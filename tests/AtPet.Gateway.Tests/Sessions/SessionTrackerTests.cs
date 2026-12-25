using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Tests.Sessions;

public sealed class SessionTrackerTests
{
    readonly SessionTracker tracker = new();
    DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    static AgentEvent Event(string name, string session = "s", string agent = "codex", string tool = "", string parent = "", string message = "") =>
        new(agent, session, EventMeaning.Of(name)) { ToolCallId = tool, ParentSessionId = parent, Message = message };

    Refusal? Send(AgentEvent e, string client = "openaicodex") => tracker.Accept(client, e, now);

    bool Pass(TimeSpan time)
    {
        now += time;
        return tracker.Expire(now);
    }

    AgentPrompt Permission(string session = "s") => new("id", PromptKind.Permission, "openaicodex", "OpenAI Codex", session,
        "Read", "", "", "", "", [], now, false);

    [Fact]
    public void Shows_what_the_agent_is_doing()
    {
        Send(Event("tool_start", tool: "a", message: "Read"));
        Send(Event("tool_start", tool: "b", message: "Grep"));
        Send(Event("tool_end", tool: "a"));
        var session = Assert.Single(tracker.Visible);
        Assert.Equal(("tool", 1, "OpenAI Codex", "openaicodex"), (session.Animation, session.ActiveToolCount, session.AgentApp, session.ClientId));
        Send(Event("tool_end", tool: "b"));
        Assert.Equal("thinking", Assert.Single(tracker.Visible).Animation);
    }

    [Fact]
    public void Clients_do_not_share_sessions()
    {
        Send(Event("work"), "one");
        Send(Event("review"), "two");
        Assert.Equal(["work", "review"], tracker.Visible.Select(session => session.Animation));
    }

    [Fact]
    public void A_finished_session_disappears_after_five_seconds_and_stays_finished()
    {
        Send(Event("done", message: "ok"));
        Assert.True(Assert.Single(tracker.Visible).IsFinished);
        Assert.False(Pass(TimeSpan.FromSeconds(4)));
        Assert.True(Pass(TimeSpan.FromSeconds(1)));
        Assert.Empty(tracker.Visible);
        Assert.Equal(Refusal.TurnFinished, Send(Event("work")));
        Assert.Equal(("done", "ok"), (tracker.Results[0].Animation, tracker.Results[0].Message));
    }

    [Fact]
    public void A_silent_session_is_forgotten_after_thirty_minutes()
    {
        Send(Event("work"));
        Send(Event("session_end", "other"));
        Pass(TimeSpan.FromMinutes(29));
        Assert.Single(tracker.Visible);
        Assert.True(Pass(TimeSpan.FromMinutes(1)));
        Assert.Empty(tracker.Visible);
        Assert.Empty(tracker.Connections.ConnectedAgents);
        Assert.Null(Send(Event("started", "other")));
    }

    [Fact]
    public void A_failed_tool_is_shown_and_the_turn_goes_on()
    {
        Send(Event("tool_start", tool: "a"));
        Send(Event("tool_start", tool: "b"));
        Send(Event("tool_failed", tool: "a"));
        Assert.Equal(("error", 1, false), (tracker.Visible[0].Animation, tracker.Visible[0].ActiveToolCount, tracker.Visible[0].IsFinished));
        Send(Event("tool_failed"));
        Assert.Null(Send(Event("tool_end", tool: "b")));
        Assert.Equal("thinking", Assert.Single(tracker.Visible).Animation);
        Assert.Empty(tracker.Results);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(3600)]
    public void Sessions_go_on_when_the_clock_is_set_back(int seconds)
    {
        Refusal? SendNow(string name, string session, string run = "1") => Send(Event(name, session) with { RunId = run, OccurredAt = now });
        SendNow("started", "running");
        SendNow("started", "finished");
        SendNow("done", "finished");

        now -= TimeSpan.FromSeconds(seconds);
        Assert.Null(SendNow("done", "running"));
        Assert.Null(SendNow("started", "running", run: "2"));
        Assert.True(Pass(TimeSpan.FromSeconds(5)));
        Assert.Equal(["running"], tracker.Visible.Select(session => session.SessionId));
        // Everything but the time still protects the order.
        Assert.Equal(Refusal.RetiredRun, SendNow("work", "running"));
        Assert.Equal(Refusal.TurnFinished, SendNow("work", "finished"));
    }

