using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Trislab.Modules.Auditing.Contracts;

namespace Trislab.Modules.Auditing.Infrastructure.OpenApi;

/// <summary>
/// Documents an enum that carries <see cref="NumericEnumConverter{TEnum}"/> (<see cref="AuditTag"/>) as an integer.
/// The API writes such a bitset as a number, but the document generator only sees the global string converter and
/// would describe it as a string, so a client generated from the document would read the wrong type.
/// </summary>
internal sealed class NumericEnumSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
        if (type.IsEnum && IsNumeric(type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType))
        {
            // Keep the null of a nullable property (AuditTag?).
            schema.Type = JsonSchemaType.Integer | (schema.Type & JsonSchemaType.Null);
            schema.Format = "int32";
            schema.Enum = null;
        }

        return Task.CompletedTask;
    }

    private static bool IsNumeric(Type? converter)
        => converter is { IsGenericType: true } && converter.GetGenericTypeDefinition() == typeof(NumericEnumConverter<>);
}
