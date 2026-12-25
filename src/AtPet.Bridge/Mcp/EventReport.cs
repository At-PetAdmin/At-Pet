using System.Collections.Immutable;
using System.Text.Json;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Mcp;

/// <summary>Checked arguments of the report_agent_event tool.</summary>
internal sealed record EventReport(string Event, string SessionId, string? AgentApp, string? ToolName,
    string? RunId, double? Sequence, string? EventId, string? ToolCallId)
{
    public static ImmutableArray<string> Events { get; } =
        ["started", "thinking", "work", "review", "tool_start", "tool_end", "tool_failed", "completed", "cancelled", "error", "idle", "session_end"];

    /// <exception cref="FormatException">An argument breaks the schema. The message names it.</exception>
    public static EventReport Parse(IDictionary<string, JsonElement> arguments)
    {
        string name = Text("event", int.MaxValue, trim: false) ?? "";
        if (!Events.Contains(name)) throw new FormatException("event must be one of " + string.Join(", ", Events) + ".");
        return new(name,
            Text("sessionId", 256, trim: true) ?? throw new FormatException("sessionId is required."),
            Text("agentApp", 64, trim: true),
            Text("toolName", 160, trim: true),
            Text("runId", 256, trim: false),
            Sequence(),
            Text("eventId", 256, trim: false),
            Text("toolCallId", 256, trim: false));

        string? Text(string key, int limit, bool trim)
        {
            if (!arguments.TryGetValue(key, out var argument)) return null;
            if (argument.ValueKind != JsonValueKind.String) throw new FormatException($"{key} must be a string.");
            string text = trim ? JsText.Trim(argument.GetString()!) : argument.GetString()!;
            return text.Length is 0 || text.Length > limit
                ? throw new FormatException($"{key} must have 1 to {limit} characters.") : text;
        }

        double? Sequence()
        {
            if (!arguments.TryGetValue("sequence", out var argument)) return null;
            return argument.ValueKind == JsonValueKind.Number && argument.TryGetDouble(out double number)
                && double.IsInteger(number) && number is >= 0 and <= JsText.MaximumSafeInteger
                ? number : throw new FormatException("sequence must be an integer from 0 to 9007199254740991.");
        }
    }

    public JsObject ToBody(string agentApp, DateTimeOffset now)
    {
        var body = new JsObject
        {
            ["sessionId"] = SessionId,
            ["agentApp"] = agentApp,
            ["event"] = Event,
            ["eventId"] = EventId ?? Guid.NewGuid().ToString(),
            ["occurredAt"] = JsText.Timestamp(now)
        };
        if (RunId != null) body["runId"] = RunId;
        if (Sequence is { } sequence) body["sequence"] = sequence;
        if (ToolCallId != null) body["toolCallId"] = ToolCallId;
        if (ToolName != null)
        {
            body["toolName"] = ToolName;
            if (Event == "tool_start") body["message"] = ToolName;
        }
        return body;
    }
}
