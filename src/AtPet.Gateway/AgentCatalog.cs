using System.Collections.Frozen;
using System.Collections.Immutable;

namespace AtPet.Gateway;

/// <param name="Key">Normalized name, also the credential id.</param>
public sealed record Agent(string Key, string DisplayName);

public static class AgentCatalog
{
    /// <summary>What every hook system has. Without a hook for the end of a turn, the pet would never stop thinking.</summary>
    static readonly ImmutableArray<string> BasicEvents = ["UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop"];
    static readonly ImmutableArray<string> TurnEvents = ["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd"];
    static readonly ImmutableArray<string> SubagentEvents = ["SubagentStart", "SubagentStop"];

    /// <summary>In the order GET /state lists them.</summary>
    internal static ImmutableArray<AgentProfile> Profiles { get; } =
    [
        new("githubcopilot", "GitHub Copilot", SetupKind.Automatic)
        {
            BridgeProfile = "github-copilot", Format = HookFormat.Copilot, Commands = ["copilot"],
            HookEvents = ["sessionStart", "userPromptSubmitted", "preToolUse", "postToolUse", "postToolUseFailure", "errorOccurred", "agentStop", "sessionEnd"],
            Aliases = ["copilot", "githubcopilotchat", "vscodecopilot", "visualstudiocopilot", "jetbrainscopilot"]
        },
        new("zcode", "ZCode", SetupKind.Manual)
        {
            BridgeProfile = "zcode", Format = HookFormat.ZCode, HookEvents = [.. BasicEvents, "PostToolUseFailure", "PermissionRequest"],
            Aliases = ["zcodeassistant"]
        },
        new("kimicode", "Kimi Code", SetupKind.Manual)
        {
            BridgeProfile = "kimi-code", Format = HookFormat.Kimi,
            HookEvents = [.. BasicEvents, "PostToolUseFailure", "StopFailure", "Interrupt", "SessionEnd"],
            Commands = ["kimi"], Aliases = ["kimi", "kimicli", "kimicodecli"]
        },
        new("deepseekharness", "DeepSeek Harness", SetupKind.Manual)
        {
            BridgeProfile = "deepseek-harness", HookEvents = BasicEvents, Commands = ["dsh"], Aliases = ["deepseek", "deepseekcli"]
        },
        new("opencode", "OpenCode", SetupKind.Automatic) { Aliases = ["opencodeai"], HasNativeAdapter = true },
        new("antigravity", "Antigravity", SetupKind.External) { Commands = ["agy"] },
        new("commandcode", "Command Code", SetupKind.Automatic)
        {
            BridgeProfile = "command-code", HookEvents = ["SessionStart", "PreToolUse", "PostToolUse", "Stop"], Aliases = ["command"]
        },
        new("claudecode", "Claude Code", SetupKind.Automatic)
        {
            BridgeProfile = "claude-code",
            HookEvents = [.. TurnEvents, "PermissionRequest", "PostToolUseFailure", "StopFailure", "Interrupt", .. SubagentEvents],
            Commands = ["claude"], Aliases = ["claude", "claudecli"], HasNativeAdapter = true
        },
        new("openaicodex", "OpenAI Codex", SetupKind.Automatic)
        {
            BridgeProfile = "openai-codex", HookEvents = [.. TurnEvents, "PermissionRequest", "Interrupt"],
            Commands = ["codex"], Aliases = ["codex", "codexcli", "openaicli"]
        },
        new("geminicli", "Gemini CLI", SetupKind.External) { Commands = ["gemini"], Aliases = ["gemini", "googlegemini"] },
        new("grokbuild", "Grok Build", SetupKind.External) { Commands = ["grok"], Aliases = ["grok"] },
        new("mimocode", "Xiaomi MiMo Code", SetupKind.Automatic) { Commands = ["mimo"], Aliases = ["mimo"] },
        new("xiaomimimoagent", "Xiaomi MiMoAgent", SetupKind.Launcher) { Commands = ["mimoagent"], Aliases = ["mimoagent"] },
        new("windsurf", "Windsurf", SetupKind.External) { Aliases = ["codeium"] },
        new("workbuddy", "WorkBuddy", SetupKind.Automatic)
        {
            BridgeProfile = "workbuddy", HookEvents = TurnEvents, Commands = ["codebuddy", "workbuddy", "workbuddyai"],
            Aliases = ["codebuddy", "workbuddyai"]
        },
        new("penguinharness", "PenguinHarness", SetupKind.Manual)
        {
            BridgeProfile = "penguin-harness", Format = HookFormat.Script, Commands = ["penguin"], Aliases = ["penguin"]
        },
        new("trae", "Trae", SetupKind.Manual)
        {
            BridgeProfile = "trae", HookEvents = BasicEvents, Commands = ["trae", "traecn"], Aliases = ["traeai", "traesolo"]
        },
        new("qoder", "Qoder", SetupKind.Automatic)
        {
            BridgeProfile = "qoder", HookEvents = [.. TurnEvents, "PermissionRequest", "PostToolUseFailure", .. SubagentEvents],
            Commands = ["qoder", "qodercli", "qoderlauncher"], Aliases = ["qoderai"]
        },
        new("qodercn", "Qoder CN", SetupKind.Manual)
        {
            BridgeProfile = "qoder-cn", HookEvents = [.. BasicEvents, "PostToolUseFailure", "PermissionRequest"],
            Commands = ["qodercn", "lingma", "tongyilingma", "qodercnlauncher"],
            Aliases = ["lingma", "tongyilingma"]
        },
        new("qwencode", "Qwen Code", SetupKind.Automatic)
        {
            BridgeProfile = "qwen-code",
            HookEvents = [.. TurnEvents, "PermissionRequest", "PostToolUseFailure", "StopFailure", .. SubagentEvents],
            Commands = ["qwen"], Aliases = ["qwen", "qwencli", "qwencodecli"]
        }
    ];

