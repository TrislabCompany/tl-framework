import { describe, expect, it, vi } from "vitest";
import { ApiError, CSRF_HEADER, asApiError, createApiClient, withQuery } from "./apiClient";
import { acceptInvitationBySso, getBffSession, linkSsoProvider, readSsoError, signOut, ssoLoginUrl, submitSsoTwoFactor } from "./bffSession";

type Call = { url: string; init: RequestInit };

function fakeFetch(answer: () => Response) {
  const calls: Call[] = [];
  const fetch = vi.fn(async (url: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ url: String(url), init: init ?? {} });
    return answer();
  }) as unknown as typeof globalThis.fetch;
  return { fetch, calls };
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

const header = (call: Call, name: string) => (call.init.headers as Record<string, string>)[name];

/** The ApiError a call rejects with; fails the test when it succeeds. */
const failure = (call: Promise<unknown>): Promise<ApiError> =>
  call.then(() => {
    throw new Error("The call succeeded.");
  }, asApiError);

describe("createApiClient", () => {
  it("calls the API on its own origin with the session cookie, and no token", async () => {
    const { fetch, calls } = fakeFetch(() => json({ id: "u1" }));
    const client = createApiClient({ fetch });

    expect(await client.get("/identity/me")).toEqual({ id: "u1" });
    expect(calls[0].url).toBe("/api/v1/identity/me");
    expect(calls[0].init.credentials).toBe("same-origin");
    expect(header(calls[0], "Authorization")).toBeUndefined();
  });

  it("sends the antiforgery header on every unsafe call, and not on a read", async () => {
    const { fetch, calls } = fakeFetch(() => new Response(null, { status: 204 }));
    const client = createApiClient({ fetch });

    await client.get("/a");
    await client.post("/a", { x: 1 });
    await client.put("/a", {});
    await client.patch("/a", {});
    await client.delete("/a");

    expect(calls.map((c) => header(c, CSRF_HEADER))).toEqual([undefined, "1", "1", "1", "1"]);
    expect(calls[1].init.body).toBe('{"x":1}');
    expect(header(calls[1], "Content-Type")).toBe("application/json");
  });

  it("refuses another origin: it would get no cookie and would bypass the BFF", () => {
    expect(() => createApiClient({ baseUrl: "https://api.example.com/api/v1" })).toThrow(/own origin/);
    expect(() => createApiClient({ baseUrl: "//api.example.com" })).toThrow(/own origin/);
    expect(() => createApiClient({ baseUrl: "/api/v2/" })).not.toThrow();
  });

  it("reads the API's ProblemDetails into the error", async () => {
    const { fetch } = fakeFetch(() =>
      json({ title: "Forbidden", detail: "Sign in with entra.", code: "Identity.SsoRequired", errors: ["entra"], traceId: "t-1" }, 403),
    );
    const error = await failure(createApiClient({ fetch }).post("/identity/token/issue", {}));

    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(403);
    expect(error.code).toBe("Identity.SsoRequired");
    expect(error.details.errors).toEqual(["entra"]);
    expect(error.traceId).toBe("t-1");
    expect(error.display).toBe("Sign in with entra.");
  });

  it("keeps a validator's messages by field", async () => {
    const { fetch } = fakeFetch(() => json({ title: "Validation", errors: { Email: ["Required."] } }, 400));
    const error = await failure(createApiClient({ fetch }).post("/x", {}));
    expect(error.details.fieldErrors).toEqual({ Email: ["Required."] });
    expect(error.details.errors).toBeUndefined();
  });

  it("answers undefined for an empty body, and text for a body that isn't JSON", async () => {
    let answer = new Response("", { status: 200, headers: { "Content-Type": "application/json" } });
    const { fetch } = fakeFetch(() => answer);
    const client = createApiClient({ fetch });
    expect(await client.post("/x")).toBeUndefined();
    answer = new Response("pong", { status: 200, headers: { "Content-Type": "text/plain" } });
    expect(await client.get("/ping")).toBe("pong");
  });

  it("tells the app when the session ended", async () => {
    const onUnauthorized = vi.fn();
    const { fetch } = fakeFetch(() => new Response(null, { status: 401 }));
    const error = await failure(createApiClient({ fetch, onUnauthorized }).get("/x"));
    expect(error.status).toBe(401);
    expect(onUnauthorized).toHaveBeenCalledWith(error);
  });

  it("turns a failed connection into an ApiError with status 0", async () => {
    const fetch = vi.fn(async () => {
      throw new TypeError("Failed to fetch");
    }) as unknown as typeof globalThis.fetch;
    const error = await failure(createApiClient({ fetch }).get("/x"));
    expect(error.status).toBe(0);
    expect(error.message).toBe("Failed to fetch");
  });

  it("builds the query, leaving out empty values and repeating arrays", () => {
    expect(withQuery("/users", { page: 2, search: "a b", status: null, role: ["x", "y"], none: undefined })).toBe(
      "/users?page=2&search=a+b&role=x&role=y",
    );
    expect(withQuery("/users?x=1", { y: true })).toBe("/users?x=1&y=true");
    expect(withQuery("/users", {})).toBe("/users");
  });
});

