using Trislab.Framework.Web.Localization;
using Trislab.Modules.Auditing.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Generic.Tests.Support;

// Builds a REAL IStringLocalizer<AuditingResources> bound to the embedded JSON catalog
//  so the Auditing validators that require the module
// localizer can be instantiated in unit tests exercising the actual catalog rather than a stub.
internal static class AuditingResourcesLocalizerFactory
{
    public static IStringLocalizer<AuditingResources> Create()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrislabTranslations();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<AuditingResources>>();
    }
}
