using Trislab.Framework.Shared.Constants;

namespace Trislab.Modules.Parties.Contracts.Authorization;

public static class PartiesPermissions
{
    public static class Parties
    {
        public const string Resource = "Parties.Parties";
        public const string View = $"Permissions.{Resource}.View";
        public const string Create = $"Permissions.{Resource}.Create";
        public const string Update = $"Permissions.{Resource}.Update";
        public const string Delete = $"Permissions.{Resource}.Delete";

        /// <summary>Sets the marketing status and the do-not-contact flag of a party.</summary>
        public const string Contact = $"Permissions.{Resource}.Contact";

        /// <summary>Links a party to a user account.</summary>
        public const string Link = $"Permissions.{Resource}.Link";
    }

    public static IReadOnlyList<TrislabPermission> All { get; } =
    [
        new("View Parties", ActionConstants.View, Parties.Resource),
        new("Create Parties", ActionConstants.Create, Parties.Resource),
        new("Update Parties", ActionConstants.Update, Parties.Resource),
        new("Delete Parties", ActionConstants.Delete, Parties.Resource),
        new("Set Party Contact Preferences", "Contact", Parties.Resource),
        new("Link Parties To Users", "Link", Parties.Resource),
    ];
}
