import { describe, expect, it, vi } from "vitest";
import { idAt, json, paged } from "./http.js";
import { createMockFetch } from "./mockApi.js";

const origin = "http://app.test";
const real = vi.fn<typeof fetch>(async () => new Response("real"));
const mock = createMockFetch(
  {
    delayMs: 0,
    routes: [
      { method: "GET", pattern: /^\/api\/v1\/items$/, handle: ({ url }) => json(paged([1, 2, 3], url)) },
      { method: "POST", pattern: /^\/api\/v1\/items$/, handle: ({ body, headers }) => json({ body, tag: headers.get("x-tag") }, { status: 201 }) },
      { method: "GET", pattern: /^\/config\.json$/, handle: () => json({ PLATFORM_ENVIRONMENT: "prototype" }) },
    ],
  },
  real,
  origin,
);

describe("the mock API", () => {
  it("answers the calls its routes know", async () => {
    expect(await (await mock("/api/v1/items?PageSize=2&PageNumber=2")).json()).toMatchObject({ items: [3], totalPages: 2, hasPrevious: true, hasNext: false });
    const posted = await mock("/api/v1/items", { method: "POST", body: JSON.stringify({ a: 1 }), headers: { "x-tag": "t" } });
    expect(posted.status).toBe(201);
    expect(await posted.json()).toEqual({ body: { a: 1 }, tag: "t" });
    expect(await (await mock("/config.json")).json()).toEqual({ PLATFORM_ENVIRONMENT: "prototype" });
    expect(real).not.toHaveBeenCalled();
  });

  it("answers 404 for a backend call no route knows", async () => {
    for (const path of ["/api/v1/none", "/bff/none"]) {
      const response = await mock(path);
      expect(response.status).toBe(404);
      expect((await response.json()).detail).toContain("not part of the prototype");
    }
  });

  it("has no live transport", async () => {
    await expect(mock("/api/v1/sse/stream")).rejects.toThrow("No live connection");
    await expect(mock("/api/v1/realtime/hub/negotiate", { method: "POST" })).rejects.toThrow("No live connection");
  });

  it("leaves everything else to the real fetch", async () => {
    expect(await (await mock("/assets/app.js")).text()).toBe("real");
    expect(await (await mock("https://other.test/api/v1/items")).text()).toBe("real");
  });

  it("reads an id from the end of a path", () => {
    const url = new URL("/api/v1/users/a%20b/roles", origin);
    expect(idAt(url, 1)).toBe("a b");
    expect(idAt(url, 0)).toBe("roles");
  });
});
