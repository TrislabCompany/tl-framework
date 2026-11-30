using Trislab.Framework.Web.Localization;
using System;
using System.Globalization;
using Trislab.Modules.Files.Contracts.v1.DTOs;
using System.Linq;
using Trislab.Modules.Files.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Files.Tests.Localization;

// Proves the FilesResources catalog is embedded under the name the localizer reads
// (i18n/{culture}/{Marker}.json). A wrong manifest name flips ResourceNotFound and leaks raw keys; a
// sl-SI key the neutral catalog lacks is an orphan of a rename or delete. Both are caught here.
// A missing sl-SI entry is allowed: it falls back to English.
public sealed class FilesResourcesTests
{
    private static IStringLocalizer BuildLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrislabTranslations();
        return services.BuildServiceProvider()
            .GetRequiredService<IStringLocalizerFactory>()
            .Create(typeof(FilesResources));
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
        var neutral = KeysFor(string.Empty);   // en-US/FilesResources.json (English / fallback)
        var sl = KeysFor("sl-SI");                 // sl-SI/FilesResources.json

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
            var en = localizer["Files.FileNotFound"];
            en.ResourceNotFound.ShouldBeFalse(
                "catalog did not resolve 'Files.FileNotFound' for en-US — check the catalog's Localization/<culture>/<Marker>.json is embedded.");
            en.Value.ShouldBe("File not found.");

            CultureInfo.CurrentUICulture = new CultureInfo("sl-SI");
            var sl = localizer["Files.FileNotFound"];
            sl.ResourceNotFound.ShouldBeFalse(
                "catalog did not resolve 'Files.FileNotFound' for sl-SI — check the .sl-SI catalog manifest name.");
            sl.Value.ShouldBe("Datoteka ni najdena.");

            sl.Value.ShouldNotBe(en.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // An enum handed to a message as an argument is looked up as "{EnumType}.{Member}" by
    // GlobalExceptionHandler. A member with no entry falls back to its C# name, which is a code
    // identifier, not display text, so every member needs a neutral entry; sl-SI may omit it and fall back.
    [Theory]
    [InlineData(typeof(FileAssetStatus))]
    [InlineData(typeof(Visibility))]
    public void Every_enum_member_that_reaches_a_message_has_a_neutral_entry(Type enumType)
    {
        ArgumentNullException.ThrowIfNull(enumType);

        var neutral = KeysFor(string.Empty);

        foreach (var member in Enum.GetNames(enumType))
        {
            var key = $"{enumType.Name}.{member}";
            neutral.ShouldContain(key);
        }
    }
}
