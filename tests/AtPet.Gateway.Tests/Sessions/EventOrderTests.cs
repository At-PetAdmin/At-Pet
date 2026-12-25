using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Tests.Sessions;

/// <summary>One test for each rule of <see cref="EventOrder"/>.</summary>
public sealed class EventOrderTests
{
    static readonly DateTimeOffset Noon = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    readonly EventOrder order = new();

    static AgentEvent Event(string name, string run = "", long? sequence = null, string tool = "", string id = "", int? second = null) =>
        new("codex", "s", EventMeaning.Of(name))
        {
            RunId = run, Sequence = sequence, ToolCallId = tool, EventId = id,
            OccurredAt = second is { } s ? Noon.AddSeconds(s) : null
        };

    Refusal? Send(AgentEvent e)
    {
        var refusal = order.Check(e);
        if (refusal is null) order.Apply(e);
        return refusal;
    }

    void Accepted(params AgentEvent[] events) => Assert.All(events, e => Assert.Null(Send(e)));

    [Fact]
    public void A_retried_event_counts_once()
    {
        Accepted(Event("work", id: "1"), Event("work", id: "2"));
        Assert.Equal(Refusal.DuplicateEvent, Send(Event("work", id: "1")));
    }

    [Fact]
    public void Only_recent_event_ids_are_remembered()
    {
        for (int i = 0; i <= 256; i++) Accepted(Event("work", id: $"{i}"));
        Accepted(Event("work", id: "0"));
        Assert.Equal(Refusal.DuplicateEvent, Send(Event("work", id: "2")));
    }

    [Fact]
    public void A_replaced_run_cannot_come_back()
    {
        Accepted(Event("started", "a"), Event("started", "b"));
        Assert.Equal(Refusal.RetiredRun, Send(Event("started", "a")));
        Assert.Equal(Refusal.RetiredRun, Send(Event("work", "a")));
    }

    [Fact]
    public void The_run_cannot_be_left_out_once_it_was_named()
    {
        Accepted(Event("started", "a"));
        Assert.Equal(Refusal.RunOmitted, Send(Event("started")));
    }

    [Fact]
    public void A_new_run_needs_a_start()
    {
        Accepted(Event("started", "a"));
        Assert.Equal(Refusal.RunChangedWithoutStart, Send(Event("work", "b")));
        Accepted(Event("work", "b") with { TurnStartFlag = true });
    }

    [Fact]
    public void The_first_event_may_join_a_run_in_the_middle() => Accepted(Event("work", "a", 7));

    [Fact]
    public void A_finished_run_does_not_start_again()
    {
        Accepted(Event("started", "a"), Event("done", "a"));
        Assert.Equal(Refusal.FinishedRunRestarted, Send(Event("started", "a")));
        Accepted(Event("started", "b"));
    }

    [Fact]
    public void A_finished_turn_ignores_late_work_until_the_next_start()
    {
        Accepted(Event("started"), Event("done"));
        Assert.Equal(Refusal.TurnFinished, Send(Event("work")));
        Assert.Equal(Refusal.TurnFinished, Send(Event("done")));
        Accepted(Event("idle"), Event("started"), Event("work"));
    }

    [Fact]
    public void A_closed_session_reopens_only_with_proof_that_the_start_is_new()
    {
        Accepted(Event("started", second: 1), Event("session_end", second: 2));
        Assert.Equal(Refusal.SessionClosed, Send(Event("work", second: 3)));
        Assert.Equal(Refusal.SessionClosed, Send(Event("started", second: 2)));
        Assert.Equal(Refusal.SessionClosed, Send(Event("session_end", second: 3)));
        Accepted(Event("started", second: 3), Event("session_end", second: 4), Event("started", "run", second: 4));
    }

    [Fact]
    public void A_closed_session_can_be_opened_before_its_next_run_begins()
    {
        Accepted(Event("started", "a", second: 1), Event("session_end", "a", second: 2));
        Assert.Equal(Refusal.RunOmitted, Send(Event("connected", second: 2)));
        Assert.Equal(Refusal.RunOmitted, Send(Event("work", second: 3)));
        Accepted(Event("connected", second: 3), Event("session_end", second: 4), Event("connected", second: 5));
        Assert.Equal(Refusal.RetiredRun, Send(Event("work", "a", second: 6)));
        Accepted(Event("started", "b", second: 6), Event("work", "b", second: 7));
    }

