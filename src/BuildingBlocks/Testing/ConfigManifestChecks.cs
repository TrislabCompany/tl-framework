using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Trislab.Framework.Testing;

/// <summary>
/// The checks a product runs against its <see cref="ConfigManifest"/> (ADR-016). Each check returns one line per
/// problem; the <c>Assert</c> methods throw a <see cref="ConfigManifestException"/> listing all of them.
/// </summary>
public static partial class ConfigManifestChecks
{
    private const int MaxDepth = 6;
    private const string Marker = "SectionName";

    /// <summary>The assembly name prefixes whose options classes a check looks at when none are given.</summary>
    public static readonly IReadOnlyList<string> DefaultAssemblyPrefixes = ["Trislab."];

    /// <summary>
    /// Compares the manifest with the options classes registered in <paramref name="services"/>. Every property
    /// of an options class needs a manifest entry, and every manifest entry that is not <c>external</c> needs a
    /// property. The section of an options class is the entry of <paramref name="sections"/>, else its
    /// <c>SectionName</c> constant, else its type name.
    /// </summary>
    /// <param name="manifest">The app's manifest.</param>
    /// <param name="services">The registrations of the app's host.</param>
    /// <param name="sections">Sections that differ from the type name and have no <c>SectionName</c> constant.</param>
    /// <param name="assemblyPrefixes">Only options classes of assemblies with these name prefixes are checked.</param>
    public static IReadOnlyList<string> OptionsMatchManifest(
        ConfigManifest manifest,
        IServiceCollection services,
        IReadOnlyDictionary<Type, string>? sections = null,
        IReadOnlyList<string>? assemblyPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(services);

        var problems = new List<string>(manifest.Validate());
        var keys = manifest.Settings.Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in OptionsTypes(services, assemblyPrefixes))
        {
            var section = SectionOf(type, sections);
            foreach (var path in LeafPaths(type, section, 0))
            {
                known.Add(path);
                if (!keys.Contains(path))
                {
                    problems.Add($"{path}: a property of {type.Name} with no entry in the manifest.");
                }
            }
        }

        problems.AddRange(manifest.Settings
            .Where(s => !s.External && !string.IsNullOrWhiteSpace(s.Key) && !known.Contains(s.Key))
            .Select(s => $"{s.Key}: in the manifest, but no registered options class has this property (mark it \"external\" if it is read elsewhere)."));

