using Trislab.Modules.Identity.Domain;

namespace Identity.Tests.Domain;

/// <summary>
/// An API key (ADR-015 of tl-product-ideas): shown once as <c>tlk_&lt;prefix&gt;_&lt;secret&gt;</c>, stored only as a hash,
/// found by its prefix, refused when wrong, revoked or expired.
/// </summary>
public sealed class ApiKeyTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_Should_StoreOnlyAHash()
    {
        var (key, secret) = ApiKey.Create("acme", "svc-1", "ci", Now, Now.AddDays(30), "admin");

        secret.ShouldStartWith($"tlk_{key.Prefix}_");
        key.Prefix.Length.ShouldBe(ApiKey.PrefixLength);
        key.SecretHash.ShouldNotContain(secret);
        key.SecretHash.Length.ShouldBe(64);
        ApiKey.PrefixOf(secret).ShouldBe(key.Prefix);
    }

    [Fact]
    public void Two_Keys_Should_Differ()
    {
        var (first, firstSecret) = ApiKey.Create("acme", "svc-1", "a", Now, Now.AddDays(1), "admin");
        var (second, secondSecret) = ApiKey.Create("acme", "svc-1", "b", Now, Now.AddDays(1), "admin");

        firstSecret.ShouldNotBe(secondSecret);
        first.Prefix.ShouldNotBe(second.Prefix);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tlk_")]
    [InlineData("tlk_abcdef")]
    [InlineData("tlk_abcdefabcdef")]
    [InlineData("tlk_abcdefabcdefXsecret")]
    [InlineData("xyz_abcdefabcdef_secret")]
    public void PrefixOf_Should_RefuseWhatIsNotAKey(string? presented) =>
        ApiKey.PrefixOf(presented).ShouldBeNull();

    [Fact]
    public void RefusalOf_Should_NameWhyAKeyIsRefused()
    {
        var (key, secret) = ApiKey.Create("acme", "svc-1", "ci", Now, Now.AddDays(30), "admin");

        key.RefusalOf(secret, Now).ShouldBeNull();
        key.RefusalOf(secret + "x", Now).ShouldBe("WrongSecret");
        key.RefusalOf(secret, Now.AddDays(30)).ShouldBe("Expired");

        key.Revoke(Now, "admin");
        key.RefusalOf(secret, Now).ShouldBe("Revoked");
        key.RevokedBy.ShouldBe("admin");
    }
}
