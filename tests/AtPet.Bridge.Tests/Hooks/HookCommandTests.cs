using AtPet.Bridge.Hooks;
using AtPet.Bridge.Json;
using AtPet.Bridge.Tests.Support;

namespace AtPet.Bridge.Tests.Hooks;

public sealed class HookCommandTests
{
    static async Task<JsObject> PostAsync(string payload, params string[] args)
    {
        await using var fake = await FakeAtPet.StartAsync();
        Assert.Equal(0, await HookCommand.RunAsync([.. args, "--strict"], TestHost.WithInput(payload, fake.Url).Host));
        return Assert.Single(fake.Requests).Json;
    }

    [Fact]
    public async Task An_event_is_posted_with_the_credential_and_ordering_data()
    {
        await using var fake = await FakeAtPet.StartAsync();
        var host = TestHost.WithInput("""
            {"session_id":"s1","hook_event_name":"PreToolUse","tool_name":"shell","model":"gpt-x","tool_use_id":"call-1","run_id":"r1","sequence":3}
            """, fake.Url);
        Assert.Equal(0, await HookCommand.RunAsync(["--profile", "openai-codex"], host.Host));

        var request = Assert.Single(fake.Requests);
        Assert.Equal(("POST", "/event", "Bearer fixture-token", "application/json"),
            (request.Method, request.Path, request.Authorization, request.ContentType));
        var body = request.Json;
        Assert.True(Guid.TryParse(body["eventId"].ToText(), out _));
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z$", body["occurredAt"].ToText());
        (body["eventId"], body["occurredAt"]) = ("id", "now");
        Assert.Equal("""{"sessionId":"s1","agentApp":"openai-codex","event":"tool_start","source":"openai-codex","model":"gpt-x","""
            + """ "toolName":"shell","message":"shell","occurredAt":"now","eventId":"id","toolCallId":"call-1","runId":"r1","sequence":3}""".TrimStart(),
            JsonText.Write(body));
        Assert.Empty(host.Output);
    }

    [Theory] // hashes computed with Node
    [InlineData("""{"session_id":"s","prompt_id":"prömpt 😀 \"q\"\n\u2028"}""", "UserPromptSubmit", "7575f401c2bedea4c95341fed0e147d19c1837f4028aa257239b9149502858ad")]
    [InlineData("""{"session_id":"s:a1","prompt_id":{"b":1.50,"a":[1e21,"\ud83d"],"5":"x"},"tool_use_id":"call/1"}""", "PreToolUse", "166d23b6de5691f664f87d83d46014616a5c729e6fd2db887e7808afee939104")]
    [InlineData("""{"session_id":"s","prompt_id":"p","event_id":"given"}""", "Stop", "given")]
    [InlineData("""{"session_id":"s","eventId":12.50}""", "Stop", "12.5")]
    public async Task Repeated_hooks_have_the_same_event_id(string payload, string hook, string expected) =>
        Assert.Equal(expected, (await PostAsync(payload, "claude-code", hook))["eventId"].ToText());

    [Fact]
    public async Task Codex_reports_one_outcome_per_turn_even_when_the_other_hook_arrives_late()
    {
        static async Task<string> EventId(string turn, string hook) =>
            (await PostAsync($$"""{"session_id":"chat","turn_id":"{{turn}}"}""", "openai-codex", hook))["eventId"].ToText();

        string start = await EventId("one", "UserPromptSubmit");
        string end = await EventId("one", "Stop");
        // Keep the same ids when a Node plugin and the installed bridge both report the turn.
        Assert.Equal("b58f8097f13cc0d42ecb1611f010e22fe29f4e0db99663c8f9c52715e5cf3255", start);
        Assert.Equal("eff4b565e8a5b858c59b97460122a8e85603ba7b55b32a4471af0db3c7e2beb3", end);
        Assert.Equal(start, await EventId("one", "UserPromptSubmit"));
        Assert.Equal(end, await EventId("one", "Interrupt"));
        Assert.NotEqual(end, await EventId("two", "Interrupt"));
    }

    [Fact]
    public async Task Structured_values_are_not_mistaken_for_ids()
    {
        var body = await PostAsync("""{"session_id":"s","event_id":{"a":1},"tool_use_id":[1],"sequence":1}""", "claude-code", "Stop");
        Assert.True(Guid.TryParse(body["eventId"].ToText(), out _));
        Assert.Equal(["", "", ""], new[] { "toolCallId", "runId", "sequence" }.Select(key => body[key].ToText()));
    }

    [Theory]
    [InlineData("SessionStart", true)]
    [InlineData("UserPromptSubmit", true)]
    [InlineData("SubagentStart", true)]
    [InlineData("user_prompt", true)]
    [InlineData("PreToolUse", false)]
    public async Task Hooks_that_begin_a_turn_say_so(string hook, bool expected) =>
        Assert.Equal(expected, (await PostAsync("""{"session_id":"s","agent_id":"a"}""", "claude-code", hook))["turnStart"] is true);

