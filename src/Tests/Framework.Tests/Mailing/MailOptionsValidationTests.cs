using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Trislab.Framework.Mailing;

namespace Framework.Tests.Mailing;

public sealed class MailOptionsValidationTests
{
    private static Task ValidateAtStart(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddLogging();
        services.AddTrislabMailing();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Start_Should_Succeed_When_SmtpIsConfigured()
    {
        await Should.NotThrowAsync(() => ValidateAtStart(new()
        {
            ["MailOptions:From"] = "noreply@example.com",
            ["MailOptions:Smtp:Host"] = "localhost",
            ["MailOptions:Smtp:Port"] = "587",
        }));
    }

    [Fact]
    public async Task Start_Should_Succeed_When_SendGridIsConfigured()
    {
        await Should.NotThrowAsync(() => ValidateAtStart(new()
        {
            ["MailOptions:UseSendGrid"] = "true",
            ["MailOptions:SendGrid:ApiKey"] = "key",
            ["MailOptions:SendGrid:From"] = "noreply@example.com",
        }));
    }

    [Theory]
    [InlineData("MailOptions:From", "MailOptions:From is required")]
    [InlineData("MailOptions:Smtp:Host", "MailOptions:Smtp:Host is required")]
    [InlineData("MailOptions:Smtp:Port", "MailOptions:Smtp:Port must be")]
    public async Task Start_Should_NameTheKey_When_ASmtpSettingIsMissing(string missing, string expected)
    {
        var values = new Dictionary<string, string?>
        {
            ["MailOptions:From"] = "noreply@example.com",
            ["MailOptions:Smtp:Host"] = "localhost",
            ["MailOptions:Smtp:Port"] = "587",
        };
        values.Remove(missing);

        var ex = await Should.ThrowAsync<OptionsValidationException>(() => ValidateAtStart(values));

        ex.Message.ShouldContain(expected);
    }

    [Fact]
    public async Task Start_Should_NameTheKey_When_SendGridHasNoApiKey()
    {
        var ex = await Should.ThrowAsync<OptionsValidationException>(() => ValidateAtStart(new()
        {
            ["MailOptions:UseSendGrid"] = "true",
            ["MailOptions:SendGrid:From"] = "noreply@example.com",
        }));

        ex.Message.ShouldContain("MailOptions:SendGrid:ApiKey is required");
    }
}
