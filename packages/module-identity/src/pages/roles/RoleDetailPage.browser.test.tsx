import { describe, expect, it } from "vitest";
import type { PermissionCatalogEntryDto, RoleDto } from "../../api/types";
import { accessibilityViolations, renderPage } from "../../testing/render";
import RoleDetailPage from "./RoleDetailPage";

const ID = "aaaaaaaa-0000-0000-0000-000000000001";

const AUDITOR: RoleDto = {
  id: ID,
  name: "Auditor",
  description: "Reads the audit trail",
  permissions: ["Permissions.Users.View"],
};

const CATALOG: PermissionCatalogEntryDto[] = [
  { name: "Permissions.Users.View", resource: "Users", action: "View", description: "See the users", isBasic: true, isRoot: false },
  { name: "Permissions.Users.Create", resource: "Users", action: "Create", description: "Add users", isBasic: false, isRoot: false },
  { name: "Permissions.Reports.View", resource: "Reports", action: "View", description: "See the reports", isBasic: false, isRoot: false },
];

const routes = {
  [`GET /identity/${ID}/permissions`]: { body: AUDITOR },
  [`PUT /identity/${ID}/permissions`]: { body: "ok" },
  "GET /identity/permissions/catalog": { body: CATALOG },
  [`DELETE /identity/roles/${ID}`]: { status: 204 },
};

const options = { routes, path: `/roles/${ID}`, pattern: "/roles/:roleId" };

describe("RoleDetailPage", () => {
  it("shows the role and its permissions", async () => {
    const { screen } = await renderPage(<RoleDetailPage />, { ...options, permissions: ["Permissions.Roles.Update"] });
    await expect.element(screen.getByRole("heading", { name: "Auditor" })).toBeVisible();
    await expect.element(screen.getByLabelText("Description")).toHaveValue("Reads the audit trail");
    await expect.element(screen.getByRole("button", { name: "Toggle all Users" })).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Toggle all Reports" })).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<RoleDetailPage />, { ...options, permissions: ["Permissions.Roles.Update"] });
    await expect.element(screen.getByRole("heading", { name: "Auditor" })).toBeVisible();
    await screen.getByRole("button", { name: /^Users/, exact: false }).first().click();
    await expect.element(screen.getByText("Add users")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("saves the permissions", async () => {
    const { screen, api } = await renderPage(<RoleDetailPage />, { ...options, permissions: ["Permissions.Roles.Update"] });
    await expect.element(screen.getByRole("heading", { name: "Auditor" })).toBeVisible();
    await screen.getByRole("button", { name: "Toggle all Reports" }).click();
    await screen.getByRole("button", { name: "Save changes" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === `PUT /identity/${ID}/permissions`)?.body)
      .toEqual({ roleId: ID, permissions: ["Permissions.Users.View", "Permissions.Reports.View"] });
  });

  it("deletes the role, with the permission", async () => {
    const { screen, api } = await renderPage(<RoleDetailPage />, {
      ...options,
      permissions: ["Permissions.Roles.Update", "Permissions.Roles.Delete"],
    });
    await screen.getByRole("button", { name: "Delete role" }).click();
    await screen.getByRole("dialog").getByRole("button", { name: "Delete role" }).click();
    await expect.poll(() => api.calls.some((c) => c.route === `DELETE /identity/roles/${ID}`)).toBe(true);
  });

  it("hides the delete button without the permission", async () => {
    const { screen, api } = await renderPage(<RoleDetailPage />, { ...options, permissions: ["Permissions.Roles.Update"] });
    await expect.element(screen.getByRole("heading", { name: "Auditor" })).toBeVisible();
    await expect.poll(() => api.calls.some((c) => c.route === "GET /identity/permissions")).toBe(true);
    expect(screen.getByRole("button", { name: "Delete role" }).query()).toBeNull();
  });
});
