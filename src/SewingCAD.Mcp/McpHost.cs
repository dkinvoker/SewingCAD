using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SewingCAD.Core.IO;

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
        var session = new McpSession { History = new VersionHistory(VersionHistory.FolderFor(null)) };
        AddServer(builder.Services, session).WithStdioServerTransport();
        var path = args.SkipWhile(a => a != "--mcp").Skip(1).FirstOrDefault(a => !a.StartsWith('-'));
        var host = builder.Build();
        if (path != null) session.OpenAtStart(path);
        await host.RunAsync();
        return 0;
    }

    /// <summary>Registers the server with its tools; the caller adds the transport.</summary>
    public static IMcpServerBuilder AddServer(IServiceCollection services, McpSession session)
    {
        services.AddSingleton(session);
        return services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = "sewingcad", Version = typeof(McpHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0" };
                o.ServerInstructions = Guide.Short;
            })
            .WithTools<SewingTools>()
            .WithRequestFilters(f => f.AddCallToolFilter(next => ToolGate.Wrap(next, session)));
    }
}