    static readonly FrozenDictionary<string, AgentProfile> ByToken = Profiles
        .SelectMany(profile => profile.Aliases.Union([profile.Key, Token(profile.DisplayName)]), (profile, token) => (token, profile))
        .ToFrozenDictionary(pair => pair.token, pair => pair.profile);

    public static ImmutableArray<Agent> All { get; } = [.. Profiles.Select(profile => new Agent(profile.Key, profile.DisplayName))];

    /// <summary>Maps any spelling or alias to its key. Unknown names keep their own token.</summary>
    public static string Normalize(string name) => Token(name) is { Length: > 0 } token
        ? ByToken.GetValueOrDefault(token)?.Key ?? token
        : "external";

    public static string DisplayNameOf(string name) => ByToken.GetValueOrDefault(Token(name))?.DisplayName
        ?? (string.IsNullOrWhiteSpace(name) ? "external" : name.Truncate(64));

    internal static AgentProfile? Find(string agentKey) =>
        ByToken.GetValueOrDefault(agentKey) is { } profile && profile.Key == agentKey ? profile : null;

    /// <summary>Lower case letters and digits, so that "Claude-Code" and "claude_code" are the same name.</summary>
    internal static string Token(string name) => string.Concat(name.ToLowerInvariant().Where(char.IsLetterOrDigit));
}

/// <summary>How an Agent wants its hooks written down.</summary>
internal enum HookFormat
{
    /// <summary>The <c>hooks</c> object of Claude Code, see Setup/HookConfiguration.cs.</summary>
    Claude,
    Copilot, ZCode, Kimi,
    /// <summary>The Agent only runs Node scripts.</summary>
    Script
}

/// <summary>What At-Pet knows about an Agent beyond its name.</summary>
internal sealed record AgentProfile(string Key, string DisplayName, SetupKind Setup)
{
    public ImmutableArray<string> Aliases { get; init; } = [];
    /// <summary>Executable names that show the Agent is installed.</summary>
    public ImmutableArray<string> Commands { get; init; } = [Key];
    /// <summary>The <c>--profile</c> of atpet-bridge, empty when the Agent does not use the bridge for hooks.</summary>
    public string BridgeProfile { get; init; } = "";
    public HookFormat Format { get; init; }
    /// <summary>The Agent's own names of the hooks At-Pet needs.</summary>
    public ImmutableArray<string> HookEvents { get; init; } = [];
    /// <summary>The gateway understands this Agent's own payloads, see Http/NativeAdapter.cs.</summary>
    public bool HasNativeAdapter { get; init; }
}
