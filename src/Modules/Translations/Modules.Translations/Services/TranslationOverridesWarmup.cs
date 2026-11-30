using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Translations.Services;

/// <summary>
/// Loads the overrides once when the host starts, so code that runs outside a request (a job, an event
/// handler, an e-mail) sees them before the first request arrives. After that, every request refreshes
/// them (<c>UseTrislabLocalization</c>); work outside a request reads what the last request loaded. A
/// failure (the migrator hasn't created the table yet) is logged, and the first request tries again.
/// </summary>
internal sealed partial class TranslationOverridesWarmup(TranslationOverrideStore store, ILogger<TranslationOverridesWarmup> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await store.LoadAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogWarmupFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Translation overrides could not be loaded at start; the first request loads them")]
    private static partial void LogWarmupFailed(ILogger logger, Exception exception);
}