    [Theory]
    [InlineData("PreToolUse", true)]
    [InlineData("PostToolUse", false)]
    [InlineData("Stop", true)]
    public async Task Command_Code_begins_a_turn_without_a_hook_for_it(string hook, bool expected) =>
        Assert.Equal(expected, (await PostAsync("""{"session_id":"s"}""", "command-code", hook))["turnStart"] is true);

    [Fact]
    public async Task Print_shows_the_event_without_sending_it()
    {
        var host = TestHost.WithInput("\uFEFF{\"session_id\":\"會話\"}\n", "http://example.com");
        Assert.Equal(0, await HookCommand.RunAsync(["--profile", "claude-code", "--hook", "Stop", "--print"], host.Host));
        Assert.Equal("{\"sessionId\":\"會話\",\"agentApp\":\"claude-code\",\"event\":\"completed\",\"source\":\"claude-code\"}\n", host.Output);
        Assert.Equal((byte)'{', host.OutputBytes[0]);
    }

    public static TheoryData<string[], string, int> Failures => new()
    {
        { [], "{}", 2 },
        { ["--profile", "nope"], "{}", 1 },
        { ["claude-code", "Stop"], "{broken", 1 },
        // What GitHub Copilot sends.
        { ["--profile", "github-copilot"], """{"sessionId":"s","timestamp":1,"cwd":"C:\\work","toolName":"powershell"}""", 1 },
        { ["claude-code"], "", 1 },
        { ["claude-code"], "[1]", 1 },
        { ["claude-code", "Stop", "--url", "http://example.com"], "{}", 1 },
        { ["claude-code", "Stop", "--url", "http://127.0.0.1:1/api"], "{}", 1 }
    };

    [Theory, MemberData(nameof(Failures))]
    public async Task A_failure_is_only_visible_with_strict(string[] args, string payload, int strictExitCode)
    {
        var silent = TestHost.WithInput(payload);
        Assert.Equal(0, await HookCommand.RunAsync(args, silent.Host));
        Assert.Equal(("", ""), (silent.Output, silent.Error));

        var strict = TestHost.WithInput(payload);
        Assert.Equal(strictExitCode, await HookCommand.RunAsync([.. args, "--strict"], strict.Host));
        Assert.StartsWith("atpet-bridge: ", strict.Error);
        Assert.Empty(strict.Output);
    }

    [Theory]
    [InlineData("Stop")]
    [InlineData("PermissionRequest")]
    public async Task The_Agent_does_not_notice_that_At_Pet_is_closed(string hook)
    {
        var host = TestHost.WithInput("""{"session_id":"s","tool_name":"Bash"}""", await FakeAtPet.UnusedUrlAsync());
        Assert.Equal(0, await HookCommand.RunAsync(["claude-code", hook], host.Host));
        Assert.Equal(("", ""), (host.Output, host.Error));
    }

    [Fact]
    public async Task A_rejected_event_is_an_error()
    {
        await using var fake = await FakeAtPet.StartAsync(_ => new(Status: 409));
        var host = TestHost.WithInput("""{"session_id":"s"}""", fake.Url);
        Assert.Equal(1, await HookCommand.RunAsync(["claude-code", "Stop", "--strict"], host.Host));
        Assert.Contains("HTTP 409", host.Error);
    }

    [Fact]
    public async Task Unmapped_hooks_do_nothing()
    {
        await using var fake = await FakeAtPet.StartAsync();
        var host = TestHost.WithInput("""{"session_id":"s"}""", fake.Url);
        Assert.Equal(0, await HookCommand.RunAsync(["--profile", "claude-code", "--hook", "Mystery", "--strict"], host.Host));
        Assert.Empty(host.Output);
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task Capture_appends_the_payload_even_without_a_hook()
    {
        using var folder = new TemporaryFolder();
        string file = folder["capture.jsonl"];
        foreach (string hook in (string[])["Stop", ""])
            await HookCommand.RunAsync(["--profile", "kimi-code", "--hook", hook, "--capture", file, "--print"], TestHost.WithInput("""{ "n" : 1.0 }""").Host);

        string[] lines = await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith(""" ,"profile":"kimi-code","hook":"stop","payload":{"n":1}}""".TrimStart(), lines[0]);
        Assert.EndsWith(""" ,"profile":"kimi-code","hook":"","payload":{"n":1}}""".TrimStart(), lines[1]);
    }

    [Fact]
    public async Task A_capture_that_cannot_be_written_does_not_cost_the_event()
    {
        using var folder = new TemporaryFolder();
        var host = TestHost.WithInput("""{"session_id":"s"}""");
        await HookCommand.RunAsync(["kimi-code", "Stop", "--capture", folder.Path, "--print"], host.Host);
        Assert.Contains("completed", host.Output);
    }

    [Theory]
    [InlineData("--profile x --hook Stop --print", "x", "Stop", true)]
    [InlineData("openai-codex PreToolUse", "openai-codex", "PreToolUse", false)]
    [InlineData("--future --profile x Stop", "x", "", false)]
    [InlineData("--profile", "", "", false)]
    public void Arguments_can_be_named_or_positional(string line, string profile, string hook, bool print)
    {
        var arguments = HookArguments.Parse(line.Split(' '));
        Assert.Equal((profile, hook, print), (arguments.Profile, arguments.Hook, arguments.Print));
    }
}
