import { describe, expect, it } from "vitest";
import type { PagedResponse } from "../../api/paged";
import type { UserSessionDto } from "../../api/types";
import { accessibilityViolations, renderPage } from "../../testing/render";
import SessionsPage from "./SessionsPage";

const USER_ID = "22222222-2222-2222-2222-222222222222";
const SESSION_ID = "cccccccc-0000-0000-0000-000000000001";

const SESSION: UserSessionDto = {
  id: SESSION_ID,
  userId: USER_ID,
  userName: "Ada Lovelace",
  userEmail: "ada@example.com",
  ipAddress: "203.0.113.7",
  deviceType: "Desktop",
  browser: "Firefox",
  browserVersion: "130",
  operatingSystem: "Linux",
  osVersion: null,
  createdAt: "2026-12-01T08:00:00Z",
  lastActivityAt: "2026-12-01T09:00:00Z",
  expiresAt: "2026-12-08T08:00:00Z",
  isActive: true,
  isCurrentSession: false,
};

const page: PagedResponse<UserSessionDto> = {
  items: [SESSION],
  pageNumber: 1,
  pageSize: 50,
  totalCount: 1,
  totalPages: 1,
  hasNext: false,
  hasPrevious: false,
};

const routes = {
  "GET /identity/sessions": { body: page },
  [`DELETE /identity/users/${USER_ID}/sessions/${SESSION_ID}`]: { status: 204 },
  [`POST /identity/users/${USER_ID}/sessions/revoke-all`]: { body: { revokedCount: 2 } },
};

const permissions = ["Permissions.Sessions.ViewAll", "Permissions.Sessions.Revoke", "Permissions.Sessions.RevokeAll"];

describe("SessionsPage", () => {
  it("lists the sessions of the tenant", async () => {
    const { screen } = await renderPage(<SessionsPage />, { routes, permissions });
    await expect.element(screen.getByRole("heading", { name: "Active sessions" })).toBeVisible();
    await expect.element(screen.getByText("Ada Lovelace").last()).toBeVisible();
    await expect.element(screen.getByText("Firefox 130").last()).toBeVisible();
    await expect.element(screen.getByText("203.0.113.7").last()).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<SessionsPage />, { routes, permissions });
    await expect.element(screen.getByText("Ada Lovelace").last()).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("revokes a session", async () => {
    const { screen, api } = await renderPage(<SessionsPage />, { routes, permissions });
    await screen.getByRole("button", { name: "Revoke", exact: true }).click();
    await expect
      .poll(() => api.calls.some((c) => c.route === `DELETE /identity/users/${USER_ID}/sessions/${SESSION_ID}`))
      .toBe(true);
  });

  it("signs a user out of every device", async () => {
    const { screen, api } = await renderPage(<SessionsPage />, { routes, permissions });
    await screen.getByRole("button", { name: /All/ }).click();
    await expect
      .poll(() => api.calls.some((c) => c.route === `POST /identity/users/${USER_ID}/sessions/revoke-all`))
      .toBe(true);
  });

  it("hides the revoke buttons without the permission", async () => {
    const { screen, api } = await renderPage(<SessionsPage />, { routes, permissions: ["Permissions.Sessions.ViewAll"] });
    await expect.element(screen.getByText("Ada Lovelace").last()).toBeVisible();
    await expect.poll(() => api.calls.some((c) => c.route === "GET /identity/permissions")).toBe(true);
    expect(screen.getByRole("button", { name: "Revoke", exact: true }).query()).toBeNull();
    expect(screen.getByRole("button", { name: /All/ }).query()).toBeNull();
  });
});
