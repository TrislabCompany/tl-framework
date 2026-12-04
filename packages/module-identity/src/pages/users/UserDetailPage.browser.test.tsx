import { describe, expect, it } from "vitest";
import type { ImpersonationRequestDto, UserDto, UserRoleDto, UserSessionDto } from "../../api/types";
import { accessibilityViolations, renderPage, type FakeRoutes } from "../../testing/render";
import UserDetailPage from "./UserDetailPage";


const ID = "22222222-2222-2222-2222-222222222222";

const user: UserDto = {
  id: ID,
  userName: "ada",
  firstName: "Ada",
  lastName: "Lovelace",
  email: "ada@example.com",
  isActive: true,
  emailConfirmed: false,
};

const roles: UserRoleDto[] = [
  { roleId: "r1", roleName: "Editor", description: "Edits things", enabled: false },
  { roleId: "r2", roleName: "Viewer", description: null, enabled: true },
];

const session = {
  id: "s1",
  userId: ID,
  userName: "ada",
  userEmail: "ada@example.com",
  ipAddress: "10.0.0.1",
  deviceType: "Desktop",
  browser: "Firefox",
  browserVersion: "130",
  operatingSystem: "Linux",
  osVersion: null,
  createdAt: "2026-11-30T08:00:00Z",
  lastActivityAt: "2026-12-01T08:00:00Z",
  isActive: true,
} as UserSessionDto;

const routes: FakeRoutes = {
  [`GET /identity/users/${ID}`]: { body: user },
  [`GET /identity/users/${ID}/roles`]: { body: roles },
  [`GET /identity/users/${ID}/sessions`]: { body: [session] },
  [`POST /identity/users/${ID}/roles`]: { body: "ok" },
  [`POST /identity/users/${ID}/resend-confirmation-email`]: { status: 204 },
  "GET /identity/impersonation/requests": { body: [] as ImpersonationRequestDto[] },
  "POST /identity/impersonation/requests": { status: 201, body: {} },
};

const options = { path: `/identity/users/${ID}`, pattern: "/identity/users/:userId", routes };
const ALL = [
  "Permissions.Users.View",
  "Permissions.Users.Impersonate",
  "Permissions.Users.ConfirmEmail",
  "Permissions.Sessions.ViewAll",
  "Permissions.Sessions.RevokeAll",
];

describe("UserDetailPage", () => {
  it("shows the user, the roles and the sessions", async () => {
    const { screen } = await renderPage(<UserDetailPage />, { ...options, permissions: ALL });
    await expect.element(screen.getByRole("heading", { name: "Ada Lovelace" })).toBeVisible();
    await expect.element(screen.getByText("Editor")).toBeVisible();
    await expect.element(screen.getByText("Firefox 130 · Linux")).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<UserDetailPage />, { ...options, permissions: ALL });
    await expect.element(screen.getByText("Firefox 130 · Linux")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("saves the staged roles", async () => {
    const { screen, api } = await renderPage(<UserDetailPage />, { ...options, permissions: ALL });
    await screen.getByRole("switch", { name: "Toggle Editor" }).click();
    await screen.getByRole("button", { name: "Save changes" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === `POST /identity/users/${ID}/roles`)?.body)
      .toMatchObject({ userId: ID, userRoles: expect.arrayContaining([expect.objectContaining({ roleId: "r1", enabled: true })]) });
  });

  it("asks the user for read-only access", async () => {
    const { screen, api } = await renderPage(<UserDetailPage />, { ...options, permissions: ALL });
    await screen.getByRole("button", { name: "Request access" }).click();
    await screen.getByLabelText(/Reason/).fill("Investigating a bug");
    await screen.getByRole("button", { name: "Request read-only access" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/impersonation/requests")?.body)
      .toEqual({ targetUserId: ID, targetTenantId: "acme", reason: "Investigating a bug" });
  });

  it("starts an approved request through the BFF, once", async () => {
    const approved = { id: "req-1", targetUserId: ID, status: "Approved" } as ImpersonationRequestDto;
    const { screen, api } = await renderPage(<UserDetailPage />, {
      ...options,
      permissions: ALL,
      // Refused, so the test page does not navigate away; the call is what counts.
      routes: {
        ...routes,
        "GET /identity/impersonation/requests": { body: [approved] },
        "POST /identity/impersonation/start": { status: 403, body: { title: "Forbidden", status: 403 } },
      },
    });
    await screen.getByRole("button", { name: "Approved: start looking in" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/impersonation/start")?.body)
      .toEqual({ requestId: "req-1" });
    await expect.element(screen.getByText("Could not start looking in")).toBeVisible();
  });

  it("hides what the permissions do not allow", async () => {
    const { screen } = await renderPage(<UserDetailPage />, { ...options, permissions: ["Permissions.Users.View"] });
    await expect.element(screen.getByRole("heading", { name: "Ada Lovelace" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Request access" }).query()).toBeNull();
    expect(screen.getByRole("button", { name: "Resend confirmation" }).query()).toBeNull();
    expect(screen.getByText("Active sessions").query()).toBeNull();
  });
});