    [Fact]
    public void A_closed_session_without_any_metadata_stays_closed()
    {
        Accepted(Event("started"), Event("session_end"));
        Assert.Equal(Refusal.SessionClosed, Send(Event("started")));
    }

    [Fact]
    public void Numbers_and_times_cannot_be_left_out_within_a_run()
    {
        Accepted(Event("started", "a", 1, second: 1));
        Assert.Equal(Refusal.OrderingOmitted, Send(Event("work", "a", second: 2)));
        Assert.Equal(Refusal.OrderingOmitted, Send(Event("work", "a", 2)));
        Accepted(Event("started", "b"));
    }

    [Fact]
    public void Numbers_increase_strictly_within_a_run_and_restart_with_the_next()
    {
        Accepted(Event("started", "a", 5));
        Assert.Equal(Refusal.OutOfOrder, Send(Event("work", "a", 5)));
        Assert.Equal(Refusal.OutOfOrder, Send(Event("work", "a", 4)));
        Accepted(Event("work", "a", 9), Event("started", "b", 0));
    }

    [Fact]
    public void Times_never_go_back_not_even_for_a_new_run()
    {
        Accepted(Event("started", "a", second: 5), Event("work", "a", second: 5));
        Assert.Equal(Refusal.OutOfOrder, Send(Event("work", "a", second: 4)));
        Assert.Equal(Refusal.OutOfOrder, Send(Event("started", "b", second: 4)));
    }

    [Fact]
    public void Tools_are_independent_of_the_order_of_other_events()
    {
        Accepted(Event("started", "a", 1), Event("tool_start", "a", 4, "x"), Event("tool_start", "a", 2, "y"));
        Assert.Equal(2, order.RunningTools);
        Accepted(Event("tool_end", "a", 3, "x"));
        Assert.Equal(1, order.RunningTools);
        Assert.Equal(Refusal.OutOfOrder, Send(Event("work", "a", 4)));
    }

    [Fact]
    public void A_tool_starts_and_ends_once()
    {
        Accepted(Event("tool_start", tool: "x"));
        Assert.Equal(Refusal.ToolAlreadyRunning, Send(Event("tool_start", tool: "x")));
        Accepted(Event("tool_end", tool: "x"));
        Assert.Equal(Refusal.ToolAlreadyFinished, Send(Event("tool_end", tool: "x")));
        Assert.Equal(Refusal.ToolAlreadyFinished, Send(Event("tool_start", tool: "x")));
    }

    [Fact]
    public void An_end_that_overtakes_its_start_wins()
    {
        Accepted(Event("tool_end", tool: "x"));
        Assert.Equal(Refusal.ToolAlreadyFinished, Send(Event("tool_start", tool: "x")));
        Assert.Equal(0, order.RunningTools);
    }

    [Fact]
    public void A_failed_tool_leaves_the_turn_running_but_a_plain_failure_ends_it()
    {
        Accepted(Event("tool_start", tool: "x"), Event("tool_start", tool: "y"), Event("error", tool: "x"));
        Assert.Equal((1, false), (order.RunningTools, order.TurnFinished));
        Accepted(Event("error"));
        Assert.Equal((0, true), (order.RunningTools, order.TurnFinished));
    }

    [Fact]
    public void A_long_turn_may_use_any_number_of_tools()
    {
        for (int i = 0; i < 1000; i++) Accepted(Event("tool_start", tool: $"{i}"), Event("tool_end", tool: $"{i}"));
        Assert.Equal(0, order.RunningTools);
    }

    [Fact]
    public void A_new_turn_forgets_the_tools_of_the_last()
    {
        Accepted(Event("tool_start", tool: "x"), Event("started"));
        Assert.Equal(0, order.RunningTools);
        Accepted(Event("tool_start", tool: "x"));
    }
}
