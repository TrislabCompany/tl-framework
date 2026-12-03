using Trislab.Framework.Mailing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SendGrid;

namespace Trislab.Framework.Mailing;

public static class Extensions
{
    public static IServiceCollection AddTrislabMailing(this IServiceCollection services)
    {
        services.AddOptions<MailOptions>()
            .BindConfiguration(nameof(MailOptions))
            .Validate(o => o.UseSendGrid || !string.IsNullOrWhiteSpace(o.From), "MailOptions:From is required.")
            .Validate(o => o.UseSendGrid || !string.IsNullOrWhiteSpace(o.Smtp?.Host), "MailOptions:Smtp:Host is required when MailOptions:UseSendGrid is false.")
            .Validate(o => o.UseSendGrid || o.Smtp is { Port: > 0 and <= 65535 }, "MailOptions:Smtp:Port must be 1 to 65535 when MailOptions:UseSendGrid is false.")
            .Validate(o => !o.UseSendGrid || !string.IsNullOrWhiteSpace(o.SendGrid?.ApiKey), "MailOptions:SendGrid:ApiKey is required when MailOptions:UseSendGrid is true.")
            .Validate(o => !o.UseSendGrid || !string.IsNullOrWhiteSpace(o.SendGrid?.From ?? o.From), "MailOptions:SendGrid:From (or MailOptions:From) is required when MailOptions:UseSendGrid is true.")
            .ValidateOnStart();

        // One SendGrid client (and its HttpClient) shared process-wide — per-send construction leaks
        // sockets under load. The factory is lazy, so it's only built when SendGrid is actually used.
        services.AddSingleton<ISendGridClient>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MailOptions>>().Value;
            return new SendGridClient(options.SendGrid?.ApiKey ?? string.Empty);
        });

        services.AddTransient<IMailService>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MailOptions>>().Value;
            if (options.UseSendGrid)
            {
                return new SendGridMailService(
                    sp.GetRequiredService<IOptions<MailOptions>>(),
                    sp.GetRequiredService<ISendGridClient>(),
                    sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SendGridMailService>>());
            }
            if (string.IsNullOrWhiteSpace(options.Smtp?.Password))
            {
                return new DisabledMailService(sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<DisabledMailService>>());
            }
            return new SmtpMailService(sp.GetRequiredService<IOptions<MailOptions>>(), sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SmtpMailService>>());
        });
        return services;
    }
}