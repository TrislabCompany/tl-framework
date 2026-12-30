using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Trislab.Framework.Web.Modules;

/// <summary>
/// The meter and the trace source of one module (ADR-017), both named <c>Trislab.Modules.&lt;Name&gt;</c>. The module
/// loader creates and registers one per module, so a module never registers its own by hand; a module asks for it
/// through <see cref="ModuleTelemetryRegistry"/> and adds its own counters to <see cref="Meter"/>. A counter never
/// carries personal data: no e-mail, no name, no address (<c>PersonalDataRedactor</c>); a tenant id is allowed.
/// </summary>
public sealed class ModuleTelemetry : IDisposable
{
    /// <summary>The prefix of every module's meter and trace source.</summary>
    public const string Prefix = "Trislab.Modules.";

    private readonly Counter<long> _operations;

    internal ModuleTelemetry(string moduleName, IMeterFactory meterFactory)
    {
        ModuleName = moduleName;
        Name = Prefix + moduleName;
        // The factory returns the one meter of that name, so a module that asks its own IMeterFactory for the same
        // name shares it.
        Meter = meterFactory.Create(Name);
        ActivitySource = new ActivitySource(Name);
        _operations = Meter.CreateCounter<long>(
            "tl.module.operations",
            unit: "{operation}",
            description: "What the module did, by operation and outcome.");
        // Reports 1 at every collection, so the module's meter shows in the dashboard from the first scrape, even
        // before the module has counted anything.
        Meter.CreateObservableGauge(
            "tl.module.up",
            () => 1,
            unit: "{module}",
            description: "1 while the module is loaded.");
    }

    /// <summary>The module's name, as in <c>Identity</c>.</summary>
    public string ModuleName { get; }

    /// <summary>The meter's and the trace source's name, as in <c>Trislab.Modules.Identity</c>.</summary>
    public string Name { get; }

    /// <summary>The module's meter: add its counters here.</summary>
    public Meter Meter { get; }

    /// <summary>The module's trace source: start its spans here.</summary>
    public ActivitySource ActivitySource { get; }

    /// <summary>Counts one thing the module did (<c>tl.module.operations</c>), for instance <c>("invoice.issued", "ok")</c>.</summary>
    public void CountOperation(string operation, string outcome = "ok") =>
        _operations.Add(1, new KeyValuePair<string, object?>("operation", operation), new KeyValuePair<string, object?>("outcome", outcome));

    /// <inheritdoc />
    public void Dispose() => ActivitySource.Dispose();
}

/// <summary>
/// The module telemetry of every loaded module. <see cref="ModuleLoader.AddModules"/> registers it; the OpenTelemetry
/// setup (<c>AddTrislabOpenTelemetry</c>) listens to exactly these names.
/// </summary>
public sealed class ModuleTelemetryRegistry : IDisposable
{
    private readonly Dictionary<string, ModuleTelemetry> _byModule = new(StringComparer.Ordinal);

    public ModuleTelemetryRegistry(IEnumerable<string> moduleNames, IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(moduleNames);
        ArgumentNullException.ThrowIfNull(meterFactory);

        foreach (var name in moduleNames)
        {
            if (_byModule.ContainsKey(name))
            {
                throw new ArgumentException($"Two modules are named {name}; each module has one meter and one trace source.", nameof(moduleNames));
            }

            _byModule[name] = new ModuleTelemetry(name, meterFactory);
        }

        Names = _byModule.Values.Select(m => m.Name).ToArray();
    }

    /// <summary>The names of the meters and trace sources, as in <c>Trislab.Modules.Identity</c>.</summary>
    public IReadOnlyCollection<string> Names { get; }

    /// <summary>The telemetry of a module by its name (<c>Identity</c>).</summary>
    public ModuleTelemetry Get(string moduleName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleName);
        return _byModule.TryGetValue(moduleName, out var telemetry)
            ? telemetry
            : throw new InvalidOperationException($"No module named {moduleName} is loaded; the loaded ones are {string.Join(", ", _byModule.Keys)}.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var telemetry in _byModule.Values)
        {
            telemetry.Dispose();
        }
    }
}
