import { afterEach, describe, expect, it, vi } from "vitest";
import { userEvent } from "vitest/browser";
import { accessibilityViolations, renderPage } from "../../testing/render";
import AcceptInvitationPage from "./AcceptInvitationPage";

const PATH = "/accept-invitation?token=tok-1&new=1";

afterEach(() => {
  vi.restoreAllMocks();
  document.querySelectorAll("form[action^='/bff/sso/']").forEach((f) => f.remove());
});

describe("AcceptInvitationPage", () => {
  it("signed out, sets a password and posts the invitation", async () => {
    const { screen, api } = await renderPage(<AcceptInvitationPage />, {
      signedOut: true,
      path: PATH,
      pattern: "/accept-invitation",
      routes: { "POST /identity/invitations/accept": { body: { tenant: "acme", tenantName: "Acme Dental" } } },
    });
    await expect.element(screen.getByRole("heading", { name: /Accept your invitation/ })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);

    await userEvent.fill(screen.getByLabelText("New password", { exact: true }), "correct-horse-1");
    await userEvent.fill(screen.getByLabelText("Confirm password", { exact: true }), "correct-horse-1");
    await userEvent.click(screen.getByRole("button", { name: "Accept invitation" }));

    await expect.element(screen.getByText("You're now a member of Acme Dental.")).toBeVisible();
    const call = api.calls.find((c) => c.route === "POST /identity/invitations/accept");
    expect(call?.body).toMatchObject({ token: "tok-1", password: "correct-horse-1" });
    expect(screen.getByRole("link", { name: "Continue to sign in" }).element().getAttribute("href")).toBe("/login?tenant=acme");
  });

  it("offers one button per provider, which posts the invitation to the BFF", async () => {
    const submit = vi.spyOn(HTMLFormElement.prototype, "submit").mockImplementation(() => {});
    const { screen } = await renderPage(<AcceptInvitationPage />, {
      signedOut: true,
      path: PATH,
      pattern: "/accept-invitation",
      ssoProviders: [{ name: "google", label: "Google" }],
    });
    await userEvent.click(screen.getByRole("button", { name: "Sign in with Google" }));

    expect(submit).toHaveBeenCalledOnce();
    const form = document.querySelector<HTMLFormElement>("form[action='/bff/sso/google/login']");
    expect(form?.method).toBe("post");
    expect(form?.querySelector<HTMLInputElement>("input[name=invitation]")?.value).toBe("tok-1");
    expect(form?.querySelector<HTMLInputElement>("input[name=returnUrl]")?.value).toBe("/");
  });

  it("has no SSO button when the product offers no provider", async () => {
    const { screen } = await renderPage(<AcceptInvitationPage />, { signedOut: true, path: PATH, pattern: "/accept-invitation" });
    await expect.element(screen.getByRole("button", { name: "Accept invitation" })).toBeVisible();
    expect(screen.getByRole("button", { name: /Sign in with/ }).elements()).toHaveLength(0);
  });

  it("shows the error the BFF sent back", async () => {
    const { screen } = await renderPage(<AcceptInvitationPage />, {
      signedOut: true,
      path: `${PATH}&ssoError=Identity.SsoRequired`,
      pattern: "/accept-invitation",
      ssoProviders: [{ name: "google", label: "Google" }],
    });
    await expect.element(screen.getByText(/Identity\.SsoRequired/)).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });
});
