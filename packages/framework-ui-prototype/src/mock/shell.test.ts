// @vitest-environment jsdom
import { beforeEach, describe, expect, it } from "vitest";
import { fileRoutes, installMockUploads, type MockFiles } from "./files.js";
import { createMockFetch } from "./mockApi.js";
import { localized, shellRoutes, type MockUser, type ShellOptions } from "./shell.js";

const user: MockUser = { id: "u-1", email: "ana@example.com", firstName: "Ana", lastName: "Novak", tenantId: "t-1", tenantName: "Demo", permissions: ["Permissions.Items.View"] };
const real: typeof fetch = async () => new Response("real");

function api(options: Partial<ShellOptions> = {}) {
  const mock = createMockFetch({ delayMs: 0, routes: shellRoutes({ user, ...options }) }, real, "http://app.test");
  const call = async (method: string, path: string, body?: unknown) => {
    const response = await mock(`/api/v1${path}`, { method, body: body === undefined ? undefined : JSON.stringify(body) });
    return { status: response.status, body: response.status === 204 ? null : await response.json(), headers: response.headers };
  };
  return { mock, call, get: async (path: string) => (await call("GET", path)).body };
}

beforeEach(() => {
  sessionStorage.clear();
  document.documentElement.lang = "en-US";
});

describe("the shell's routes", () => {
  it("say who is signed in and what they may do", async () => {
    const { mock, get } = api();
    expect(await (await mock("/bff/session")).json()).toMatchObject({ isSignedIn: true });
    expect(await get("/identity/me")).toMatchObject({ displayName: "Ana Novak", tenantId: "t-1" });
    expect(await get("/identity/permissions")).toEqual(["Permissions.Items.View"]);
  });

  it("answer every call the dashboard's shell and overview make", async () => {
    const { call, get } = api();
    const calls = [
      "/identity/me",
      "/identity/permissions",
      "/identity/profile",
      "/identity/profile/tenants",
      "/identity/impersonation/requests/mine",
      "/tenants/me/status",
      "/translations/overrides",
      "/notifications?pageSize=30",
      "/notifications/unread-count",
      "/chat/channels?pageSize=100",
      "/billing/subscriptions/me",
      "/billing/usage",
      "/audits?PageNumber=1&PageSize=5",
    ];
    for (const path of calls) expect((await call("GET", path)).status, path).toBe(200);
    expect(await get("/billing/subscriptions/me")).toMatchObject({ tenantId: "t-1", planKey: "Prototype", status: "Active" });
    expect(await get("/billing/usage")).toEqual([]);
    expect(await get("/audits?PageSize=5")).toMatchObject({ items: [], totalCount: 0, pageSize: 5 });
  });

  it("answer the pages that billing and auditing permissions open, with nothing in them", async () => {
    const { get } = api();
    expect(await get("/billing/limits/me")).toEqual([]);
    expect(await get("/billing/invoices/me")).toMatchObject({ items: [] });
    expect(await get("/audits/mine")).toMatchObject({ items: [] });
    expect(await get("/audits/summary")).toMatchObject({ eventsByType: {}, eventsBySeverity: {} });
    expect(await get("/audits/by-correlation/abc")).toEqual([]);
  });

  it("sign out, stay signed out, and sign in again with any password", async () => {
    const first = api();
    await first.mock("/bff/logout", { method: "POST" });
    const reloaded = api();
    expect(await (await reloaded.mock("/bff/session")).json()).toMatchObject({ isSignedIn: false });
    expect((await reloaded.call("GET", "/identity/me")).status).toBe(401);
    await reloaded.call("POST", "/identity/token/issue", { email: "x", password: "y" });
    expect((await reloaded.call("GET", "/identity/me")).status).toBe(200);
  });

  it("check the sign-in the product gives", async () => {
    const other = { ...user, id: "u-2", firstName: "Bor" };
    const { call, get } = api({ signIn: (email) => (email === "bor@example.com" ? other : "No such account.") });
    const refused = await call("POST", "/identity/token/issue", { email: "x", password: "y" });
    expect(refused).toMatchObject({ status: 401, body: { detail: "No such account." } });
    await call("POST", "/identity/token/issue", { email: "bor@example.com", password: "y" });
    expect(await get("/identity/me")).toMatchObject({ id: "u-2", firstName: "Bor" });
  });

  it("keep a changed profile", async () => {
    const { call, get } = api();
    await call("PUT", "/identity/profile", { firstName: "Eva" });
    await call("PUT", "/identity/profile/image", { imageUrl: "data:x" });
    expect(await get("/identity/profile")).toMatchObject({ firstName: "Eva", lastName: "Novak", imageUrl: "data:x" });
  });

  it("list, count and read notifications in the language on screen", async () => {
    const { call, get } = api({
      notifications: [
        { id: "n-1", type: "t", title: { en: "Hello", "sl-SI": "Živjo", de: "Hallo" }, body: { en: "Body" } },
        { id: "n-2", type: "t", title: { en: "Two" }, body: { en: "Body" } },
      ],
    });
    document.documentElement.lang = "de-DE";
    expect((await get("/notifications"))[0]).toMatchObject({ title: "Hallo", body: "Body" });
    expect(await get("/notifications/unread-count")).toBe(2);
    await call("POST", "/notifications/n-1/read");
    expect(await get("/notifications?unreadOnly=true")).toHaveLength(1);
    expect((await call("POST", "/notifications/read-all")).body).toEqual({ updated: 1 });
  });

  it("end the other sessions", async () => {
    const { call, get } = api();
    await call("POST", "/identity/sessions/revoke-all");
    expect((await get("/identity/sessions/me")).map((s: { isActive: boolean }) => s.isActive)).toEqual([true, false]);
  });

  it("mock the theme only when the product gives one", async () => {
    expect((await api().call("GET", "/tenants/theme")).status).toBe(404);
    const { call, get } = api({ theme: { isDefault: true } });
    await call("PUT", "/tenants/theme", { isDefault: false });
    expect(await get("/tenants/theme")).toEqual({ isDefault: false });
    await call("POST", "/tenants/theme/reset");
    expect(await get("/tenants/theme")).toEqual({ isDefault: true });
  });

  it("pick a text by language, with English as the fallback", () => {
    const text = { en: "en", "sl-SI": "sl", "sr-Latn-RS": "sr" };
    expect(localized(text, "sl")).toBe("sl");
    expect(localized(text, "sr-Latn-RS")).toBe("sr");
    expect(localized(text, "it-IT")).toBe("en");
    expect(localized({ fr: "fr" }, "it")).toBe("fr");
  });
});

describe("uploads", () => {
  it("takes the three steps and hands the bytes back", async () => {
    const files: MockFiles = new Map();
    installMockUploads(files);
    const mock = createMockFetch({ delayMs: 0, routes: fileRoutes(files) }, real, "http://app.test");
    const post = async (path: string, body?: unknown) => (await mock(path, { method: "POST", body: JSON.stringify(body) })).json();
    const { fileAssetId, uploadUrl } = await post("/api/v1/files/upload-url", { fileName: "a.txt", contentType: "text/plain", sizeBytes: 2, ownerType: "Item" });

    await new Promise<void>((resolve, reject) => {
      const request = new XMLHttpRequest();
      request.open("PUT", uploadUrl);
      request.setRequestHeader("Content-Type", "text/plain");
      request.addEventListener("load", () => (request.status === 200 ? resolve() : reject(new Error(String(request.status)))));
      request.addEventListener("error", reject);
      request.send(new Blob(["hi"], { type: "text/plain" }));
    });

    expect(await post(`/api/v1/files/${fileAssetId}/finalize`)).toMatchObject({ originalFileName: "a.txt", publicUrl: "data:text/plain;base64,aGk=" });
  });
});
