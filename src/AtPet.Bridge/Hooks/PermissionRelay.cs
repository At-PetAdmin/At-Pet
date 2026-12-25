using System.Net;
using AtPet.Bridge.Client;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Hooks;

/// <summary>Lets the user answer an Agent's permission request in At-Pet.</summary>
internal static class PermissionRelay
{
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    /// <summary>Just under the ten minutes after which At-Pet and the Agents give up.</summary>
    static readonly TimeSpan MaximumWait = TimeSpan.FromSeconds(590);

    /// <returns>True or false for the user's decision, null to leave the Agent to its own prompt.</returns>
    public static async Task<bool?> AskAsync(AgentProfile profile, HookPayload payload, string sessionId, AtPetClient client, TimeProvider time)
    {
        if (profile.Permission is not { } permission) return null;
        string toolName = JsText.Cut(payload.First(permission["toolName"].IsTruthy
            ? AgentProfile.Strings(permission["toolName"]) : ["tool_name", "toolName"]), 160);
        if (toolName == "") return null;

        string path = "";
        try
        {
            var accepted = await client.SendAsync(HttpMethod.Post, "/permission", new()
            {
                ["sessionId"] = sessionId,
                ["agentApp"] = profile.AgentApp,
                ["toolName"] = toolName,
                // All of it: At-Pet has to tell the user when it cannot show everything.
                ["description"] = payload.First(AgentProfile.Strings(permission["description"]))
            });
            if (!accepted.IsSuccess || accepted.Body["requestId"].ToText() is not { Length: > 0 } requestId) return null;
            path = "/permission/" + Uri.EscapeDataString(requestId);

            long started = time.GetTimestamp();
            while (time.GetElapsedTime(started) < MaximumWait)
            {
                // At once for the first time. From then on At-Pet notices when this process is gone.
                var reply = await client.SendAsync(HttpMethod.Get, path);
                if (reply.Status == HttpStatusCode.NotFound) return null;
                if (reply.IsSuccess && reply.Body["status"] is "allowed_once") return true;
                if (reply.IsSuccess && reply.Body["status"] is "denied") return false;
                await Task.Delay(PollInterval, time);
            }
        }
        catch (AtPetException)
        {
            // At-Pet went away. The Agent asks in its own way instead.
        }
        if (path != "") await WithdrawAsync(client, path);
        return null;
    }

    static async Task WithdrawAsync(AtPetClient client, string path)
    {
        try
        {
            await client.SendAsync(HttpMethod.Delete, path);
        }
        catch (AtPetException)
        {
            // Nothing left to clean up if At-Pet is gone.
        }
    }

    /// <summary>The decision in the form the Agent expects, or null when silence means the same.</summary>
    public static JsObject? Answer(AgentProfile profile, bool allow)
    {
        var response = profile.Permission?["response"] is JsObject section ? section : [];
        if (response[allow ? "allow" : "deny"] is not JsObject decision) return null;
        var output = new JsObject
        {
            ["hookEventName"] = AgentProfile.Text(response, "eventName") ?? "PermissionRequest",
            ["decision"] = decision
        };
        switch (AgentProfile.Text(response, "style"))
        {
            case "hookSpecificOutput":
                return new() { ["hookSpecificOutput"] = output };
            case "hookSpecificOutputAndPermissionDecision":
                output["permissionDecision"] = allow ? "allow" : "deny";
                return new() { ["hookSpecificOutput"] = output };
            case "permissionDecision":
                return new() { ["hookSpecificOutput"] = decision };
            default:
                return decision;
        }
    }
}
