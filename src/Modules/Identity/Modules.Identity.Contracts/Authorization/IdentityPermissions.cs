using Trislab.Framework.Shared.Constants;

namespace Trislab.Modules.Identity.Contracts.Authorization;

/// <summary>
/// Identity module permissions. Single source of truth — string literals (used by
/// <c>.RequirePermission(...)</c>) and the <see cref="All"/> registry list are derived
/// from the same Resource/Action constants below, so they cannot drift.
/// </summary>
public static class IdentityPermissions
{
    public static class Users
    {
        public const string Resource = nameof(Users);
        public const string View          = $"Permissions.{Resource}.View";
        /// <summary>
        /// Pick a user in a picker or show a user's name: the lookup endpoint returns only the name
        /// and picture of active users. Basic, unlike <see cref="View"/>, which shows the full list.
        /// </summary>
        public const string Pick          = $"Permissions.{Resource}.Pick";
        public const string Search        = $"Permissions.{Resource}.Search";
        public const string Create        = $"Permissions.{Resource}.Create";
        public const string Update        = $"Permissions.{Resource}.Update";
        public const string Delete        = $"Permissions.{Resource}.Delete";
        public const string Export        = $"Permissions.{Resource}.Export";
        public const string ManageRoles   = $"Permissions.{Resource}.ManageRoles";
        public const string Impersonate   = $"Permissions.{Resource}.Impersonate";
        public const string ConfirmEmail  = $"Permissions.{Resource}.ConfirmEmail";
        /// <summary>
        /// Give a tenant with no active Admin one again (ADR-015): an existing member becomes Admin, or an address is
        /// invited as Admin. Root only.
        /// </summary>
        public const string RestoreAdmin  = $"Permissions.{Resource}.RestoreAdmin";
        /// <summary>
        /// Lock or unlock a global account (ADR-015 of tl-product-ideas): its sessions end and it can't sign in anywhere
        /// until it is unlocked. Root only.
        /// </summary>
        public const string Lock          = $"Permissions.{Resource}.Lock";
        /// <summary>Invite an address into a customer's tenant in the tenant's name (ADR-015 of tl-product-ideas). Root only.</summary>
        public const string InviteToTenant = $"Permissions.{Resource}.InviteToTenant";
    }

    public static class UserRoles
    {
        public const string Resource = nameof(UserRoles);
        public const string View   = $"Permissions.{Resource}.View";
        public const string Update = $"Permissions.{Resource}.Update";
    }

    public static class Roles
    {
        public const string Resource = nameof(Roles);
        public const string View   = $"Permissions.{Resource}.View";
        public const string Create = $"Permissions.{Resource}.Create";
        public const string Update = $"Permissions.{Resource}.Update";
        public const string Delete = $"Permissions.{Resource}.Delete";
    }

    public static class RoleClaims
    {
        public const string Resource = nameof(RoleClaims);
        public const string View   = $"Permissions.{Resource}.View";
        public const string Update = $"Permissions.{Resource}.Update";
    }

    public static class Sessions
    {
        public const string Resource = nameof(Sessions);
        public const string View      = $"Permissions.{Resource}.View";
        public const string Revoke    = $"Permissions.{Resource}.Revoke";
        public const string ViewAll   = $"Permissions.{Resource}.ViewAll";
        public const string RevokeAll = $"Permissions.{Resource}.RevokeAll";
    }

    /// <summary>
    /// Machine access (ADR-015 of tl-product-ideas): a tenant's service accounts and their API keys. Not basic: a key
    /// acts with the roles its account holds, so only an administrator manages them.
    /// </summary>
    public static class ServiceAccounts
    {
        public const string Resource = nameof(ServiceAccounts);
        public const string View   = $"Permissions.{Resource}.View";
        public const string Manage = $"Permissions.{Resource}.Manage";
    }

    /// <summary>
    /// Whether the tenant's members must sign in with a single sign-on provider (ADR-015 of tl-product-ideas). Not basic:
    /// requiring a provider ends every other session of the tenant.
    /// </summary>
    public static class SignInPolicy
    {
        public const string Resource = nameof(SignInPolicy);
        public const string View   = $"Permissions.{Resource}.View";
        public const string Manage = $"Permissions.{Resource}.Manage";
    }

