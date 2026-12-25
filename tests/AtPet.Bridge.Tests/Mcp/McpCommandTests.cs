using System.IO.Pipelines;
using System.Text.Json;
using AtPet.Bridge.Mcp;
using AtPet.Bridge.Tests.Support;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AtPet.Bridge.Tests.Mcp;

public sealed class McpCommandTests
{
    /// <summary>Connects the SDK's own client to the command through a pair of pipes.</summary>
    sealed class Session : IAsyncDisposable
    {
        readonly Pipe input = new(), output = new();
        readonly Task<int> server;
        McpClient? client;

        Session(string url)
        {
            var host = new TestHost();
            host.Variables["AT_PET_URL"] = url;
            host.Variables["AT_PET_AGENT_APP"] = " opencode ";
            server = McpCommand.RunAsync(host.Host with { Input = input.Reader.AsStream(), Output = output.Writer.AsStream() });
        }

        public McpClient Client => client!;

        public static async Task<Session> StartAsync(string url)
        {
            var session = new Session(url);
            session.client = await McpClient.CreateAsync(new StreamClientTransport(session.input.Writer.AsStream(), session.output.Reader.AsStream()),
                cancellationToken: TestContext.Current.CancellationToken);
            return session;
        }

        public async Task<(string Text, bool IsError)> CallAsync(string tool, string arguments = "{}")
        {
            var result = await Client.CallToolAsync(new CallToolRequestParams
            {
                Name = tool,
                Arguments = JsonDocument.Parse(arguments).RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value)
            }, TestContext.Current.CancellationToken);
            return (Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text, result.IsError ?? false);
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await input.Writer.CompleteAsync();
            Assert.Equal(0, await server);
        }
    }

    [Fact]
    public async Task The_tools_describe_themselves()
    {
        await using var session = await Session.StartAsync("http://127.0.0.1:1");
        Assert.Equal("at-pet-mcp", session.Client.ServerInfo?.Name);
        var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([("check_at_pet_connection", "Check At-Pet connection"), ("report_agent_event", "Report an Agent event to At-Pet")],
            tools.Select(tool => (tool.Name, tool.Title)));

        var schema = tools[1].ProtocolTool.InputSchema;
        Assert.Equal(["event", "sessionId"], schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()));
        var properties = schema.GetProperty("properties");
        Assert.Equal(["event", "sessionId", "agentApp", "toolName", "runId", "sequence", "eventId", "toolCallId"],
            properties.EnumerateObject().Select(property => property.Name));
        Assert.Equal(EventReport.Events, properties.GetProperty("event").GetProperty("enum").EnumerateArray().Select(item => item.GetString()!));
        Assert.Equal(64, properties.GetProperty("agentApp").GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public async Task An_event_is_forwarded_with_only_the_fields_it_needs()
    {
        await using var fake = await FakeAtPet.StartAsync();
        await using var session = await Session.StartAsync(fake.Url);
        Assert.Equal(("At-Pet accepted tool_start for opencode (session test-session).", false),
            await session.CallAsync("report_agent_event", """{"event":"tool_start","sessionId":" test-session ","toolName":"Read","prompt":"private"}"""));
        Assert.Equal(("At-Pet accepted tool_failed for zcode (session s).", false),
            await session.CallAsync("report_agent_event", """{"event":"tool_failed","sessionId":"s","agentApp":"zcode","toolName":"Read","runId":"r","sequence":2.0,"eventId":"e","toolCallId":"c"}"""));

        var (first, second) = (fake.Requests[0], fake.Requests[1]);
        Assert.Equal(("POST", "/event", "Bearer fixture-token"), (first.Method, first.Path, first.Authorization));
        var body = first.Json;
        Assert.True(Guid.TryParse(body["eventId"].ToText(), out _));
        Assert.Equal($$"""{"sessionId":"test-session","agentApp":"opencode","event":"tool_start","eventId":{{body["eventId"]}},"occurredAt":{{body["occurredAt"]}},"toolName":"Read","message":"Read"}""", first.Body);
        Assert.Equal($$"""{"sessionId":"s","agentApp":"zcode","event":"tool_failed","eventId":"e","occurredAt":{{second.Json["occurredAt"]}},"runId":"r","sequence":2,"toolCallId":"c","toolName":"Read"}""", second.Body);
    }

    [Theory]
    [InlineData("""{}""", "event must be one of")]
    [InlineData("""{"event":"dance","sessionId":"s"}""", "event must be one of")]
    [InlineData("""{"event":"work"}""", "sessionId is required")]
    [InlineData("""{"event":"work","sessionId":"  "}""", "sessionId must have 1 to 256 characters")]
    [InlineData("""{"event":"work","sessionId":7}""", "sessionId must be a string")]
    [InlineData("""{"event":"work","sessionId":"s","agentApp":null}""", "agentApp must be a string")]
    [InlineData("""{"event":"work","sessionId":"s","runId":"r","sequence":1.5}""", "sequence must be an integer")]
    [InlineData("""{"event":"work","sessionId":"s","runId":"r","sequence":-1}""", "sequence must be an integer")]
    [InlineData("""{"event":"work","sessionId":"s","sequence":1}""", "sequence requires a stable runId.")]
    public async Task Bad_arguments_are_explained_and_not_sent(string arguments, string expected)
    {
        await using var fake = await FakeAtPet.StartAsync();
        await using var session = await Session.StartAsync(fake.Url);
        var (text, isError) = await session.CallAsync("report_agent_event", arguments);
        Assert.Contains(expected, text);
        Assert.True(isError);
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData("""{"ok":true}""", 200, "At-Pet is available.", false)]
    [InlineData("""{"ok":false}""", 200, "At-Pet returned an unexpected health response.", true)]
    [InlineData("""{"ok":true}""", 503, "At-Pet health check returned HTTP 503.", true)]
    public async Task The_connection_check_reports_the_health(string body, int status, string expected, bool isError)
    {
        await using var fake = await FakeAtPet.StartAsync(_ => new(body, status));
        await using var session = await Session.StartAsync(fake.Url);
        Assert.Equal((expected, isError), await session.CallAsync("check_at_pet_connection"));
        Assert.Null(Assert.Single(fake.Requests).Authorization);
    }

    [Fact]
    public async Task Failures_are_told_to_the_model()
    {
        string url = await FakeAtPet.UnusedUrlAsync();
        await using (var session = await Session.StartAsync(url))
        {
            const string Event = """{"event":"work","sessionId":"s"}""";
            Assert.Equal(($"Cannot reach At-Pet at {url}: fetch failed", true), await session.CallAsync("check_at_pet_connection"));
            Assert.Equal(($"Cannot send the event to At-Pet at {url}: fetch failed", true), await session.CallAsync("report_agent_event", Event));
            Assert.Equal(("MCP error -32602: Tool dance not found", true), await session.CallAsync("dance"));
        }
        await using var fake = await FakeAtPet.StartAsync(_ => new(Status: 403));
        await using var refused = await Session.StartAsync(fake.Url);
        Assert.Equal(("At-Pet event endpoint returned HTTP 403.", true), await refused.CallAsync("report_agent_event", """{"event":"work","sessionId":"s"}"""));
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("http://127.0.0.1:8765/api")]
    public async Task Only_loopback_addresses_are_accepted(string url)
    {
        var host = new TestHost();
        host.Variables["AT_PET_URL"] = url;
        Assert.Equal(1, await McpCommand.RunAsync(host.Host, TestContext.Current.CancellationToken));
        Assert.Contains("must be an HTTP URL on loopback", host.Error);
        Assert.Empty(host.Output);
    }
}
