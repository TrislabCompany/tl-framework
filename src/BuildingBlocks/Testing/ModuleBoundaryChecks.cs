using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Trislab.Framework.Testing;

/// <summary>
/// The module boundary checks (ADR-012) a product runs in its architecture tests, on its own modules and on the
/// framework's modules it references: a module uses another module only through its <c>.Contracts</c>, and no
/// module queries another module's schema. Each check returns one line per problem; the <c>Assert</c> methods
/// throw a <see cref="ModuleBoundaryException"/> listing all of them.
/// </summary>
/// <remarks>
/// A module is an assembly named <c>&lt;prefix&gt;&lt;Name&gt;</c> (default prefix <c>Trislab.Modules.</c>)
/// next to its <c>&lt;prefix&gt;&lt;Name&gt;.Contracts</c>. A module owns the schemas named by the
/// <c>const string Schema</c> or <c>SchemaName</c> of its types (the DbContext's, see the add-module skill).
/// The checks read the compiled assemblies, so they hold for a module that comes from a package as well as
/// for one in the product's solution.
/// </remarks>
public static class ModuleBoundaryChecks
{
    /// <summary>The assembly name prefix of a module when none is given.</summary>
    public const string DefaultModulePrefix = "Trislab.Modules.";

    private const string ContractsSuffix = ".Contracts";

    private static readonly string[] SchemaConstantNames = ["Schema", "SchemaName"];

    /// <summary>
    /// Loads the module assemblies (without the <c>.Contracts</c> ones, the <c>.Tests</c> ones and the running
    /// test assembly) found next to the running tests, that is the ones the test project references, directly or
    /// through another project. Call it once and pass the result to every check. Throws a
    /// <see cref="ModuleBoundaryException"/> when fewer than <paramref name="minimumCount"/> modules are found,
    /// so a wrong prefix or a missing project reference never makes the checks pass on nothing.
    /// </summary>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    /// <param name="directory">Where to look; the base directory of the app domain when null.</param>
    /// <param name="minimumCount">The fewest modules that must be found.</param>
    public static IReadOnlyList<Assembly> DiscoverModules(string modulePrefix = DefaultModulePrefix, string? directory = null, int minimumCount = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulePrefix);
        var self = Assembly.GetEntryAssembly()?.GetName().Name;

