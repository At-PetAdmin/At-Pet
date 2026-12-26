using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AtPet.Gateway;

// Only called from an explicit local setup action. Never executes a hook or changes trust settings.
public sealed class AgentSetup(string home, string runtime, string? codexHome = null, string? xdgHome = null,
    string? workBuddyConfigDir = null)
{
    static readonly Dictionary<string, (string Profile, string Config)> Targets = new()
    {
        ["claudecode"] = ("claude-code", ".claude/settings.json"),
        ["openaicodex"] = ("openai-codex", ".codex/hooks.json"),
        ["workbuddy"] = ("workbuddy", ".workbuddy/settings.json"),
        ["commandcode"] = ("command-code", ".commandcode/settings.json"),
        ["qwencode"] = ("qwen-code", ".qwen/settings.json")
    };

    public static AgentSetup Current() => new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Path.Combine(Path.GetDirectoryName(Credentials.DirectoryPath)!, "integrations"),
        Environment.GetEnvironmentVariable("CODEX_HOME"), Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
        Environment.GetEnvironmentVariable("WORKBUDDY_CONFIG_DIR"));

    public string? Target(string key)
    {
        string config = Path.IsPathFullyQualified(xdgHome ?? "") ? xdgHome! : Path.Combine(home, ".config");
        return key switch
        {
            "openaicodex" when Path.IsPathFullyQualified(codexHome ?? "") => Path.Combine(codexHome!, "hooks.json"),
            "workbuddy" when Path.IsPathFullyQualified(workBuddyConfigDir ?? "") => Path.Combine(workBuddyConfigDir!, "settings.json"),
            "opencode" => Path.Combine(config, "opencode/plugins/at-pet.ts"),
            "mimocode" => Path.Combine(config, "mimocode/plugins/at-pet.js"),
            "xiaomimimoagent" => Path.Combine(runtime, "mimoagent/at-pet-mimoagent.mjs"),
            _ => Targets.TryGetValue(key, out var t) ? Path.Combine(home, t.Config) : null
        };
    }

    public static bool OnPath(string key)
    {
        string[] commands = key switch
        {
            "openaicodex" => ["codex"], "claudecode" => ["claude"], "githubcopilot" => ["copilot"],
            "kimicode" => ["kimi"], "geminicli" => ["gemini"], "qwencode" => ["qwen"],
            "deepseekharness" => ["dsh"], "antigravity" => ["agy"], "grokbuild" => ["grok"],
            "mimocode" => ["mimo"], "xiaomimimoagent" => ["mimoagent"], "penguinharness" => ["penguin"],
            "workbuddy" => ["codebuddy", "workbuddy", "workbuddyai"],
            "trae" => ["trae", "traecn"],
            "qoder" => ["qoder", "qodercli", "qoderlauncher"],
            "qodercn" => ["qodercn", "lingma", "tongyilingma", "qodercnlauncher"],
            _ => [key]
        };
        string[] extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat", ".ps1", ".com"] : [""];
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(Path.IsPathFullyQualified)
            .Any(dir => commands.Any(cmd => extensions.Any(ext => File.Exists(Path.Combine(dir, cmd + ext)))));
    }

    static string Resource(string name)
    {
        using var stream = typeof(AgentSetup).Assembly.GetManifestResourceStream("senders/" + name)
            ?? throw new InvalidDataException("Missing bundled sender");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    static void Write(string path, string content, List<string> backups, bool backup = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var info = new FileInfo(path);
        if (info.LinkTarget != null) throw new InvalidDataException("Refusing to replace a symbolic link");
        if (info.Exists && File.ReadAllText(path) == content) return;
        string suffix = Guid.NewGuid().ToString("N");
        string temp = path + ".at-pet-" + suffix + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = new FileStream(temp, options)) file.Write(Encoding.UTF8.GetBytes(content));
            if (info.Exists && backup)
            {
                var backupPath = path + ".at-pet-" + suffix + ".bak";
                File.Replace(temp, path, backupPath);
                backups.Add(backupPath);
            }
            else File.Move(temp, path, overwrite: info.Exists);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public IReadOnlyList<string> Configure(string key, int port)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        string target = Target(key) ?? throw new ArgumentException("Manual setup required");
        string url = $"http://127.0.0.1:{port}";
        var backups = new List<string>();
        if (!Targets.TryGetValue(key, out var spec))
        {
            var plugin = Resource(Path.GetFileName(target)).Replace("http://127.0.0.1:8765", url);
            string auth = key == "mimocode" ? "at-pet-client-auth.mjs" : "client-auth.mjs";
            Write(Path.Combine(Path.GetDirectoryName(target)!, auth), Resource("client-auth.mjs"), backups);
            Write(target, plugin, backups);
            return backups;
        }
        var config = File.Exists(target) ? JsonNode.Parse(File.ReadAllText(target)) as JsonObject
            ?? throw new InvalidDataException("Invalid configuration") : new JsonObject();
        if (!config.ContainsKey("hooks")) config["hooks"] = new JsonObject();
        if (config["hooks"] is not JsonObject hooks) throw new InvalidDataException("Invalid hooks");
        var root = Path.Combine(runtime, "agent-bridge");
        string launcher = Path.Combine(root, $"at-pet-{spec.Profile}.mjs").Replace('\\', '/');
        if (launcher.IndexOfAny(['"', '$', '\x60', '%', '\r', '\n', '!']) >= 0)
            throw new InvalidDataException("Unsupported character in integration path");
        List<string> events = key == "commandcode" ? ["SessionStart", "PreToolUse", "PostToolUse", "Stop"]
            : ["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd"];
        if (key is "claudecode" or "openaicodex" or "qwencode") events.Add("PermissionRequest");
        if (key == "openaicodex") events.Add("Interrupt");
        bool changed = false;
        foreach (var name in events)
        {
            if (!hooks.ContainsKey(name)) hooks[name] = new JsonArray();
            if (hooks[name] is not JsonArray entries) throw new InvalidDataException("Invalid hook list");
            int timeout = name switch { "PermissionRequest" => 600, "Interrupt" => 3, _ => 10 };
            var item = JsonSerializer.SerializeToNode(new
            {
                hooks = new[] { new { type = "command", command = $"node \"{launcher}\"", timeout } }
            });
            if (entries.Any(entry => JsonNode.DeepEquals(entry, item))) continue;
            entries.Add(item);
            changed = true;
        }
        foreach (var resource in typeof(AgentSetup).Assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith("senders/", StringComparison.Ordinal)) continue;
            string file = resource[8..];
            if (file.EndsWith(".json")) Write(Path.Combine(root, "profiles", file), Resource(file), backups, backup: false);
            else if (file is "bridge.mjs" or "client-auth.mjs") Write(Path.Combine(root, file), Resource(file), backups, backup: false);
        }
        var script = $"import {{ main }} from './bridge.mjs';\nmain(['--profile', '{spec.Profile}', '--url', '{url}']).catch(() => {{}});\n";
        Write(launcher, script, backups, backup: false);
        if (changed) Write(target, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), backups);
        return backups;
    }
}
