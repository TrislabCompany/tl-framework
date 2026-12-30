using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Services;

namespace Identity.Tests.Services;

/// <summary>
/// The access token carries only ids (ADR-015 of tl-product-ideas): the token id, the user, the tenant and the
/// security stamp. The e-mail, the names, the phone, the image and the language stay in the user store.
/// </summary>
public sealed class CreateBasicClaimsTests
{
    private static TrislabUser User() => new()
    {
        Id = "u1",
        Email = "u@codefi.com.br",
        UserName = "u",
        FirstName = "First",
        LastName = "Last",
        PhoneNumber = "+38640111222",
        Locale = "sl-SI",
        ImageUrl = new Uri("https://cdn.test/a.png"),
    };

    [Fact]
    public void Carries_only_ids()
    {
        var claims = IdentityService.CreateBasicClaims(User(), "codefi");

        claims.Select(c => c.Type).ShouldBe(["jti", "sub", "tenant", IdentityService.SecurityStampClaim], ignoreOrder: true);
        claims.Single(c => c.Type == "sub").Value.ShouldBe("u1");
        claims.Single(c => c.Type == "tenant").Value.ShouldBe("codefi");
    }

    [Fact]
    public void Carries_nothing_a_person_reads()
    {
        var values = IdentityService.CreateBasicClaims(User(), "codefi").Select(c => c.Value).ToList();

        values.ShouldNotContain(v => v.Contains("codefi.com.br", StringComparison.Ordinal)
            || v.Contains("First", StringComparison.Ordinal)
            || v.Contains("+386", StringComparison.Ordinal)
            || v.Contains("sl-SI", StringComparison.Ordinal)
            || v.Contains("cdn.test", StringComparison.Ordinal));
    }
}
