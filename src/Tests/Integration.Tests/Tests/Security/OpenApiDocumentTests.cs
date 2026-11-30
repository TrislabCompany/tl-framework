using System.Text.Json;
using Integration.Tests.Infrastructure;

namespace Integration.Tests.Tests.Security;

/// <summary>
/// The OpenAPI document is the contract the starters generate their front ends' types from
/// (tl-product-saas and tl-product-webapp, <c>scripts/api-contract.mjs</c>), so it has to say what the API sends.
/// Three checks on the test host's document, which has every module:
/// every success response other than 204 declares its body (<c>TypedResults</c> or <c>.Produces&lt;T&gt;()</c>,
/// <c>.claude/rules/api-conventions.md</c>), unless it is listed in <see cref="UndeclaredBodies"/> with a reason;
/// the <c>[Flags]</c> enums written as numbers are documented as integers; and the ids of the user DTOs are never null.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class OpenApiDocumentTests
{
    /// <summary>"METHOD /path" of a success response without a declared body, and why. Keep the reason specific.</summary>
    private static readonly Dictionary<string, string> UndeclaredBodies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GET /"] = "The test host's hello-world root; no product has it.",
        ["GET /api/health/info"] = "The test host's own info endpoint, for the smoke tests; a product maps its own.",
        ["GET /__test/permissions/two"] = "A test-only endpoint (TestPermissionEndpointStartupFilter).",
        ["POST /api/v1/test/channels"] = "The test module's endpoint (TestHost/Module).",
        ["POST /api/v1/test/channels/{channelId}/members"] = "The test module's endpoint (TestHost/Module).",
        ["POST /api/v1/test/items"] = "The test module's endpoint (TestHost/Module).",
        ["POST /api/v1/test/limits/{meterKey}/consume"] = "The test module's endpoint (TestHost/Module).",
        ["POST /api/v1/test/notifications"] = "The test module's endpoint (TestHost/Module).",
        ["POST /api/v1/sse/token"] = "Mapped by BuildingBlocks/Web (Sse), which changes only with its own approval (.claude/rules/buildingblocks-protection.md).",
        ["GET /api/v1/realtime/presence"] = "Mapped by BuildingBlocks/Web (Realtime), which changes only with its own approval (.claude/rules/buildingblocks-protection.md).",
    };

    private readonly TrislabWebApplicationFactory _factory;

    public OpenApiDocumentTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task EverySuccessResponse_Should_DeclareItsBody()
    {
        using var document = await Document();

        var undeclared = new List<string>();
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var responses = operation.Value.GetProperty("responses").EnumerateObject().ToList();
                var success = responses.Where(r => r.Name.StartsWith('2')).ToList();
                var declared = success.Any(r => r.Name == "204" || r.Value.TryGetProperty("content", out _));
                if (!declared)
                {
                    undeclared.Add($"{operation.Name.ToUpperInvariant()} {path.Name}");
                }
            }
        }

        undeclared.Where(k => !UndeclaredBodies.ContainsKey(k)).Order().ShouldBeEmpty(
            "These operations answer a success without a declared body, so the generated client types have none. "
            + "Return TypedResults (Ok<T>, NoContent) or add .Produces<T>(), or list the operation with the reason.");
        UndeclaredBodies.Keys.Where(k => !undeclared.Contains(k, StringComparer.OrdinalIgnoreCase)).Order().ShouldBeEmpty(
            "These entries of UndeclaredBodies now declare their body, or are gone. Remove them.");
    }

    [Fact]
    public async Task AuditTag_Should_BeDocumentedAsAnInteger()
    {
        using var document = await Document();

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        schemas.TryGetProperty("AuditTag", out var definition).ShouldBeTrue("The document has no AuditTag schema.");
        definition.GetProperty("type").GetString().ShouldBe(
            "integer",
            "AuditTag is a bitset written as a number (NumericEnumConverter), so the document must say integer.");
        definition.TryGetProperty("enum", out _).ShouldBeFalse("AuditTag is a bitset: any combination of its flags is valid.");
    }

    [Theory]
    [InlineData("UserDto", "id")]
    [InlineData("UserRoleDto", "roleId")]
    [InlineData("UserRoleDto", "roleName")]
    public async Task UserIds_Should_NeverBeNull(string schema, string property)
    {
        using var document = await Document();

        var type = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty(schema).GetProperty("properties").GetProperty(property).GetProperty("type");
        type.ValueKind.ShouldBe(JsonValueKind.String, $"{schema}.{property} is documented as nullable: {type}.");
        type.GetString().ShouldBe("string");
    }

    private async Task<JsonDocument> Document()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        return await JsonDocument.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken);
    }
}
