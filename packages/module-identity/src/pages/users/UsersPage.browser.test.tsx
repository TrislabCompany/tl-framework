import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import type { InvitationDto, UserDto } from "../../api/types";
import type { PagedResponse } from "../../api/paged";
import { accessibilityViolations, renderPage } from "../../testing/render";
import UsersPage from "./UsersPage";


const ADA: UserDto = {
  id: "22222222-2222-2222-2222-222222222222",
  userName: "ada",
  firstName: "Ada",
  lastName: "Lovelace",
  email: "ada@example.com",
  isActive: true,
  emailConfirmed: true,
};

const page: PagedResponse<UserDto> = {
  items: [ADA],
  pageNumber: 1,
  pageSize: 20,
  totalCount: 1,
  totalPages: 1,
  hasNext: false,
  hasPrevious: false,
};

const invitation: InvitationDto = {
  id: "33333333-3333-3333-3333-333333333333",
  email: "grace@example.com",
  status: "Pending",
  createdOnUtc: "2026-11-01T10:00:00Z",
  expiresOnUtc: "2026-12-01T10:00:00Z",
  acceptedOnUtc: null,
  revokedOnUtc: null,
};

const routes = {
  "GET /identity/users/search": { body: page },
  "GET /identity/roles": { body: [] },
  "GET /identity/invitations": { body: [invitation] },
  "POST /identity/invitations": { status: 201, body: invitation },
  "DELETE /identity/invitations/33333333-3333-3333-3333-333333333333": { status: 204 },
};

const permissions = ["Permissions.Users.View"];

describe("UsersPage", () => {
  it("lists the users and the pending invitations", async () => {
    const { screen } = await renderPage(<UsersPage />, { routes, permissions });
    await expect.element(screen.getByRole("heading", { name: /Users/ }).first()).toBeVisible();
    await expect.element(screen.getByText("@ada").first()).toBeVisible();
    await expect.element(screen.getByRole("heading", { name: "Pending invitations" })).toBeVisible();
    await expect.element(screen.getByText("grace@example.com")).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<UsersPage />, { routes, permissions });
    await expect.element(screen.getByText("grace@example.com")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("sends the invitation", async () => {
    const { screen, api } = await renderPage(<UsersPage />, { routes, permissions });
    await expect.element(screen.getByText("@ada").first()).toBeVisible();
    await screen.getByRole("button", { name: "Invite user" }).first().click();
    await userEvent.fill(screen.getByRole("textbox", { name: /^Email/ }), "linus@example.com");
    await screen.getByRole("button", { name: "Send invitation" }).click();
    await expect
      .poll(() => api.calls.find((c) => c.route === "POST /identity/invitations")?.body)
      .toEqual({ email: "linus@example.com" });
  });

  it("revokes a pending invitation", async () => {
    const { screen, api } = await renderPage(<UsersPage />, { routes, permissions });
    await screen.getByRole("button", { name: "Revoke the invitation of grace@example.com" }).click();
    await expect
      .poll(() => api.calls.some((c) => c.route === "DELETE /identity/invitations/33333333-3333-3333-3333-333333333333"))
      .toBe(true);
  });
});
