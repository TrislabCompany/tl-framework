import { createApiClient } from "@trislabcompany/framework-ui";
import { afterEach, describe, expect, it } from "vitest";
import { apiFetch, setIdentityApiClient } from "./http";
import { searchUsers } from "./identity";

const calls: { url: string; method: string; body: unknown; headers: Headers }[] = [];

function useFake(status = 200, body: unknown = { ok: true }) {
  const fetchImpl = (async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push({
      url: String(input),
      method: init?.method ?? "GET",
      body: typeof init?.body === "string" ? JSON.parse(init.body) : undefined,
      headers: new Headers(init?.headers),
    });
    return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
  }) as typeof fetch;
  setIdentityApiClient(createApiClient({ fetch: fetchImpl }));
}

afterEach(() => {
  calls.length = 0;
  setIdentityApiClient(undefined);
});

describe("apiFetch", () => {
  it("calls /api/v1 on the page's origin with the body as JSON and the BFF's CSRF header", async () => {
    useFake();
    await apiFetch("/identity/invitations", { method: "POST", body: { email: "new@acme.com" } });
    expect(calls).toHaveLength(1);
    expect(calls[0].url).toBe("/api/v1/identity/invitations");
    expect(calls[0].method).toBe("POST");
    expect(calls[0].body).toEqual({ email: "new@acme.com" });
    expect(calls[0].headers.get("X-CSRF")).toBe("1");
    expect(calls[0].headers.get("Authorization")).toBeNull();
  });

  it("sends the query of a search as the API names it", async () => {
    useFake(200, { items: [], pageNumber: 1, pageSize: 20, totalCount: 0, totalPages: 0, hasNext: false, hasPrevious: false });
    await searchUsers({ search: "ada", isActive: true });
    expect(calls[0].url).toBe("/api/v1/identity/users/search?PageNumber=1&PageSize=20&Search=ada&IsActive=true");
  });

  it("rejects with the API's problem", async () => {
    useFake(403, { title: "Forbidden", detail: "No.", code: "Identity.Forbidden" });
    await expect(apiFetch("/identity/users/x", { method: "DELETE" })).rejects.toMatchObject({ status: 403, code: "Identity.Forbidden" });
  });
});
