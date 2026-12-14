using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SewingCAD.Mcp;

/// <summary>Runs SewingCAD as an MCP server over stdio (<c>SewingCAD.exe --mcp</c>).</summary>
public static class McpHost
{
    public static async Task<int> RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], DisableDefaults = true });
        // stdout is the protocol channel: logs must go to stderr only
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddSingleton<McpSession>();
        builder.Services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = "sewingcad", Version = typeof(McpHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0" };
                o.ServerInstructions = Guide.Short;
            })
            .WithStdioServerTransport()
            .WithTools<SewingTools>();
        var path = args.SkipWhile(a => a != "--mcp").Skip(1).FirstOrDefault(a => !a.StartsWith('-'));
        var host = builder.Build();
        if (path != null && File.Exists(path))
        {
            var session = host.Services.GetRequiredService<McpSession>();
            session.Project = Core.IO.ProjectSerializer.Load(path);
            session.Path = path;
        }
        await host.RunAsync();
        return 0;
    }
}
