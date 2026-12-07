using Trislab.Framework.Testing;

namespace Framework.Tests.Testing;

public sealed class ModuleBoundaryChecksTests
{
    // This assembly stands in for a module: it references Trislab.Framework.* runtime assemblies, and its
    // literals below name schemas.
    private static readonly System.Reflection.Assembly Fixture = typeof(ModuleBoundaryChecksTests).Assembly;

    private const string ForeignQuery = "SELECT id FROM fixtureother.items WHERE id = 1";
    private const string OtherTable = "\"fixtureother\".\"items\"";
    private const string EnglishFile = "Could not create files.zip";
    private const string EnglishLog = "Cannot delete audit.log";
    private const string UpdateSql = "UPDATE fixtureupd.items SET x = 1";
    private const string Harmless = "fixtureother is mentioned in a sentence, and fixtureother.read is a key";

    [Fact]
    public void A_Reference_To_A_Runtime_Assembly_Of_Another_Module_Is_A_Problem()
    {
        var problems = ModuleBoundaryChecks.ModulesUseOnlyContracts([Fixture], "Trislab.Framework.");

        Assert.Contains(problems, p => p.Contains("Trislab.Framework.Testing", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Reference_Outside_The_Module_Prefix_Is_Fine()
    {
        Assert.Empty(ModuleBoundaryChecks.ModulesUseOnlyContracts([Fixture], "Fixture.Modules."));
    }

    [Fact]
    public void A_Literal_That_Names_Another_Modules_Schema_Is_A_Problem()
    {
        Assert.NotEmpty(new[] { ForeignQuery, OtherTable, Harmless });
        var schemas = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Framework.Tests"] = ["fixtureown"],
            ["Fixture.Other"] = ["fixtureother"],
        };

        var problems = ModuleBoundaryChecks.ModulesDoNotQueryOtherSchemas([Fixture], schemas);

        Assert.Contains(problems, p => p.Contains("SELECT id FROM", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains(OtherTable[..5], StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("is mentioned", StringComparison.Ordinal));
    }

    [Fact]
    public void English_Text_That_Looks_Like_A_Qualified_Name_Is_Fine()
    {
        Assert.NotEmpty(new[] { EnglishFile, EnglishLog, UpdateSql });
        var schemas = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Framework.Tests"] = ["fixtureown"],
            ["Fixture.Other"] = ["files", "audit", "fixtureupd"],
        };

        var problems = ModuleBoundaryChecks.ModulesDoNotQueryOtherSchemas([Fixture], schemas);

        Assert.DoesNotContain(problems, p => p.Contains("Could not", StringComparison.Ordinal) || p.Contains("Cannot", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("UPDATE fixtureupd", StringComparison.Ordinal));
    }

    [Fact]
    public void A_Module_Without_A_Schema_Constant_Is_A_Problem()
    {
        // This assembly has DbContext fixtures and declares no schema constant.
        var problems = ModuleBoundaryChecks.ModulesWithDbContextOwnASchema([Fixture], new Dictionary<string, IReadOnlyList<string>>());

        Assert.Single(problems);
        Assert.Empty(ModuleBoundaryChecks.ModulesWithDbContextOwnASchema([Fixture], new Dictionary<string, IReadOnlyList<string>> { ["Framework.Tests"] = ["x"] }));
    }

    [Fact]
    public void Discovery_Without_A_Module_Throws()
    {
        var ex = Assert.Throws<ModuleBoundaryException>(() => ModuleBoundaryChecks.DiscoverModules("No.Such.Prefix."));

        Assert.Contains("at least 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Discovery_Skips_Contracts_And_Test_Assemblies()
    {
        var dir = Path.Combine(Path.GetTempPath(), "modules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var self = typeof(ModuleBoundaryChecksTests).Assembly.Location;
            foreach (var name in new[] { "Fix.Modules.A.dll", "Fix.Modules.A.Contracts.dll", "Fix.Modules.A.Tests.dll" })
            {
                File.Copy(self, Path.Combine(dir, name));
            }

            // The copies are not loadable under their file names' identities twice, so only the count of files matters:
            // loading the plain copy yields this test assembly, the other two are skipped by name.
            var modules = ModuleBoundaryChecks.DiscoverModules("Fix.Modules.", dir);

            Assert.Single(modules);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void An_Allowed_Literal_Is_Skipped()
    {
        var schemas = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Framework.Tests"] = ["fixtureown"],
            ["Fixture.Other"] = ["fixtureother"],
        };

        var problems = ModuleBoundaryChecks.ModulesDoNotQueryOtherSchemas([Fixture], schemas, [ForeignQuery, OtherTable]);

        Assert.Empty(problems);
    }

    [Fact]
    public void A_Module_May_Name_Its_Own_Schema()
    {
        var schemas = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Framework.Tests"] = ["fixtureother"],
            ["Fixture.Other"] = ["fixtureother"],
        };

        Assert.Empty(ModuleBoundaryChecks.ModulesDoNotQueryOtherSchemas([Fixture], schemas));
    }

    [Fact]
    public void Two_Modules_Owning_One_Schema_Is_A_Problem()
    {
        var schemas = new Dictionary<string, IReadOnlyList<string>>
        {
            ["A"] = ["shared"],
            ["B"] = ["SHARED"],
            ["C"] = ["own"],
        };

        var problems = ModuleBoundaryChecks.ModulesOwnDistinctSchemas([], schemas);

        Assert.Single(problems);
        Assert.Contains("A, B", problems[0], StringComparison.Ordinal);
    }

    [Fact]
    public void The_Schema_Of_A_Module_Is_Its_Schema_Constant()
    {
        var schemas = ModuleBoundaryChecks.OwnedSchemas([Fixture]);

        Assert.Equal([FixtureContext.Schema], schemas["Framework.Tests"]);
    }

    [Fact]
    public void An_Assert_Throws_With_Every_Problem()
    {
        var ex = Assert.Throws<ModuleBoundaryException>(() => ModuleBoundaryChecks.AssertModulesUseOnlyContracts([Fixture], "Trislab.Framework."));

        Assert.NotEmpty(ex.Problems);
    }
}

#pragma warning disable CA1812
internal static class FixtureContext
#pragma warning restore CA1812
{
    public const string Schema = "fixturecontext";
}
