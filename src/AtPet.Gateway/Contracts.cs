using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace AtPet.Gateway;

/// <summary>Fixed for the lifetime of a running gateway.</summary>
/// <param name="Port">Loopback port; 0 picks a free one.</param>
public sealed record GatewayOptions(string CredentialsDirectory, int Port, bool RequireKey = true)
{
    /// <summary>AT_PET_PORT, which takes precedence over the saved port.</summary>
    public static int? PortOverride => int.TryParse(Environment.GetEnvironmentVariable("AT_PET_PORT"), out int port)
        && port is > 0 and <= 65535 ? port : null;
}

/// <summary>Can change while running, see <see cref="LocalGateway.Policy"/>.</summary>
public sealed record GatewayPolicy(bool Enabled = true, bool ForwardPermissions = true)
{
    public ImmutableHashSet<string> MutedAgents { get; init; } = [];
    [JsonIgnore] public bool AcceptsPermissions => Enabled && ForwardPermissions;
}

/// <summary>One Agent conversation as shown to the user and in GET /state.</summary>
public sealed record AgentSession(string ClientId, string AgentApp, string SessionId, string Animation,
    string Message, int ActiveToolCount, DateTimeOffset UpdatedAt, string Model, string Source,
    bool IsSubagent, string ParentSessionId)
{
    [JsonIgnore] public string AgentKey => AgentCatalog.Normalize(AgentApp);
    /// <summary>The turn is over. Only shown for a moment.</summary>
    [JsonIgnore] public bool IsFinished { get; init; }
    /// <summary>The user has just refused something. Only shown for a moment, then the Agent goes on.</summary>
    [JsonIgnore] public bool IsRefused { get; init; }
}

public sealed record TaskResult(string SessionId, string AgentApp, string Animation, string Message, DateTimeOffset UpdatedAt);

public enum PromptKind { Permission, Question }

/// <summary>Something an Agent is waiting for the user to decide.</summary>
public sealed record AgentPrompt(string RequestId, PromptKind Kind, string ClientId, string AgentApp, string SessionId,
    string ToolName, string Title, string Description, string Header, string Question,
    ImmutableArray<string> Choices, DateTimeOffset CreatedAt, bool IsDangerous)
{
    /// <summary>Of what the Agent has sent, which can be more than there is in <see cref="Description"/>.</summary>
    public int DescriptionLength { get; init; } = Description.Length;
    public string Message => Kind == PromptKind.Question ? Question : Description;
}

public sealed record AllowOnce;
public sealed record Refuse;
public sealed record Reply(string Text);

/// <summary>The user's decision. Refusing a question cancels it.</summary>
public union PromptAnswer(AllowOnce, Refuse, Reply);

/// <summary>Administrator commands received over HTTP.</summary>
public closed record PetCommand;
public sealed record AnimateCommand(string Animation) : PetCommand;
public sealed record SayCommand(string Text) : PetCommand;
public sealed record SummonCommand(string PetId) : PetCommand;
public sealed record SummonAllCommand : PetCommand;

/// <summary>A pet as reported by GET /state.</summary>
public sealed record PetPresence(string Id, string Name, string Animation, string Speech);

/// <summary>An immutable view for the client. Prompts are oldest first, results newest first.</summary>
public sealed record GatewaySnapshot(ImmutableArray<AgentSession> Sessions, ImmutableArray<AgentPrompt> Prompts,
    ImmutableArray<TaskResult> Results, ImmutableHashSet<string> ConnectedAgents)
{
    public static GatewaySnapshot Empty { get; } = new([], [], [], []);
    /// <summary>When each known Agent was last heard, also after its sessions have ended. The others were not heard yet.</summary>
    public ImmutableDictionary<string, DateTimeOffset> LastMessages { get; init; } = [];
}

public enum GatewayFailureReason { PortUnavailable, CredentialsUnusable, Unexpected }

public sealed record GatewayFailure(GatewayFailureReason Reason, int Port, Exception Error);

public union GatewayStart(LocalGateway, GatewayFailure);
