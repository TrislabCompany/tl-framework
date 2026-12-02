import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import type { SignInPolicyDto } from "../../api/types";
import { accessibilityViolations, renderPage } from "../../testing/render";
import SignInPolicyPage from "./SignInPolicyPage";

const POLICY: SignInPolicyDto = { requiredSsoProvider: null, providers: ["entra", "google"] };
const VIEW = "Permissions.SignInPolicy.View";
const MANAGE = "Permissions.SignInPolicy.Manage";

describe("SignInPolicyPage", () => {
  it("shows the current choice and saves a new one", async () => {
    const { screen, api } = await renderPage(<SignInPolicyPage />, {
      permissions: [VIEW, MANAGE],
      routes: {
        "GET /identity/sign-in-policy": { body: POLICY },
        "PUT /identity/sign-in-policy": { status: 204 },
      },
    });
    await expect.element(screen.getByRole("heading", { name: "Sign-in policy" })).toBeVisible();
    await expect.element(screen.getByRole("radio", { name: "Password or any sign-in" })).toBeChecked();
    expect(await accessibilityViolations()).toEqual([]);

    await userEvent.click(screen.getByRole("radio", { name: "Only google" }));
    await userEvent.click(screen.getByRole("button", { name: "Save policy" }));

    await expect.element(screen.getByText("Sign-in policy saved.")).toBeVisible();
    expect(api.calls.find((c) => c.route === "PUT /identity/sign-in-policy")?.body).toEqual({ requiredSsoProvider: "google" });
  });

  it("shows the required provider as chosen", async () => {
    const { screen } = await renderPage(<SignInPolicyPage />, {
      permissions: [VIEW, MANAGE],
      routes: { "GET /identity/sign-in-policy": { body: { ...POLICY, requiredSsoProvider: "entra" } } },
    });
    await expect.element(screen.getByRole("radio", { name: "Only entra" })).toBeChecked();
  });

  it("is read-only without the Manage permission", async () => {
    const { screen } = await renderPage(<SignInPolicyPage />, {
      permissions: [VIEW],
      routes: { "GET /identity/sign-in-policy": { body: POLICY } },
    });
    await expect.element(screen.getByRole("radio", { name: "Only google" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Save policy" }).elements()).toHaveLength(0);
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("says so when no provider is set up", async () => {
    const { screen } = await renderPage(<SignInPolicyPage />, {
      permissions: [VIEW, MANAGE],
      routes: { "GET /identity/sign-in-policy": { body: { requiredSsoProvider: null, providers: [] } } },
    });
    await expect.element(screen.getByText(/Single sign-on isn't set up/)).toBeVisible();
  });
});
