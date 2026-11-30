using Trislab.Framework.Web.Localization;
using System.Globalization;
using System.Linq;
using Trislab.Modules.Webhooks.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Webhooks.Tests.Localization;

// Proves the WebhooksResources catalog is embedded under the name the localizer reads
// (i18n/{culture}/{Marker}.json). A wrong manifest name flips ResourceNotFound and leaks raw keys; a
// sl-SI key the neutral catalog lacks is an orphan of a rename or delete. Both are caught here.
// A missing sl-SI entry is allowed: it falls back to English.
public sealed class WebhooksResourcesTests
{
    private static IStringLocalizer BuildLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrislabTranslations();
        return services.BuildServiceProvider()
            .GetRequiredService<IStringLocalizerFactory>()
            .Create(typeof(WebhooksResources));
    }

    private static List<string> KeysFor(string culture)
    {
        var localizer = BuildLocalizer();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = culture.Length == 0
                ? CultureInfo.InvariantCulture
                : new CultureInfo(culture);
            return localizer.GetAllStrings(includeParentCultures: false)
                .Select(s => s.Name)
                .ToList();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void Every_slSI_key_exists_in_the_neutral_catalog()
    {
        var neutral = KeysFor(string.Empty);   // en-US/WebhooksResources.json (English / fallback)
        var sl = KeysFor("sl-SI");                 // sl-SI/WebhooksResources.json

        neutral.ShouldNotBeEmpty();
        sl.Except(neutral, StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Known_key_resolves_and_differs_between_en_and_pt()
    {
        var localizer = BuildLocalizer();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            var en = localizer["Webhooks.SubscriptionNotFound"];
            en.ResourceNotFound.ShouldBeFalse(
                "catalog did not resolve 'Webhooks.SubscriptionNotFound' for en-US — check the catalog's Localization/<culture>/<Marker>.json is embedded.");
            en.Value.ShouldBe("Webhook subscription {0} not found.");

            CultureInfo.CurrentUICulture = new CultureInfo("sl-SI");
            var sl = localizer["Webhooks.SubscriptionNotFound"];
            sl.ResourceNotFound.ShouldBeFalse(
                "catalog did not resolve 'Webhooks.SubscriptionNotFound' for sl-SI — check the .sl-SI catalog manifest name.");
            sl.Value.ShouldBe("Naročnina na webhook {0} ni najdena.");

            sl.Value.ShouldNotBe(en.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
