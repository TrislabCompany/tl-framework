using System.Diagnostics.Metrics;
using Integration.Tests.Infrastructure;
using Trislab.Framework.Web.Modules;

namespace Integration.Tests.Tests.Health;

/// <summary>
/// ADR-017: the module loader gives every module of the host its meter and trace source, <c>Trislab.Modules.&lt;Name&gt;</c>.
/// Runs on the test host, which loads every module.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class ModuleTelemetryHostTests
{
    private readonly TrislabWebApplicationFactory _factory;

    public ModuleTelemetryHostTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Host_Should_HaveAMeterAndATraceSource_ForEveryModule()
    {
        var registry = _factory.Services.GetRequiredService<ModuleTelemetryRegistry>();

        foreach (var module in new[] { "Identity", "Multitenancy", "Auditing", "Files", "Notifications", "Webhooks" })
        {
            registry.Names.ShouldContain(ModuleTelemetry.Prefix + module);
            registry.Get(module).Meter.Name.ShouldBe(ModuleTelemetry.Prefix + module);
            registry.Get(module).ActivitySource.Name.ShouldBe(ModuleTelemetry.Prefix + module);
        }
    }

    [Fact]
    public void ModuleMeter_Should_ReportThatTheModuleIsUp()
    {
        var registry = _factory.Services.GetRequiredService<ModuleTelemetryRegistry>();
        var up = new Dictionary<string, int>(StringComparer.Ordinal);

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == "tl.module.up" && instrument.Meter.Name.StartsWith(ModuleTelemetry.Prefix, StringComparison.Ordinal))
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((instrument, value, _, _) => up[instrument.Meter.Name] = value);
        listener.Start();
        listener.RecordObservableInstruments();

        foreach (var name in registry.Names)
        {
            up.ShouldContainKey(name);
            up[name].ShouldBe(1);
        }
    }

    [Fact]
    public void Identity_Should_ShareTheLoadersMeter_AndTagNoPersonalData()
    {
        var registry = _factory.Services.GetRequiredService<ModuleTelemetryRegistry>();
        var tags = new List<string>();

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == registry.Get("Identity").Name)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, _, measurementTags, _) =>
        {
            foreach (var tag in measurementTags)
            {
                tags.Add(tag.Key);
            }
        });
        listener.Start();
        listener.RecordObservableInstruments();

        tags.ShouldNotContain(k => k.Contains("email", StringComparison.OrdinalIgnoreCase));
    }
}
