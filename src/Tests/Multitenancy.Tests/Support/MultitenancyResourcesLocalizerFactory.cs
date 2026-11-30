using Trislab.Framework.Web.Localization;
using Trislab.Modules.Multitenancy.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Multitenancy.Tests.Support;

// Builds a REAL IStringLocalizer<MultitenancyResources> bound to the embedded JSON catalog
//  so validators that require a localizer can be
// instantiated in unit tests exercising the actual catalog rather than a stub.
internal static class MultitenancyResourcesLocalizerFactory
{
    public static IStringLocalizer<MultitenancyResources> Create()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrislabTranslations();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<MultitenancyResources>>();
    }
}
