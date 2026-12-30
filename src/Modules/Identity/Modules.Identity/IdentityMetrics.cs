using System.Diagnostics.Metrics;

namespace Trislab.Modules.Identity;

public sealed class IdentityMetrics : IDisposable
{
    public const string MeterName = "Trislab.Modules.Identity";
    private readonly Counter<long> _tokensGenerated;
    private readonly Meter _meter;

    public IdentityMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);

        _tokensGenerated = _meter.CreateCounter<long>(
            name: "identity_tokens_generated",
            unit: "tokens",
            description: "Number of tokens generated");
    }

    /// <summary>Counts a token issued. No tag: a metric never carries a user, an e-mail or an address (ADR-017).</summary>
    public void TokenGenerated()
    {
        _tokensGenerated.Add(1);
    }

    public void Dispose()
    {
        _meter?.Dispose();
    }
}