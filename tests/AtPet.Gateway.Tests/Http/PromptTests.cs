using System.Net;
using System.Net.Http.Json;

namespace AtPet.Gateway.Tests.Http;

public sealed class PromptTests : IAsyncLifetime
{
    static readonly object Permission = new { agentApp = "codex", sessionId = "s", toolName = "Read", description = "a.txt" };
    static readonly object Question = new { agentApp = "codex", question = "Pick", choices = new[] { "a", "b" } };
    static readonly object ClaudeHook = new { session_id = "s", hook_event_name = "PermissionRequest", tool_name = "Bash", tool_input = new { command = "ls" } };

    TestGateway test = null!;
    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => test = await TestGateway.StartAsync();
    public ValueTask DisposeAsync() => test.DisposeAsync();

    async Task<string> SubmitAsync(string path, object body)
    {
        var (status, answer) = await test.PostAsync("openaicodex", path, body);
        Assert.Equal((HttpStatusCode.Accepted, "pending", true),
            (status, answer.GetProperty("status").GetString(), answer.GetProperty("accepted").GetBoolean()));
        return answer.GetProperty("requestId").GetString()!;
    }

    [Theory]
    [InlineData("permission", "agent/permission")]
    [InlineData("agent/permission", "permission")]
    public async Task A_permission_is_decided_here_and_collected_once(string submit, string poll)
    {
        string id = await SubmitAsync(submit, Permission);
        Assert.Equal($$"""{"requestId":"{{id}}","status":"pending"}""", (await test.GetAsync("openaicodex", $"{poll}/{id}")).Body.GetRawText());
        var prompt = Assert.Single(test.Gateway.Read().Prompts);
        Assert.Equal((id, PromptKind.Permission, "Read", "a.txt", false), (prompt.RequestId, prompt.Kind, prompt.ToolName, prompt.Message, prompt.IsDangerous));
        Assert.True(test.Gateway.Decide(id, new AllowOnce()));
        Assert.False(test.Gateway.Decide(id, new Refuse()));
        Assert.Empty(test.Gateway.Read().Prompts);
        Assert.Equal($$"""{"requestId":"{{id}}","status":"allowed_once"}""", (await test.GetAsync("openaicodex", $"{poll}/{id}")).Body.GetRawText());
        Assert.Equal((HttpStatusCode.NotFound, """{"error":"request not found"}"""), await StatusAndText($"{poll}/{id}"));

        async Task<(HttpStatusCode, string)> StatusAndText(string path)
        {
            var (status, body) = await test.GetAsync("openaicodex", path);
            return (status, body.GetRawText());
        }
    }

    [Fact]
    public async Task Refusing_denies_a_permission_and_cancels_a_question()
    {
        string permission = await SubmitAsync("permission", Permission), question = await SubmitAsync("question", Question);
        test.Gateway.Decide(permission, new Refuse());
        test.Gateway.Decide(question, new Refuse());
        Assert.Equal("denied", (await test.GetAsync("openaicodex", "permission/" + permission)).Body.GetProperty("status").GetString());
        Assert.Equal("cancelled", (await test.GetAsync("openaicodex", "question/" + question)).Body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_question_is_answered_with_text()
    {
        string id = await SubmitAsync("agent/question", Question);
        Assert.Equal(["a", "b"], Assert.Single(test.Gateway.Read().Prompts).Choices);
        Assert.True(test.Gateway.Decide(id, new Reply("b")));
        Assert.Equal($$"""{"requestId":"{{id}}","status":"answered","answer":"b"}""", (await test.GetAsync("openaicodex", "question/" + id)).Body.GetRawText());
    }

    [Fact]
    public async Task An_answer_of_the_wrong_kind_never_allows_anything()
    {
        string permission = await SubmitAsync("permission", Permission), question = await SubmitAsync("question", Question);
        Assert.Throws<ArgumentException>(() => test.Gateway.Decide(permission, new Reply("yes")));
        Assert.Throws<ArgumentException>(() => test.Gateway.Decide(question, new AllowOnce()));
        Assert.Equal(2, test.Gateway.Read().Prompts.Length);
    }

    [Fact]
    public async Task Only_the_sender_and_the_administrator_see_a_prompt()
    {
        string id = await SubmitAsync("permission", Permission);
        Assert.Equal(HttpStatusCode.NotFound, (await test.GetAsync("claudecode", "permission/" + id)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await test.SendAsync("claudecode", HttpMethod.Delete, "permission/" + id)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await test.GetAsync("openaicodex", "question/" + id)).Status);
        Assert.Equal(HttpStatusCode.OK, (await test.GetAsync("admin", "permission/" + id)).Status);
    }

    [Fact]
    public async Task No_request_can_answer_a_prompt()
    {
        string id = await SubmitAsync("question", Question);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await test.PostAsync("admin", "question/" + id, new { answer = "a", status = "answered" })).Status);
        Assert.Single(test.Gateway.Read().Prompts);
    }

