import { describe, expect, it } from "vitest";
import { accessibilityViolations, renderPage } from "../../testing/render";
import type { SsoLinksDto, UserDto, UserSessionDto } from "../../api/types";
import SecurityPage from "./SecurityPage";

const PROFILE: UserDto = { id: "11111111-1111-1111-1111-111111111111", email: "admin@acme.com", twoFactorEnabled: false };

const SESSION: UserSessionDto = {
  id: "22222222-2222-2222-2222-222222222222",
  userId: PROFILE.id,
  userName: "ada",
  userEmail: "admin@acme.com",
  ipAddress: "10.0.0.1",
  deviceType: "Desktop",
  browser: "Firefox",
  browserVersion: "130",
  operatingSystem: "Windows",
  osVersion: "11",
  createdAt: "2026-12-01T08:00:00Z",
  lastActivityAt: "2026-12-02T08:00:00Z",
  expiresAt: "2026-12-09T08:00:00Z",
  isActive: true,
  isCurrentSession: true,
};

const NO_LINKS: SsoLinksDto = { links: [], providers: ["entra", "google"] };

const PROVIDERS = [
  { name: "entra", label: "Microsoft" },
  { name: "google", label: "Google" },
];

const routes = {
  "GET /identity/profile": { body: PROFILE },
  "GET /identity/sso-links": { body: NO_LINKS },
  "GET /identity/sessions/me": { body: [SESSION] },
  "POST /identity/change-password": { status: 204 },
  "POST /identity/2fa/enroll": {
    body: { sharedKey: "JBSWY3DPEHPK3PXP", authenticatorUri: "otpauth://totp/Acme:admin@acme.com?secret=JBSWY3DPEHPK3PXP&issuer=Acme" },
  },
};

describe("SecurityPage", () => {
  it("shows the password, two-factor and session cards", async () => {
    const { screen } = await renderPage(<SecurityPage />, { routes });
    await expect.element(screen.getByText("Firefox 130 · Windows", { exact: false })).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Change password" })).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Enable two-factor" })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("changes the password with a post to /identity/change-password", async () => {
    const { screen, api } = await renderPage(<SecurityPage />, { routes });
    await screen.getByRole("button", { name: "Change password" }).click();
    await screen.getByLabelText("Current password").fill("old-password-1");
    await screen.getByLabelText("New password", { exact: true }).fill("new-password-22");
    await screen.getByLabelText("Confirm new password").fill("new-password-22");
    await screen.getByRole("button", { name: "Update password" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/change-password")?.body)
      .toEqual({ password: "old-password-1", newPassword: "new-password-22", confirmNewPassword: "new-password-22" });
  });

  it("enrolling two-factor shows the code form", async () => {
    const { screen } = await renderPage(<SecurityPage />, { routes });
    await screen.getByRole("button", { name: "Enable two-factor" }).click();
    await expect.element(screen.getByText("JBSWY3DPEHPK3PXP")).toBeVisible();
    await expect.element(screen.getByLabelText("6-digit code from your app")).toBeVisible();
    await expect.element(screen.getByRole("img", { name: /QR/i })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("lists the linked sign-ins, and offers to link the product's other providers", async () => {
    const { screen } = await renderPage(<SecurityPage />, {
      routes: { ...routes, "GET /identity/sso-links": { body: { ...NO_LINKS, links: [{ provider: "entra", requiredByTenant: false }] } } },
      ssoProviders: PROVIDERS,
    });
    await expect.element(screen.getByRole("button", { name: "Remove the Microsoft sign-in" })).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Link Google" })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("removes a sign-in after the confirmation, with a delete of its provider", async () => {
    const { screen, api } = await renderPage(<SecurityPage />, {
      routes: {
        ...routes,
        "GET /identity/sso-links": { body: { ...NO_LINKS, links: [{ provider: "entra", requiredByTenant: false }] } },
        "DELETE /identity/sso-links/entra": { status: 204 },
      },
      ssoProviders: PROVIDERS,
    });
    await screen.getByRole("button", { name: "Remove the Microsoft sign-in" }).click();
    await expect.element(screen.getByRole("dialog")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
    await screen.getByRole("button", { name: "Remove", exact: true }).click();
    await expect.poll(() => api.calls.some((c) => c.route === "DELETE /identity/sso-links/entra")).toBe(true);
  });

  it("keeps a sign-in that a tenant requires", async () => {
    const { screen } = await renderPage(<SecurityPage />, {
      routes: { ...routes, "GET /identity/sso-links": { body: { ...NO_LINKS, links: [{ provider: "entra", requiredByTenant: true }] } } },
      ssoProviders: PROVIDERS,
    });
    await expect.element(screen.getByText("Required by an organization you belong to")).toBeVisible();
    expect(screen.getByRole("button", { name: "Remove the Microsoft sign-in" }).query()).toBeNull();
  });

  it("says why a link was refused, from the BFF's ?ssoError=", async () => {
    const { screen } = await renderPage(<SecurityPage />, {
      routes,
      ssoProviders: PROVIDERS,
      path: "/security?ssoError=Identity.SsoLinkEmailMismatch",
      pattern: "/security",
    });
    await expect
      .element(screen.getByText("Not linked: your identity provider hasn't verified this account's e-mail address.", { exact: false }))
      .toBeVisible();
  });

  it("shows no single sign-on card when the product offers no provider", async () => {
    const { screen } = await renderPage(<SecurityPage />, { routes });
    await expect.element(screen.getByRole("button", { name: "Change password" })).toBeVisible();
    expect(screen.getByText("Single sign-on").query()).toBeNull();
  });
});
