using Trislab.Framework.Core.Common;

namespace Framework.Tests.Observability;

/// <summary>ADR-017: the redaction policy that keeps personal data out of a log, a metric and a trace.</summary>
public sealed class PersonalDataRedactorTests
{
    [Theory]
    [InlineData("Email")]
    [InlineData("email")]
    [InlineData("UserEmail")]
    [InlineData("user.email")]
    [InlineData("user_email")]
    [InlineData("EmailAddress")]
    [InlineData("PhoneNumber")]
    [InlineData("IpAddress")]
    [InlineData("RemoteIp")]
    [InlineData("FirstName")]
    [InlineData("DisplayName")]
    [InlineData("Password")]
    [InlineData("RefreshToken")]
    [InlineData("ConnectionString")]
    [InlineData("api-key")]
    [InlineData("x-api-key")]
    [InlineData("access-token")]
    [InlineData("client-secret")]
    [InlineData("BillingEmail")]
    [InlineData("Surname")]
    public void PropertyName_Should_BePersonal(string name) =>
        PersonalDataRedactor.IsPersonalName(name).ShouldBeTrue();

    [Theory]
    [InlineData("UserId")]
    [InlineData("TenantId")]
    [InlineData("TraceId")]
    [InlineData("InvoiceId")]
    [InlineData("Count")]
    [InlineData("")]
    [InlineData(null)]
    public void PropertyName_Should_NotBePersonal_ForAnId(string? name) =>
        PersonalDataRedactor.IsPersonalName(name).ShouldBeFalse();

    [Theory]
    [InlineData("jan.skof@example.com")]
    [InlineData("Failed for jan+tag@sub.example.co.uk twice")]
    [InlineData("o'brien@example.com")]
    public void Text_Should_LoseItsEmailAddresses(string text)
    {
        var redacted = PersonalDataRedactor.RedactText(text);

        redacted!.ShouldNotContain("@");
        redacted!.ShouldContain(PersonalDataRedactor.RedactedEmail);
    }

    [Theory]
    [InlineData("GET /api?token=abc123&x=1", "abc123")]
    [InlineData("Authorization: Bearer abc.def.ghi", "abc.def.ghi")]
    [InlineData("failed eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2ln here", "eyJhbGci")]
    public void Text_Should_LoseItsSecrets(string text, string secret) =>
        PersonalDataRedactor.RedactText(text)!.ShouldNotContain(secret);

    [Theory]
    [InlineData("GET https://user:pw@api.test/x failed", "pw")]
    [InlineData("postgres://admin:s3cret@db.internal:5432/app", "s3cret")]
    [InlineData("https://token@host.test/", "token")]
    public void Text_Should_LoseTheUserInfoOfAnAddress(string text, string secret)
    {
        var redacted = PersonalDataRedactor.RedactText(text);

        redacted!.ShouldNotContain(secret);
        redacted!.ShouldContain("[redacted]@");
    }

    [Fact]
    public void Text_Should_StayWhole_WithoutAnEmailAddress()
    {
        PersonalDataRedactor.RedactText("Invoice inv-1 issued at 12:00").ShouldBe("Invoice inv-1 issued at 12:00");
        PersonalDataRedactor.RedactText(null).ShouldBeNull();
    }
}