    [Fact]
    public async Task The_sender_can_withdraw_a_prompt()
    {
        string pending = await SubmitAsync("permission", Permission), decided = await SubmitAsync("permission", Permission);
        test.Gateway.Decide(decided, new AllowOnce());
        var withdrawn = await test.SendAsync("openaicodex", HttpMethod.Delete, "agent/permission/" + pending);
        Assert.Equal((HttpStatusCode.Accepted, """{"cancelled":true}"""), (withdrawn.Status, withdrawn.Body.GetRawText()));
        Assert.False(test.Gateway.Decide(pending, new AllowOnce()));
        Assert.Equal("""{"cancelled":false}""", (await test.SendAsync("openaicodex", HttpMethod.Delete, "permission/" + decided)).Body.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await test.GetAsync("openaicodex", "permission/" + decided)).Status);
    }

    [Fact]
    public async Task Open_requests_are_limited_per_client_and_expire()
    {
        for (int i = 0; i < 16; i++) await SubmitAsync("question", Question);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await test.PostAsync("openaicodex", "permission", Permission)).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("admin", "question", Question)).Status);
        test.Time.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(test.Gateway.Read().Prompts);
        await SubmitAsync("permission", Permission);
    }

    /// <summary>Like the app, which looks several times a second.</summary>
    void Pass(TimeSpan time)
    {
        for (var step = TimeSpan.FromMilliseconds(500); time > TimeSpan.Zero; time -= step)
        {
            test.Time.Advance(step);
            test.Gateway.Read();
        }
    }

    [Fact]
    public async Task A_prompt_disappears_when_its_sender_stops_asking()
    {
        string gone = await SubmitAsync("permission", Permission), next = await SubmitAsync("permission", Permission);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await test.GetAsync("openaicodex", "permission/" + gone)).Status);
            Pass(TimeSpan.FromSeconds(9));
        }
        Assert.Equal([gone, next], test.Gateway.Read().Prompts.Select(prompt => prompt.RequestId));
        Pass(TimeSpan.FromSeconds(1));
        // The other sender has never asked, so nothing says that it has stopped.
        Assert.Equal(next, Assert.Single(test.Gateway.Read().Prompts).RequestId);
        Assert.Equal(HttpStatusCode.NotFound, (await test.GetAsync("openaicodex", "permission/" + gone)).Status);
    }

    [Fact]
    public async Task Only_its_sender_shows_whether_anybody_waits_for_a_prompt()
    {
        string gone = await SubmitAsync("permission", Permission), neverAsks = await SubmitAsync("permission", Permission);
        await test.GetAsync("openaicodex", "permission/" + gone);
        for (int i = 0; i < 2; i++)
        {
            foreach (string id in new[] { gone, neverAsks }) await test.GetAsync("admin", "permission/" + id);
            Pass(TimeSpan.FromSeconds(6));
        }
        Assert.Equal(neverAsks, Assert.Single(test.Gateway.Read().Prompts).RequestId);
        Pass(TimeSpan.FromSeconds(20));
        Assert.Single(test.Gateway.Read().Prompts);
    }

    [Fact]
    public async Task A_prompt_survives_the_sleep_of_the_PC()
    {
        string id = await SubmitAsync("permission", Permission);
        await test.GetAsync("openaicodex", "permission/" + id);
        test.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Single(test.Gateway.Read().Prompts);
        Assert.Equal(HttpStatusCode.OK, (await test.GetAsync("openaicodex", "permission/" + id)).Status);
    }

    [Fact]
    public async Task A_clock_that_is_set_back_does_not_keep_the_prompt_of_a_lost_sender()
    {
        string id = await SubmitAsync("permission", Permission);
        await test.GetAsync("openaicodex", "permission/" + id);
        test.Time.AdjustTime(test.Time.GetUtcNow().AddHours(-1));
        Pass(TimeSpan.FromSeconds(11));
        Assert.Empty(test.Gateway.Read().Prompts);
    }

    [Fact]
    public async Task A_waiting_hook_is_not_mistaken_for_a_silent_sender()
    {
        var hook = test.PostAsync("claudecode", "agent-event/claudecode", ClaudeHook);
        string id = (await test.WaitForAsync(snapshot => snapshot.Prompts.Length > 0)).Prompts[0].RequestId;
        await test.GetAsync("claudecode", "permission/" + id);
        Pass(TimeSpan.FromSeconds(20));
        Assert.True(test.Gateway.Decide(id, new AllowOnce()));
        Assert.Equal(HttpStatusCode.OK, (await hook).Status);
    }

    [Fact]
    public async Task The_end_of_a_session_withdraws_what_it_asked_for()
    {
        await SubmitAsync("permission", Permission);
        string other = await SubmitAsync("permission", new { sessionId = "other", toolName = "Read" });
        // A subagent in the background may still be waiting for its answer when the turn ends.
        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "completed" });
        Assert.Equal(2, test.Gateway.Read().Prompts.Length);
        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "session_end" });
        Assert.Equal(other, Assert.Single(test.Gateway.Read().Prompts).RequestId);
    }

    [Fact]
    public async Task Incomplete_prompts_are_errors()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("openaicodex", "permission", new { agentApp = "codex", toolName = "Read" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("openaicodex", "permission", new { agentApp = "codex", sessionId = "s" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("openaicodex", "question", new { agentApp = "codex" })).Status);
        // The administrator acts for every Agent and has to say for which.
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("admin", "question", new { question = "whose?" })).Status);
    }

    [Fact]
    public async Task The_key_names_the_agent_when_the_request_does_not()
    {
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("openaicodex", "agent/permission", new { sessionId = "s", toolName = "Read" })).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await test.PostAsync("external", "agent/question", new { question = "Which?" })).Status);
        Assert.Equal(["openaicodex", "external"], test.Gateway.Read().Prompts.Select(prompt => AgentCatalog.Normalize(prompt.AgentApp)));
        Assert.Equal(HttpStatusCode.Forbidden, (await test.PostAsync("openaicodex", "question", new { agentApp = "claude", question = "whose?" })).Status);
    }

    [Theory]
    [InlineData("PowerShell", "Get-Date", true)]
    [InlineData("bash", "ls", true)]
    [InlineData("Write", "sudo reboot", true)]
    [InlineData("Read", "readme", false)]
    public async Task Risky_tools_are_marked(string tool, string command, bool dangerous)
    {
        await SubmitAsync("permission", new { agentApp = "codex", sessionId = "s", tool, command });
        Assert.Equal(dangerous, Assert.Single(test.Gateway.Read().Prompts).IsDangerous);
    }

    [Theory]
    [InlineData(20_000, false)]
    [InlineData(20_001, true)]
    public async Task What_cannot_be_shown_is_not_hidden_from_the_user(int length, bool isCut)
    {
        await SubmitAsync("permission", new { agentApp = "codex", sessionId = "s", toolName = "Read", description = new string('x', length) });
        var prompt = Assert.Single(test.Gateway.Read().Prompts);
        Assert.Equal((20_000, length, isCut), (prompt.Description.Length, prompt.DescriptionLength, prompt.IsDangerous));
    }

    [Fact]
    public async Task A_risky_command_is_found_at_the_end_of_a_long_text()
    {
        await SubmitAsync("permission", new { agentApp = "codex", sessionId = "s", toolName = "Write", description = new string('x', 15_000) + "\nRemove-Item C:/work" });
        Assert.True(Assert.Single(test.Gateway.Read().Prompts).IsDangerous);
    }

    [Theory]
    [InlineData(true, "allow")]
    [InlineData(false, "deny")]
    public async Task Claude_waits_for_the_decision(bool allow, string behavior)
    {
        var hook = test.PostAsync("claudecode", "agent/native/claude-code", ClaudeHook);
        var prompt = Assert.Single((await test.WaitForAsync(snapshot => snapshot.Prompts.Length > 0)).Prompts);
        Assert.Equal(("Claude Code", "Bash", """{"command":"ls"}""", true), (prompt.AgentApp, prompt.ToolName, prompt.Description, prompt.IsDangerous));
        var cancel = await test.SendAsync("claudecode", HttpMethod.Delete, "permission/" + prompt.RequestId);
        Assert.Equal((HttpStatusCode.Conflict, """{"error":"Claude hook cannot be cancelled here"}"""), (cancel.Status, cancel.Body.GetRawText()));
        Assert.True(test.Gateway.Decide(prompt.RequestId, allow ? new AllowOnce() : new Refuse()));
        var (status, body) = await hook;
        Assert.Equal((HttpStatusCode.OK, "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"" + behavior + "\"}}}"),
            (status, body.GetRawText()));
    }

    [Fact]
    public async Task A_claude_prompt_disappears_with_its_request()
    {
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var hook = test.Client("claudecode").PostAsJsonAsync("agent-event/claudecode", ClaudeHook, abort.Token);
        await test.WaitForAsync(snapshot => snapshot.Prompts.Length > 0);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => hook);
        await test.WaitForAsync(snapshot => snapshot.Prompts.Length == 0);
    }

    [Fact]
    public async Task An_ignored_claude_prompt_expires()
    {
        var hook = test.PostAsync("claudecode", "agent-event/claudecode", ClaudeHook);
        await test.WaitForAsync(snapshot => snapshot.Prompts.Length > 0);
        test.Time.Advance(TimeSpan.FromMinutes(10));
        test.Gateway.Read();
        Assert.Equal(HttpStatusCode.RequestTimeout, (await hook).Status);
    }

    [Fact]
    public async Task Policy_applies_at_once_to_new_requests_only()
    {
        string pending = await SubmitAsync("permission", Permission);
        test.Gateway.Policy = new(ForwardPermissions: false);
        Assert.Equal("permission_forwarding_disabled", await ErrorOf("openaicodex", "permission", Permission));
        Assert.Equal("{}", (await test.PostAsync("claudecode", "agent-event/claudecode", ClaudeHook)).Body.GetRawText());
        await SubmitAsync("question", Question);

        test.Gateway.Policy = new(Enabled: false);
        Assert.Equal("""{"enabled":false,"permissionForwardingEnabled":false}""", (await test.GetAsync("openaicodex", "agent")).Body.GetRawText());
        foreach (string path in new[] { "event", "permission", "question" }) Assert.Equal("agent_gateway_disabled", await ErrorOf("openaicodex", path, Permission));
        Assert.Equal("agent_gateway_disabled", await ErrorOf("opencode", "agent-event/opencode", new { }));
        Assert.Equal("{}", (await test.PostAsync("claudecode", "agent-event/claudecode", ClaudeHook)).Body.GetRawText());

        Assert.True(test.Gateway.Decide(pending, new AllowOnce()));
        Assert.Equal(HttpStatusCode.OK, (await test.GetAsync("openaicodex", "permission/" + pending)).Status);

        async Task<string?> ErrorOf(string client, string path, object body)
        {
            var (status, answer) = await test.PostAsync(client, path, body);
            Assert.Equal((HttpStatusCode.Conflict, false), (status, answer.GetProperty("accepted").GetBoolean()));
            return answer.GetProperty("error").GetString();
        }
    }
}
