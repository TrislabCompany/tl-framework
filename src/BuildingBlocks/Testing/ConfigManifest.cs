using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Trislab.Framework.Testing;

/// <summary>
/// The settings manifest of one app (ADR-016): every setting with its type, default, whether it is required
/// and secret, who sets it and in which environments. A product keeps it as a JSON file
/// (<c>config-manifest.json</c>) and checks it with <see cref="ConfigManifestChecks"/>.
/// </summary>
public sealed class ConfigManifest
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Who may set a setting.</summary>
    public static readonly IReadOnlyList<string> SetByValues = ["platform", "stamp", "product"];

    /// <summary>Every setting of the app.</summary>
    public IReadOnlyList<ConfigSetting> Settings { get; init; } = [];

    /// <summary>Reads a manifest from a JSON file. Comments and trailing commas are allowed.</summary>
    /// <param name="path">The path of the manifest file.</param>
    public static ConfigManifest Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    /// <summary>Reads a manifest from JSON text.</summary>
    /// <param name="json">The manifest as JSON.</param>
    public static ConfigManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<ConfigManifest>(json, JsonOptions)
                ?? throw new ConfigManifestException(["The manifest is empty."]);
        }
        catch (JsonException ex)
        {
            throw new ConfigManifestException([$"The manifest is not valid: {ex.Message}"]);
        }
    }

    /// <summary>
    /// Renders the settings as a Markdown table, in the order of the manifest, with the lines separated by <c>\n</c>.
    /// Columns: key, variable, type, default, set by, environments, description. A secret shows as "(secret)" after
    /// its type; a required setting always shows "required" in place of a default. A "-" means none; an empty default shows as <c>""</c>.
    /// </summary>
    public string ToMarkdownTable()
    {
        var table = new StringBuilder();
        table.Append("| Key | Variable | Type | Default | Set by | Environments | Description |\n");
        table.Append("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var s in Settings)
        {
            var type = s.Secret ? $"{s.Type} (secret)" : s.Type;
            var value = "-";
            if (s.Default is not null)
            {
                value = s.Default.Length == 0 ? "`\"\"`" : Code(s.Default);
            }

            if (s.Required)
            {
                value = "required";
            }

            var variable = string.IsNullOrWhiteSpace(s.Env) ? "-" : Code(s.Env);
            var environments = s.Environments.Count == 0 ? "-" : Cell(string.Join(", ", s.Environments));
            var description = string.IsNullOrWhiteSpace(s.Description) ? "-" : Cell(s.Description);
            table.Append("\n| ").Append(string.Join(" | ", Code(s.Key), variable, Cell(type), value, string.IsNullOrWhiteSpace(s.SetBy) ? "-" : Cell(s.SetBy), environments, description)).Append(" |");
        }

        return table.ToString();
    }

    private static string Cell(string text)
        => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();

    // A code span; a backtick inside makes it a double-backtick span.
    private static string Code(string text)
    {
        var cell = Cell(text);
        if (cell.Length == 0)
        {
            return "-";
        }

        return cell.Contains('`', StringComparison.Ordinal) ? $"`` {cell} ``" : $"`{cell}`";
    }

    /// <summary>
    /// Checks the manifest on its own: a key once, a known <c>setBy</c>, at least one environment, no default
    /// for a required or secret setting. Returns one line per problem.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var setting in Settings)
        {
            if (string.IsNullOrWhiteSpace(setting.Key))
            {
                problems.Add("A setting has no key.");
                continue;
            }

            if (!seen.Add(setting.Key))
            {
                problems.Add($"{setting.Key}: listed more than once.");
            }

            if (!SetByValues.Contains(setting.SetBy, StringComparer.Ordinal))
            {
                problems.Add($"{setting.Key}: setBy must be one of {string.Join(", ", SetByValues)}, not \"{setting.SetBy}\".");
            }

            if (setting.Environments.Count == 0)
            {
                problems.Add($"{setting.Key}: environments is empty.");
            }

            if (string.IsNullOrWhiteSpace(setting.Type))
            {
                problems.Add($"{setting.Key}: type is missing.");
            }

            if (setting.Required && setting.Default is not null)
            {
                problems.Add($"{setting.Key}: a required setting has no default; remove the default or make it optional.");
            }

            if (setting.Secret && setting.Default is not null)
            {
                problems.Add($"{setting.Key}: a secret never has a default.");
            }
        }

        return problems;
    }
}

/// <summary>One setting of an app (see <see cref="ConfigManifest"/>).</summary>
public sealed class ConfigSetting
{
    /// <summary>The configuration key, sections separated by a colon, for example <c>JwtOptions:SigningKey</c>.</summary>
    public string Key { get; init; } = "";

    /// <summary>The platform environment variable that sets it, when it has one (for example <c>DATABASE_URL</c>).</summary>
    public string? Env { get; init; }

    /// <summary>The type as written in the docs: <c>string</c>, <c>int</c>, <c>bool</c>, <c>url</c>, <c>string[]</c>...</summary>
    public string Type { get; init; } = "";

    /// <summary>The default, as the text of the value (a JSON string, number or boolean). <c>null</c> when there is none.</summary>
    [JsonConverter(typeof(ScalarTextConverter))]
    public string? Default { get; init; }

    /// <summary>True when the app does not start without a value (no default).</summary>
    public bool Required { get; init; }

    /// <summary>True for a key, password, connection string or client secret.</summary>
    public bool Secret { get; init; }

    /// <summary>Who sets the value: <c>platform</c>, <c>stamp</c> or <c>product</c>.</summary>
    public string SetBy { get; init; } = "";

    /// <summary>The environments that set it, for example <c>local</c>, <c>sandbox</c>, <c>production</c>.</summary>
    public IReadOnlyList<string> Environments { get; init; } = [];

    /// <summary>True when the setting is read outside an options class (a logging level, a host setting), so it has no property to match.</summary>
    public bool External { get; init; }

    /// <summary>One line for the generated docs.</summary>
    public string? Description { get; init; }
}

/// <summary>Reads a JSON string, number or boolean as its text.</summary>
#pragma warning disable CA1812 // Created by System.Text.Json, through the attribute on ConfigSetting.Default.
internal sealed class ScalarTextConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            _ => throw new JsonException("A default must be a string, a number or a boolean."),
        };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        => writer.WriteStringValue(value);
}
#pragma warning restore CA1812

/// <summary>Raised by the manifest checks. The message lists every problem, one per line.</summary>
#pragma warning disable CA1032 // Only the list of problems is meaningful.
public sealed class ConfigManifestException : Exception
#pragma warning restore CA1032
{
    /// <summary>Creates the exception from the problems found.</summary>
    /// <param name="problems">One line per problem.</param>
    public ConfigManifestException(IReadOnlyList<string> problems)
        : base(string.Join(Environment.NewLine, problems ?? []))
    {
        Problems = problems ?? [];
    }

    /// <summary>Every problem found.</summary>
    public IReadOnlyList<string> Problems { get; }
}
