using FluentValidation;
using Trislab.Framework.Shared.Multitenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Diagnostics.Metrics;
using System.Reflection;

namespace Trislab.Framework.Web.Modules;

public static class ModuleLoader
{
    private static readonly List<IModule> _modules = new();
    private static readonly object _lock = new();
    private static readonly List<string> _telemetryNames = new();
    private static bool _modulesLoaded;

    public static IHostApplicationBuilder AddModules(this IHostApplicationBuilder builder, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);

        lock (_lock)
        {
            if (_modulesLoaded)
            {
                // A second host in one process (a test factory) gets no module services, as before, but its
                // telemetry registry is registered all the same, so OpenTelemetry never silently listens to nothing.
                builder.Services.AddSingleton(sp => new ModuleTelemetryRegistry(_telemetryNames.Distinct().ToArray(), sp.GetRequiredService<IMeterFactory>()));
                return builder;
            }

            builder.Services.AddValidatorsFromAssemblies(assemblies);

            var source = assemblies is { Length: > 0 }
                ? assemblies
                : AppDomain.CurrentDomain.GetAssemblies();

            var mode = TenancyOptions.ReadMode(builder.Configuration);

            _telemetryNames.Clear();
            foreach (var moduleType in DiscoverModuleTypes(source))
            {
                if (Activator.CreateInstance(moduleType) is not IModule module)
                {
                    throw new InvalidOperationException($"Unable to create module {moduleType.Name}.");
                }

                EnsureSupports(module, moduleType, mode);

                module.ConfigureServices(builder);
                _modules.Add(module);
                _telemetryNames.Add(TelemetryNameOf(moduleType));
            }

            // A meter and a trace source per module, named Trislab.Modules.<Name> (ADR-017). The loader makes them, and
            // AddTrislabOpenTelemetry listens to exactly these names: a module registers nothing by hand.
            builder.Services.AddSingleton(sp => new ModuleTelemetryRegistry(_telemetryNames.Distinct().ToArray(), sp.GetRequiredService<IMeterFactory>()));

            _modulesLoaded = true;
        }

        return builder;
    }

    /// <summary>
    /// Returns the assemblies whose modules all support <paramref name="mode"/>, in the given order. A host that
    /// serves both modes lists every module it knows and passes the list through here, so a multi-tenant-only
    /// module (Multitenancy, Billing) drops out of a single-tenant run. A host with a fixed module list does not
    /// need it: <see cref="AddModules"/> refuses an unsupported module either way.
    /// </summary>
    public static Assembly[] SelectSupported(TenancyMode mode, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        return assemblies
            .Where(a => DiscoverModuleTypes([a])
                .All(t => (Activator.CreateInstance(t) as IModule)?.SupportedTenancyModes.Supports(mode) ?? false))
            .ToArray();
    }

    /// <summary>
    /// The name a module's meter and trace source are named after (<c>Trislab.Modules.&lt;Name&gt;</c>): the type's name
    /// without a trailing <c>Module</c>, so <c>IdentityModule</c> is <c>Identity</c>.
    /// </summary>
    public static string TelemetryNameOf(Type moduleType)
    {
        ArgumentNullException.ThrowIfNull(moduleType);

        const string suffix = "Module";
        var name = moduleType.Name;
        return name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal)
            ? name[..^suffix.Length]
            : name;
    }

    /// <summary>Throws when <paramref name="module"/> does not support <paramref name="mode"/>.</summary>
    public static void EnsureSupports(IModule module, Type moduleType, TenancyMode mode)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(moduleType);

        var supported = module.SupportedTenancyModes;
        if (supported == TenancyModes.None)
        {
            throw new InvalidOperationException(
                $"Module {moduleType.Name} declares no tenancy mode. Return {nameof(TenancyModes)}.{nameof(TenancyModes.All)}, " +
                $"{nameof(TenancyModes)}.{nameof(TenancyModes.Multitenant)} or {nameof(TenancyModes)}.{nameof(TenancyModes.SingleTenant)} " +
                "from SupportedTenancyModes.");
        }

        if (!supported.Supports(mode))
        {
            throw new InvalidOperationException(
                $"Module {moduleType.Name} supports {supported} mode only, but the host runs in {mode} mode " +
                $"({TenancyOptions.SectionName}:Mode). Remove the module from the host's module list, or run the host in a mode the module supports.");
        }
    }

    private static IEnumerable<Type> DiscoverModuleTypes(IEnumerable<Assembly> source) =>
        source
            .SelectMany(a => a.GetCustomAttributes<TrislabModuleAttribute>())
            .Where(r => typeof(IModule).IsAssignableFrom(r.ModuleType))
            .DistinctBy(r => r.ModuleType)
            .OrderBy(r => r.Order)
            .ThenBy(r => r.ModuleType.Name)
            .Select(r => r.ModuleType);

    public static IApplicationBuilder UseModuleMiddlewares(this IApplicationBuilder app)
    {
        foreach (var m in _modules)
            m.ConfigureMiddleware(app);

        return app;
    }

    public static IEndpointRouteBuilder MapModules(this IEndpointRouteBuilder endpoints)
    {
        foreach (var m in _modules)
            m.MapEndpoints(endpoints);

        return endpoints;
    }
}