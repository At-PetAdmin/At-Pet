using System.Text.Json;
using AtPet.Bridge.Client;
using AtPet.Bridge.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AtPet.Bridge.Mcp;

/// <summary>A stdio MCP server for Agents without hooks. The model reports its own progress.</summary>
internal static class McpCommand
{
    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    public static async Task<int> RunAsync(CommandHost host, CancellationToken cancel = default)
    {
        Uri origin;
        try
        {
            origin = AtPetClient.ParseOrigin(host.Setting("AT_PET_URL") ?? AtPetClient.DefaultOrigin);
        }
        catch (AtPetException)
        {
            host.WriteError("[at-pet-mcp] AT_PET_URL must be an HTTP URL on loopback (127.0.0.1, localhost, or ::1), without a path.");
            return 1;
        }

        var options = new McpServerOptions
        {
            ServerInfo = new() { Name = "at-pet-mcp", Version = typeof(McpCommand).Assembly.GetName().Version!.ToString(3) },
            Handlers = new()
            {
                ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [ToolCatalog.CheckConnection, ToolCatalog.ReportEvent] }),
                CallToolHandler = async (request, _) => request.Params.Name switch
                {
                    ToolCatalog.CheckConnectionName => await CheckConnectionAsync(origin, host),
                    ToolCatalog.ReportEventName => await ReportEventAsync(origin, host, request.Params.Arguments),
                    var unknown => Error($"MCP error -32602: Tool {unknown} not found")
                }
            }
        };
        await using var server = McpServer.Create(new StreamServerTransport(host.Input, host.Output, options.ServerInfo.Name), options);
        await server.RunAsync(cancel);
        return 0;
    }

    static async Task<CallToolResult> CheckConnectionAsync(Uri origin, CommandHost host)
    {
        using var client = new AtPetClient(origin, "", RequestTimeout, host);
        try
        {
            var health = await client.GetHealthAsync();
            return !health.IsSuccess ? Error($"At-Pet health check returned HTTP {(int)health.Status}.")
                : health.Body["ok"] is not true ? Error("At-Pet returned an unexpected health response.")
                : Success("At-Pet is available.");
        }
        catch (AtPetException problem)
        {
            return Error($"Cannot reach At-Pet at {Display(origin)}: {problem.Message}");
        }
    }

    static async Task<CallToolResult> ReportEventAsync(Uri origin, CommandHost host, IDictionary<string, JsonElement>? arguments)
    {
        EventReport report;
        try
        {
            report = EventReport.Parse(arguments ?? new Dictionary<string, JsonElement>());
        }
        catch (FormatException problem)
        {
            return Error($"MCP error -32602: Input validation error: Invalid arguments for tool {ToolCatalog.ReportEventName}: {problem.Message}");
        }
        if (report is { Sequence: not null, RunId: null }) return Error("sequence requires a stable runId.");

        string agentApp = report.AgentApp ?? (JsText.Trim(host.Setting("AT_PET_AGENT_APP") ?? "") is { Length: > 0 } configured ? configured : "external");
        using var client = new AtPetClient(origin, agentApp, RequestTimeout, host);
        try
        {
            var reply = await client.SendAsync(HttpMethod.Post, "/event", report.ToBody(agentApp, host.Time.GetUtcNow()));
            return reply.IsSuccess ? Success($"At-Pet accepted {report.Event} for {agentApp} (session {report.SessionId}).")
                : Error($"At-Pet event endpoint returned HTTP {(int)reply.Status}.");
        }
        catch (AtPetException problem)
        {
            return Error($"Cannot send the event to At-Pet at {Display(origin)}: {problem.Message}");
        }
    }

    static string Display(Uri origin) => origin.GetLeftPart(UriPartial.Authority);
    static CallToolResult Success(string text) => new() { Content = [new TextContentBlock { Text = text }] };
    static CallToolResult Error(string text) => new() { Content = [new TextContentBlock { Text = text }], IsError = true };
}
