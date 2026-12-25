using System.Text.Json;
using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Http;

/// <summary>Understands the payloads one Agent sends on its own, without a sender translating them.</summary>
internal abstract class NativeAdapter(string agentKey)
{
    static readonly NativeAdapter[] All = [new ClaudeCodeAdapter(), new OpenCodeAdapter()];

    public string AgentKey => agentKey;
    public static NativeAdapter? Find(string name) => Array.Find(All, adapter => adapter.AgentKey == AgentCatalog.Normalize(name));

    public abstract string SessionIdOf(JsonElement body);
    /// <summary>The Agent's own name of the event.</summary>
    public abstract string EventNameOf(JsonElement body);
    /// <returns>Null for events that do not concern At-Pet.</returns>
    public abstract EventMeaning? Interpret(JsonElement body);
    /// <summary>Adds what the Agent expresses differently from the common event fields.</summary>
    public virtual AgentEvent Complete(AgentEvent e, JsonElement body) => e with
    {
        RunId = e.RunId != "" ? e.RunId : body.Text("prompt_id"),
        ToolCallId = e.ToolCallId != "" ? e.ToolCallId : body.Text("tool_use_id")
    };
}

/// <summary>
/// HTTP hooks of Claude Code, https://code.claude.com/docs/en/hooks. The response body is the hook's output:
/// an empty object has no opinion and leaves everything to Claude Code.
/// </summary>
internal sealed class ClaudeCodeAdapter() : NativeAdapter("claudecode")
{
    public override string EventNameOf(JsonElement body) => body.Text("hook_event_name");

    public override string SessionIdOf(JsonElement body)
    {
        string session = body.Text("session_id");
        return session != "" && EventNameOf(body).StartsWith("Subagent", StringComparison.Ordinal)
            && body.Text("agent_id") is { Length: > 0 } subagent ? $"{session}:{subagent}" : session;
    }

    public override EventMeaning? Interpret(JsonElement body) => EventNameOf(body) switch
    {
        // Without its id it would be taken for the session it works for.
        "SubagentStart" or "SubagentStop" when body.Text("agent_id") == "" => null,
        "SessionStart" => EventMeaning.Connected,
        "UserPromptSubmit" or "SubagentStart" => EventMeaning.TurnStarted,
        "PreToolUse" => EventMeaning.ToolStarted,
        "PostToolUse" => EventMeaning.ToolEnded,
        // This marks an aborted tool, after which the turn goes on. When the user stops the turn, Interrupt says so.
        "PostToolUseFailure" => body.IsTrue("is_interrupt") ? EventMeaning.ToolEnded : EventMeaning.ToolFailed,
        "Stop" => EventMeaning.Completed,
        "StopFailure" => EventMeaning.Failed,
        "Interrupt" => EventMeaning.Cancelled,
        // A subagent has finished, not the task. Claude Code also sends this for helpers that never started.
        "SessionEnd" or "SubagentStop" => EventMeaning.SessionEnded,
        _ => null
    };

    public override AgentEvent Complete(AgentEvent e, JsonElement body)
    {
        e = base.Complete(e, body);
        string session = body.Text("session_id");
        return e with
        {
            // Several matching hooks may report the same moment; this makes them one event.
            EventId = e.EventId == "" && e.RunId != "" ? $"{e.RunId}\n{EventNameOf(body)}\n{e.ToolCallId}" : e.EventId,
            ParentSessionId = e.SessionId != session ? session.Truncate(EventReader.MaxIdLength) : e.ParentSessionId,
            Message = e.Meaning.Animation == "error" ? body.TextOrJson("error").Truncate(180) : e.Message
        };
    }
}

/// <summary>Events of integrations/opencode/at-pet.ts.</summary>
internal sealed class OpenCodeAdapter() : NativeAdapter("opencode")
{
    public override string SessionIdOf(JsonElement body) => body.Text("sessionID");
    public override string EventNameOf(JsonElement body) => body.Text("sourceEvent");

    public override EventMeaning? Interpret(JsonElement body) => (EventNameOf(body), body.Text("statusType")) switch
    {
        ("session.created", _) => EventMeaning.Connected,
        ("session.deleted", _) => EventMeaning.SessionEnded,
        ("session.execution.started", _) => EventMeaning.TurnStarted,
        ("session.status", "busy" or "retry") => EventMeaning.Thinking,
        ("session.execution.succeeded" or "session.idle", _) or ("session.status", "idle") => EventMeaning.Completed,
        ("session.execution.interrupted", _) or ("session.error", "MessageAbortedError") => EventMeaning.Cancelled,
        ("session.execution.failed" or "session.error", _) => EventMeaning.Failed,
        ("tool.execute.before", _) => EventMeaning.ToolStarted,
        ("tool.execute.after", "error") => EventMeaning.ToolFailed,
        ("tool.execute.after", _) => EventMeaning.ToolEnded,
        _ => null
    };
}
