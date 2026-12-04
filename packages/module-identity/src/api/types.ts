// The Identity and Auditing DTOs as the API sends them, taken from a starter's OpenAPI document
// (`node scripts/api-contract.mjs` in tl-product-saas). A change to one of these DTOs in
// Modules.Identity.Contracts or Modules.Auditing.Contracts changes it here in the same pull request.

export type AcceptInvitationResponse = {
  tenant: string;
  tenantName: null | string;
};

export type AuditSummaryAggregateDto = {
  eventsByType: {
    [key: string]: number;
  };
  eventsBySeverity: {
    [key: string]: number;
  };
  eventsBySource: {
    [key: string]: number;
  };
  eventsByTenant: {
    [key: string]: number;
  };
};

export type AuditSummaryDto = {
  /** Format: uuid */
  id: string;
  /** Format: date-time */
  occurredAtUtc: string;
  eventType: AuditEventType;
  severity: AuditSeverity;
  tenantId: null | string;
  userId: null | string;
  userName: null | string;
  traceId: null | string;
  correlationId: null | string;
  requestId: null | string;
  source: null | string;
  tags: AuditTag;
};

export type GroupDto = {
  /** Format: uuid */
  id: string;
  name: string;
  description: null | string;
  isDefault: boolean;
  isSystemGroup: boolean;
  /** Format: int32 */
  memberCount: number;
  roleIds: null | string[];
  roleNames: null | string[];
  /** Format: date-time */
  createdAt: string;
};

export type GroupMemberDto = {
  userId: string;
  userName: null | string;
  email: null | string;
  firstName: null | string;
  lastName: null | string;
  /** Format: date-time */
  addedAt: string;
  addedBy: null | string;
};

export type ImpersonationRequestDto = {
  /** Format: uuid */
  id: string;
  actorUserId: string;
  actorUserName: null | string;
  actorTenantId: string;
  targetUserId: string;
  targetUserName: null | string;
  targetTenantId: string;
  reason: string;
  /** Format: date-time */
  requestedAtUtc: string;
  /** Format: date-time */
  expiresAtUtc: string;
  /** Format: date-time */
  answeredAtUtc: null | string;
  /** Format: uuid */
  grantId: null | string;
  status: ImpersonationRequestStatus;
};

export type ImpersonationRequestStatus = "Pending" | "Approved" | "Denied" | "Used" | "Expired";

export type InvitationDto = {
  /** Format: uuid */
  id: string;
  email: string;
  status: string;
  /** Format: date-time */
  createdOnUtc: string;
  /** Format: date-time */
  expiresOnUtc: string;
  /** Format: date-time */
  acceptedOnUtc: null | string;
  /** Format: date-time */
  revokedOnUtc: null | string;
};

export type MeDto = {
  id: string;
  tenantId: string;
  email: string;
  firstName: null | string;
  lastName: null | string;
  displayName: string;
  imageUrl: null | string;
  locale: null | string;
  roles: string[];
  impersonation: null | MeImpersonationDto;
};

export type PermissionCatalogEntryDto = {
  name: string;
  description: string;
  resource: string;
  action: string;
  isBasic: boolean;
  isRoot: boolean;
};

export type RoleDto = {
  id: string;
  name: string;
  description: null | string;
  permissions: null | string[];
};

export type TwoFactorEnrollmentResponse = {
  sharedKey: string;
  authenticatorUri: string;
};

export type UserDto = {
  id: string;
  userName?: null | string;
  firstName?: null | string;
  lastName?: null | string;
  email?: null | string;
  isActive?: boolean;
  emailConfirmed?: boolean;
  isLocked?: boolean;
  phoneNumber?: null | string;
  imageUrl?: null | string;
  twoFactorEnabled?: boolean;
  locale?: null | string;
};

export type UserLookupDto = {
  id: string;
  userName: null | string;
  firstName: null | string;
  lastName: null | string;
  imageUrl: null | string;
};

export type UserRoleDto = {
  roleId: string;
  roleName: string;
  description: null | string;
  enabled: boolean;
};

export type UserSessionDto = {
  /** Format: uuid */
  id: string;
  userId: null | string;
  userName: null | string;
  userEmail: null | string;
  ipAddress: null | string;
  deviceType: null | string;
  browser: null | string;
  browserVersion: null | string;
  operatingSystem: null | string;
  osVersion: null | string;
  /** Format: date-time */
  createdAt: string;
  /** Format: date-time */
  lastActivityAt: string;
  /** Format: date-time */
  expiresAt: string;
  isActive: boolean;
  isCurrentSession: boolean;
};

export type SsoLinkDto = {
  provider: string;
  requiredByTenant: boolean;
};

export type SsoLinksDto = {
  links: SsoLinkDto[];
  providers: string[];
};

export type SignInPolicyDto = {
  requiredSsoProvider: null | string;
  providers: string[];
};

export type SetSignInPolicyCommand = {
  requiredSsoProvider: null | string;
};

export type SecurityAction = "None" | "LoginSucceeded" | "LoginFailed" | "TokenIssued" | "TokenRevoked" | "PasswordChanged" | "RoleAssigned" | "RoleRevoked" | "PermissionDenied" | "PolicyFailed" | "ImpersonationStarted" | "ImpersonationEnded" | "TwoFactorEnabled" | "TwoFactorDisabled" | "InvitationSent" | "InvitationAccepted" | "InvitationRevoked" | "InvitationExpired" | "MembershipAdded" | "MembershipRemoved" | "MembershipDeactivated" | "MembershipActivated" | "TenantSwitched" | "RefreshTokenReuseDetected" | "SessionsRevoked" | "PasswordReset" | "AccountLockedOut" | "ImpersonationRequested" | "ImpersonationApproved" | "ImpersonationDenied" | "AdminAccessRestored" | "RoleCreated" | "RoleUpdated" | "RoleDeleted" | "RolePermissionsChanged" | "GroupCreated" | "GroupUpdated" | "GroupDeleted" | "GroupMembersAdded" | "GroupMemberRemoved" | "ServiceAccountCreated" | "ServiceAccountDeleted" | "ApiKeyCreated" | "ApiKeyRevoked" | "ApiKeyRejected" | "AccountLocked" | "AccountUnlocked" | "InvitedByProductAdmin" | "SignInLinked" | "SignInPolicyChanged" | "SignInUnlinked" | "ImpersonationHandoffIssued" | "ImpersonationHandoffRedeemed";

export type AuditEventType = "None" | "EntityChange" | "Security" | "Activity" | "Exception";

export type AuditSeverity = "None" | "Trace" | "Debug" | "Information" | "Warning" | "Error" | "Critical";

export type AuditTag = number;

export type MeImpersonationDto = {
  actorUserId: string;
  actorTenantId: string;
  actorDisplayName: string;
};
