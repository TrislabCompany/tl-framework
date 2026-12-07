import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import type { GroupDto, GroupMemberDto, RoleDto } from "../../api/types";
import { pagedOf } from "../../api/paged";
import { accessibilityViolations, renderPage } from "../../testing/render";
import GroupDetailPage from "./GroupDetailPage";

const ID = "bbbbbbbb-0000-0000-0000-000000000001";
const USER_ID = "22222222-2222-2222-2222-222222222222";

const GROUP: GroupDto = {
  id: ID,
  name: "Engineering",
  description: "Engineers across the stack",
  isDefault: false,
  isSystemGroup: false,
  memberCount: 1,
  roleIds: [],
  roleNames: [],
  createdAt: "2026-11-01T10:00:00Z",
};

const MEMBER: GroupMemberDto = {
  userId: USER_ID,
  userName: "ada",
  email: "ada@example.com",
  firstName: "Ada",
  lastName: "Lovelace",
  addedAt: "2026-11-02T10:00:00Z",
  addedBy: null,
};

const AUDITOR: RoleDto = { id: "r1", name: "Auditor", description: "Reads the audit trail", permissions: [] };

const routes = {
  [`GET /identity/groups/${ID}`]: { body: GROUP },
  [`GET /identity/groups/${ID}/members`]: { body: [MEMBER] },
  "GET /identity/roles": { body: pagedOf([AUDITOR]) },
  [`PUT /identity/groups/${ID}`]: { body: GROUP },
  [`DELETE /identity/groups/${ID}/members/${USER_ID}`]: { status: 204 },
};

const options = { routes, path: `/groups/${ID}`, pattern: "/groups/:groupId" };
const base = ["Permissions.Groups.Update"];

describe("GroupDetailPage", () => {
  it("shows the group, its roles and its members", async () => {
    const { screen } = await renderPage(<GroupDetailPage />, { ...options, permissions: base });
    await expect.element(screen.getByRole("heading", { name: "Engineering" })).toBeVisible();
    await expect.element(screen.getByText("Ada Lovelace")).toBeVisible();
    await expect.element(screen.getByText("Auditor")).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<GroupDetailPage />, { ...options, permissions: base });
    await expect.element(screen.getByText("Ada Lovelace")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("saves the changed name", async () => {
    const { screen, api } = await renderPage(<GroupDetailPage />, { ...options, permissions: base });
    await expect.element(screen.getByRole("heading", { name: "Engineering" })).toBeVisible();
    await userEvent.fill(screen.getByLabelText(/^Name/), "Platform");
    await screen.getByRole("button", { name: "Save changes" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === `PUT /identity/groups/${ID}`)?.body)
      .toMatchObject({ name: "Platform", roleIds: [] });
  });

  it("removes a member, with the permission", async () => {
    const { screen, api } = await renderPage(<GroupDetailPage />, {
      ...options,
      permissions: [...base, "Permissions.Groups.ManageMembers"],
    });
    await screen.getByRole("button", { name: "Remove" }).click();
    await expect
      .poll(() => api.calls.some((c) => c.route === `DELETE /identity/groups/${ID}/members/${USER_ID}`))
      .toBe(true);
  });

  it("hides the member actions without the permission", async () => {
    const { screen } = await renderPage(<GroupDetailPage />, { ...options, permissions: [...base, "Permissions.Groups.Delete"] });
    // The delete button shows once the permissions are in, so the members' actions are decided too.
    await expect.element(screen.getByRole("button", { name: "Delete group" })).toBeVisible();
    await expect.element(screen.getByText("Ada Lovelace")).toBeVisible();
    expect(screen.getByRole("button", { name: "Remove" }).query()).toBeNull();
    expect(screen.getByRole("button", { name: "Add members" }).query()).toBeNull();
  });
});
