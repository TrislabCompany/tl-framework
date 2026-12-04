import { describe, expect, it, vi } from "vitest";
import { CSRF_HEADER } from "./apiClient";
import { getBffSession, handOffImpersonation } from "./bffSession";

interface FakeForm {
  method?: string;
  action?: string;
  children: { name?: string; value?: string }[];
  appendChild(child: { name?: string; value?: string }): void;
  submit(): void;
}

/** Just enough of a Document for the page that posts a form. */
function fakeDocument(submitted: FakeForm[]): Document {
  return {
    createElement: () => {
      const form: FakeForm = {
        children: [],
        appendChild(child) {
          this.children.push(child);
        },
        submit() {
          submitted.push(this);
        },
      };
      return form;
    },
    body: { appendChild: () => undefined },
  } as unknown as Document;
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

describe("handOffImpersonation", () => {
  it("asks the BFF for a code and posts it, in a form, to the address the BFF names", async () => {
    const code = "c".repeat(43);
    const fetchMock = vi.fn(async () => json({ url: "https://dashboard.example.com/bff/impersonation/redeem", code, expiresAt: "2026-12-03T10:00:00Z" }));
    const submitted: FakeForm[] = [];

    await handOffImpersonation("dashboard", { fetch: fetchMock as unknown as typeof fetch, document: fakeDocument(submitted) });

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe("/bff/impersonation/handoff");
    expect(init.method).toBe("POST");
    expect((init.headers as Record<string, string>)[CSRF_HEADER]).toBe("1");
    expect(JSON.parse(init.body as string)).toEqual({ target: "dashboard" });
    expect(submitted).toHaveLength(1);
    expect(submitted[0]).toMatchObject({ method: "POST", action: "https://dashboard.example.com/bff/impersonation/redeem" });
    // The code is in the form's body, not in the address.
    expect(submitted[0]!.action).not.toContain(code);
    expect(submitted[0]!.children).toMatchObject([{ name: "code", value: code }]);
  });

  it("posts nothing when the BFF refuses", async () => {
    const fetchMock = vi.fn(async () => json({ title: "There is no impersonation to hand over.", status: 400 }, 400));
    const submitted: FakeForm[] = [];

    await expect(
      handOffImpersonation("dashboard", { fetch: fetchMock as unknown as typeof fetch, document: fakeDocument(submitted) }),
    ).rejects.toMatchObject({ status: 400 });
    expect(submitted).toHaveLength(0);
  });
});

describe("getBffSession", () => {
  it("says whether the session impersonates", async () => {
    const fetchMock = vi.fn(async () => json({ isSignedIn: true, impersonating: true }));
    expect(await getBffSession({ fetch: fetchMock as unknown as typeof fetch })).toMatchObject({ isSignedIn: true, impersonating: true });

    const plain = vi.fn(async () => json({ isSignedIn: true }));
    expect(await getBffSession({ fetch: plain as unknown as typeof fetch })).toMatchObject({ impersonating: false });
  });
});
