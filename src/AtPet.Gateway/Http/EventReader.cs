using System.Text.Json;
using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Http;

internal static class EventReader
{
    public const int MaxIdLength = 256;
    /// <summary>Largest integer a JavaScript sender can represent exactly.</summary>
    const long MaxSequence = 9007199254740991;

    /// <returns>Null when the ordering metadata is malformed. Guessing an order would be worse than ignoring the event.</returns>
    public static AgentEvent? Read(JsonElement body, string agentApp, string sessionId, EventMeaning meaning, NativeAdapter? native = null)
    {
        if (!HasValidId(body, "runId") || !HasValidId(body, "eventId") || !HasValidId(body, "toolCallId")
            || !TryReadSequence(body, out long? sequence) || !TryReadTime(body, out var occurredAt)) return null;
        string message = body.Text("message", "statusMessage");
        if (message == "" && meaning.Phase == EventPhase.ToolStart) message = body.Text("toolName", "tool_name", "tool");
        var e = new AgentEvent(agentApp, sessionId, meaning)
        {
            RunId = body.Text("runId"),
            EventId = body.Text("eventId"),
            ToolCallId = body.Text("toolCallId"),
            Sequence = sequence,
            OccurredAt = occurredAt,
            TurnStartFlag = body.IsTrue("turnStart"),
            ParentSessionId = body.Text("parentSessionId", "parent_session_id", "parentID", "parentSessionID").Truncate(MaxIdLength),
            IsSubagent = body.IsTrue("isSubagent") || body.IsTrue("subagent"),
            Message = message.Truncate(180),
            Model = body.Text("model").Truncate(120),
            Source = body.Text("source").Truncate(40)
        };
        if (native is not null) e = native.Complete(e, body);
        // A number only has a meaning within a run.
        bool valid = e.RunId.Length <= MaxIdLength && e.ToolCallId.Length <= MaxIdLength && (sequence is null || e.RunId != "");
        return valid ? e : null;
    }

    static bool HasValidId(JsonElement body, string name) => !body.TryGetProperty(name, out var value)
        || value.ValueKind == JsonValueKind.String && value.GetString()!.Length <= MaxIdLength;

    static bool TryReadSequence(JsonElement body, out long? sequence)
    {
        sequence = null;
        if (!body.TryGetProperty("sequence", out var value)) return true;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number) || number is < 0 or > MaxSequence) return false;
        sequence = number;
        return true;
    }

    static bool TryReadTime(JsonElement body, out DateTimeOffset? time)
    {
        time = null;
        if (!body.TryGetProperty("occurredAt", out var value)) return true;
        if (value.ValueKind != JsonValueKind.String || !value.TryGetDateTimeOffset(out var parsed)) return false;
        time = parsed;
        return true;
    }
}
