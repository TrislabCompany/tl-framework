import { afterEach, describe, expect, it } from "vitest";
import { createApiClient } from "@trislabcompany/framework-ui";
import { createParty, deleteParty, findDuplicates, searchParties, setDoNotContact } from "./parties";
import { setPartiesApiClient } from "./http";

function recorder(answer: unknown = {}) {
  const calls: { method: string; url: string; body: unknown }[] = [];
  const fetchImpl = (async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ method: (init?.method ?? "GET").toUpperCase(), url: String(input), body: typeof init?.body === "string" ? JSON.parse(init.body) : undefined });
    return new Response(JSON.stringify(answer), { status: 200, headers: { "Content-Type": "application/json" } });
  }) as typeof fetch;
  setPartiesApiClient(createApiClient({ fetch: fetchImpl }));
  return calls;
}

afterEach(() => setPartiesApiClient(undefined));

describe("the parties API client", () => {
  it("searches with only the filters that are set", async () => {
    const calls = recorder({ items: [] });
    await searchParties({ search: "ana", kind: "Person", pageNumber: 2 });
    expect(calls[0].url).toContain("/parties?");
    const query = new URL(calls[0].url, "http://x").searchParams;
    expect(Object.fromEntries(query)).toEqual({ search: "ana", kind: "Person", pageNumber: "2" });
  });

  it("asks for duplicates by e-mail and tax number", async () => {
    const calls = recorder([]);
    await findDuplicates(" a@b.test ", undefined, "id-1");
    const query = new URL(calls[0].url, "http://x").searchParams;
    expect(Object.fromEntries(query)).toEqual({ email: "a@b.test", excludePartyId: "id-1" });
    expect(new URL(calls[0].url, "http://x").pathname).toMatch(/\/parties\/duplicates$/);
  });

  it("creates, sets do-not-contact and deletes with the right verbs and bodies", async () => {
    const calls = recorder("abc");
    await createParty({ kind: "Person", name: "Ana" });
    await setDoNotContact("abc", true, "asked");
    await deleteParty("abc");
    expect(calls.map((c) => c.method)).toEqual(["POST", "PUT", "DELETE"]);
    expect(calls[0].body).toEqual({ kind: "Person", name: "Ana" });
    expect(calls[1].url).toContain("/parties/abc/do-not-contact");
    expect(calls[1].body).toEqual({ doNotContact: true, reason: "asked" });
  });
});
