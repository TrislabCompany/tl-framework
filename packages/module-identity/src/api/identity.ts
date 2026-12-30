import { apiFetch } from "./http";
import { fetchAllPages, type PagedResponse } from "./paged";
import type * as Schemas from "./types";

// -----------------------------
// Types
// -----------------------------

export type UserDto = Schemas.UserDto;

export type UserRoleDto = Schemas.UserRoleDto;

export type RoleDto = Schemas.RoleDto;

export type SearchUsersParams = {
  pageNumber?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  isActive?: boolean | null;
  emailConfirmed?: boolean | null;
  roleId?: string | null;
};

/** An invitation into the caller's tenant (`POST/GET /identity/invitations`). */
export type InvitationDto = Schemas.InvitationDto;

export type InviteUserInput = {
  email: string;
  firstName?: string;
  lastName?: string;
};

/** What a user picker shows (`GET /identity/users/lookup`): no e-mail, phone or status. */
export type UserLookupDto = Schemas.UserLookupDto;

export type UpsertRoleInput = {
  id: string;
  name: string;
  description?: string;
};

// -----------------------------
// Users
// -----------------------------

export async function searchUsers(params: SearchUsersParams = {}): Promise<PagedResponse<UserDto>> {
  const query = new URLSearchParams();
  query.set("PageNumber", String(params.pageNumber ?? 1));
  query.set("PageSize", String(params.pageSize ?? 20));
  if (params.sort) query.set("Sort", params.sort);
  if (params.search) query.set("Search", params.search);
  if (params.isActive !== null && params.isActive !== undefined) {
    query.set("IsActive", String(params.isActive));
  }
  if (params.emailConfirmed !== null && params.emailConfirmed !== undefined) {
    query.set("EmailConfirmed", String(params.emailConfirmed));
  }
  if (params.roleId) query.set("RoleId", params.roleId);
  return apiFetch<PagedResponse<UserDto>>(`/identity/users/search?${query.toString()}`);
}

export async function getUserById(id: string): Promise<UserDto> {
  return apiFetch<UserDto>(`/identity/users/${encodeURIComponent(id)}`);
}

export async function getUserRoles(id: string): Promise<UserRoleDto[]> {
  return apiFetch<UserRoleDto[]>(`/identity/users/${encodeURIComponent(id)}/roles`);
}

export async function assignUserRoles(userId: string, userRoles: UserRoleDto[]): Promise<string> {
  return apiFetch<string>(`/identity/users/${encodeURIComponent(userId)}/roles`, {
    method: "POST",
    body: { userId, userRoles },
  });
}

export async function toggleUserStatus(userId: string, activate: boolean): Promise<void> {
  await apiFetch<void>(`/identity/users/${encodeURIComponent(userId)}`, {
    method: "PATCH",
    body: { userId, activateUser: activate },
  });
}

export async function deleteUser(userId: string): Promise<void> {
  await apiFetch<void>(`/identity/users/${encodeURIComponent(userId)}`, {
    method: "DELETE",
  });
}

export async function resendUserConfirmationEmail(userId: string): Promise<void> {
  await apiFetch<void>(
    `/identity/users/${encodeURIComponent(userId)}/resend-confirmation-email`,
    { method: "POST" },
  );
}

/**
 * Persist a durable avatar URL on the authenticated user. Typically the publicUrl returned
 * by the Files module after a presigned upload; pass null/empty to clear.
 */
export async function setProfileImage(imageUrl: string | null): Promise<void> {
  await apiFetch<void>(`/identity/profile/image`, {
    method: "PUT",
    body: { imageUrl },
  });
}

/** Fetch the authenticated user's full profile (name, email, phone, imageUrl, etc.). */
/**
 * The signed-in user's effective permissions. The JWT carries only role names;
 * permissions are resolved server-side per role here. The auth context calls
 * this after login and on subject changes so gated UI reflects the live grants.
 */
export type MeDto = Schemas.MeDto;

/** Who the signed-in user is in the token's tenant; the access token carries only ids (ADR-015). */
export async function getMe(): Promise<MeDto> {
  return apiFetch<MeDto>(`/identity/me`);
}

export async function getMyPermissions(): Promise<string[]> {
  return (await apiFetch<string[] | null>(`/identity/permissions`)) ?? [];
}

// Users are global: an administrator invites an address, and its owner accepts the e-mailed link.
export async function inviteUser(input: InviteUserInput): Promise<void> {
  await apiFetch<InvitationDto>(`/identity/invitations`, {
    method: "POST",
    body: input,
  });
}

/**
 * Every invitation of the tenant, newest first (`GET /identity/invitations` answers a page, and has no status
 * filter), so the caller picks the ones it needs, such as the Pending ones.
 */