        var assemblies = new List<Assembly>();
        foreach (var file in Directory.GetFiles(directory ?? AppContext.BaseDirectory, modulePrefix + "*.dll"))
        {
            var fileName = Path.GetFileNameWithoutExtension(file);
            if (fileName.EndsWith(ContractsSuffix, StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".Test", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, self, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                assemblies.Add(Assembly.Load(AssemblyName.GetAssemblyName(file)));
            }
            catch (BadImageFormatException)
            {
                // Not a .NET assembly: not a module.
            }
        }

        if (assemblies.Count < Math.Max(minimumCount, 1))
        {
            throw new ModuleBoundaryException(
            [
                $"Found {assemblies.Count} module assemblies '{modulePrefix}*.dll' (without .Contracts and .Tests) in '{directory ?? AppContext.BaseDirectory}', at least {Math.Max(minimumCount, 1)} expected: " +
                "check the prefix, and that the test project references every module's runtime project.",
            ]);
        }

        return [.. assemblies.OrderBy(a => a.GetName().Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// A module may reference another module only through its <c>.Contracts</c> assembly, never its runtime
    /// assembly. A country pack or other extension of a module goes through the module's Contracts too: it is
    /// checked like any module, and a reference to its parent's runtime assembly is a problem.
    /// </summary>
    /// <param name="modules">The runtime assemblies of the modules to check.</param>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    public static IReadOnlyList<string> ModulesUseOnlyContracts(IEnumerable<Assembly> modules, string modulePrefix = DefaultModulePrefix)
    {
        ArgumentNullException.ThrowIfNull(modules);

        var problems = new List<string>();
        foreach (var module in modules)
        {
            var name = module.GetName().Name;
            foreach (var reference in module.GetReferencedAssemblies())
            {
                var referenced = reference.Name ?? string.Empty;
                if (referenced.StartsWith(modulePrefix, StringComparison.Ordinal)
                    && !referenced.EndsWith(ContractsSuffix, StringComparison.Ordinal)
                    && !string.Equals(referenced, name, StringComparison.Ordinal))
                {
                    problems.Add($"{name} references {referenced}: a module uses another module only through its {ContractsSuffix.TrimStart('.')} assembly.");
                }
            }
        }

        return problems;
    }

    /// <summary>
    /// The schemas each module owns: the values of the <c>const string Schema</c> and <c>SchemaName</c> of its
    /// types. The key is the assembly's simple name.
    /// </summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> OwnedSchemas(IEnumerable<Assembly> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            result[module.GetName().Name ?? string.Empty] =
            [
                .. LoadableTypes(module)
                    .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    .Where(f => f is { IsLiteral: true } && f.FieldType == typeof(string) && SchemaConstantNames.Contains(f.Name, StringComparer.Ordinal))
                    .Select(f => (string?)f.GetRawConstantValue())
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Select(v => v!)
                    .Distinct(StringComparer.OrdinalIgnoreCase),
            ];
        }

        return result;
    }

    /// <summary>
    /// No two modules own the same schema, so each module's tables, history table and migrations are its own.
    /// </summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="schemas">The owned schemas per module; found with <see cref="OwnedSchemas"/> when null.</param>
    public static IReadOnlyList<string> ModulesOwnDistinctSchemas(
        IEnumerable<Assembly> modules,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? schemas = null)
    {
        ArgumentNullException.ThrowIfNull(modules);
        schemas ??= OwnedSchemas(modules);

        return
        [
            .. schemas
                .SelectMany(m => m.Value.Select(s => (Module: m.Key, Schema: s)))
                .GroupBy(x => x.Schema, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(x => x.Module).Distinct(StringComparer.Ordinal).Count() > 1)
                .Select(g => $"The schema '{g.Key}' is owned by more than one module: {string.Join(", ", g.Select(x => x.Module).Distinct(StringComparer.Ordinal))}."),
        ];
    }

    /// <summary>
    /// Every module with a <c>DbContext</c> owns a schema: a <c>const string Schema</c> or <c>SchemaName</c> on one
    /// of its types. A module without one owns nothing the other checks can protect.
    /// </summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="schemas">The owned schemas per module; found with <see cref="OwnedSchemas"/> when null.</param>
    public static IReadOnlyList<string> ModulesWithDbContextOwnASchema(
        IEnumerable<Assembly> modules,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? schemas = null)
    {
        ArgumentNullException.ThrowIfNull(modules);
        var list = modules.ToList();
        schemas ??= OwnedSchemas(list);

        return
        [
            .. list
                .Where(m => LoadableTypes(m).Any(IsDbContext))
                .Where(m => !schemas.TryGetValue(m.GetName().Name ?? string.Empty, out var owned) || owned.Count == 0)
                .Select(m => $"{m.GetName().Name} has a DbContext but declares no schema: add `public const string Schema = \"<name>\";` to it and use it with HasDefaultSchema."),
        ];
    }

    /// <summary>
    /// No module queries another module's schema: the string literals of a module's code never name a schema another
    /// module owns as <c>schema.table</c> in a SQL statement, or as a quoted <c>"schema"."table"</c>. A module reads another module's data through its Contracts.
    /// </summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="schemas">The owned schemas per module; found with <see cref="OwnedSchemas"/> when null.</param>
    /// <param name="allowedLiterals">Literals to skip, when a text only looks like a reference to a schema.</param>
    public static IReadOnlyList<string> ModulesDoNotQueryOtherSchemas(
        IEnumerable<Assembly> modules,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? schemas = null,
        IReadOnlyCollection<string>? allowedLiterals = null)
    {
        ArgumentNullException.ThrowIfNull(modules);
        var moduleList = modules.ToList();
        schemas ??= OwnedSchemas(moduleList);

        var problems = new List<string>();
        foreach (var module in moduleList)
        {
            var name = module.GetName().Name ?? string.Empty;
            var own = schemas.TryGetValue(name, out var mine) ? mine : [];
            var foreign = schemas
                .Where(s => !string.Equals(s.Key, name, StringComparison.Ordinal))
                .SelectMany(s => s.Value.Select(schema => (Owner: s.Key, Schema: schema)))
                .Where(x => !own.Contains(x.Schema, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (foreign.Count == 0)
            {
                continue;
            }

            foreach (var literal in StringLiterals(module))
            {
                if (allowedLiterals?.Contains(literal, StringComparer.Ordinal) == true)
                {
                    continue;
                }

                foreach (var (owner, schema) in foreign)
                {
                    if (NamesSchema(literal, schema))
                    {
                        problems.Add($"{name} names the schema '{schema}' of {owner} in \"{Shorten(literal)}\": a module reads another module's data through its Contracts, never its tables.");
                    }
                }
            }
        }

        return [.. problems.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Runs every check; the problems of all of them in one list.</summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    /// <param name="allowedLiterals">Literals the schema check skips.</param>
    public static IReadOnlyList<string> All(
        IEnumerable<Assembly> modules,
        string modulePrefix = DefaultModulePrefix,
        IReadOnlyCollection<string>? allowedLiterals = null)
    {
        var list = modules.ToList();
        var schemas = OwnedSchemas(list);
        return
        [
            .. ModulesUseOnlyContracts(list, modulePrefix),
            .. ModulesWithDbContextOwnASchema(list, schemas),
            .. ModulesOwnDistinctSchemas(list, schemas),
            .. ModulesDoNotQueryOtherSchemas(list, schemas, allowedLiterals),
        ];
    }

    /// <summary>Throws a <see cref="ModuleBoundaryException"/> when <see cref="ModulesUseOnlyContracts"/> finds a problem.</summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    public static void AssertModulesUseOnlyContracts(IEnumerable<Assembly> modules, string modulePrefix = DefaultModulePrefix)
        => Assert(ModulesUseOnlyContracts(modules, modulePrefix));

    /// <summary>Throws a <see cref="ModuleBoundaryException"/> when a schema check finds a problem.</summary>
    /// <param name="modules">The runtime assemblies of the modules.</param>
    /// <param name="allowedLiterals">Literals the schema check skips.</param>
    public static void AssertModulesDoNotQueryOtherSchemas(IEnumerable<Assembly> modules, IReadOnlyCollection<string>? allowedLiterals = null)
    {
        var list = modules.ToList();
        var schemas = OwnedSchemas(list);
        Assert([.. ModulesWithDbContextOwnASchema(list, schemas), .. ModulesOwnDistinctSchemas(list, schemas), .. ModulesDoNotQueryOtherSchemas(list, schemas, allowedLiterals)]);
    }

    private static void Assert(IReadOnlyList<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new ModuleBoundaryException(problems);
        }
    }

    private static bool NamesSchema(string literal, string schema)
    {
        var qualified = Regex.Escape(schema);
        var timeout = TimeSpan.FromSeconds(1);

        // "schema"."table", `schema`.`table` or [schema].[table]: unmistakably a name in SQL.
        if (Regex.IsMatch(literal, $"""(?<![\w.])(?:"{qualified}"|`{qualified}`|\[{qualified}\])\s*\.\s*["`\[]?\w""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, timeout))
        {
            return true;
        }

        // schema.table right after a SQL keyword (FROM files.items, UPDATE files.items SET ...): English text such as
        // "Could not create files.zip" and keys such as "files.read" pass.
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var afterKeyword = $"""(?<![\w.])(?:from|join|into|table|references|truncate(?:\s+table)?|delete\s+from)\s+(?:only\s+|if\s+exists\s+)?{qualified}\.\w""";
        var update = $"""(?<![\w.])update\s+{qualified}\.\w+\s+set\b""";
        return Regex.IsMatch(literal, afterKeyword, options, timeout) || Regex.IsMatch(literal, update, options, timeout);
    }

    private static string Shorten(string text)
    {
        var one = text.ReplaceLineEndings(" ");
        return one.Length <= 80 ? one : one[..80] + "...";
    }

    private static IEnumerable<string> StringLiterals(Assembly assembly)
    {
        if (string.IsNullOrEmpty(assembly.Location) || !File.Exists(assembly.Location))
        {
            yield break;
        }

        using var stream = File.OpenRead(assembly.Location);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            yield break;
        }

        var reader = pe.GetMetadataReader();
        var handle = reader.GetNextHandle(MetadataTokens.UserStringHandle(0));
        while (!handle.IsNil)
        {
            var value = reader.GetUserString(handle);
            if (value.Length > 0)
            {
                yield return value;
            }

            handle = reader.GetNextHandle(handle);
        }
    }

    private static bool IsDbContext(Type type)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (t.FullName == "Microsoft.EntityFrameworkCore.DbContext")
            {
                return !type.IsAbstract;
            }
        }

        return false;
    }

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}

/// <summary>Raised by the module boundary checks. The message lists every problem, one per line.</summary>
#pragma warning disable CA1032 // Only the list of problems is meaningful.
public sealed class ModuleBoundaryException : Exception
#pragma warning restore CA1032
{
    /// <summary>Creates the exception from the problems found.</summary>
    /// <param name="problems">One line per problem.</param>
    public ModuleBoundaryException(IReadOnlyList<string> problems)
        : base(string.Join(Environment.NewLine, problems ?? []))
    {
        Problems = problems ?? [];
    }

    /// <summary>Every problem found.</summary>
    public IReadOnlyList<string> Problems { get; }
}
