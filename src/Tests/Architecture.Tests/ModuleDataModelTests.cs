using Trislab.Framework.Testing;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// D-51: every module has a data model file, agreed before it was built, run with the check a product runs too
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
}