    [Fact]
    public void Results_are_newest_first_and_limited()
    {
        for (int i = 0; i < 60; i++) Send(Event("done", $"s{i}"));
        Assert.Equal(50, tracker.Results.Length);
        Assert.Equal("s59", tracker.Results[0].SessionId);
    }

    [Fact]
    public void Codex_background_request_shutdown_does_not_add_a_cancelled_task()
    {
        Send(Event("started", "chat"));
        Send(Event("done", "chat"));
        Send(Event("thinking", "background"));
        Send(Event("idle", "background"));
        Send(Event("session_end", "background"));
        var result = Assert.Single(tracker.Results);
        Assert.Equal(("chat", "done"), (result.SessionId, result.Animation));
    }

    [Theory]
    [InlineData("stop", "done")]
    [InlineData("interrupt", "cancelled")]
    public void Codex_request_cleanup_leaves_the_turn_outcome_to_its_final_hook(string hook, string expected)
    {
        Send(Event("started"));
        Send(Event("idle"));
        Assert.Empty(tracker.Results);
        Assert.Null(Send(Event(hook)));
        Assert.Equal(expected, Assert.Single(tracker.Results).Animation);
    }

    [Fact]
    public void Idle_and_ended_sessions_are_not_shown_and_are_no_result()
    {
        Send(Event("work"));
        Send(Event("idle"));
        Assert.Empty(tracker.Visible);
        Assert.Contains("openaicodex", tracker.Connections.ConnectedAgents);
        Send(Event("session_end"));
        Assert.Empty(tracker.Connections.ConnectedAgents);
        Assert.Equal("disconnected", tracker.Connections.StatusOf("openaicodex").Status);
        Assert.Empty(tracker.Results);
    }

    [Fact]
    public void A_subagent_belongs_to_its_parent_even_after_idling()
    {
        Send(Event("work", "child", parent: "parent"));
        Send(Event("idle", "child"));
        Send(Event("work", "child"));
        var child = Assert.Single(tracker.Visible);
        Assert.Equal((true, "parent"), (child.IsSubagent, child.ParentSessionId));
        Send(Event("session_end", "child"));
        Assert.Equal(1, tracker.Connections.StatusOf("openaicodex").SessionCount);
    }

    [Theory]
    [InlineData("done")]
    [InlineData("error")]
    [InlineData("cancelled")]
    public void What_a_subagent_finishes_is_not_the_task(string end)
    {
        Send(Event("work", "parent"));
        Send(Event("work", "child", parent: "parent"));
        Send(Event(end, "child"));
        Assert.Equal("parent", Assert.Single(tracker.Visible).SessionId);
        Assert.Empty(tracker.Results);
    }

    [Fact]
    public void An_opened_agent_is_connected_without_a_session_to_show()
    {
        Send(Event("connected"));
        Assert.Empty(tracker.Visible);
        Assert.Contains("openaicodex", tracker.Connections.ConnectedAgents);
    }

    [Fact]
    public void Agents_that_start_their_session_again_after_compacting_it_go_on_with_their_turn()
    {
        Send(Event("work"));
        Assert.Null(Send(Event("connected")));
        Assert.Equal(("work", false), (tracker.Visible[0].Animation, tracker.Visible[0].IsFinished));
        Send(Event("done"));
        Assert.Single(tracker.Results);
    }

