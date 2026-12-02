import type { ComponentType } from "react";
import type { IdentityNamespace } from "./i18n";

/**
 * One page of the module, as a value the product mounts in its own router: under its own prefix,
 * behind its own layout, with its own lazy loading. `permission` is what the page needs to open;
 * the product hides the route and its menu item without it (`useCan`), and the API checks every call.
 */
export interface IdentityRoute {
  id: IdentityRouteId;
  /** Relative to where the product mounts the module, such as `users/:userId`. */
  path: string;
  /** No permission: any signed-in user (the account's security) or no sign-in at all (`public`). */
  permission?: string;
  /** True for the invitation link: it opens signed out too, outside the product's signed-in layout. */
  public?: boolean;
  namespaces: readonly IdentityNamespace[];
  load: () => Promise<{ default: ComponentType }>;
}

export type IdentityRouteId =
  | "users"
  | "user"
  | "roles"
  | "role"
  | "groups"
  | "group"
  | "sessions"
  | "audits"
  | "security"
  | "signInPolicy"
  | "acceptInvitation";

const IDENTITY: readonly IdentityNamespace[] = ["identity"];

export const IDENTITY_ROUTES: readonly IdentityRoute[] = [
  { id: "users", path: "users", permission: "Permissions.Users.View", namespaces: IDENTITY, load: () => import("./pages/users/UsersPage") },
  { id: "user", path: "users/:userId", permission: "Permissions.Users.View", namespaces: IDENTITY, load: () => import("./pages/users/UserDetailPage") },
  { id: "roles", path: "roles", permission: "Permissions.Roles.Update", namespaces: ["identityRoles"], load: () => import("./pages/roles/RolesPage") },
  { id: "role", path: "roles/:roleId", permission: "Permissions.Roles.Update", namespaces: ["identityRoles"], load: () => import("./pages/roles/RoleDetailPage") },
  { id: "groups", path: "groups", permission: "Permissions.Groups.Update", namespaces: ["identityGroups"], load: () => import("./pages/groups/GroupsPage") },
  { id: "group", path: "groups/:groupId", permission: "Permissions.Groups.Update", namespaces: ["identityGroups"], load: () => import("./pages/groups/GroupDetailPage") },
  { id: "sessions", path: "sessions", permission: "Permissions.Sessions.ViewAll", namespaces: ["identitySessions"], load: () => import("./pages/sessions/SessionsPage") },
  { id: "audits", path: "audits", permission: "Permissions.AuditTrails.View", namespaces: ["identityAudits"], load: () => import("./pages/audits/AuditsPage") },
  { id: "security", path: "security", namespaces: ["identitySecurity"], load: () => import("./pages/security/SecurityPage") },
  { id: "signInPolicy", path: "sign-in-policy", permission: "Permissions.SignInPolicy.View", namespaces: ["identitySignInPolicy"], load: () => import("./pages/sign-in-policy/SignInPolicyPage") },
  { id: "acceptInvitation", path: "accept-invitation", public: true, namespaces: ["identityInvitation"], load: () => import("./pages/invitation/AcceptInvitationPage") },
];

