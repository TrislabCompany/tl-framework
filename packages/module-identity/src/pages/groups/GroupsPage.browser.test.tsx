import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import type { GroupDto } from "../../api/types";
import { accessibilityViolations, renderPage } from "../../testing/render";
import GroupsPage from "./GroupsPage";

const ENGINEERING: GroupDto = {
  id: "bbbbbbbb-0000-0000-0000-000000000001",
  name: "Engineering",
  description: "Engineers across the stack",
  isDefault: true,
  isSystemGroup: false,
  memberCount: 3,
  roleIds: ["r1"],
  roleNames: ["Auditor"],
  createdAt: "2026-11-01T10:00:00Z",
};

const routes = {
  "GET /identity/groups": { body: [ENGINEERING] },
  "POST /identity/groups": { body: ENGINEERING },
};

const permissions = ["Permissions.Groups.Update", "Permissions.Groups.Create"];

describe("GroupsPage", () => {
  it("lists the groups with their composition", async () => {
    const { screen } = await renderPage(<GroupsPage />, { routes, permissions });
    await expect.element(screen.getByRole("heading", { name: "Groups" })).toBeVisible();
    await expect.element(screen.getByRole("link", { name: /Engineering/ })).toBeVisible();
    await expect.element(screen.getByText("3 members").last()).toBeVisible();
    await expect.element(screen.getByText("Default").last()).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<GroupsPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Engineering/ })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("creates a group", async () => {
    const { screen, api } = await renderPage(<GroupsPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Engineering/ })).toBeVisible();
    await screen.getByRole("button", { name: "New group" }).click();
    await userEvent.fill(screen.getByLabelText(/Name/), "Support");
    await screen.getByRole("button", { name: "Create group" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/groups")?.body)
      .toEqual({ name: "Support", isDefault: false, roleIds: [] });
  });

  it("hides the create button without the permission", async () => {
    const { screen, api } = await renderPage(<GroupsPage />, { routes, permissions: ["Permissions.Groups.Update"] });
    await expect.element(screen.getByRole("link", { name: /Engineering/ })).toBeVisible();
    await expect.poll(() => api.calls.some((c) => c.route === "GET /identity/permissions")).toBe(true);
    expect(screen.getByRole("button", { name: "New group" }).query()).toBeNull();
  });
});