    [Fact]
    public void Remembers_when_an_agent_was_last_heard()
    {
        Assert.Empty(tracker.Connections.LastMessages);
        Send(Event("work"));
        Send(Event("work", agent: "someone else"), "external");
        now += TimeSpan.FromMinutes(1);
        Send(Event("session_end"));
        var ended = now;
        Pass(TimeSpan.FromHours(1));
        Assert.Equal([new("openaicodex", ended)], tracker.Connections.LastMessages);
    }

    [Fact]
    public void A_muted_agent_is_hidden_but_keeps_its_order()
    {
        Send(Event("work"));
        tracker.Muted = ["openaicodex"];
        Assert.Empty(tracker.Visible);
        Send(Event("done"));
        Assert.Empty(tracker.Visible);
        Assert.Empty(tracker.Results);
        tracker.Muted = [];
        Assert.Equal(Refusal.TurnFinished, Send(Event("work")));
        Send(Event("started"));
        Assert.Single(tracker.Visible);
    }

    [Fact]
    public void Events_from_the_future_are_refused()
    {
        Assert.Equal(Refusal.FromTheFuture, Send(Event("work") with { OccurredAt = now.AddMinutes(5).AddTicks(1) }));
        Assert.Null(Send(Event("work") with { OccurredAt = now.AddMinutes(5) }));
    }

    [Fact]
    public void The_number_of_sessions_is_limited()
    {
        for (int i = 0; i < SessionTracker.Capacity; i++) Send(Event("idle", $"s{i}"));
        Assert.Equal(Refusal.TooManySessions, Send(Event("work", "one more")));
        Assert.Null(Send(Event("work", "s0")));
    }

    [Fact]
    public void An_allowed_permission_lets_the_session_continue()
    {
        Send(Event("tool_start", tool: "a"));
        tracker.ApplyDecision(Permission(), allowed: true, now);
        var session = Assert.Single(tracker.Visible);
        Assert.Equal(("tool", 1, false), (session.Animation, session.ActiveToolCount, session.IsFinished));
        Send(Event("tool_end", tool: "a"));
        tracker.ApplyDecision(Permission(), allowed: true, now);
        Assert.Equal(("thinking", 0), (tracker.Visible[0].Animation, tracker.Visible[0].ActiveToolCount));
    }

    [Fact]
    public void After_a_denied_permission_the_turn_goes_on()
    {
        Send(Event("tool_start", tool: "a"));
        tracker.ApplyDecision(Permission(), allowed: false, now);
        var session = Assert.Single(tracker.Visible);
        Assert.Equal(("cancelled", 0, false), (session.Animation, session.ActiveToolCount, session.IsFinished));
        Assert.Empty(tracker.Results);
        Assert.Null(Send(Event("tool_start", tool: "b")));
        Assert.Null(Send(Event("tool_end", tool: "b")));
        Assert.Equal(("thinking", 0, false), (tracker.Visible[0].Animation, tracker.Visible[0].ActiveToolCount, tracker.Visible[0].IsFinished));
        Send(Event("done"));
        Assert.Equal("done", Assert.Single(tracker.Results).Animation);
    }

    [Fact]
    public void A_denied_permission_is_not_shown_for_long()
    {
        Send(Event("tool_start", tool: "a"));
        tracker.ApplyDecision(Permission(), allowed: false, now);
        Assert.False(Pass(TimeSpan.FromSeconds(4)));
        Assert.True(Pass(TimeSpan.FromSeconds(1)));
        Assert.Equal("thinking", Assert.Single(tracker.Visible).Animation);
        Assert.False(Pass(TimeSpan.FromMinutes(29)));
        Assert.True(Pass(TimeSpan.FromMinutes(1)));
        Assert.Empty(tracker.Visible);
    }

