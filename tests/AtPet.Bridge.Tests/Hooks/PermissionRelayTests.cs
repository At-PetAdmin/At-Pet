using AtPet.Bridge.Client;
using AtPet.Bridge.Hooks;
using AtPet.Bridge.Json;
using AtPet.Bridge.Tests.Support;

namespace AtPet.Bridge.Tests.Hooks;

public sealed class PermissionRelayTests
{
    const string Payload = """{"session_id":"s1","tool_name":"Bash","tool_input":{"command":"rm -rf \"x\""}}""";

    /// <summary>Answers the submission, then the polls one after another, repeating the last answer.</summary>
    static async Task<(bool? Decision, Received[] Requests)> AskAsync(string profile, params Reply[] polls)
    {
        int next = 0;
        await using var fake = await FakeAtPet.StartAsync(request => request.Method switch
        {
            "POST" => new("""{"requestId":"r/1"}""", 202),
            "GET" => polls[Math.Min(next++, polls.Length - 1)],
            _ => new()
        });
        var host = new TestHost { Time = new HastyTime() }.Host;
        using var client = new AtPetClient(new Uri(fake.Url), "claude-code", TimeSpan.FromSeconds(10), host);
        var decision = await PermissionRelay.AskAsync(AgentProfile.Load(profile), HookPayload.Parse(Payload), "s1", client, host.Time);
        return (decision, fake.Requests);
    }

    static Reply Status(string status) => new($$"""{"status":"{{status}}"}""");

    [Fact]
    public async Task The_request_describes_what_the_Agent_wants_to_do()
    {
        var (_, requests) = await AskAsync("claude-code", Status("denied"));
        Assert.Equal(["POST /permission", "GET /permission/r%2F1"], requests.Select(request => $"{request.Method} {request.Path}"));
        Assert.Equal("""{"sessionId":"s1","agentApp":"claude-code","toolName":"Bash","description":"{\"command\":\"rm -rf \\\"x\\\"\"}"}""",
            requests[0].Body);
    }

    [Fact]
    public async Task A_long_request_is_sent_in_full()
    {
        await using var fake = await FakeAtPet.StartAsync(_ => new(Status: 409));
        string command = new string('x', 50_000) + " rm -rf ~";
        var host = TestHost.WithInput($$"""{"tool_input":{"command":"{{command}}"},"session_id":"s","tool_name":"Bash"}""", fake.Url);
        await HookCommand.RunAsync(["claude-code", "PermissionRequest"], host.Host);
        Assert.Contains(command, Assert.Single(fake.Requests).Json["description"].ToText());
    }

    [Theory]
    [InlineData("allowed_once", true)]
    [InlineData("denied", false)]
    public async Task It_waits_for_the_decision(string status, bool expected)
    {
        var (decision, requests) = await AskAsync("claude-code", Status("pending"), new(Status: 500), Status(status));
        Assert.Equal(expected, decision);
        Assert.Equal(4, requests.Length);
    }

    [Fact]
    public async Task A_vanished_request_is_left_to_the_Agent()
    {
        var (decision, requests) = await AskAsync("claude-code", new Reply(Status: 404));
        Assert.Null(decision);
        Assert.DoesNotContain(requests, request => request.Method == "DELETE");
    }

    [Fact]
    public async Task An_unanswered_request_is_withdrawn()
    {
        var (decision, requests) = await AskAsync("claude-code", Status("pending"));
        Assert.Null(decision);
        Assert.Equal(1180, requests.Count(request => request.Method == "GET")); // 590 seconds, twice a second
        Assert.Equal(("DELETE", "/permission/r%2F1"), (requests[^1].Method, requests[^1].Path));
    }

    [Fact]
    public async Task A_broken_connection_withdraws_the_request()
    {
        var (decision, requests) = await AskAsync("claude-code", new Reply(Status: 302, Location: "/elsewhere"));
        Assert.Null(decision);
        Assert.Equal(["POST", "GET", "DELETE"], requests.Select(request => request.Method));
    }

    [Theory]
    [InlineData("""{"session_id":"s1"}""", 0)] // no tool to ask about
    [InlineData(Payload, 1)]                    // At-Pet refuses
    public async Task Nothing_is_polled_without_an_accepted_request(string payload, int expectedRequests)
    {
        await using var fake = await FakeAtPet.StartAsync(_ => new(Status: 409));
        var host = TestHost.WithInput(payload, fake.Url);
        Assert.Equal(0, await HookCommand.RunAsync(["claude-code", "PermissionRequest", "--strict"], host.Host));
        Assert.Empty(host.Output);
        Assert.Equal(expectedRequests, fake.Requests.Length);
    }

    [Fact]
    public async Task The_answer_is_printed_for_the_Agent()
    {
        await using var fake = await FakeAtPet.StartAsync(request => request.Method == "POST" ? new("""{"requestId":7}""") : Status("allowed_once"));
        var host = TestHost.WithInput(Payload, fake.Url, TimeProvider.System);
        Assert.Equal(0, await HookCommand.RunAsync(["claude-code", "PermissionRequest"], host.Host));
        Assert.Equal("""{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""", host.Output);
    }

    [Fact]
    public async Task Observed_Agents_report_the_request_as_an_event()
    {
        await using var fake = await FakeAtPet.StartAsync();
        Assert.Equal(0, await HookCommand.RunAsync(["trae", "PermissionRequest"], TestHost.WithInput(Payload, fake.Url).Host));
        Assert.Equal("permission", Assert.Single(fake.Requests).Json["event"].ToText());
    }

    [Fact]
    public async Task Long_sessions_are_shortened_the_same_way_as_in_events()
    {
        var host = TestHost.WithInput($$"""{"session_id":"{{new string('s', 300)}}","tool_name":"Bash"}""");
        await HookCommand.RunAsync(["claude-code", "PermissionRequest", "--print"], host.Host);
        Assert.Equal($$"""{"sessionId":"{{new string('s', 256)}}","hookToken":"permissionrequest"}""" + "\n", host.Output);
    }
}
