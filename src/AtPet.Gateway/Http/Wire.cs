using System.Collections.Immutable;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AtPet.Gateway.Prompts;
using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Http;

internal sealed record HealthBody(bool Ok, bool AuthenticationRequired);
internal sealed record GatewayStatusBody(bool Enabled, bool PermissionForwardingEnabled);
internal sealed record AcceptedBody(bool Accepted);
internal sealed record ErrorBody(string Error, bool Accepted = false);
/// <summary>Errors about one prompt say nothing about acceptance.</summary>
internal sealed record PromptErrorBody(string Error);
internal sealed record PromptAcceptedBody(bool Accepted, string RequestId, PromptStatus Status);
internal sealed record PromptCancelledBody(bool Cancelled);
internal sealed record PromptStatusBody(string RequestId, PromptStatus Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Answer);

/// <summary>Output of a Claude Code hook. Without a decision it serializes to <c>{}</c>.</summary>
internal sealed record HookBody(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HookOutput? HookSpecificOutput = null);
internal sealed record HookOutput(string HookEventName, HookDecision Decision);
internal sealed record HookDecision(string Behavior);

/// <summary>GET /state and every message of GET /events.</summary>
internal sealed record StateBody(ImmutableArray<PetPresence> Pets, bool AgentGatewayEnabled, bool PermissionForwardingEnabled,
    ImmutableArray<AgentSession> Sessions, ImmutableArray<TaskResult> RecentResults, ImmutableArray<PromptBody> PendingRequests,
    ImmutableArray<AgentSourceBody> AgentSources)
{
    static readonly string CurrentVersion = typeof(StateBody).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    static readonly ImmutableArray<string> AllAgents = [.. AgentCatalog.All.Select(agent => agent.DisplayName)];

    public string App => "At-Pet";
    public string Version => CurrentVersion;
    public ImmutableArray<string> SupportedAgentApps => AllAgents;
}

/// <summary>A prompt under the names senders and dashboards have always used.</summary>
internal sealed record PromptBody(string RequestId, string ClientId, string AgentApp, string SessionId, string Animation,
    string ToolName, string Title, string Description, string Header, string Question, ImmutableArray<string> Choices,
    DateTimeOffset UpdatedAt, string Message)
{
    public static PromptBody From(AgentPrompt prompt) => new(prompt.RequestId, prompt.ClientId, prompt.AgentApp, prompt.SessionId,
        prompt.Kind == PromptKind.Question ? "question" : "permission", prompt.ToolName, prompt.Title, prompt.Description,
        prompt.Header, prompt.Question, prompt.Choices, prompt.CreatedAt, prompt.Message);
}

internal sealed record AgentSourceBody(string Key, string DisplayName, string MonitorType, string Integration,
    string? NativeEndpoint, AgentConnection Connection)
{
    public static AgentSourceBody From(AgentProfile profile, AgentConnection connection) => new(profile.Key, profile.DisplayName,
        profile.Key switch { "claudecode" => "claude_code_http_hooks", "opencode" => "opencode_v2_plugin", _ => "external_http_api" },
        profile switch
        {
            { HasNativeAdapter: true } => "built_in_adapter",
            { Setup: SetupKind.External } => "external_required",
            _ => "bridge_profile"
        },
        profile.HasNativeAdapter ? "/agent-event/" + profile.Key : null, connection);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(HealthBody))]
[JsonSerializable(typeof(GatewayStatusBody))]
[JsonSerializable(typeof(AcceptedBody))]
[JsonSerializable(typeof(ErrorBody))]
[JsonSerializable(typeof(PromptErrorBody))]
[JsonSerializable(typeof(PromptAcceptedBody))]
[JsonSerializable(typeof(PromptCancelledBody))]
[JsonSerializable(typeof(PromptStatusBody))]
[JsonSerializable(typeof(HookBody))]
[JsonSerializable(typeof(StateBody))]
internal sealed partial class WireJson : JsonSerializerContext
{
    /// <summary>The output is never embedded in HTML, so readable text stays readable.</summary>
    public static WireJson Readable { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });
}
