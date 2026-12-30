using Trislab.Framework.Testing;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// The module boundary rules of ADR-012, run with the checks a product runs too (<see cref="ModuleBoundaryChecks"/>
/// of the Trislab.Framework.Testing package): a module uses another only through its Contracts, and no module
/// queries another module's schema.
/// </summary>
public sealed class ModuleBoundaryTests
{
    [Fact]
    public void Modules_Use_Other_Modules_Only_Through_Their_Contracts()
    {
        var modules = ModuleAssemblyDiscovery.GetModuleAssemblies();

        ModuleBoundaryChecks.AssertModulesUseOnlyContracts(modules);
    }

    [Fact]
    public void No_Module_Queries_Another_Modules_Schema()
    {
        var modules = ModuleAssemblyDiscovery.GetModuleAssemblies();

        ModuleBoundaryChecks.AssertModulesDoNotQueryOtherSchemas(modules);
    }

    [Fact]
    public void Every_Module_With_A_DbContext_Declares_Its_Schema()
    {
        var schemas = ModuleBoundaryChecks.OwnedSchemas(ModuleAssemblyDiscovery.GetModuleAssemblies());

        Assert.True(schemas.Count(s => s.Value.Count > 0) >= 7, "the schema scan found too few modules; the constant `Schema` of the DbContext moved or was renamed");
    }
}
