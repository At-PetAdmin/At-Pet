namespace AtPet.Gateway.Sessions;

/// <summary>One lifecycle event, validated but not yet checked against what the session already reported.</summary>
internal sealed record AgentEvent(string AgentApp, string SessionId, EventMeaning Meaning)
{
    /// <summary>The turn this event belongs to. Empty for senders that do not know.</summary>
    public string RunId { get; init; } = "";
    public string EventId { get; init; } = "";
    public string ToolCallId { get; init; } = "";
    /// <summary>Position within the run.</summary>
    public long? Sequence { get; init; }
    public DateTimeOffset? OccurredAt { get; init; }
    /// <summary>The sender marked this event as the start of a turn, whatever its name.</summary>
    public bool TurnStartFlag { get; init; }

    public string ParentSessionId { get; init; } = "";
    public bool IsSubagent { get; init; }
    public string Message { get; init; } = "";
    public string Model { get; init; } = "";
    public string Source { get; init; } = "";

    public bool StartsTurn => TurnStartFlag || Meaning.Phase == EventPhase.TurnStart;

    /// <summary>The failure of an identified tool leaves the turn running.</summary>
    public bool EndsTurn => Meaning.Phase is EventPhase.TurnEnd or EventPhase.SessionEnd
        || Meaning.Phase == EventPhase.Failure && ToolCallId == "";
}
