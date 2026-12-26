using System.Text.Json;

namespace AtPet.Gateway;

public record ApiOptions(int Port = 8765, bool AuthenticationRequired = true,
    bool Enabled = true, bool AllowPermissions = true)
{
    volatile bool enabled = Enabled;
    volatile bool allowPermissions = AllowPermissions;
    public bool Enabled { get => enabled; set => enabled = value; }
    public bool AllowPermissions { get => allowPermissions; set => allowPermissions = value; }
    public bool Permissions => Enabled && AllowPermissions;
    public HashSet<string> Muted { get; } = [];
    public Dictionary<string, string> Bindings { get; } = new();
    public bool ShowSubagents { get; set; }

    public static int? EnvironmentPort => int.TryParse(Environment.GetEnvironmentVariable("AT_PET_PORT"),
        out int port) && port is > 0 and <= 65535 ? port : null;

    public static ApiOptions FromDesktop(DesktopSettings? settings = null)
    {
        int port = EnvironmentPort ?? (settings is { ApiPort: >= 1024 and <= 65535 } s ? s.ApiPort : 8765);
        var options = new ApiOptions(
            port,
            settings?.AuthenticationRequired ?? true,
            settings?.AgentGateway ?? true,
            settings?.PermissionForwarding ?? true)
        {
            ShowSubagents = settings?.ShowSubagents ?? false
        };
        if (settings != null)
        {
            foreach (var (key, enabled) in settings.MonitorAgents)
            {
                if (!enabled) options.Muted.Add(key);
            }
            foreach (var (key, id) in settings.AgentPets)
            {
                if (PetLibrary.SafeName(id)) options.Bindings[key] = id;
            }
        }
        return options;
    }
}

public record Agent(string Key, string DisplayName, string Aliases = "", string Integration = "bridge_profile")
{
    public string MonitorType => Key switch
    {
        "claudecode" => "claude_code_http_hooks", "opencode" => "opencode_v2_plugin", _ => "external_http_api"
    };
    public static readonly Agent[] All =
    [
        new("githubcopilot", "GitHub Copilot", "copilot githubcopilotchat vscodecopilot visualstudiocopilot jetbrainscopilot"),
        new("zcode", "ZCode", "zcodeassistant"),
        new("kimicode", "Kimi Code", "kimi kimicli kimicodecli"),
        new("deepseekharness", "DeepSeek Harness", "deepseek deepseekcli"),
        new("opencode", "OpenCode", "opencodeai", "built_in_adapter"),
        new("antigravity", "Antigravity", "", "external_required"),
        new("commandcode", "Command Code", "command"),
        new("claudecode", "Claude Code", "claude claudecli", "built_in_adapter"),
        new("openaicodex", "OpenAI Codex", "codex codexcli openaicli"),
        new("geminicli", "Gemini CLI", "gemini googlegemini", "external_required"),
        new("grokbuild", "Grok Build", "grok", "external_required"),
        new("mimocode", "Xiaomi MiMo Code", "mimo"),
        new("xiaomimimoagent", "Xiaomi MiMoAgent", "mimoagent"),
        new("windsurf", "Windsurf", "codeium", "external_required"),
        new("workbuddy", "WorkBuddy", "codebuddy workbuddyai"),
        new("penguinharness", "PenguinHarness", "penguin"),
        new("trae", "Trae", "traeai traesolo"),
        new("qoder", "Qoder", "qoderai"),
        new("qodercn", "Qoder CN", "lingma tongyilingma"),
        new("qwencode", "Qwen Code", "qwen qwencli qwencodecli")
    ];
    static readonly Dictionary<string, Agent> Lookup = All.SelectMany(a =>
        a.Aliases.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Append(a.Key).Append(Token(a.DisplayName)).Distinct().Select(k => (k, a)))
        .ToDictionary(pair => pair.k, pair => pair.a);

    public static string Token(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    public static string Normalize(string name)
    {
        var token = Token(name);
        return token.Length == 0 ? "external" : Lookup.GetValueOrDefault(token)?.Key ?? token;
    }
    public static string Display(string name) => Lookup.GetValueOrDefault(Normalize(name))?.DisplayName ??
        (string.IsNullOrWhiteSpace(name) ? "external" : name.Limit(64));
}

internal static class Fields
{
    public static string Limit(this string text, int length) => text.Length <= length ? text : text[..length];
    public static string Text(this JsonElement json, params string[] keys)
    {
        foreach (string key in keys)
            if (json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                value.GetString()!.Trim() is { Length: > 0 } s) return s;
        return "";
    }
    public static bool Flag(this JsonElement json, string key) =>
        json.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
}
