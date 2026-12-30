using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Localization;

namespace SewingCAD.Mcp;

/// <summary>
/// Runs around every tool call: one call at a time, the file re-read when someone else changed it, core messages and default
/// texts in the project's language, and every failure returned as <c>{"ok":false,"error":…}</c> that says what went wrong.
/// </summary>
public static class ToolGate
{
    private static readonly SemaphoreSlim Lock = new(1, 1);

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(McpRequestHandler<CallToolRequestParams, CallToolResult> next, McpSession session) =>
        async (context, ct) =>
        {
            await Lock.WaitAsync(ct);
            string? note = null;
            CallToolResult result;
            try
            {
                note = session.TakeStartNote() ?? session.Refresh();
                using var language = CoreText.Use(session.Language);
                if (context.MatchedPrimitive is McpServerTool tool && context.Params is { } call)
                {
                    CheckArguments(tool.ProtocolTool.InputSchema, call.Arguments?.Keys ?? []);
                    foreach (var (name, value) in call.Arguments?.ToList() ?? [])
                    {
                        RefuseNullItems(name, value);
                        if (tool.ProtocolTool.InputSchema.GetProperty("properties").TryGetProperty(name, out var schema)) call.Arguments![name] = NumbersAsText(value, schema);
                    }
                }
                result = await next(context, ct);
            }
            catch (JsonException) when (WrongType(context) is { } hint)
            {
                result = new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = SewingTools.Error(new EditException(hint), null) }] };
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or ModelContextProtocol.McpException))
            {
                result = new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = SewingTools.Error(ex, session.Project) }] };
            }
            finally
            {
                Lock.Release();
            }
            foreach (var text in new[] { note, session.TakeHistoryNote() })
                if (text != null) result.Content = [.. result.Content, new TextContentBlock { Text = text }];
            return result;
        };

    /// <summary>The deserializer does not say which argument it could not read.</summary>
    private static string? WrongType(RequestContext<CallToolRequestParams> context)
    {
        if (context.MatchedPrimitive is not McpServerTool tool || !tool.ProtocolTool.InputSchema.TryGetProperty("properties", out var schema)) return null;
        foreach (var (name, value) in context.Params?.Arguments ?? new Dictionary<string, JsonElement>())
        {
            if (!schema.TryGetProperty(name, out var p) || !p.TryGetProperty("type", out var type)) continue;
            var allowed = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!];
            var given = value.ValueKind switch
            {
                JsonValueKind.True or JsonValueKind.False => "boolean", JsonValueKind.Number => "number", JsonValueKind.Null => "null",
                JsonValueKind.Array => "array", JsonValueKind.Object => "object", _ => "string",
            };
            if (!allowed.Contains(given) && !(given == "number" && allowed.Contains("integer") && value.TryGetInt32(out _)))
                return $"Argument '{name}' must be of type {string.Join(" or ", allowed.Where(t => t != "null"))}, not {given}";
        }
        return null;
    }

    /// <summary>A null in a list would otherwise fail somewhere inside the tool with a message that names nothing.</summary>
    internal static void RefuseNullItems(string name, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array) return;
        var i = 0;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Null) throw new EditException($"{name}[{i}] is null");
            i++;
        }
    }

    /// <summary>Formulas are texts, but a plain number is what one writes for "5": it is taken as its text.</summary>
    private static JsonElement NumbersAsText(JsonElement value, JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object) return value;
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when schema.TryGetProperty("type", out var type) && Types(type) is var types && types.Contains("string") && !types.Contains("number") && !types.Contains("integer"):
                return JsonSerializer.SerializeToElement(NumberText(value));
            case JsonValueKind.Array when schema.TryGetProperty("items", out var items):
                return JsonSerializer.SerializeToElement(value.EnumerateArray().Select(v => NumbersAsText(v, items)).ToList());
            case JsonValueKind.Object when schema.TryGetProperty("properties", out var properties):
                return JsonSerializer.SerializeToElement(value.EnumerateObject().GroupBy(p => p.Name)
                    .ToDictionary(g => g.Key, g => properties.TryGetProperty(g.Key, out var p) ? NumbersAsText(g.Last().Value, p) : g.Last().Value));
            default:
                return value;
        }
    }

    private static List<string?> Types(JsonElement type) => type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()).ToList() : [type.GetString()];

    /// <summary>The number as a formula can hold it: without an exponent.</summary>
    internal static string NumberText(JsonElement value) => value.GetDouble().ToString("0.###############", CultureInfo.InvariantCulture);

    /// <summary>A misspelt optional argument would otherwise be ignored in silence.</summary>
    private static void CheckArguments(JsonElement schema, IEnumerable<string> given)
    {
        var known = schema.TryGetProperty("properties", out var p) ? p.EnumerateObject().Select(x => x.Name).ToList() : [];
        foreach (var name in given) SewingTools.RequireArgument(name, known);
    }
}

/// <summary>Reads numbers where a text (a formula) is expected, for the calls inside a batch.</summary>
internal sealed class TextOrNumber : JsonConverter<string>
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { Converters = { new TextOrNumber() } };

    public override string? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.Number => ToolGate.NumberText(JsonElement.ParseValue(ref reader)),
            JsonTokenType.String => reader.GetString(),
            _ => throw new JsonException(),
        };

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetString()!;

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WritePropertyName(value);
}
