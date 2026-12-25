using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace AtPet.Bridge.Mcp;

/// <summary>The two tools as clients see them. <see cref="EventReport"/> enforces what the schema promises.</summary>
internal static class ToolCatalog
{
    public const string CheckConnectionName = "check_at_pet_connection";
    public const string ReportEventName = "report_agent_event";

    public static Tool CheckConnection { get; } = new()
    {
        Name = CheckConnectionName,
        Title = "Check At-Pet connection",
        Description = "Check whether the local At-Pet HTTP API is responding.",
        InputSchema = Schema("""
            {
              "type": "object",
              "properties": {},
              "additionalProperties": false,
              "$schema": "http://json-schema.org/draft-07/schema#"
            }
            """)
    };

    public static Tool ReportEvent { get; } = new()
    {
        Name = ReportEventName,
        Title = "Report an Agent event to At-Pet",
        Description = "Report one lifecycle event to At-Pet. Reuse the same sessionId for every event in the current Agent "
            + "conversation. This tool only sends the event you explicitly provide; it does not monitor the Agent automatically.",
        InputSchema = Schema($$"""
            {
              "type": "object",
              "properties": {
                "event": {
                  "type": "string",
                  "enum": ["{{string.Join("\", \"", EventReport.Events)}}"],
                  "description": "Lifecycle event to report. The work goes on after tool_failed; error ends it."
                },
                "sessionId": {
                  "type": "string", "minLength": 1, "maxLength": 256,
                  "description": "Stable identifier for this Agent conversation."
                },
                "agentApp": {
                  "type": "string", "minLength": 1, "maxLength": 64,
                  "description": "Optional source label; defaults to AT_PET_AGENT_APP or external."
                },
                "toolName": {
                  "type": "string", "minLength": 1, "maxLength": 160,
                  "description": "Optional tool name for tool_start, tool_end or tool_failed. Do not include tool arguments or results."
                },
                "runId": { "type": "string", "minLength": 1, "maxLength": 256 },
                "sequence": { "type": "integer", "minimum": 0, "maximum": 9007199254740991 },
                "eventId": { "type": "string", "minLength": 1, "maxLength": 256 },
                "toolCallId": { "type": "string", "minLength": 1, "maxLength": 256 }
              },
              "required": ["event", "sessionId"],
              "additionalProperties": false,
              "$schema": "http://json-schema.org/draft-07/schema#"
            }
            """)
    };

    static JsonElement Schema(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