export async function listInvitations(): Promise<InvitationDto[]> {
  return fetchAllPages<InvitationDto>(`/identity/invitations`);
}

export async function revokeInvitation(id: string): Promise<void> {
  await apiFetch<void>(`/identity/invitations/${encodeURIComponent(id)}`, { method: "DELETE" });
}

/** The tenant an accepted invitation opened. */
export type AcceptInvitationResponse = Schemas.AcceptInvitationResponse;

/**
 * Accepts an invitation. A new or unconfirmed account sends the password it sets (which also confirms the
 * e-mail); a confirmed account must be signed in, and is answered 401 `Identity.InvitationSignInRequired` otherwise.
 */
export async function acceptInvitation(input: {
  token: string;
  password?: string;
  firstName?: string;
  lastName?: string;
  /** False for a confirmed account accepting while signed in. */
  anonymous: boolean;
}): Promise<AcceptInvitationResponse> {
  const { anonymous, ...body } = input;
  return apiFetch<AcceptInvitationResponse>(`/identity/invitations/accept`, {
    method: "POST",
    body: body,
  });
}

/** The shortest search `GET /users/lookup` takes. */
export const MIN_USER_SEARCH = 2;

function fromLookup(u: UserLookupDto): UserDto {
  return {
    id: u.id,
    userName: u.userName ?? undefined,
    firstName: u.firstName ?? undefined,
    lastName: u.lastName ?? undefined,
    imageUrl: u.imageUrl ?? undefined,
    // The lookup returns active users only, and never their e-mail.
    isActive: true,
    emailConfirmed: true,
  };
}

/**
 * The users a picker offers for a search, in the shape the pickers render. Every user may pick (Users.Pick), so
 * this goes through the lookup, never the Admin-only user list. A search shorter than MIN_USER_SEARCH finds nobody.
 */
export async function pickUsers(search: string, limit = 8): Promise<{ items: UserDto[] }> {
  const term = search.trim();
  if (term.length < MIN_USER_SEARCH) return { items: [] };
  return { items: (await lookupUsers({ search: term, limit })).map(fromLookup) };
}

/** One user's name and picture by id, for showing who wrote or owns something. Null when not an active member. */
export async function lookupUser(id: string): Promise<UserDto | null> {
  const [found] = await lookupUsers({ ids: [id] });
  return found ? fromLookup(found) : null;
}

/** Users for a picker by name (at least 2 characters), or the names of users by id. Needs only Users.Pick. */
export async function lookupUsers(params: { search?: string; ids?: string[]; limit?: number }): Promise<UserLookupDto[]> {
  const query = new URLSearchParams();
  if (params.search) query.set("search", params.search);
  for (const id of params.ids ?? []) query.append("ids", id);
  if (params.limit) query.set("limit", String(params.limit));
  return (await apiFetch<UserLookupDto[] | null>(`/identity/users/lookup?${query.toString()}`)) ?? [];
}

// -----------------------------
// Roles
// -----------------------------

/** Every role of the tenant (`GET /identity/roles` answers a page of at most 100). */
export async function listRoles(): Promise<RoleDto[]> {
  return fetchAllPages<RoleDto>(`/identity/roles`);
}

export async function getRoleWithPermissions(id: string): Promise<RoleDto> {
  return apiFetch<RoleDto>(`/identity/${encodeURIComponent(id)}/permissions`);
}

export async function upsertRole(input: UpsertRoleInput): Promise<RoleDto> {
  return apiFetch<RoleDto>(`/identity/roles`, {
    method: "POST",
    body: input,
  });
}

export async function updateRolePermissions(roleId: string, permissions: string[]): Promise<string> {
  return apiFetch<string>(`/identity/${encodeURIComponent(roleId)}/permissions`, {
    method: "PUT",
    body: { roleId, permissions },
  });
}

