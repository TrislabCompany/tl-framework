using Trislab.Framework.Shared.Constants;

namespace Trislab.Modules.Translations.Contracts.Authorization;

/// <summary>
/// Permissions of the Translations module. Overrides change the texts of the whole product, for
/// every tenant: the endpoints also require the root tenant in a multi-tenant product
/// (<c>RequireProductOperator</c>), so in effect the root operator manages them there and the Admin in a
/// single-tenant product. Reading the overrides of one language and namespace is anonymous (a front
/// end needs them before sign-in) and needs no permission.
/// </summary>
public static class TranslationPermissions
{
    public static class OverrideTexts
    {
        public const string Resource = "Translations.Overrides";
        public const string View     = $"Permissions.{Resource}.View";
        public const string Manage   = $"Permissions.{Resource}.Manage";
    }

    public static IReadOnlyList<TrislabPermission> All { get; } =
    [
        new("View Translation Overrides",   ActionConstants.View, OverrideTexts.Resource),
        new("Manage Translation Overrides", "Manage",             OverrideTexts.Resource),
    ];
}