        return problems;
    }

    /// <summary>
    /// Finds the options classes that are not really validated at start: registered without
    /// <c>ValidateOnStart()</c>, or with it but with no <c>IValidateOptions&lt;T&gt;</c> (<c>ValidateDataAnnotations()</c>,
    /// <c>Validate(...)</c> or a validator class), so nothing checks the value. An options class a host does not use is
    /// not registered by that host at all, never left unvalidated.
    /// <para>
    /// <c>ValidateOnStart()</c> keeps its list in an internal options class, read here by reflection; checked on
    /// .NET 11.0.0. When a later .NET changes it, the check reports that it cannot read the list.
    /// </para>
    /// </summary>
    /// <param name="services">The registrations of the app's host.</param>
    /// <param name="assemblyPrefixes">Only options classes of assemblies with these name prefixes are checked.</param>
    public static IReadOnlyList<string> OptionsNotValidatedOnStart(
        IServiceCollection services,
        IReadOnlyList<string>? assemblyPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var validated = StartupValidatedTypes(services);
        if (validated is null)
        {
            return ["Cannot read which options are validated at start: the options validator changed. Update Trislab.Framework.Testing."];
        }

        var validators = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IValidateOptions<>))
            .Select(t => t.GetGenericArguments()[0])
            .ToHashSet();

        var problems = new List<string>();
        foreach (var type in OptionsTypes(services, assemblyPrefixes))
        {
            if (!validated.Contains(type))
            {
                problems.Add($"{type.FullName}: registered without ValidateOnStart().");
            }
            else if (!validators.Contains(type))
            {
                problems.Add($"{type.FullName}: has ValidateOnStart() but nothing validates it; add ValidateDataAnnotations(), Validate(...) or an IValidateOptions<T>.");
            }
        }

        return problems.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Finds the required settings of <paramref name="environment"/> that have no value in
    /// <paramref name="configuration"/>. Build the configuration as the app does there (the files plus the
    /// variables the stamp sets); the platform's stamp check uses the same rule.
    /// </summary>
    /// <param name="manifest">The app's manifest.</param>
    /// <param name="configuration">The configuration of that environment.</param>
    /// <param name="environment">The environment name used in the manifest, for example <c>sandbox</c>.</param>
    public static IReadOnlyList<string> MissingRequiredSettings(
        ConfigManifest manifest,
        IConfiguration configuration,
        string environment)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);

        return manifest.Settings
            .Where(s => s.Required && s.Environments.Contains(environment, StringComparer.OrdinalIgnoreCase))
            .Where(s => string.IsNullOrWhiteSpace(configuration[s.Key]))
            .Select(s => $"{s.Key}: required in {environment}, but has no value.")
            .ToList();
    }

    /// <summary>
    /// Refuses Development-only values outside Development: a deployed environment has no
    /// <c>appsettings.&lt;Environment&gt;.json</c> of its own, and the committed <c>appsettings.json</c> holds
    /// no value for a secret or a required setting (such a value would hide a missing one) and, for any other
    /// setting, only its manifest default.
    /// </summary>
    /// <param name="manifest">The app's manifest.</param>
    /// <param name="hostDirectory">The folder with the host's <c>appsettings*.json</c> files.</param>
    /// <param name="localEnvironments">The file suffixes that may exist: local values only. Default: <c>Development</c>.</param>
    public static IReadOnlyList<string> DevelopmentValuesStayInDevelopment(
        ConfigManifest manifest,
        string hostDirectory,
        IReadOnlyList<string>? localEnvironments = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostDirectory);

        var local = localEnvironments ?? ["Development"];
        var problems = new List<string>(manifest.Validate());

        foreach (var file in Directory.GetFiles(hostDirectory, "appsettings.*.json"))
        {
            var name = Path.GetFileName(file);
            var environment = name["appsettings.".Length..^".json".Length];

            // Only an environment name counts: not appsettings.schema.json, nor a file with a further dot.
            if (environment.Contains('.', StringComparison.Ordinal)
                || string.Equals(environment, "schema", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!local.Contains(environment, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"{name}: a deployed environment has no settings file; set the value through the stamp's variables, or put a safe default in appsettings.json.");
            }
        }

        var baseFile = Path.Combine(hostDirectory, "appsettings.json");
        if (!File.Exists(baseFile))
        {
            return problems;
        }

        var byKey = new Dictionary<string, ConfigSetting>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in manifest.Settings.Where(s => !string.IsNullOrWhiteSpace(s.Key)))
        {
            byKey.TryAdd(setting.Key, setting);
        }

        using var document = JsonDocument.Parse(
            File.ReadAllText(baseFile),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        foreach (var (path, value) in Flatten(document.RootElement, ""))
        {
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var key = ArrayIndex().Replace(path, "");
            if (!byKey.TryGetValue(key, out var setting))
            {
                continue;
            }

            if (setting.Secret)
            {
                problems.Add($"appsettings.json: {path} is a secret and has a value; a secret is never committed outside appsettings.Development.json.");
            }
            else if (setting.Required)
            {
                problems.Add($"appsettings.json: {path} is required and has a value; a required setting has no default, so the value belongs in appsettings.Development.json.");
            }
            else if (setting.Default is not null
                && !SameValue(setting.Default, value)
                && !setting.Type.EndsWith("[]", StringComparison.Ordinal))
            {
                problems.Add($"appsettings.json: {path} is \"{value}\", but the manifest default is \"{setting.Default}\"; a default is written once.");
            }
        }

        return problems;
    }

    /// <summary>Throws a <see cref="ConfigManifestException"/> when <paramref name="problems"/> is not empty.</summary>
    /// <param name="problems">The result of one of the checks.</param>
    public static void Assert(IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        if (problems.Count > 0)
        {
            throw new ConfigManifestException(problems);
        }
    }

    /// <summary>The options classes registered in <paramref name="services"/> (configured, post-configured or validated).</summary>
    /// <param name="services">The registrations of a host.</param>
    /// <param name="assemblyPrefixes">Only classes of assemblies with these name prefixes are returned.</param>
    public static IReadOnlyList<Type> RegisteredOptionsTypes(IServiceCollection services, IReadOnlyList<string>? assemblyPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        return OptionsTypes(services, assemblyPrefixes).ToList();
    }

    private static IEnumerable<Type> OptionsTypes(IServiceCollection services, IReadOnlyList<string>? prefixes)
    {
        var allowed = prefixes ?? DefaultAssemblyPrefixes;
        return services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType)
            .Where(t => t.GetGenericTypeDefinition() == typeof(IConfigureOptions<>)
                || t.GetGenericTypeDefinition() == typeof(IPostConfigureOptions<>)
                || t.GetGenericTypeDefinition() == typeof(IValidateOptions<>))
            .Select(t => t.GetGenericArguments()[0])
            .Where(t => t.IsClass && !t.IsGenericType)
            .Where(t => allowed.Any(p => (t.Assembly.GetName().Name ?? "").StartsWith(p, StringComparison.Ordinal)))
            .Distinct();
    }

    private static string SectionOf(Type type, IReadOnlyDictionary<Type, string>? sections)
    {
        if (sections is not null && sections.TryGetValue(type, out var mapped))
        {
            return mapped;
        }

        var constant = type.GetField(Marker, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string
            ?? type.GetProperty(Marker, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string;
        return constant ?? type.Name;
    }

    private static IEnumerable<string> LeafPaths(Type type, string prefix, int depth)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetMethod is null || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            // The binder sets public setters (init included) and fills a get-only collection that is already created.
            var settable = property.SetMethod is { IsPublic: true };
            if (!settable && !(IsCollection(property.PropertyType) && property.GetMethod.IsPublic))
            {
                continue;
            }

            var name = property.GetCustomAttribute<ConfigurationKeyNameAttribute>()?.Name ?? property.Name;
            var path = $"{prefix}:{name}";
            var propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

            if (IsLeaf(propertyType) || depth >= MaxDepth)
            {
                yield return path;
                continue;
            }

            foreach (var inner in LeafPaths(propertyType, path, depth + 1))
            {
                yield return inner;
            }
        }
    }

    // Numbers and booleans by value ("25" and "25.0", "true" and "True"), anything else as text.
    private static bool SameValue(string expected, string actual)
    {
        if (decimal.TryParse(expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a)
            && decimal.TryParse(actual, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b))
        {
            return a == b;
        }

        if (bool.TryParse(expected, out var x) && bool.TryParse(actual, out var y))
        {
            return x == y;
        }

        return string.Equals(expected, actual, StringComparison.Ordinal);
    }

    private static bool IsCollection(Type type)
        => type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);

    private static bool IsLeaf(Type type)
        => type.IsPrimitive
            || type.IsEnum
            || type == typeof(string)
            || type == typeof(decimal)
            || type == typeof(TimeSpan)
            || type == typeof(DateTime)
            || type == typeof(DateTimeOffset)
            || type == typeof(Guid)
            || type == typeof(Uri)
            || type.IsArray
            || type.IsValueType
            || typeof(IEnumerable).IsAssignableFrom(type);

    private static IEnumerable<KeyValuePair<string, string>> Flatten(JsonElement element, string prefix)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var path = prefix.Length == 0 ? property.Name : $"{prefix}:{property.Name}";
                    foreach (var pair in Flatten(property.Value, path))
                    {
                        yield return pair;
                    }
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var pair in Flatten(item, $"{prefix}:{index}"))
                    {
                        yield return pair;
                    }

                    index++;
                }

                break;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                break;
            default:
                yield return new(prefix, element.ValueKind is JsonValueKind.String ? element.GetString() ?? "" : element.ToString());
                break;
        }
    }

    // Microsoft.Extensions.Options keeps what ValidateOnStart() registers in an internal options class,
    // StartupValidatorOptions, as a dictionary keyed by (options type, name). Read it by reflection.
    private static HashSet<Type>? StartupValidatedTypes(IServiceCollection services)
    {
        var holder = typeof(IOptions<>).Assembly.GetType("Microsoft.Extensions.Options.StartupValidatorOptions");
        if (holder is null)
        {
            return null;
        }

        // A copy, with an empty configuration when the host's own is not in the list: building it must not need more.
        var copy = new ServiceCollection();
        foreach (var descriptor in services)
        {
            copy.Add(descriptor);
        }

        copy.TryAddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        using var built = copy.BuildServiceProvider();
        var options = built.GetService(typeof(IOptions<>).MakeGenericType(holder));
        var value = options?.GetType().GetProperty("Value")?.GetValue(options);
        if (value is null)
        {
            return null;
        }

        // Every dictionary of the options object whose keys are (options type, name): the synchronous and
        // the asynchronous validators alike.
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var dictionaries = value.GetType().GetProperties(all).Where(p => p.GetIndexParameters().Length == 0).Select(p => p.GetValue(value))
            .Concat(value.GetType().GetFields(all).Select(f => f.GetValue(value)))
            .OfType<IDictionary>()
            .ToList();
        if (dictionaries.Count == 0)
        {
            return null;
        }

        var result = new HashSet<Type>();
        foreach (var key in dictionaries.SelectMany(dictionary => dictionary.Keys.Cast<object>()))
        {
            if (key is ITuple { Length: 2 } tuple && tuple[0] is Type type)
            {
                result.Add(type);
            }
        }

        return result;
    }

    [GeneratedRegex(@"(:\d+)+$")]
    private static partial Regex ArrayIndex();
}
