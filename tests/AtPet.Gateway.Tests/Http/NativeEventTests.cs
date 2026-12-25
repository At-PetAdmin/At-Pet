using System.Net;

namespace AtPet.Gateway.Tests.Http;

public sealed class NativeEventTests : IAsyncLifetime
{
    TestGateway test = null!;

    public async ValueTask InitializeAsync() => test = await TestGateway.StartAsync();
    public ValueTask DisposeAsync() => test.DisposeAsync();

    AgentSession? Session(string id) => test.Gateway.Read().Sessions.SingleOrDefault(session => session.SessionId == id);

    async Task<string> HookAsync(object body)
    {
        var (status, answer) = await test.PostAsync("claudecode", "agent-event/claudecode", body);
        Assert.Equal(HttpStatusCode.OK, status);
        return answer.GetRawText();
    }

    [Fact]
    public async Task Claude_hooks_report_a_turn_and_get_an_empty_answer()
    {
        Task<string> Hook(string name, string? tool = null, object? error = null) =>
            HookAsync(new { session_id = "s", hook_event_name = name, prompt_id = "p", tool_use_id = tool, tool_name = "Bash", error });
        Assert.Equal("{}", await Hook("SessionStart"));
        Assert.Null(Session("s"));
        Assert.Contains("claudecode", test.Gateway.Read().ConnectedAgents);
        await HookAsync(new { session_id = "s", hook_event_name = "UserPromptSubmit", prompt_id = "p2" });
        Assert.Equal("thinking", Session("s")!.Animation);
        await HookAsync(new { session_id = "s", hook_event_name = "PreToolUse", prompt_id = "p2", tool_use_id = "1", tool_name = "Bash" });
        Assert.Equal(("tool", "Bash", 1), (Session("s")!.Animation, Session("s")!.Message, Session("s")!.ActiveToolCount));
        await HookAsync(new { session_id = "s", hook_event_name = "PostToolUseFailure", prompt_id = "p2", tool_use_id = "1", error = new { code = 1 } });
        Assert.Equal(("error", """{"code":1}""", false), (Session("s")!.Animation, Session("s")!.Message, Session("s")!.IsFinished));
        await HookAsync(new { session_id = "s", hook_event_name = "Stop", prompt_id = "p2" });
        Assert.Equal("done", Session("s")!.Animation);
        Assert.Equal("{}", await HookAsync(new { session_id = "s", hook_event_name = "PreCompact" }));
    }

    [Theory]
    [InlineData("StopFailure", "error", "rate_limit")]
    [InlineData("Interrupt", "cancelled", "")]
    public async Task A_claude_turn_can_end_without_being_done(string name, string animation, string message)
    {
        await HookAsync(new { session_id = "s", hook_event_name = "PreToolUse", tool_use_id = "1" });
        await HookAsync(new { session_id = "s", hook_event_name = name, error = "rate_limit" });
        Assert.Equal((animation, message, true), (Session("s")!.Animation, Session("s")!.Message, Session("s")!.IsFinished));
    }

    [Fact]
    public async Task A_claude_turn_goes_on_after_an_aborted_tool()
    {
        Task Hook(string name, string? tool = null) =>
            HookAsync(new { session_id = "s", hook_event_name = name, prompt_id = "p", tool_use_id = tool, is_interrupt = true });
        await Hook("UserPromptSubmit");
        await Hook("PreToolUse", "1");
        await Hook("PostToolUseFailure", "1");
        Assert.Equal(("thinking", 0), (Session("s")!.Animation, Session("s")!.ActiveToolCount));
        await Hook("PreToolUse", "2");
        Assert.Equal(("tool", 1), (Session("s")!.Animation, Session("s")!.ActiveToolCount));
        Assert.Empty(test.Gateway.Read().Results);
    }

    [Fact]
    public async Task Matching_claude_hooks_count_once()
    {
        for (int i = 0; i < 2; i++)
        {
            await HookAsync(new { session_id = "s", hook_event_name = "UserPromptSubmit", prompt_id = "p" });
            await HookAsync(new { session_id = "s", hook_event_name = "PreToolUse", prompt_id = "p", tool_use_id = "1" });
        }
        Assert.Equal(1, Session("s")!.ActiveToolCount);
    }

    [Fact]
    public async Task A_claude_subagent_is_a_session_of_its_own()
    {
        await HookAsync(new { session_id = "s", hook_event_name = "SubagentStart", agent_id = "a" });
        Assert.Equal((true, "s", "thinking"), (Session("s:a")!.IsSubagent, Session("s:a")!.ParentSessionId, Session("s:a")!.Animation));
        await HookAsync(new { session_id = "s", hook_event_name = "SubagentStop", agent_id = "a" });
        Assert.Null(Session("s:a"));
    }

    [Fact]
    public async Task A_finished_subagent_is_not_a_finished_task()
    {
        await HookAsync(new { session_id = "s", hook_event_name = "UserPromptSubmit" });
        await HookAsync(new { session_id = "s", hook_event_name = "SubagentStop", agent_id = "helper" });
        await HookAsync(new { session_id = "s", hook_event_name = "SubagentStop" });
        Assert.Equal("thinking", Assert.Single(test.Gateway.Read().Sessions).Animation);
        Assert.Contains("claudecode", test.Gateway.Read().ConnectedAgents);
        Assert.Empty(test.Gateway.Read().Results);
    }

    [Fact]
    public async Task A_failed_tool_does_not_end_the_turn_of_OpenCode()
    {
        Task Send(string sourceEvent, string? statusType = null) =>
            test.PostAsync("opencode", "agent-event/opencode", new { sessionID = "s", sourceEvent, statusType });
        await Send("session.execution.started");
        await Send("tool.execute.before");
        await Send("tool.execute.after", "error");
        Assert.Equal(("error", false), (Session("s")!.Animation, Session("s")!.IsFinished));
        await Send("tool.execute.before");
        Assert.Equal("tool", Session("s")!.Animation);
        Assert.Empty(test.Gateway.Read().Results);
    }

    [Theory]
    [InlineData("session.created", null, null)]
    [InlineData("session.execution.started", null, "thinking")]
    [InlineData("session.execution.succeeded", null, "done")]
    [InlineData("session.execution.failed", null, "error")]
    [InlineData("session.execution.interrupted", null, "cancelled")]
    [InlineData("session.status", "busy", "thinking")]
    [InlineData("session.status", "retry", "thinking")]
    [InlineData("session.status", "idle", "done")]
    [InlineData("session.idle", null, "done")]
    [InlineData("session.error", "ApiError", "error")]
    [InlineData("session.error", "MessageAbortedError", "cancelled")]
    [InlineData("session.deleted", null, null)]
    [InlineData("tool.execute.before", null, "tool")]
    [InlineData("tool.execute.after", "completed", "thinking")]
    [InlineData("tool.execute.after", "error", "error")]
    [InlineData("something.else", null, null)]
    public async Task OpenCode_events_have_their_animation(string sourceEvent, string? statusType, string? animation)
    {
        var (status, body) = await test.PostAsync("opencode", "agent/native/OpenCode", new { sessionID = "s", sourceEvent, statusType });
        Assert.Equal((HttpStatusCode.Accepted, """{"accepted":true}"""), (status, body.GetRawText()));
        Assert.Equal(animation, Session("s")?.Animation);
    }

    [Fact]
    public async Task Unknown_adapters_and_empty_events_are_errors()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await test.PostAsync("admin", "agent-event/codex", new { })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("claudecode", "agent-event/claude", new { session_id = "s" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await test.PostAsync("opencode", "agent-event/opencode", new { sourceEvent = "session.idle" })).Status);
    }
}
