using System.Net;
using System.Text.Json;

namespace AtPet.Gateway.Tests.Http;

public sealed class EventTests : IAsyncLifetime
{
    TestGateway test = null!;

    public async ValueTask InitializeAsync() => test = await TestGateway.StartAsync();
    public ValueTask DisposeAsync() => test.DisposeAsync();

    AgentSession Session(string id) => test.Gateway.Read().Sessions.Single(session => session.SessionId == id);

    [Theory]
    [InlineData("event")]
    [InlineData("agent/event")]
    public async Task An_event_becomes_a_session(string path)
    {
        var (status, body) = await test.PostAsync("openaicodex", path, new
        {
            agentApp = "codex", sessionId = " s ", @event = "tool_start", tool_name = "Read", model = "m", source = "openai-codex",
            clientId = "forged", toolCallId = "1"
        });
        Assert.Equal((HttpStatusCode.Accepted, """{"accepted":true}"""), (status, body.GetRawText()));
        var session = Session("s");
        Assert.Equal(("openaicodex", "OpenAI Codex", "tool", "Read", 1, "m", "openai-codex", "openaicodex"),
            (session.ClientId, session.AgentApp, session.Animation, session.Message, session.ActiveToolCount, session.Model, session.Source, session.AgentKey));
    }

    [Fact]
    public async Task An_agent_reports_only_for_itself()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await test.PostAsync("openaicodex", "event", new { agentApp = "claude", sessionId = "s", @event = "work" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await test.PostAsync("openaicodex", "agent/native/claude-code", new { })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("openaicodex", "event", new { sessionId = "own", @event = "work" })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "event", new { agentApp = "My Agent", sessionId = "any", @event = "work" })).Status);
        Assert.Equal("OpenAI Codex", Session("own").AgentApp);
        Assert.Equal("My Agent", Session("any").AgentApp);
    }

    [Fact]
    public async Task Incomplete_or_oversized_events_are_errors()
    {
        async Task<HttpStatusCode> Send(object body) => (await test.PostAsync("admin", "event", body)).Status;
        string tooLong = new('x', 257);
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = "a", @event = "work" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = "a", sessionId = "s" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = "a", sessionId = 1, @event = "work" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = "a", sessionId = tooLong, @event = "work" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = "a", sessionId = "s", @event = tooLong }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { agentApp = tooLong, sessionId = "s", @event = "work" }));
    }

    public static TheoryData<string> MalformedOrdering => new(
        """{"runId":1}""", """{"runId":null}""", """{"eventId":true}""", $$"""{"toolCallId":"{{new string('x', 257)}}"}""",
        """{"sequence":1}""", """{"runId":"r","sequence":-1}""", """{"runId":"r","sequence":"1"}""", """{"runId":"r","sequence":1.5}""",
        """{"runId":"r","sequence":9007199254740992}""", """{"occurredAt":"yesterday"}""", """{"occurredAt":1}""",
        """{"occurredAt":"2999-01-01T00:00:00Z"}""");

    [Theory]
    [MemberData(nameof(MalformedOrdering))]
    public async Task Events_with_malformed_ordering_are_acknowledged_but_ignored(string ordering)
    {
        var body = JsonSerializer.Deserialize<Dictionary<string, object>>(ordering)!;
        (body["sessionId"], body["event"]) = ("s", "work");
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("openaicodex", "event", body)).Status);
        Assert.Empty(test.Gateway.Read().Sessions);
    }

    [Fact]
    public async Task Late_and_repeated_events_do_not_disturb_the_run()
    {
        Task Send(string name, int sequence, string tool = "", string run = "r") => test.PostAsync("openaicodex", "event",
            new { @event = name, sessionId = "s", runId = run, sequence, toolCallId = tool, eventId = $"{run}-{sequence}" });
        await Send("started", 1);
        await Send("tool_start", 3, "b");
        await Send("tool_start", 2, "a");
        Assert.Equal(2, Session("s").ActiveToolCount);
        await Send("tool_end", 4, "a");
        await Send("tool_start", 5, "a");
        await Send("done", 3);
        Assert.Equal(("tool", 1), (Session("s").Animation, Session("s").ActiveToolCount));
        await Send("completed", 6);
        test.Time.Advance(TimeSpan.FromSeconds(6));
        await Send("work", 7);
        Assert.Empty(test.Gateway.Read().Sessions);
        await Send("started", 1, run: "next");
        await Send("started", 8);
        await Send("review", 2, run: "next");
        Assert.Equal("review", Session("s").Animation);
        Assert.Equal("done", Assert.Single(test.Gateway.Read().Results).Animation);
    }

    [Fact]
    public async Task Commands_reach_the_client_once()
    {
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "animation", new { name = "sleep" })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "say", new { text = " hi " })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "summon", new { petId = "claude" })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "summon", new { })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "summon", new { all = true })).Status);
        Assert.Equal([new AnimateCommand("sleep"), new SayCommand("hi"), new SummonCommand("claude"), new SummonCommand("builtin-clawd"), new SummonAllCommand()],
            test.Gateway.TakeCommands());
        Assert.Empty(test.Gateway.TakeCommands());
    }

    [Theory]
    [InlineData("animation", "{}")]
    [InlineData("say", """{"text":"  "}""")]
    [InlineData("summon", """{"petId":"../escape"}""")]
    [InlineData("summon", """{"petId":"a:b"}""")]
    [InlineData("summon", """{"petId":"a."}""")]
    public async Task Invalid_commands_are_errors(string path, string body)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("admin", path, JsonSerializer.Deserialize<JsonElement>(body))).Status);
        Assert.Empty(test.Gateway.TakeCommands());
    }

    [Fact]
    public async Task Commands_do_not_pile_up_without_a_client()
    {
        for (int i = 0; i < 128; i++) await test.PostAsync("admin", "say", new { text = "a" });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await test.PostAsync("admin", "say", new { text = "a" })).Status);
        Assert.Equal(128, test.Gateway.TakeCommands().Length);
    }

    [Fact]
    public async Task The_state_has_the_shape_dashboards_expect()
    {
        test.Gateway.ReportPets([new("default", "Pet", "idle", "")]);
        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "done", message = "ok" });
        await test.PostAsync("openaicodex", "question", new { agentApp = "codex", question = "Pick", choices = new object[] { " a ", "", 1, "b" } });
        var state = (await test.GetAsync("admin", "state")).Body;
        Assert.Equal(["pets", "agentGatewayEnabled", "permissionForwardingEnabled", "sessions", "recentResults", "pendingRequests",
            "agentSources", "app", "version", "supportedAgentApps"], Names(state));
        Assert.Equal("""{"id":"default","name":"Pet","animation":"idle","speech":""}""", state.GetProperty("pets")[0].GetRawText());
        Assert.Equal(["clientId", "agentApp", "sessionId", "animation", "message", "activeToolCount", "updatedAt", "model", "source",
            "isSubagent", "parentSessionId"], Names(state.GetProperty("sessions")[0]));
        Assert.Equal(["sessionId", "agentApp", "animation", "message", "updatedAt"], Names(state.GetProperty("recentResults")[0]));
        var prompt = state.GetProperty("pendingRequests")[0];
        Assert.Equal(["requestId", "clientId", "agentApp", "sessionId", "animation", "toolName", "title", "description", "header", "question",
            "choices", "updatedAt", "message"], Names(prompt));
        Assert.Equal(("question", "Pick", """["a","b"]"""),
            (prompt.GetProperty("animation").GetString(), prompt.GetProperty("message").GetString(), prompt.GetProperty("choices").GetRawText()));
        var sources = state.GetProperty("agentSources").EnumerateArray().ToDictionary(source => source.GetProperty("key").GetString()!);
        Assert.Equal(20, sources.Count);
        Assert.Equal("""{"key":"claudecode","displayName":"Claude Code","monitorType":"claude_code_http_hooks","integration":"built_in_adapter","nativeEndpoint":"/agent-event/claudecode","connection":{"status":"not_connected","connected":false,"sessionCount":0,"lastSeen":null}}""",
            sources["claudecode"].GetRawText());
        Assert.Equal(("connected", 2), (sources["openaicodex"].GetProperty("connection").GetProperty("status").GetString(),
            sources["openaicodex"].GetProperty("connection").GetProperty("sessionCount").GetInt32()));
        Assert.Equal("external_required", sources["windsurf"].GetProperty("integration").GetString());

        static IEnumerable<string> Names(JsonElement json) => json.EnumerateObject().Select(property => property.Name);
    }
}
