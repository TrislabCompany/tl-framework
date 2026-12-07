import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import type { RoleDto } from "../../api/types";
import { identityTranslations } from "../../i18n";
import { pagedOf } from "../../api/paged";
import { accessibilityViolations, renderPage } from "../../testing/render";
import RolesPage from "./RolesPage";

const AUDITOR: RoleDto = {
  id: "aaaaaaaa-0000-0000-0000-000000000001",
  name: "Auditor",
  description: "Reads the audit trail",
  permissions: ["Permissions.AuditTrails.View", "Permissions.Users.View"],
};

const ADMIN: RoleDto = {
  id: "aaaaaaaa-0000-0000-0000-000000000002",
  name: "Admin",
  description: null,
  permissions: [],
};

const routes = {
  "GET /identity/roles": { body: pagedOf([AUDITOR, ADMIN]) },
  "POST /identity/roles": { status: 200, body: AUDITOR },
};

const permissions = ["Permissions.Roles.Update", "Permissions.Roles.Create"];

describe("RolesPage", () => {
  it("lists the roles with their permission counts", async () => {
    const { screen } = await renderPage(<RolesPage />, { routes, permissions });
    await expect.element(screen.getByRole("heading", { name: "Roles" })).toBeVisible();
    await expect.element(screen.getByRole("link", { name: /Auditor/ })).toBeVisible();
    await expect.element(screen.getByText("2 permissions").last()).toBeVisible();
    await expect.element(screen.getByText("2 roles", { exact: true }).last()).toBeVisible();
    await expect.element(screen.getByText("System").last()).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<RolesPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Auditor/ })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("creates a role", async () => {
    const { screen, api } = await renderPage(<RolesPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Auditor/ })).toBeVisible();
    await screen.getByRole("button", { name: "New role" }).click();
    await userEvent.fill(screen.getByLabelText(/Name/), "Reviewer");
    await screen.getByRole("button", { name: "Create role" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/roles")?.body)
      .toMatchObject({ name: "Reviewer" });
  });

  it("hides the create button without the permission", async () => {
    const { screen, api } = await renderPage(<RolesPage />, { routes, permissions: ["Permissions.Roles.Update"] });
    await expect.element(screen.getByRole("link", { name: /Auditor/ })).toBeVisible();
    await expect.poll(() => api.calls.some((c) => c.route === "GET /identity/permissions")).toBe(true);
    expect(screen.getByRole("button", { name: "New role" }).query()).toBeNull();
  });

  it("speaks Slovenian", async () => {
    const { screen, i18n } = await renderPage(<RolesPage />, { routes, permissions });
    // The harness switches the language before it loads the namespaces, so load this page's catalog here.
    i18n.addResourceBundle("sl-SI", "identityRoles", (await identityTranslations["sl-SI"].identityRoles()).default, true, true);
    await i18n.changeLanguage("sl-SI");
    await expect.element(screen.getByRole("heading", { name: "Vloge" })).toBeVisible();
  });
});