    [Fact]
    public void A_refusal_the_agent_reports_is_like_one_in_AtPet()
    {
        Send(Event("tool_start", tool: "a"));
        Assert.Null(Send(Event("permission_denied", tool: "a")));
        Assert.Equal(("cancelled", 0), (tracker.Visible[0].Animation, tracker.Visible[0].ActiveToolCount));
        Assert.True(Pass(TimeSpan.FromSeconds(5)));
        Assert.Equal("thinking", Assert.Single(tracker.Visible).Animation);
        Assert.Null(Send(Event("tool_start", tool: "b")));
        Assert.Empty(tracker.Results);
    }

    [Theory]
    [InlineData(true, false, "cancelled")]
    [InlineData(false, true, "thinking")]
    public void Decisions_about_two_open_requests_both_count(bool first, bool second, string animation)
    {
        Send(Event("work"));
        var (one, other) = (Permission(), Permission());
        now += TimeSpan.FromSeconds(1);
        tracker.ApplyDecision(one, first, now);
        now += TimeSpan.FromSeconds(1);
        tracker.ApplyDecision(other, second, now);
        Assert.Equal(animation, Assert.Single(tracker.Visible).Animation);
    }

    [Theory]
    [InlineData("session_end")]
    [InlineData("cancelled")]
    public void Subagents_leave_with_the_session_that_started_them(string end)
    {
        Send(Event("work", "parent"));
        Send(Event("work", "child", parent: "parent"));
        Send(Event("work", "other"));
        Send(Event(end, "parent"));
        Assert.DoesNotContain(tracker.Visible, session => session.IsSubagent);
        Assert.Contains(tracker.Visible, session => session.SessionId == "other");
        Send(Event("review", "child"));
        Assert.Contains(tracker.Visible, session => session.IsSubagent);
    }

    [Fact]
    public void The_late_end_of_a_subagent_does_not_open_the_agent_again()
    {
        Send(Event("work", "parent"));
        Send(Event("work", "child", parent: "parent"));
        Send(Event("session_end", "parent"));
        Send(Event("session_end", "child"));
        Assert.Equal(0, tracker.Connections.StatusOf("openaicodex").SessionCount);
    }

    [Fact]
    public void A_denied_permission_of_a_session_without_events_is_not_shown_for_long()
    {
        tracker.ApplyDecision(Permission(), allowed: false, now);
        Assert.True(Pass(TimeSpan.FromSeconds(5)));
        Assert.Empty(tracker.Visible);
        Assert.Null(Send(Event("work")));
        Assert.Equal("work", Assert.Single(tracker.Visible).Animation);
    }

    [Fact]
    public void A_denied_tool_does_not_count_as_running_when_the_session_has_moved_on()
    {
        Send(Event("tool_start", tool: "a"));
        Send(Event("tool_start", tool: "denied"));
        var prompt = Permission();
        now += TimeSpan.FromSeconds(1);
        Send(Event("tool_end", tool: "a"));
        tracker.ApplyDecision(prompt, allowed: false, now);
        Send(Event("tool_start", tool: "b"));
        Assert.Equal(1, Assert.Single(tracker.Visible).ActiveToolCount);
    }

    [Fact]
    public void A_decision_changes_nothing_once_the_session_moved_on()
    {
        var prompt = Permission();
        now += TimeSpan.FromSeconds(1);
        Send(Event("review"));
        tracker.ApplyDecision(prompt, allowed: false, now);
        Assert.Equal("review", Assert.Single(tracker.Visible).Animation);
    }

    [Fact]
    public void A_decision_can_come_before_the_first_event_of_a_run()
    {
        tracker.ApplyDecision(Permission(), allowed: true, now);
        Assert.Equal("thinking", Assert.Single(tracker.Visible).Animation);
        Assert.Null(Send(Event("work") with { RunId = "r", Sequence = 4 }));
    }

    [Fact]
    public void A_decision_does_not_show_a_muted_agent()
    {
        tracker.Muted = ["openaicodex"];
        tracker.ApplyDecision(Permission(), allowed: true, now);
        Assert.Empty(tracker.Visible);
    }
}
