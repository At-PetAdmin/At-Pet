using System.Security.Cryptography;
using System.Text;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Hooks;

/// <param name="ParentId">Empty unless this is a subagent.</param>
internal sealed record HookSession(string Id, bool IsSubagent, string ParentId);

/// <summary>Turns an Agent's hook into the event At-Pet understands, following the Agent's profile.</summary>
internal static class EventMapper
{
    static readonly string[] TurnStarts =
        ["sessionstart", "userpromptsubmit", "userpromptsubmitted", "userprompt", "turnstart", "turnstarted", "subagentstart", "sessioncreated"];

    /// <summary>The normalized hook name, or an empty string when nobody names one.</summary>
    public static string ResolveHook(AgentProfile profile, HookPayload payload, string argument) => argument != ""
        ? JsText.Normalize(argument)
        : profile.HookPaths.Select(path => JsText.Normalize(payload.Get(path).ToText())).FirstOrDefault(name => name != "") ?? "";

    public static HookSession ResolveSession(AgentProfile profile, HookPayload payload, string hook, string workingDirectory)
    {
        string id = payload.First(profile.Paths("session", "session_id", "sessionId", "sessionID"));
        if (id == "")
        {
            string place = payload.First(profile.Paths("cwd", "cwd"));
            id = $"{profile.AgentApp}-{Hash(SHA1.HashData, place == "" ? workingDirectory : place)[..12]}";
        }

        var subagent = profile.Subagent;
        string parent = payload.First(AgentProfile.Strings(subagent["parentFrom"]));
        bool isSubagentHook = AgentProfile.Strings(subagent["hooks"]).Any(name => JsText.Normalize(name) == hook);
        bool isSubagent = parent != "" || isSubagentHook || payload.First(AgentProfile.Strings(subagent["flag"])) == "true";
        string own = isSubagentHook ? payload.First(AgentProfile.Strings(subagent["idFrom"])) : "";

        int limit = profile.Limit("sessionId", 256);
        return new(JsText.Cut(own == "" ? id : $"{id}:{own}", limit), isSubagent,
            isSubagent ? JsText.Cut(parent == "" ? id : parent, limit) : "");
    }

    /// <returns>Null when the profile has nothing to say about this hook.</returns>
    public static JsObject? Map(AgentProfile profile, HookPayload payload, string hook, string workingDirectory)
    {
        var rule = profile.Rules(hook).FirstOrDefault(rule => rule["enabled"] is not false && Matches(rule["when"], payload));
        if (rule == null || AgentProfile.Text(rule, "event") is not { } name) return null;

        var session = ResolveSession(profile, payload, hook, workingDirectory);
        var body = new JsObject
        {
            ["sessionId"] = session.Id,
            ["agentApp"] = profile.AgentApp,
            ["event"] = name,
            ["source"] = profile.Id
        };
        if (session.IsSubagent)
        {
            body["isSubagent"] = true;
            body["parentSessionId"] = session.ParentId;
        }
        if (rule["turnStart"] is true) body["turnStart"] = true;
        AddText("model", payload.First(profile.Paths("model", "model")), 120);
        AddText("toolName", payload.First(profile.ToolNamePaths), profile.Limit("toolName", 160));
        AddText("message", payload.First(MessagePaths(profile, rule)), profile.Limit("message", 180));
        return body;

        void AddText(string key, string text, int limit)
        {
            if (text != "") body[key] = JsText.Cut(text, limit);
        }
    }

    /// <summary>Adds what At-Pet needs to order and deduplicate events.</summary>
    public static void AddOrdering(JsObject body, HookPayload payload, string hook, DateTimeOffset now)
    {
        body["occurredAt"] = JsText.Timestamp(now);

        // The same hook can be configured twice, for the user and for the project. Deriving the id from what is
        // unique about the call lets At-Pet drop the second report.
        var prompt = payload["prompt_id"];
        List<JsValue> call = [prompt, hook, Pick("tool_use_id", "toolCallId") ?? "", body["sessionId"]];
        body["eventId"] = Id("event_id", "eventId")
            ?? (prompt.IsTruthy ? Hash(SHA256.HashData, JsonText.Write(call)) : Guid.NewGuid().ToString());
        if (Id("tool_use_id", "toolCallId", "callID", "call_id") is { } toolCall) body["toolCallId"] = toolCall;
        if (Id("runId", "run_id", "prompt_id") is { } run)
        {
            body["runId"] = run;
            if (payload["sequence"] is double number and >= 0 and <= JsText.MaximumSafeInteger && double.IsInteger(number))
                body["sequence"] = number;
        }
        if (TurnStarts.Contains(hook)) body["turnStart"] = true;

        JsValue? Pick(params ReadOnlySpan<string> keys)
        {
            foreach (string key in keys)
            {
                if (payload[key].IsTruthy) return payload[key];
            }
            return null;
        }

        string? Id(params ReadOnlySpan<string> keys) => Pick(keys) switch
        {
            string text => JsText.Cut(text, 256),
            double or bool => Pick(keys).ToString(),
            _ => null
        };
    }

    static string[] MessagePaths(AgentProfile profile, JsObject rule)
    {
        string[] own = AgentProfile.Strings(rule["messagePaths"]);
        return AgentProfile.Text(rule, "messageFrom") is { } key ? [.. profile.Paths(key), .. own]
            : rule["messagePaths"].IsTruthy ? own : profile.Paths("message");
    }

    static bool Matches(JsValue condition, HookPayload payload)
    {
        if (condition is not JsObject when || when["path"] is not string path) return true;
        string value = payload.Get(path).ToText();
        return (when["exists"] is not bool exists || exists == (value != ""))
            && (when["equals"] is null || when["equals"].ToText() == value)
            && (when["in"] is not List<JsValue> || AgentProfile.Strings(when["in"]).Contains(value))
            && (when["includes"] is not string part || value.Contains(part));
    }

    static string Hash(Func<byte[], byte[]> algorithm, string text) => Convert.ToHexStringLower(algorithm(Encoding.UTF8.GetBytes(text)));
}
