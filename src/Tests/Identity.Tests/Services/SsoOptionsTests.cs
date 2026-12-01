using System.ComponentModel.DataAnnotations;
using Trislab.Modules.Identity.Services.Sso;

namespace Identity.Tests.Services;

/// <summary>A provider the API would trust must be fully named: an https issuer, our client id and the claims.</summary>
public sealed class SsoOptionsTests
{
    [Fact]
    public void No_Provider_Is_Valid_And_Means_Sso_Is_Off()
    {
        Validate(new SsoOptions()).ShouldBeEmpty();
    }

    [Fact]
    public void A_Complete_Provider_Is_Valid()
    {
        Validate(With(new SsoProviderOptions { Authority = new Uri("https://login.example/tenant/v2.0"), ClientId = "app" }))
            .ShouldBeEmpty();
    }

    public static TheoryData<string> Incomplete => new() { "http", "relative", "no-client", "no-verified-claim" };

    [Theory]
    [MemberData(nameof(Incomplete))]
    public void An_Incomplete_Provider_Is_Refused(string kind)
    {
        var provider = new SsoProviderOptions { Authority = new Uri("https://login.example/"), ClientId = "app" };
        switch (kind)
        {
            case "http":
                provider.Authority = new Uri("http://login.example/");
                break;
            case "relative":
                provider.Authority = new Uri("/login", UriKind.Relative);
                break;
            case "no-client":
                provider.ClientId = " ";
                break;
            default:
                provider.EmailVerifiedClaim = "";
                break;
        }

        Validate(With(provider)).ShouldNotBeEmpty();
    }

    private static SsoOptions With(SsoProviderOptions provider)
    {
        var options = new SsoOptions();
        options.Providers["entra"] = provider;
        return options;
    }

    private static List<ValidationResult> Validate(SsoOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
