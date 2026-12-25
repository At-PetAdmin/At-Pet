using System.Collections.Frozen;

namespace AtPet.Gateway.Sessions;

internal enum EventPhase { Progress, TurnStart, ToolStart, ToolEnd, Failure, TurnEnd, Idle, SessionEnd }

/// <summary>What an event does to its session, independent of how the Agent spells it.</summary>
/// <param name="Animation">Empty when the event only shows that the Agent is alive.</param>
internal readonly record struct EventMeaning(EventPhase Phase, string Animation)
{
    /// <summary>The Agent was opened, but nobody has asked it for anything yet.</summary>
    public static EventMeaning Connected { get; } = new(EventPhase.TurnStart, "");
    public static EventMeaning TurnStarted { get; } = new(EventPhase.TurnStart, "thinking");
    public static EventMeaning Thinking { get; } = new(EventPhase.Progress, "thinking");
    public static EventMeaning ToolStarted { get; } = new(EventPhase.ToolStart, "tool");
    public static EventMeaning ToolEnded { get; } = new(EventPhase.ToolEnd, "thinking");
    /// <summary>Unlike <see cref="Failed"/>, this never ends the turn. Some Agents do not say which tool it was.</summary>
    public static EventMeaning ToolFailed { get; } = new(EventPhase.ToolEnd, "error");
    /// <summary>The user said no to a tool. The Agent learns of it and goes on.</summary>
    public static EventMeaning Refused { get; } = new(EventPhase.ToolEnd, "cancelled");
    public static EventMeaning Failed { get; } = new(EventPhase.Failure, "error");
    public static EventMeaning Completed { get; } = new(EventPhase.TurnEnd, "done");
    public static EventMeaning Cancelled { get; } = new(EventPhase.TurnEnd, "cancelled");
    public static EventMeaning Idle { get; } = new(EventPhase.Idle, "idle");
    public static EventMeaning SessionEnded { get; } = new(EventPhase.SessionEnd, "idle");

    static readonly FrozenDictionary<string, EventMeaning> Vocabulary = new (EventMeaning Meaning, string[] Names)[]
    {
        (Connected, ["connected"]),
        // "sessionstart" is how senders of the API begin their work. The hook of that name is mapped to "connected".
        (TurnStarted, ["started", "sessionstart", "sessionstarted", "turnstart", "turnstarted", "userpromptsubmit"]),
        (Thinking, ["thinking", "modelthinking", "assistantmessage", "permissionapproved", "approvalapproved"]),
        (ToolStarted, ["toolstart", "pretooluse", "toolcall"]),
        (new(EventPhase.Progress, "tool"), ["tool", "tooluse", "toolrunning"]),
        (ToolEnded, ["toolend", "toolcomplete", "toolcompleted", "posttooluse"]),
        (ToolFailed, ["toolfailed"]),
        (Refused, ["permissiondenied", "approvaldenied"]),
        (new(EventPhase.Progress, "permission"),
            ["permission", "permissionrequest", "permissionrequested", "approvalrequest", "approvalrequested"]),
        (new(EventPhase.Progress, "work"), ["work"]),
        (new(EventPhase.Progress, "review"), ["review", "reflection"]),
        (Completed, ["completed", "completion", "done", "stop", "turncomplete", "agentturncomplete"]),
        (Cancelled, ["cancelled", "canceled", "aborted", "interrupt", "interrupted"]),
        (Failed, ["error", "failed", "exception", "apierror"]),
        (Idle, ["idle"]),
        (SessionEnded, ["sessionend", "sessionended", "disconnect", "disconnected"])
    }
    .SelectMany(entry => entry.Names, (entry, name) => (name, entry.Meaning))
    .ToFrozenDictionary(pair => pair.name, pair => pair.Meaning);

    /// <summary>Case and punctuation do not matter. An unknown name counts as progress without an animation.</summary>
    public static EventMeaning Of(string eventName) =>
        Vocabulary.TryGetValue(AgentCatalog.Token(eventName), out var meaning) ? meaning : new(EventPhase.Progress, "");
}
