import { describe, expect, it } from "vitest";
import { ImpersonationBanner } from "./ImpersonationBanner";
import { ME, renderPage } from "./testing/render";

const looking = {
  ...ME,
  displayName: "Ada Lovelace",
  impersonation: { actorUserId: "a", actorTenantId: "root", actorDisplayName: "Pat Operator" },
};

describe("ImpersonationBanner", () => {
  it("says who looks in as whom, and ends it through the BFF", async () => {
    const { screen, api } = await renderPage(<ImpersonationBanner />, {
      me: looking,
      // Refused, so the test page does not navigate away; the call is what counts.
      routes: { "POST /identity/impersonation/end": { status: 502, body: { title: "Bad Gateway", status: 502 } } },
    });
    await expect.element(screen.getByText("Pat Operator is looking in as Ada Lovelace. Everything is read only.")).toBeVisible();
    await screen.getByRole("button", { name: "Stop looking in" }).click();
    await expect.poll(() => api.calls.some((c) => c.route === "POST /identity/impersonation/end")).toBe(true);
    await expect.element(screen.getByText("Could not end looking in")).toBeVisible();
  });

  it("shows nothing when nobody impersonates", async () => {
    const { screen } = await renderPage(<ImpersonationBanner />);
    await expect.poll(() => screen.getByRole("status").query()).toBeNull();
  });
});
