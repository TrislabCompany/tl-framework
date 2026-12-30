using Trislab.Framework.Eventing.Abstractions;
using Trislab.Modules.Identity.Contracts.Events;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Identity.Events;

/// <summary>
/// Example handler that logs when a token is generated.
/// This is primarily intended to make it easier to test the integration event pipeline.
/// </summary>
public sealed class TokenGeneratedLogHandler
    : IIntegrationEventHandler<TokenGeneratedIntegrationEvent>
{
    private readonly ILogger<TokenGeneratedLogHandler> _logger;

    public TokenGeneratedLogHandler(ILogger<TokenGeneratedLogHandler> logger)
    {
        _logger = logger;
    }

    public Task HandleAsync(TokenGeneratedIntegrationEvent @event, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            // No personal data in a log (ADR-017): the pseudonymous UserId, never the e-mail address or the IP address.
            _logger.LogInformation(
                "Token generated for user {UserId} with client {ClientId}, UserAgent {UserAgent}, expires at {ExpiresAtUtc} (fingerprint: {Fingerprint})",
                @event.UserId,
                @event.ClientId,
                @event.UserAgent,
                @event.AccessTokenExpiresAtUtc,
                @event.TokenFingerprint);
        }

        return Task.CompletedTask;
    }
}