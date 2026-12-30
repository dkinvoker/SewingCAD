using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;

namespace SewingCAD.Mcp;

public sealed partial class SewingTools
{
    /// <summary>Not null while a batch runs: edits are applied without saving, their results are collected here.</summary>
    private List<object?>? _batch;

    /// <summary>Editing tools by name: everything that changes the project through <see cref="Mutate"/>.</summary>
    private static readonly Dictionary<string, MethodInfo> Editing = typeof(SewingTools).GetMethods()
        .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>()))
        .Where(x => x.Tool is { ReadOnly: false, Name: { } name } && !name.StartsWith("export_") && !name.StartsWith("open_")
                    && name is not ("new_project" or "save_project" or "set_autosave" or "replace_project_json" or "restore_version" or "render_preview" or "undo" or "batch"))
        .ToDictionary(x => x.Tool!.Name!, x => x.Method);

    [McpServerTool(Name = "batch")]
    [Description("Runs several editing tools in order, all or nothing (one undo step, one save). Cheaper than separate calls. Seams can be referred to by name.")]
    public string Batch([Description("[{\"tool\":\"set_variable\",\"args\":{\"name\":\"ease\",\"formula\":\"3\"}}, …]")] List<BatchCall> calls)
    {
        if (calls.Count == 0) throw new EditException("calls is empty");
        return Mutate(_ =>
        {
            var results = _batch = [];
            try
            {
                for (var i = 0; i < calls.Count; i++)
                {
                    try
                    {
                        Run(calls[i]);
                    }
                    catch (Exception ex)
                    {
                        throw new EditException($"Call {i} ({calls[i].Tool}) failed, nothing was changed: {ex.Message}");
                    }
                }
            }
            finally
            {
                _batch = null;
            }
            _lastBatch = results;
        }, _ => _lastBatch!.Any(r => r != null) ? _lastBatch : null);
    }

    private List<object?>? _lastBatch;

    private void Run(BatchCall call)
    {
        if (!Editing.TryGetValue(call.Tool, out var method)) throw new EditException("not an editing tool" + Hint(call.Tool, Editing.Keys));
        var args = call.Args ?? [];
        var parameters = method.GetParameters();
        foreach (var name in args.Keys) RequireArgument(name, parameters.Select(p => p.Name!).ToList());
        var values = parameters.Select(p =>
        {
            if (!args.TryGetValue(p.Name!, out var value) || value.ValueKind == JsonValueKind.Null && p.HasDefaultValue)
                return p.HasDefaultValue ? p.DefaultValue : throw new EditException($"argument '{p.Name}' is missing");
            ToolGate.RefuseNullItems(p.Name!, value);
            try
            {
                return value.Deserialize(p.ParameterType, TextOrNumber.Options);
            }
            catch (JsonException)
            {
                throw new EditException($"argument '{p.Name}' has the wrong type");
            }
        }).ToArray();
        method.Invoke(this, BindingFlags.DoNotWrapExceptions, null, values, null);
    }

    [McpServerTool(Name = "undo")]
    [Description("Takes back your last edits (a batch counts as one).")]
    public string Undo(int steps = 1)
    {
        var left = session.Undo(steps);
        return Ok(new { ok = true, stepsLeft = left, notSaved = session.NotSaved });
    }
}

public sealed class BatchCall
{
    public string Tool { get; set; } = "";
    public Dictionary<string, JsonElement>? Args { get; set; }
}