describe("the BFF's routes", () => {
  it("reads the session", async () => {
    const { fetch, calls } = fakeFetch(() => json({ isSignedIn: false, tenantSelection: null, twoFactorRequired: true }));
    expect(await getBffSession({ fetch })).toEqual({ isSignedIn: false, impersonating: false, tenantSelection: null, twoFactorRequired: true });
    expect(calls[0].url).toBe("/bff/session");
    expect(calls[0].init.credentials).toBe("same-origin");
  });

  it("signs out and sends the two-factor code with the antiforgery header", async () => {
    const { fetch, calls } = fakeFetch(() => json({ isSignedIn: true }));
    await signOut({ fetch });
    expect(await submitSsoTwoFactor("123456", { fetch })).toEqual({ isSignedIn: true });

    expect(calls.map((c) => [c.url, c.init.method, header(c, CSRF_HEADER)])).toEqual([
      ["/bff/logout", "POST", "1"],
      ["/bff/sso/two-factor", "POST", "1"],
    ]);
    expect(calls[1].init.body).toBe('{"code":"123456"}');
  });

  it("starts a provider's sign-in with a return address on this origin only", () => {
    expect(ssoLoginUrl("entra", { returnUrl: "/users?x=1", tenant: "acme" })).toBe(
      "/bff/sso/entra/login?returnUrl=%2Fusers%3Fx%3D1&tenant=acme",
    );
    for (const foreign of ["https://evil.example", "//evil.example", "/\\evil.example", "users"]) {
      expect(ssoLoginUrl("entra", { returnUrl: foreign })).toBe("/bff/sso/entra/login?returnUrl=%2F");
    }
  });

  it("accepts an invitation by SSO with a posted form, so the token is in no URL", () => {
    const { doc, appended } = fakeDocument();

    acceptInvitationBySso("entra", "tok_ABCDEFGHIJKLMNOP", { returnUrl: "https://evil.example", document: doc });

    expect(appended).toHaveLength(1);
    expect(appended[0]).toMatchObject({
      method: "POST",
      action: "/bff/sso/entra/login",
      inputs: { invitation: "tok_ABCDEFGHIJKLMNOP", returnUrl: "/" },
      submitted: true,
    });
  });

  it("links a provider with a posted form that returns to a local page", () => {
    const { doc, appended } = fakeDocument();

    linkSsoProvider("entra", { returnUrl: "/identity/security", document: doc });

    expect(appended).toHaveLength(1);
    expect(appended[0]).toMatchObject({
      method: "POST",
      action: "/bff/sso/entra/link",
      inputs: { returnUrl: "/identity/security" },
      submitted: true,
    });
  });

  it("reads the code of a refused SSO sign-in", () => {
    expect(readSsoError("?ssoError=Identity.SsoRequired")).toBe("Identity.SsoRequired");
    expect(readSsoError("?x=1")).toBeUndefined();
  });
});

/** A document that keeps the forms appended to its body, with their inputs. */
function fakeDocument() {
  const appended: { method: string; action: string; inputs: Record<string, string>; submitted: boolean }[] = [];
  const doc = {
    createElement: (tag: string) => {
      if (tag === "form") {
        const form = {
          method: "",
          action: "",
          hidden: false,
          inputs: {} as Record<string, string>,
          submitted: false,
          appendChild: (input: { name: string; value: string }) => (form.inputs[input.name] = input.value),
          submit: () => (form.submitted = true),
        };
        return form;
      }
      return { type: "", name: "", value: "" };
    },
    body: { appendChild: (form: (typeof appended)[number]) => appended.push(form) },
  } as unknown as Document;
  return { doc, appended };
}
