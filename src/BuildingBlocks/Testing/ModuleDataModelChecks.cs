using System.Reflection;

namespace Trislab.Framework.Testing;

/// <summary>
/// The data model check (ADR-032) a product runs in its architecture tests, next to <see cref="ModuleBoundaryChecks"/>:
/// every module has a data model file, <c>data-model.md</c>, in its folder under the modules root
/// (<c>&lt;modulesRoot&gt;/&lt;Name&gt;/data-model.md</c>), agreed before the module was built. The file has the
/// sections <c>## Entities</c> and <c>## Demo data</c> (see docs/modules.md, "The data model file"). A module
/// without the file fails, unless it is on the allow-list: a checked-in text file with one module name per line
/// (blank lines and lines starting with <c>#</c> are skipped) that only shrinks, as each listed module gets its file
/// at its next change. A listed module that has its file, or that no longer exists, fails too, so the list never
/// goes stale. A country pack (a module whose name has a dot, such as <c>InvoiceDocuments.Si</c>) is described in
/// its parent module's file and is not checked on its own.
/// </summary>
/// <remarks>
/// The check reads source folders, so a product passes only the modules of its own solution; a framework module
/// that comes from a package has its file in the framework repository.
/// </remarks>
public static class ModuleDataModelChecks
{
    /// <summary>The name of the data model file in a module's folder.</summary>
    public const string FileName = "data-model.md";

    /// <summary>The headings every data model file has, in this form on a line of their own.</summary>
    public static readonly IReadOnlyList<string> RequiredHeadings = ["## Entities", "## Demo data"];

    /// <summary>Reads an allow-list file: one module name per line, <c>#</c> comments and blank lines skipped.</summary>
    /// <param name="file">The path of the allow-list file.</param>
    public static IReadOnlyList<string> ReadAllowList(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        return
        [
            .. File.ReadAllLines(file)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith('#', StringComparison.Ordinal)),
        ];
    }

    /// <summary>One line per problem: a module without a data model file that is not allow-listed, a file without its required headings, an allow-listed module that has its file, an allow-list entry that names no module.</summary>
    /// <param name="modules">The runtime assemblies of the modules to check.</param>
    /// <param name="modulesRoot">The folder that holds one folder per module, for example <c>src/Modules</c>.</param>
    /// <param name="allowList">The module names allowed to lack the file for now.</param>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    public static IReadOnlyList<string> ModulesWithoutDataModel(
        IEnumerable<Assembly> modules,
        string modulesRoot,
        IReadOnlyCollection<string>? allowList = null,
        string modulePrefix = ModuleBoundaryChecks.DefaultModulePrefix)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentException.ThrowIfNullOrWhiteSpace(modulesRoot);
        allowList ??= [];

        var names = modules
            .Select(a => a.GetName().Name ?? string.Empty)
            .Where(n => n.StartsWith(modulePrefix, StringComparison.Ordinal))
            .Select(n => n[modulePrefix.Length..])
            .Where(n => n.Length > 0 && !n.Contains('.', StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        var problems = new List<string>();
        foreach (var name in names)
        {
            var path = Path.Combine(modulesRoot, name, FileName);
            var listed = allowList.Contains(name, StringComparer.Ordinal);

            if (!File.Exists(path))
            {
                if (!listed)
                {
                    problems.Add($"The module '{name}' has no data model file '{name}/{FileName}'. Draft it in business terms and get a yes before the build (ADR-032, the add-module skill).");
                }

                continue;
            }

            if (listed)
            {
                problems.Add($"The module '{name}' has its data model file: remove it from the allow-list.");
            }

            var lines = File.ReadAllLines(path).Select(l => l.TrimEnd()).ToHashSet(StringComparer.Ordinal);
            problems.AddRange(RequiredHeadings
                .Where(h => !lines.Contains(h))
                .Select(h => $"The data model file of '{name}' has no '{h}' section."));
        }

        problems.AddRange(allowList
            .Where(a => !names.Contains(a, StringComparer.Ordinal))
            .Select(a => $"The allow-list names '{a}', which is not a module: remove it."));

        return problems;
    }

    /// <summary>Throws a <see cref="ModuleBoundaryException"/> when <see cref="ModulesWithoutDataModel"/> finds a problem.</summary>
    /// <param name="modules">The runtime assemblies of the modules to check.</param>
    /// <param name="modulesRoot">The folder that holds one folder per module.</param>
    /// <param name="allowList">The module names allowed to lack the file for now.</param>
    /// <param name="modulePrefix">The assembly name prefix of the modules.</param>
    public static void AssertModulesHaveDataModel(
        IEnumerable<Assembly> modules,
        string modulesRoot,
        IReadOnlyCollection<string>? allowList = null,
        string modulePrefix = ModuleBoundaryChecks.DefaultModulePrefix)
    {
        var problems = ModulesWithoutDataModel(modules, modulesRoot, allowList, modulePrefix);
        if (problems.Count > 0)
        {
            throw new ModuleBoundaryException(problems);
        }
    }
}
