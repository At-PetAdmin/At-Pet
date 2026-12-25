using System.Text.Json;
using AtPet.Gateway.Prompts;
using AtPet.Gateway.Security;
using AtPet.Gateway.Sessions;
using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

/// <summary>What Agents send: events and requests for a decision.</summary>
/// <param name="stopping">Lets waiting hooks go when the gateway stops.</param>
internal sealed class AgentEndpoints(GatewayState state, TimeProvider time, CancellationToken stopping)
{
    public ApiResponse SubmitEvent(ApiClient client, JsonElement body)
    {
        string agent = AgentOf(client, body), session = body.Text("sessionId"), name = body.Text("event");
        if (!client.MayActFor(agent)) return ApiResponse.Error(403, "agent not owned");
        if (!state.Policy.Enabled) return ApiResponse.Error(409, "agent_gateway_disabled");
        if (IsTooLong(agent, session, name)) return ApiResponse.Error(400, "identifier too long");
        if (session == "" || name == "") return ApiResponse.Error(400, "sessionId and event required");
        // An event that comes too late is no error of the sender, so it gets the same answer.
        if (EventReader.Read(body, agent, session, EventMeaning.Of(name)) is { } e) state.Accept(client.Id, e);
        return ApiResponse.Accepted;
    }

    public ApiResponse SubmitPrompt(ApiClient client, PromptKind kind, JsonElement body)
    {
        string agent = AgentOf(client, body), session = body.Text("sessionId"), tool = body.Text("toolName", "tool", "permission");
        if (!client.MayActFor(agent)) return ApiResponse.Error(403, "agent not owned");
        if (!state.Policy.Enabled) return ApiResponse.Error(409, "agent_gateway_disabled");
        if (IsTooLong(agent, session, body.Text("event"))) return ApiResponse.Error(400, "identifier too long");
        if (kind == PromptKind.Permission && !state.Policy.AcceptsPermissions) return ApiResponse.Error(409, "permission_forwarding_disabled");
        bool complete = agent != "" && (kind == PromptKind.Permission ? tool != "" && session != "" : body.Text("question") != "");
        if (!complete) return ApiResponse.Error(400, "missing prompt fields");
        var prompt = PromptReader.Read(body, kind, client.Id, agent, session, tool, body.Text("description", "command", "input"), time.GetUtcNow());
        return state.Submit(prompt, heldByHook: false) is null
            ? ApiResponse.Error(429, "too many pending requests")
            : new(StatusCodes.Status202Accepted, new PromptAcceptedBody(true, prompt.RequestId, PromptStatus.Pending));
    }

    public async Task<ApiResponse> SubmitNativeAsync(HttpContext context, ApiClient client, string agent, JsonElement body)
    {
        if (NativeAdapter.Find(agent) is not { } native) return ApiResponse.Error(404, "unknown agent adapter");
        if (!client.MayActFor(native.AgentKey)) return ApiResponse.Error(403, "agent not owned");
        // The answer to a Claude Code hook controls Claude Code, so it must not carry anything but a decision.
        bool isHook = native is ClaudeCodeAdapter;
        var acknowledged = isHook ? ApiResponse.NoOpinion : ApiResponse.Accepted;
        if (!state.Policy.Enabled) return isHook ? ApiResponse.NoOpinion : ApiResponse.Error(409, "agent_gateway_disabled");
        string session = native.SessionIdOf(body);
        if (session == "" || native.EventNameOf(body) == "") return ApiResponse.Error(400, "invalid native event");
        bool asksPermission = isHook && native.EventNameOf(body) == "PermissionRequest";
        if (!asksPermission && native.Interpret(body) is null) return acknowledged;
        if (session.Length > EventReader.MaxIdLength) return ApiResponse.Error(400, "identifier too long");
        if (asksPermission) return await RelayPermissionAsync(context, client, session, body).ConfigureAwait(false);
        if (EventReader.Read(body, native.AgentKey, session, native.Interpret(body)!.Value, native) is { } e) state.Accept(client.Id, e);
        return acknowledged;
    }

    /// <summary>Claude Code waits on this request until the user decides.</summary>
    async Task<ApiResponse> RelayPermissionAsync(HttpContext context, ApiClient client, string session, JsonElement body)
    {
        if (!state.Policy.AcceptsPermissions) return ApiResponse.NoOpinion;
        string tool = body.Text("tool_name");
        if (tool == "") return ApiResponse.Error(400, "missing prompt fields");
        var prompt = PromptReader.Read(body, PromptKind.Permission, client.Id, "claudecode", session, tool,
            body.TextOrJson("tool_input"), time.GetUtcNow());
        if (state.Submit(prompt, heldByHook: true) is not { } entry) return ApiResponse.Error(429, "too many pending requests");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping);
        try
        {
            return await entry.Outcome.WaitAsync(PromptQueue.Lifetime, time, cancel.Token).ConfigureAwait(false) switch
            {
                PromptStatus.AllowedOnce => Decision("allow"),
                PromptStatus.Denied => Decision("deny"),
                _ => ApiResponse.Error(408, "request expired")
            };
        }
        catch (TimeoutException) { return ApiResponse.Error(408, "request expired"); }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested) { return ApiResponse.NoOpinion; }
        finally { state.Release(prompt.RequestId); }

        static ApiResponse Decision(string behavior) => ApiResponse.Ok(new HookBody(new("PermissionRequest", new(behavior))));
    }

    /// <summary>There is deliberately no route that decides a prompt: only the person at this computer can.</summary>
    public ApiResponse ReadPrompt(ApiClient client, PromptKind kind, string requestId, bool withdraw)
    {
        bool MayRead(AgentPrompt prompt) => prompt.Kind == kind && client.MayRead(prompt);
        if (withdraw)
        {
            return state.Cancel(MayRead, requestId) switch
            {
                null => NotFound(),
                { HeldByHook: true } => new(StatusCodes.Status409Conflict, new PromptErrorBody("Claude hook cannot be cancelled here")),
                // False when the user decided first; the sender then has to ignore its own cancellation.
                { Status: var status } => new(StatusCodes.Status202Accepted, new PromptCancelledBody(status == PromptStatus.Expired))
            };
        }
        return state.Collect(client.Id, MayRead, requestId) is { } entry
            ? ApiResponse.Ok(new PromptStatusBody(requestId, entry.Status, entry.Reply))
            : NotFound();

        static ApiResponse NotFound() => new(StatusCodes.Status404NotFound, new PromptErrorBody("request not found"));
    }

    /// <summary>Every key but the administrator's belongs to one Agent, so the name can be left out.</summary>
    static string AgentOf(ApiClient client, JsonElement body) =>
        body.Text("agentApp") is { Length: > 0 } agent ? agent : client.IsAdministrator ? "" : client.AgentKey;

    static bool IsTooLong(string agent, string session, string eventName) =>
        session.Length > EventReader.MaxIdLength || agent.Length > 128 || eventName.Length > 256;
}
