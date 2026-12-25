using AtPet.Bridge.Json;
using AtPet.Bridge.Launch;
using AtPet.Bridge.Tests.Support;

namespace AtPet.Bridge.Tests.Launch;

/// <summary>The command interpreter stands in for MiMoAgent.</summary>
public sealed class MimoAgentCommandTests
{
    static TestHost CreateHost(string url)
    {
        var host = new TestHost();
        host.Variables["AT_PET_URL"] = url;
        host.Variables["PATH"] = "relative;" + Environment.SystemDirectory;
        return host;
    }

    [Theory]
    [InlineData("exit 0", 0, "done")]
    [InlineData("exit 3", 3, "error")]
    public async Task The_run_is_reported_and_its_exit_code_returned(string script, int exitCode, string lastEvent)
    {
        await using var fake = await FakeAtPet.StartAsync();
        Assert.Equal(exitCode, await MimoAgentCommand.RunAsync(["/d", "/c", script], CreateHost(fake.Url).Host, "cmd"));

        Assert.All(fake.Requests, request => Assert.Equal(("POST", "/agent/event"), (request.Method, request.Path)));
        JsObject[] events = [.. fake.Requests.Select(request => request.Json)];
        Assert.Equal([("session_start", "1", "true"), (lastEvent, "2", "false")],
            events.Select(item => (item["event"].ToText(), item["sequence"].ToText(), item["turnStart"].ToText())));
        Assert.All(events, item => Assert.Equal(("xiaomimimoagent", events[0]["sessionId"].ToText(), events[0]["sessionId"].ToText()),
            (item["agentApp"].ToText(), item["sessionId"].ToText(), item["runId"].ToText())));
        Assert.NotEqual(events[0]["eventId"].ToText(), events[1]["eventId"].ToText());
    }

    [Fact]
    public async Task A_url_in_first_place_is_ours_and_the_rest_is_MiMoAgents()
    {
        await using var fake = await FakeAtPet.StartAsync();
        var host = CreateHost(await FakeAtPet.UnusedUrlAsync());
        Assert.Equal(4, await MimoAgentCommand.RunAsync(["--url", fake.Url, "/d", "/c", "exit 4"], host.Host, "cmd"));
        Assert.Equal(["session_start", "error"], fake.Requests.Select(request => request.Json["event"].ToText()));
    }

    [Fact]
    public async Task A_missing_program_is_an_error()
    {
        await using var fake = await FakeAtPet.StartAsync();
        var host = CreateHost(fake.Url);
        Assert.Equal(127, await MimoAgentCommand.RunAsync([], host.Host, "no-such-agent"));
        Assert.StartsWith("Could not run no-such-agent: ", host.Error);
        Assert.Equal("error", fake.Requests[^1].Json["event"].ToText());
    }

    [Fact]
    public async Task MiMoAgent_runs_without_At_Pet() => Assert.Equal(0,
        await MimoAgentCommand.RunAsync(["/d", "/c", "exit 0"], CreateHost(await FakeAtPet.UnusedUrlAsync()).Host, "cmd"));
}
