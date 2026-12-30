using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;
using Shouldly;
using Trislab.Framework.Web.Modules;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// ADR-017: every module has a meter and a trace source named <c>Trislab.Modules.&lt;Name&gt;</c>, made and registered by
/// the module loader, never by hand. A module's own meter keeps the same naming.
/// </summary>
public sealed class ModuleTelemetryTests
{
    private static Type[] ModuleTypes() =>
        ModuleAssemblyDiscovery.GetModuleAssemblies()
            .SelectMany(a => a.GetCustomAttributes<TrislabModuleAttribute>())
            .Select(a => a.ModuleType)
            .Distinct()
            .ToArray();

    [Fact]
    public void Every_Module_Should_BeNamedAfterItsAssembly_SoItsMeterAndSourceAreTrislabModulesName()
    {
        var types = ModuleTypes();
        types.ShouldNotBeEmpty();

        foreach (var type in types)
        {
            $"{ModuleTelemetry.Prefix}{ModuleLoader.TelemetryNameOf(type)}".ShouldBe(
                type.Assembly.GetName().Name,
                $"{type.Name} must be named <Name>Module in the assembly Trislab.Modules.<Name>: " +
                "its meter and trace source are Trislab.Modules.<Name> (ADR-017)");
        }
    }

    [Fact]
    public void Loader_Should_GiveEveryModule_AMeterAndATraceSourceThatAreListenedTo()
    {
        var names = ModuleTypes().Select(ModuleLoader.TelemetryNameOf).ToArray();
        var expected = names.Select(n => ModuleTelemetry.Prefix + n).ToHashSet(StringComparer.Ordinal);
        var seenMeters = new HashSet<string>(StringComparer.Ordinal);
        var seenGauges = new HashSet<string>(StringComparer.Ordinal);

        using var meterFactory = new TestMeterFactory();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (expected.Contains(instrument.Meter.Name))
            {
                seenMeters.Add(instrument.Meter.Name);
                if (instrument.Name == "tl.module.up")
                {
                    seenGauges.Add(instrument.Meter.Name);
                }

                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.Start();

        using var registry = new ModuleTelemetryRegistry(names, meterFactory);

        registry.Names.ToHashSet(StringComparer.Ordinal).ShouldBe(expected, ignoreOrder: true);
        seenMeters.ShouldBe(expected, ignoreOrder: true);
        seenGauges.ShouldBe(expected, ignoreOrder: true);

        var sources = new HashSet<string>(StringComparer.Ordinal);
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => expected.Contains(source.Name) && sources.Add(source.Name),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(activityListener);
        foreach (var name in names)
        {
            using var activity = registry.Get(name).ActivitySource.StartActivity("test");
            activity.ShouldNotBeNull();
        }

        sources.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void AMeterConstantOfAModule_Should_BeTheModulesOwnName()
    {
        var names = ModuleTypes().Select(t => ModuleTelemetry.Prefix + ModuleLoader.TelemetryNameOf(t)).ToHashSet(StringComparer.Ordinal);

        var constants = ModuleAssemblyDiscovery.GetModuleAssemblies()
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name is "MeterName" or "ActivitySourceName")
            .Select(f => (Field: f, Value: (string)f.GetRawConstantValue()!))
            .ToArray();

        constants.ShouldNotBeEmpty();
        foreach (var (field, value) in constants)
        {
            names.ShouldContain(value, $"{field.DeclaringType!.FullName}.{field.Name} = \"{value}\" must be Trislab.Modules.<Name> of a module (ADR-017)");
        }
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options.Name, options.Version, options.Tags, scope: this);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var meter in _meters)
            {
                meter.Dispose();
            }
        }
    }
}
