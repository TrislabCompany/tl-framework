using Trislab.Framework.Web.Localization;
using Trislab.Framework.Core.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Generic.Tests.Support;

// Builds a REAL IStringLocalizer<SharedResources> bound to the embedded JSON catalog
//  so validators that require a localizer can be
// instantiated in unit tests exercising the actual catalog rather than a stub.
internal static class SharedResourcesLocalizerFactory
{
    public static IStringLocalizer<SharedResources> Create()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrislabTranslations();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<SharedResources>>();
    }
}
