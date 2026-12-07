import { createApiClient } from "@trislabcompany/framework-ui";
import { afterEach, describe, expect, it } from "vitest";
import { setIdentityApiClient } from "./http";
import { listInvitations, listRoles } from "./identity";
import { pagedOf } from "./paged";

const urls: string[] = [];

function useFake(answer: (url: URL) => unknown) {
  const fetchImpl = (async (input: RequestInfo | URL) => {
    urls.push(String(input));
    return new Response(JSON.stringify(answer(new URL(String(input), "http://localhost"))), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }) as typeof fetch;
  setIdentityApiClient(createApiClient({ fetch: fetchImpl }));
}

afterEach(() => {
  urls.length = 0;
  setIdentityApiClient(undefined);
});

describe("paged list endpoints", () => {
  it("listInvitations reads the paged answer, page after page, at the largest page size", async () => {
    useFake((url) =>
      url.searchParams.get("PageNumber") === "1"
        ? { ...pagedOf([{ id: "a" }]), hasNext: true, totalPages: 2 }
        : { ...pagedOf([{ id: "b" }]), pageNumber: 2, hasPrevious: true },
    );
    const all = await listInvitations();
    expect(all.map((i) => i.id)).toEqual(["a", "b"]);
    expect(urls).toHaveLength(2);
    expect(urls[0]).toContain("/identity/invitations?PageNumber=1&PageSize=100");
  });

  it("listInvitations of an empty page is an empty array", async () => {
    useFake(() => pagedOf([]));
    expect(await listInvitations()).toEqual([]);
  });

  it("listRoles reads the paged answer", async () => {
    useFake(() => pagedOf([{ id: "r1", name: "Admin" }]));
    expect((await listRoles()).map((r) => r.name)).toEqual(["Admin"]);
  });
});
