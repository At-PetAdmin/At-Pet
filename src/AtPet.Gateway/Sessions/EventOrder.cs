namespace AtPet.Gateway.Sessions;

/// <summary>Why an event was acknowledged but ignored.</summary>
internal enum Refusal
{
    DuplicateEvent, RetiredRun, RunOmitted, RunChangedWithoutStart, FinishedRunRestarted, SessionClosed,
    TurnFinished, OrderingOmitted, OutOfOrder, ToolAlreadyFinished, ToolAlreadyRunning,
    FromTheFuture, TooManySessions
}

/// <summary>
/// The ordering rules of one session. HTTP requests overtake each other and are retried, so an event only
/// counts when it can still belong to the story told so far. See "Events" in docs/local-api.md.
/// </summary>
internal sealed class EventOrder
{
    readonly RecentSet events = new(256), retiredRuns = new(64), runningTools = new(256), finishedTools = new(256);
    string run = "";
    long? sequence;
    DateTimeOffset? occurred;
    bool hasEvents, sessionClosed;

    public bool TurnFinished { get; private set; }
    public int RunningTools => runningTools.Count;

    /// <returns>Null when the event may be applied.</returns>
    public Refusal? Check(AgentEvent e) =>
        events.Contains(e.EventId) ? Refusal.DuplicateEvent
        : retiredRuns.Contains(e.RunId) ? Refusal.RetiredRun
        : OmitsRun(e) ? Refusal.RunOmitted
        : ChangesRunWithoutStart(e) ? Refusal.RunChangedWithoutStart
        : RestartsFinishedRun(e) ? Refusal.FinishedRunRestarted
        : TouchesClosedSession(e) ? Refusal.SessionClosed
        : ContinuesFinishedTurn(e) ? Refusal.TurnFinished
        : OmitsOrdering(e) ? Refusal.OrderingOmitted
        : IsLate(e) ? Refusal.OutOfOrder
        : CheckTool(e);

    public void Apply(AgentEvent e)
    {
        if (IsNewRun(e))
        {
            retiredRuns.Add(run);
            run = e.RunId;
            sequence = null;
        }
        if (e.StartsTurn)
        {
            TurnFinished = sessionClosed = false;
            runningTools.Clear();
            finishedTools.Clear();
        }
        switch (e.Meaning.Phase)
        {
            case EventPhase.ToolStart:
                runningTools.Add(e.ToolCallId);
                break;
            case EventPhase.ToolEnd or EventPhase.Failure:
                runningTools.Remove(e.ToolCallId);
                finishedTools.Add(e.ToolCallId);
                break;
            case EventPhase.SessionEnd:
                sessionClosed = true;
                break;
        }
        if (e.EndsTurn)
        {
            TurnFinished = true;
            runningTools.Clear();
        }
        events.Add(e.EventId);
        if (sequence is null || e.Sequence > sequence) sequence = e.Sequence;
        if (occurred is null || e.OccurredAt > occurred) occurred = e.OccurredAt;
        hasEvents = true;
    }

    /// <summary>The user refused a tool, and Agents do not report the end of a tool that never ran.</summary>
    public void ForgetTools() => runningTools.Clear();

    /// <summary>The clock was set back, so everything that comes now is older than what was applied before.</summary>
    public void ForgetTime() => occurred = null;

    /// <summary>When the user opens an ended session again, there is nothing yet that the Agent could name.</summary>
    bool IsNewRun(AgentEvent e) => e.RunId != run && (e.RunId != "" || sessionClosed && e.StartsTurn && IsStrictlyNewer(e));

    /// <summary>A sender that names its runs cannot get around their order by leaving the name out.</summary>
    bool OmitsRun(AgentEvent e) => run != "" && e.RunId == "" && !IsNewRun(e);

    bool ChangesRunWithoutStart(AgentEvent e) => hasEvents && IsNewRun(e) && !e.StartsTurn;

    bool RestartsFinishedRun(AgentEvent e) => TurnFinished && e.StartsTurn && run != "" && !IsNewRun(e);

    /// <summary>Only a new run or a strictly newer timestamp proves that a start is not a late one.</summary>
    bool TouchesClosedSession(AgentEvent e) => sessionClosed && !(e.StartsTurn && (IsNewRun(e) || IsStrictlyNewer(e)));

    bool ContinuesFinishedTurn(AgentEvent e) =>
        TurnFinished && !e.StartsTurn && e.Meaning.Phase is not (EventPhase.Idle or EventPhase.SessionEnd);

    /// <summary>Within a run, numbers and timestamps stay once they have been used.</summary>
    bool OmitsOrdering(AgentEvent e) =>
        !IsNewRun(e) && (sequence is not null && e.Sequence is null || occurred is not null && e.OccurredAt is null);

    bool IsLate(AgentEvent e) =>
        !IsIndependentTool(e) && (e.OccurredAt < occurred || !IsNewRun(e) && e.Sequence <= sequence);

    /// <summary>Concurrent tools report in any order, so only their own identity counts.</summary>
    bool IsIndependentTool(AgentEvent e) => e.ToolCallId != "" && !e.StartsTurn && !IsNewRun(e)
        && e.Meaning.Phase is EventPhase.ToolStart or EventPhase.ToolEnd or EventPhase.Failure;

    bool IsStrictlyNewer(AgentEvent e) => e.OccurredAt is not null && (occurred is null || e.OccurredAt > occurred);

    /// <summary>A start that arrives after its end must not revive the tool. A new turn begins with no tools.</summary>
    Refusal? CheckTool(AgentEvent e) => e.StartsTurn ? null : e.Meaning.Phase switch
    {
        EventPhase.ToolStart or EventPhase.ToolEnd or EventPhase.Failure when finishedTools.Contains(e.ToolCallId)
            => Refusal.ToolAlreadyFinished,
        EventPhase.ToolStart when runningTools.Contains(e.ToolCallId) => Refusal.ToolAlreadyRunning,
        _ => null
    };
}
