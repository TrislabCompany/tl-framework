using Trislab.Framework.Testing;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// ADR-032: every module has a data model file, agreed before it was built, run with the check a product runs too
/// (<see cref="ModuleDataModelChecks"/> of the Trislab.Framework.Testing package). Today's modules without the
/// file are on <c>data-model-allowlist.txt</c>, which only shrinks.
/// </summary>
public sealed class ModuleDataModelTests
{
    private static readonly string SolutionRoot = ModuleArchitectureTestsFixture.SolutionRoot;

    [Fact]
    public void Every_Module_Has_A_Data_Model_File_Or_Is_On_The_Allow_List()
    {
        var allowList = ModuleDataModelChecks.ReadAllowList(Path.Combine(SolutionRoot, "src", "Tests", "Architecture.Tests", "data-model-allowlist.txt"));

        ModuleDataModelChecks.AssertModulesHaveDataModel(
            ModuleAssemblyDiscovery.GetModuleAssemblies(),
            Path.Combine(SolutionRoot, "src", "Modules"),
            allowList);
    }

    [Fact]
    public void A_Module_Without_A_Data_Model_File_Fails_The_Check()
    {
        var modules = ModuleAssemblyDiscovery.GetModuleAssemblies();
        var empty = Directory.CreateTempSubdirectory("data-model-check");
        try
        {
            var problems = ModuleDataModelChecks.ModulesWithoutDataModel(modules, empty.FullName);

            Assert.NotEmpty(problems);
            Assert.All(problems, p => Assert.Contains("has no data model file", p, StringComparison.Ordinal));
        }
        finally
        {
            empty.Delete(recursive: true);
        }
    }

    private static readonly string Good = string.Join(Environment.NewLine, "# Data model: Parties", "", "## Entities", "", "## Demo data", "");

    [Fact]
    public void A_Data_Model_File_Without_A_Required_Heading_Fails()
    {
        foreach (var heading in ModuleDataModelChecks.RequiredHeadings)
        {
            var problems = Check(Good.Replace(heading, "## Other", StringComparison.Ordinal), allowList: []);

            Assert.Contains(problems, p => p.Contains($"no '{heading}' section", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_File_With_Both_Headings_Passes()
    {
        Assert.Empty(Check(Good, allowList: []));
    }

    [Fact]
    public void An_Allow_Listed_Module_That_Has_Its_File_Fails()
    {
        var problems = Check(Good, allowList: ["Parties"]);

        Assert.Contains(problems, p => p.Contains("remove it from the allow-list", StringComparison.Ordinal));
    }

    [Fact]
    public void An_Allow_List_Entry_That_Names_No_Module_Fails()
    {
        var problems = Check(Good, allowList: ["NoSuchModule"]);

        Assert.Contains(problems, p => p.Contains("'NoSuchModule'", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadAllowList_Skips_Comments_And_Blank_Lines()
    {
        var dir = Directory.CreateTempSubdirectory("data-model-check");
        try
        {
            var file = Path.Combine(dir.FullName, "list.txt");
            File.WriteAllText(file, string.Join(Environment.NewLine, "# comment", "", "  Files  ", "   ", "#Another", "Parties", ""));

            Assert.Equal(["Files", "Parties"], ModuleDataModelChecks.ReadAllowList(file));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    // Checks only the Parties module, whose folder in a temp root holds the given data-model.md.
    private static IReadOnlyList<string> Check(string content, string[] allowList)
    {
        var parties = ModuleAssemblyDiscovery.GetModuleAssemblies()
            .Where(a => a.GetName().Name == "Trislab.Modules.Parties")
            .ToList();
        var root = Directory.CreateTempSubdirectory("data-model-check");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "Parties"));
            File.WriteAllText(Path.Combine(root.FullName, "Parties", ModuleDataModelChecks.FileName), content);

            return ModuleDataModelChecks.ModulesWithoutDataModel(parties, root.FullName, allowList);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