    public static class Groups
    {
        public const string Resource = nameof(Groups);
        public const string View          = $"Permissions.{Resource}.View";
        public const string Create        = $"Permissions.{Resource}.Create";
        public const string Update        = $"Permissions.{Resource}.Update";
        public const string Delete        = $"Permissions.{Resource}.Delete";
        public const string ManageMembers = $"Permissions.{Resource}.ManageMembers";
    }

    public static class Impersonation
    {
        public const string Resource = nameof(Impersonation);
        /// <summary>List impersonation grants (read-only access to the grant history).</summary>
        public const string View   = $"Permissions.{Resource}.View";
        /// <summary>Revoke an active impersonation grant before its natural expiry.</summary>
        public const string Revoke = $"Permissions.{Resource}.Revoke";
        /// <summary>Approve or deny the requests to impersonate yourself, or take an approval back (ADR-015).</summary>
        public const string Respond = $"Permissions.{Resource}.Respond";
    }

    public static IReadOnlyList<TrislabPermission> All { get; } =
    [
        new("View Users",          ActionConstants.View,   Users.Resource),
        new("Pick Users",          "Pick",                 Users.Resource, IsBasic: true),
        new("Search Users",        ActionConstants.Search, Users.Resource),
        new("Create Users",        ActionConstants.Create, Users.Resource),
        new("Update Users",        ActionConstants.Update, Users.Resource),
        new("Delete Users",        ActionConstants.Delete, Users.Resource),
        new("Export Users",        ActionConstants.Export, Users.Resource),
        new("Manage User Roles",   "ManageRoles",          Users.Resource),
        new("Impersonate User",    "Impersonate",          Users.Resource),
        new("Confirm User Email",  "ConfirmEmail",         Users.Resource),

        new("View User Roles",     ActionConstants.View,   UserRoles.Resource, IsBasic: true),
        new("Update User Roles",   ActionConstants.Update, UserRoles.Resource),

        new("View Roles",          ActionConstants.View,   Roles.Resource, IsBasic: true),
        new("Create Roles",        ActionConstants.Create, Roles.Resource),
        new("Update Roles",        ActionConstants.Update, Roles.Resource),
        new("Delete Roles",        ActionConstants.Delete, Roles.Resource),

        new("View Role Claims",    ActionConstants.View,   RoleClaims.Resource, IsBasic: true),
        new("Update Role Claims",  ActionConstants.Update, RoleClaims.Resource),

        new("View Service Accounts",   ActionConstants.View, ServiceAccounts.Resource),
        new("Manage Service Accounts", "Manage",             ServiceAccounts.Resource),

        new("View My Sessions",    ActionConstants.View,    Sessions.Resource, IsBasic: true),
        new("Revoke My Sessions",  "Revoke",                Sessions.Resource, IsBasic: true),
        new("View All Sessions",   "ViewAll",               Sessions.Resource),
        new("Revoke Any Session",  "RevokeAll",             Sessions.Resource),

        new("View Sign-in Policy",   ActionConstants.View, SignInPolicy.Resource),
        new("Manage Sign-in Policy", "Manage",             SignInPolicy.Resource),

        new("View Groups",         ActionConstants.View,   Groups.Resource, IsBasic: true),
        new("Create Groups",       ActionConstants.Create, Groups.Resource),
        new("Update Groups",       ActionConstants.Update, Groups.Resource),
        new("Delete Groups",       ActionConstants.Delete, Groups.Resource),
        new("Manage Group Members","ManageMembers",        Groups.Resource),

        new("View Impersonation Grants",   ActionConstants.View, Impersonation.Resource),
        new("Revoke Impersonation Grants", "Revoke",             Impersonation.Resource),
        new("Answer Impersonation Requests", "Respond",          Impersonation.Resource, IsBasic: true),

        new("Restore Tenant Admin Access", "RestoreAdmin",       Users.Resource, IsRoot: true),
        new("Lock or Unlock Accounts",     "Lock",               Users.Resource, IsRoot: true),
        new("Invite Users in a Tenant's Name", "InviteToTenant", Users.Resource, IsRoot: true),
    ];
}
