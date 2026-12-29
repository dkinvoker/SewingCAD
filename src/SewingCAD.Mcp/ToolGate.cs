using System.Text.Json;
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
            var language = CoreText.Language;
            string? note = null;
            CallToolResult result;
            try
            {
                note = session.Refresh();
                CoreText.Language = session.Language;
                if (context.MatchedPrimitive is McpServerTool tool) CheckArguments(tool.ProtocolTool.InputSchema, context.Params?.Arguments?.Keys ?? []);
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
                CoreText.Language = language;
                Lock.Release();
            }
            if (note != null) result.Content = [.. result.Content, new TextContentBlock { Text = note }];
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

    /// <summary>A misspelt optional argument would otherwise be ignored in silence.</summary>
    private static void CheckArguments(JsonElement schema, IEnumerable<string> given)
    {
        var known = schema.TryGetProperty("properties", out var p) ? p.EnumerateObject().Select(x => x.Name).ToList() : [];
        foreach (var name in given) SewingTools.RequireArgument(name, known);
    }
}
