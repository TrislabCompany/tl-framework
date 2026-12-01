using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Trislab.Framework.Core.Localization;
using Trislab.Framework.Web.Localization;

namespace Framework.Tests.Localization;

/// <summary>
/// The JSON catalogs, the product's languages setting, the localizer's order of overrides and files, and
/// the request middleware that loads the overrides.
/// </summary>
public sealed class JsonTranslationsTests
{
    // ─── TranslationCatalog ──────────────────────────────────────────

    [Fact]
    public void Catalog_Reads_A_Languages_Own_File_And_Lists_Its_Languages()
    {
        TranslationCatalog.Load(typeof(FallbackProbeResources), "en-US")!["Probe.EnglishOnly"].ShouldBe("Only in English");
        TranslationCatalog.Load(typeof(FallbackProbeResources), "sl-SI")!.ContainsKey("Probe.EnglishOnly").ShouldBeFalse();
        TranslationCatalog.Load(typeof(FallbackProbeResources), "de-DE").ShouldBeNull();
        TranslationCatalog.CulturesOf(typeof(FallbackProbeResources)).ShouldBe(["en-US", "sl-SI"]);
        TranslationCatalog.Exists(typeof(SharedResources)).ShouldBeTrue();
        TranslationCatalog.Exists(typeof(JsonTranslationsTests)).ShouldBeFalse();
    }

    [Fact]
    public void Catalog_Returns_The_Same_Parsed_File_On_Every_Read()
    {
        TranslationCatalog.Load(typeof(SharedResources), "sl-SI")
            .ShouldBeSameAs(TranslationCatalog.Load(typeof(SharedResources), "sl-SI"));
    }

    // ─── TrislabLocalizationOptions ──────────────────────────────────

    [Fact]
    public void Options_Default_To_The_Framework_Languages()
    {
        new TrislabLocalizationOptions().Validated().ShouldBe(["en-US", "sl-SI"]);
    }

    [Fact]
    public void Options_Accept_A_Product_Language_The_Framework_Does_Not_Ship()
    {
        var options = new TrislabLocalizationOptions { DefaultCulture = "de-DE" };
        options.Languages.Add("en-US");
        options.Languages.Add("de-DE");
        options.Validated().ShouldBe(["en-US", "de-DE"]);
    }

    [Theory]
    [InlineData("sl", "en-US")]        // a neutral tag
    [InlineData("sl-si", "en-US")]     // not the canonical form
    [InlineData("xx-YY", "en-US")]     // not a culture
    [InlineData("sl-SI", "sl-SI")]     // en-US missing
    [InlineData("en-US,sl-SI", "de-DE")] // the default is not among the languages
    public void Options_Stop_The_Host_On_A_Wrong_Setting(string languages, string defaultCulture)
    {
        var options = new TrislabLocalizationOptions { DefaultCulture = defaultCulture };
        foreach (var tag in languages.Split(',')) options.Languages.Add(tag);
        Should.Throw<InvalidOperationException>(() => options.Validated());
    }

    // ─── JsonStringLocalizer ─────────────────────────────────────────

    [Fact]
    public void An_Override_Wins_Over_The_File_In_Its_Language_Only()
    {
        var localizer = Localizer(new FakeOverrides { [("sl-SI", "Probe.Translated")] = "Spremenjeno" });

        InCulture("sl-SI", () => localizer["Probe.Translated"].Value).ShouldBe("Spremenjeno");
        InCulture("en-US", () => localizer["Probe.Translated"].Value).ShouldBe("Translated in English");
    }

    [Fact]
    public void A_Key_Missing_In_A_Language_Takes_The_English_Override_Before_The_English_File()
    {
        var localizer = Localizer(new FakeOverrides { [("en-US", "Probe.EnglishOnly")] = "Changed in English" });

        var text = InCulture("sl-SI", () => localizer["Probe.EnglishOnly"]);

        text.Value.ShouldBe("Changed in English");
        text.ResourceNotFound.ShouldBeFalse();
    }

    [Fact]
    public void An_Override_That_Cannot_Take_The_Arguments_Falls_Back_To_The_File()
    {
        var localizer = Localizer(new FakeOverrides
        {
            [("sl-SI", "Probe.ItemNotFound")] = "Elementa {1} ni {",
        });

        InCulture("sl-SI", () => localizer["Probe.ItemNotFound", 7].Value).ShouldBe("Elementa 7 ni bilo mogoče najti");
    }

    [Fact]
    public void An_Unknown_Key_Renders_As_Itself_And_Says_So()
    {
        var text = InCulture("sl-SI", () => Localizer(new FakeOverrides())["Probe.Nothing"]);
        text.Value.ShouldBe("Probe.Nothing");
        text.ResourceNotFound.ShouldBeTrue();
    }

    [Fact]
    public void The_Invariant_Culture_Reads_The_English_File()
    {
        InCulture(string.Empty, () => Localizer(new FakeOverrides())["Probe.Translated"].Value).ShouldBe("Translated in English");
    }

    // ─── the middleware ──────────────────────────────────────────────

    [Fact]
    public async Task A_Failed_Overrides_Load_Never_Fails_The_Request()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITranslationOverrides>(new FailingOverrides());
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        var ran = false;

        await LocalizationExtensions.LoadOverridesAsync(context, _ =>
        {
            ran = true;
            return Task.CompletedTask;
        });

        ran.ShouldBeTrue();
    }

    // ─── UserLocaleRequestCultureProvider ────────────────────────────

    [Fact]
    public async Task The_Locale_Claim_Counts_Only_In_A_Language_The_Product_Offers()
    {
        var englishOnly = new UserLocaleRequestCultureProvider(new ProductLanguages(["en-US"], "en-US"));
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "u1")], "test")),
            RequestServices = new ServiceCollection()
                .AddSingleton<Trislab.Framework.Core.Context.IUserLocaleSource>(new SlovenianUser())
                .BuildServiceProvider(),
        };

        (await englishOnly.DetermineProviderCultureResult(context)).ShouldBeNull();
    }

    // ─── helpers ─────────────────────────────────────────────────────

    private sealed class SlovenianUser : Trislab.Framework.Core.Context.IUserLocaleSource
    {
        public ValueTask<string?> GetLocaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
            ValueTask.FromResult<string?>("sl-SI");
    }

    private static IStringLocalizer Localizer(ITranslationOverrides overrides)
    {
        var services = new ServiceCollection();
        services.AddSingleton(overrides);
        services.AddTrislabTranslations();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizerFactory>().Create(typeof(FallbackProbeResources));
    }

    private static T InCulture<T>(string culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = culture.Length == 0 ? CultureInfo.InvariantCulture : new CultureInfo(culture);
            return action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private sealed class FakeOverrides : Dictionary<(string Culture, string Key), string>, ITranslationOverrides
    {
        public ValueTask LoadAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public string? Find(string culture, string catalog, string key) =>
            catalog == nameof(FallbackProbeResources) && TryGetValue((culture, key), out var value) ? value : null;
    }

    private sealed class FailingOverrides : ITranslationOverrides
    {
        public ValueTask LoadAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("relation \"translations.Overrides\" does not exist");

        public string? Find(string culture, string catalog, string key) => null;
    }
}