export async function deleteRole(id: string): Promise<void> {
  await apiFetch<void>(`/identity/roles/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}

// One row in the host's permission catalog. Mirrors
// Trislab.Modules.Identity.Contracts.DTOs.PermissionCatalogEntryDto. The catalog
// endpoint is the single source of truth — every module's permissions land
// here at startup, filtered to the caller's tenant context (Admin set for
// regular tenants; Admin + Root set for the root tenant).
export type PermissionCatalogEntryDto = Schemas.PermissionCatalogEntryDto;

export async function getPermissionsCatalog(): Promise<PermissionCatalogEntryDto[]> {
  return apiFetch<PermissionCatalogEntryDto[]>(`/identity/permissions/catalog`);
}

// -----------------------------
// User sessions (admin)
// -----------------------------

export type AdminUserSessionDto = Schemas.UserSessionDto;

export async function getUserSessionsAdmin(userId: string): Promise<AdminUserSessionDto[]> {
  return apiFetch<AdminUserSessionDto[]>(
    `/identity/users/${encodeURIComponent(userId)}/sessions`,
  );
}

export async function adminRevokeUserSession(userId: string, sessionId: string): Promise<void> {
  await apiFetch<void>(
    `/identity/users/${encodeURIComponent(userId)}/sessions/${encodeURIComponent(sessionId)}`,
    { method: "DELETE" },
  );
}

export async function adminRevokeAllUserSessions(
  userId: string,
): Promise<{ revokedCount: number }> {
  return apiFetch<{ revokedCount: number }>(
    `/identity/users/${encodeURIComponent(userId)}/sessions/revoke-all`,
    { method: "POST", body: {} },
  );
}

// -----------------------------
// Groups
// -----------------------------

export type GroupDto = Schemas.GroupDto;

export type GroupMemberDto = Schemas.GroupMemberDto;

export type CreateGroupInput = {
  name: string;
  description?: string;
  isDefault: boolean;
  roleIds?: string[];
};

export type UpdateGroupInput = {
  name: string;
  description?: string;
  isDefault: boolean;
  roleIds?: string[];
};

export async function listGroups(search?: string): Promise<GroupDto[]> {
  const q = search ? `?search=${encodeURIComponent(search)}` : "";
  return apiFetch<GroupDto[]>(`/identity/groups${q}`);
}

export async function getGroupById(id: string): Promise<GroupDto> {
  return apiFetch<GroupDto>(`/identity/groups/${encodeURIComponent(id)}`);
}

export async function createGroup(input: CreateGroupInput): Promise<GroupDto> {
  return apiFetch<GroupDto>(`/identity/groups`, {
    method: "POST",
    body: input,
  });
}

export async function updateGroup(id: string, input: UpdateGroupInput): Promise<GroupDto> {
  return apiFetch<GroupDto>(`/identity/groups/${encodeURIComponent(id)}`, {
    method: "PUT",
    body: input,
  });
}

export async function deleteGroup(id: string): Promise<void> {
  await apiFetch<void>(`/identity/groups/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}

export async function getGroupMembers(groupId: string): Promise<GroupMemberDto[]> {
  return apiFetch<GroupMemberDto[]>(
    `/identity/groups/${encodeURIComponent(groupId)}/members`,
  );
}

export async function addUsersToGroup(
  groupId: string,
  userIds: string[],
): Promise<{ addedCount: number; alreadyMemberUserIds: string[] }> {
  return apiFetch<{ addedCount: number; alreadyMemberUserIds: string[] }>(
    `/identity/groups/${encodeURIComponent(groupId)}/members`,
    { method: "POST", body: { userIds } },
  );
}

export async function removeUserFromGroup(groupId: string, userId: string): Promise<void> {
  await apiFetch<void>(
    `/identity/groups/${encodeURIComponent(groupId)}/members/${encodeURIComponent(userId)}`,
    { method: "DELETE" },
  );
}

// -----------------------------
// Impersonation
// -----------------------------

// The API's types come from its OpenAPI document (src/api/generated/schema.d.ts, scripts/api-contract.mjs).

// Impersonation only reads and needs the user's approval (the framework's ADR-015 rule): the actor requests access
// with a reason, the user approves or denies it here, and only an approved request starts, once. The user can
// deny it at any time, which also ends the impersonation it started.

/** The request's status as the API computes it. */
export type ImpersonationRequestStatus = Schemas.ImpersonationRequestStatus;
export type ImpersonationRequestDto = Schemas.ImpersonationRequestDto;

const IMPERSONATION = "/identity/impersonation";

/** Asks a user for read-only access. A second open request for the same user is a 409. */
export async function requestImpersonation(input: {
  targetUserId: string;
  targetTenantId: string;
  reason: string;
}): Promise<ImpersonationRequestDto> {
  return apiFetch<ImpersonationRequestDto>(`${IMPERSONATION}/requests`, {
    method: "POST",
    body: input,
  });
}

/** The caller's own requests, newest first. Needs Users.Impersonate. */
export async function listSentImpersonationRequests(take = 100): Promise<ImpersonationRequestDto[]> {
  return apiFetch<ImpersonationRequestDto[]>(`${IMPERSONATION}/requests?Take=${take}`);
}

/**
 * Requests to impersonate the caller that still need an answer, and approved or used ones the caller can still
 * take back. Needs Impersonation.Respond, which every user has.
 */
export async function getMyImpersonationRequests(): Promise<ImpersonationRequestDto[]> {
  return apiFetch<ImpersonationRequestDto[]>(`${IMPERSONATION}/requests/mine`);
}

/**
 * Starts the impersonation of an approved request, once. The BFF keeps the read-only token in its session: the
 * answer names who is impersonated and never carries a token, and the page's cookie now belongs to the impersonation.
 */
export async function startImpersonation(requestId: string, durationMinutes?: number): Promise<ImpersonationStarted> {
  return apiFetch<ImpersonationStarted>(`${IMPERSONATION}/start`, {
    method: "POST",
    body: { requestId, durationMinutes },
  });
}

/** Who is impersonated; there is no token (the BFF has it). */
export type ImpersonationStarted = {
  actorUserId: string;
  actorTenantId: string;
  impersonatedUserId: string;
  impersonatedTenantId: string;
};

/**
 * Ends the running impersonation: it ends in the API (audited), and the BFF restores the user's own session, or,
 * in an app that only holds the impersonation (the dashboard after a handoff), ends the session.
 */
export async function endImpersonation(): Promise<{ restored: boolean }> {
  return apiFetch<{ restored: boolean }>(`${IMPERSONATION}/end`, { method: "POST" });
}

export async function approveImpersonationRequest(id: string): Promise<ImpersonationRequestDto> {
  return apiFetch<ImpersonationRequestDto>(`${IMPERSONATION}/requests/${encodeURIComponent(id)}/approve`, {
    method: "POST",
  });
}

/** Denies a request, or takes an approval back; an impersonation it started ends. */
export async function denyImpersonationRequest(id: string): Promise<ImpersonationRequestDto> {
  return apiFetch<ImpersonationRequestDto>(`${IMPERSONATION}/requests/${encodeURIComponent(id)}/deny`, {
    method: "POST",
  });
}

// -----------------------------
// Profile update (PUT /identity/profile)
// -----------------------------

export async function requestPasswordReset(input: { email: string }): Promise<void> {
  await apiFetch<string>(`/identity/forgot-password`, {
    method: "POST",
    body: { email: input.email },
  });
}

/**
 * Step 2 of the forgot-password flow. The caller carries (token, email,
 * tenant) from the emailed link plus a new password from the form. The
 * server validates the token via UserManager.ResetPasswordAsync and
 * persists the new hash. Existing JWTs remain valid until natural expiry —
 * the UI should bounce the user to /login to acquire a fresh session.
 */
export async function resetPassword(input: {
  email: string;
  password: string;
  token: string;
  /** Only when the link names one: users are global. */
  tenant?: string;
}): Promise<void> {
  await apiFetch<string>(`/identity/reset-password`, {
    method: "POST",
    headers: input.tenant ? { tenant: input.tenant } : {},
    body: {
      email: input.email,
      password: input.password,
      token: input.token,
    },
  });
}

/**
 * Confirm-email link landing. The link carries (userId, code, tenant); the owner sets the account's password
 * here, which proves the address. The tenant goes in the header the endpoint reads. Returns the server's
 * confirmation message on 2xx.
 */
export async function confirmEmail(input: {
  userId: string;
  code: string;
  tenant: string;
  password: string;
}): Promise<string> {
  return apiFetch<string>(`/identity/confirm-email`, {
    method: "POST",
    headers: { tenant: input.tenant },
    body: { userId: input.userId, code: input.code, password: input.password },
  });
}

// -----------------------------
// Password change (authenticated)
// -----------------------------

export async function changePassword(input: {
  password: string;
  newPassword: string;
  confirmNewPassword: string;
}): Promise<void> {
  await apiFetch<string>(`/identity/change-password`, {
    method: "POST",
    body: input,
  });
}

// -----------------------------
// Two-factor enrollment (TOTP)
// -----------------------------

export type TwoFactorEnrollmentResponse = Schemas.TwoFactorEnrollmentResponse;

/**
 * Begin (or rotate) TOTP enrollment. 2FA is NOT enabled until the user
 * confirms with a code via verifyEnrollTwoFactor — this just hands back
 * the secret + otpauth:// URI so the QR can render.
 */
export async function enrollTwoFactor(): Promise<TwoFactorEnrollmentResponse> {
  return apiFetch<TwoFactorEnrollmentResponse>(`/identity/2fa/enroll`, {
    method: "POST",
  });
}

export async function verifyEnrollTwoFactor(code: string): Promise<{ success: boolean }> {
  return apiFetch<{ success: boolean }>(`/identity/2fa/verify`, {
    method: "POST",
    body: { code },
  });
}

export async function disableTwoFactor(currentPassword: string): Promise<{ success: boolean }> {
  return apiFetch<{ success: boolean }>(`/identity/2fa/disable`, {
    method: "POST",
    body: { currentPassword },
  });
}
