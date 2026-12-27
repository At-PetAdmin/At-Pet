using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway.Tests.Setup;

public sealed class AgentSetupTests : IDisposable
{
    readonly TempDirectory files = new();
    readonly AgentSetup setup;

    public AgentSetupTests() => setup = new(files["home"], files.Write("app/atpet-bridge.exe", "bridge 1"), files["bridge"]);

    public void Dispose() => files.Dispose();

    string Bridge => files["bridge/atpet-bridge.exe"];
    string BridgeInCommand => Bridge.Replace('\\', '/');

    [Fact]
    public void Every_agent_has_its_kind_of_setup()
    {
        string[] Keys(SetupKind kind) => [.. AgentCatalog.All.Select(agent => agent.Key).Where(key => setup.KindOf(key) == kind)];
        Assert.Equal(["githubcopilot", "opencode", "commandcode", "claudecode", "openaicodex", "mimocode", "workbuddy", "qoder", "qwencode"],
            Keys(SetupKind.Automatic));
        Assert.Equal(["zcode", "kimicode", "deepseekharness", "penguinharness", "trae", "qodercn"], Keys(SetupKind.Manual));
        Assert.Equal(["xiaomimimoagent"], Keys(SetupKind.Launcher));
        Assert.Equal(["antigravity", "geminicli", "grokbuild", "windsurf"], Keys(SetupKind.External));
        Assert.Equal(SetupKind.External, setup.KindOf("someone else"));
        Assert.All(AgentCatalog.All, agent =>
        {
            var kind = setup.KindOf(agent.Key);
            Assert.Equal(kind == SetupKind.Automatic, setup.TargetFile(agent.Key) is not null);
            Assert.Equal(kind is SetupKind.Manual or SetupKind.Launcher, setup.Snippet(agent.Key, 8765) is not null);
        });
    }

    [Theory]
    [InlineData("claudecode", "home/.claude/settings.json")]
    [InlineData("openaicodex", "home/.codex/hooks.json")]
    [InlineData("workbuddy", "home/.workbuddy/settings.json")]
    [InlineData("commandcode", "home/.commandcode/settings.json")]
    [InlineData("qwencode", "home/.qwen/settings.json")]
    [InlineData("qoder", "home/.qoder/settings.json")]
    [InlineData("githubcopilot", "home/.copilot/hooks/atpet.json")]
    [InlineData("opencode", "home/.config/opencode/plugins/at-pet.ts")]
    [InlineData("mimocode", "home/.config/mimocode/plugins/at-pet.js")]
    public void Writes_where_the_agent_looks(string agent, string file)
    {
        Assert.Equal(files[file], setup.TargetFile(agent));
        Assert.Empty(setup.Configure(agent, 8765));
        Assert.True(File.Exists(files[file]));
        Assert.Empty(setup.Configure(agent, 8765));
    }

    [Fact]
    public void Respects_the_configuration_folders_the_user_chose()
    {
        var moved = new AgentSetup(files["home"], files["app/atpet-bridge.exe"], files["bridge"], files["codex"], files["xdg"], files["copilot"]);
        Assert.Equal(files["copilot/hooks/atpet.json"], moved.TargetFile("githubcopilot"));
        Assert.Equal(files["codex/hooks.json"], moved.TargetFile("openaicodex"));
        Assert.Equal(files["xdg/opencode/plugins/at-pet.ts"], moved.TargetFile("opencode"));
        var relative = new AgentSetup(files["home"], files["app/atpet-bridge.exe"], files["bridge"], "codex", "xdg", "copilot");
        Assert.Equal(files["home/.copilot/hooks/atpet.json"], relative.TargetFile("githubcopilot"));
        Assert.Equal(files["home/.codex/hooks.json"], relative.TargetFile("openaicodex"));
        Assert.Equal(files["home/.config/mimocode/plugins/at-pet.js"], relative.TargetFile("mimocode"));
    }

    [Fact]
    public void WorkBuddy_uses_the_desktop_folder_and_leaves_CodeBuddy_alone()
    {
        string cli = files.Write("home/.codebuddy/settings.json", "{}");
        AgentSetup WithFolder(string folder) => new(files["home"], files["app/atpet-bridge.exe"], files["bridge"],
            workBuddyConfigDir: folder);

        Assert.Empty(WithFolder("relative").Configure("workbuddy", 8765));
        Assert.True(File.Exists(files["home/.workbuddy/settings.json"]));
        var custom = WithFolder(files["custom"]);
        Assert.Empty(custom.Configure("workbuddy", 8765));
        Assert.Contains("--profile workbuddy", File.ReadAllText(files["custom/settings.json"]));
        Assert.Empty(custom.Configure("workbuddy", 8765));
        Assert.Equal("{}", File.ReadAllText(cli));
    }

    [Fact]
    public void Installs_the_bridge_and_merges_the_hooks()
    {
        const string existing = """{"other":9,"hooks":{"Stop":[{"matcher":"test","hooks":[]}]}}""";
        string target = files.Write("home/.codex/hooks.json", existing);
        string backup = Assert.Single(setup.Configure("openaicodex", 9000));
        Assert.Equal(existing, File.ReadAllText(backup));
        Assert.StartsWith(target + ".at-pet-", backup);
        Assert.Equal("bridge 1", File.ReadAllText(Bridge));

        var merged = JsonNode.Parse(File.ReadAllText(target))!;
        Assert.Equal(9, (int)merged["other"]!);
        Assert.Equal(["Stop", "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "SessionEnd", "PermissionRequest", "Interrupt"],
            merged["hooks"]!.AsObject().Select(entry => entry.Key));
        Assert.Equal(3, (int)merged["hooks"]!["Interrupt"]![0]!["hooks"]![0]!["timeout"]!);
        Assert.Equal(BridgeInCommand + " hook --profile openai-codex --url http://127.0.0.1:9000",
            (string?)merged["hooks"]!["Stop"]![1]!["hooks"]![0]!["command"]);

        Assert.Single(setup.Configure("openaicodex", 9001));
        Assert.DoesNotContain(":9000", File.ReadAllText(target));
        Assert.Equal(2, JsonNode.Parse(File.ReadAllText(target))!["hooks"]!["Stop"]!.AsArray().Count);
    }

    [Theory]
    [InlineData("commandcode", new[] { "SessionStart", "PreToolUse", "PostToolUse", "Stop" })]
    [InlineData("workbuddy", new[] { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd" })]
    [InlineData("openaicodex", new[] { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd", "PermissionRequest", "Interrupt" })]
    [InlineData("claudecode", new[] { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd", "PermissionRequest",
        "PostToolUseFailure", "StopFailure", "Interrupt", "SubagentStart", "SubagentStop" })]
    [InlineData("qwencode", new[] { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd", "PermissionRequest",
        "PostToolUseFailure", "StopFailure", "SubagentStart", "SubagentStop" })]
    [InlineData("qoder", new[] { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SessionEnd", "PermissionRequest",
        "PostToolUseFailure", "SubagentStart", "SubagentStop" })]
    [InlineData("githubcopilot", new[] { "sessionStart", "userPromptSubmitted", "preToolUse", "postToolUse", "postToolUseFailure", "errorOccurred", "agentStop", "sessionEnd" })]
    public void Subscribes_to_the_events_the_agent_has(string agent, string[] events)
    {
        setup.Configure(agent, 8765);
        Assert.Equal(events, JsonNode.Parse(File.ReadAllText(setup.TargetFile(agent)!))!["hooks"]!.AsObject().Select(entry => entry.Key));
    }

    [Fact]
    public void Copilot_hooks_are_a_file_of_their_own_and_name_each_hook()
    {
        string target = files.Write("home/.copilot/hooks/atpet.json", "from an earlier version");
        Assert.True(setup.OwnsTargetFile("githubcopilot"));
        Assert.Equal("from an earlier version", File.ReadAllText(Assert.Single(setup.Configure("githubcopilot", 9000))));
        Assert.Equal("bridge 1", File.ReadAllText(Bridge));

        var file = JsonNode.Parse(File.ReadAllText(target))!;
        Assert.Equal(1, (int)file["version"]!);
        Assert.All(file["hooks"]!.AsObject(), hook => Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""
            [{
              "type": "command",
              "powershell": "try { & {{BridgeInCommand}} hook --profile github-copilot --url http://127.0.0.1:9000 --hook {{hook.Key}} } catch { }; exit 0",
              "timeoutSec": 10
            }]
            """), hook.Value)));
    }

    [Theory]
    [InlineData("claudecode", false)]
    [InlineData("opencode", true)]
    [InlineData("kimicode", false)]
    public void Knows_which_files_are_its_own(string agent, bool isOwn) => Assert.Equal(isOwn, setup.OwnsTargetFile(agent));

    [Fact]
    public void A_file_it_cannot_merge_stays_as_it_is_and_nothing_is_installed()
    {
        string target = files.Write("home/.codex/hooks.json", """{"hooks":{"Stop":1}}""");
        Assert.Equal(SetupProblem.UnexpectedHooks, Assert.Throws<SetupException>(() => setup.Configure("openaicodex", 8765)).Problem);
        Assert.Equal("""{"hooks":{"Stop":1}}""", File.ReadAllText(target));
        Assert.Equal([target], Directory.GetFiles(files["home/.codex"]));
        Assert.False(Directory.Exists(files["bridge"]));
    }

    [Fact]
    public void Says_which_file_it_could_not_use()
    {
        string target = files.Write("home/.codex/hooks.json", "{}");
        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None)) AssertFails("openaicodex", target);
        // A file where the folder of the plugin should be.
        files.Write("home/.config/opencode", "");
        AssertFails("opencode", files["home/.config/opencode/plugins/client-auth.mjs"]);
        File.Delete(files["app/atpet-bridge.exe"]);
        AssertFails("openaicodex", Bridge);

        void AssertFails(string agent, string path)
        {
            var error = Assert.Throws<SetupException>(() => setup.Configure(agent, 8765));
            Assert.Equal((SetupProblem.Inaccessible, path), (error.Problem, error.Path));
        }
    }

    [Theory]
    [InlineData("opencode", "home/.config/opencode/plugins", "at-pet.ts", "client-auth.mjs")]
    [InlineData("mimocode", "home/.config/mimocode/plugins", "at-pet.js", "at-pet-client-auth.mjs")]
    public void Installs_plugins_with_the_port_and_their_helper(string agent, string folder, string plugin, string helper)
    {
        setup.Configure(agent, 9000);
        Assert.Contains("http://127.0.0.1:9000", File.ReadAllText(files[$"{folder}/{plugin}"]));
        Assert.DoesNotContain(":8765", File.ReadAllText(files[$"{folder}/{plugin}"]));
        Assert.Contains("authenticatedFetch", File.ReadAllText(files[$"{folder}/{helper}"]));
        Assert.Contains($"./{helper}", File.ReadAllText(files[$"{folder}/{plugin}"]));

        File.WriteAllText(files[$"{folder}/{plugin}"], "edited by the user");
        Assert.Equal("edited by the user", File.ReadAllText(Assert.Single(setup.Configure(agent, 9000))));
    }

    [Fact]
    public void Gives_a_command_to_start_an_agent_without_hooks() =>
        Assert.Equal(BridgeInCommand + " run-mimoagent --url http://127.0.0.1:9000", setup.Snippet("xiaomimimoagent", 9000));

    [Theory]
    [InlineData("zcode", new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "PostToolUseFailure", "PermissionRequest" })]
    [InlineData("deepseekharness", new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop" })]
    [InlineData("trae", new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop" })]
    [InlineData("qodercn", new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "PostToolUseFailure", "PermissionRequest" })]
    public void Hooks_to_paste_are_complete(string agent, string[] events)
    {
        var hooks = JsonNode.Parse(setup.Snippet(agent, 9000)!)!["hooks"]!;
        if (agent == "zcode")
        {
            Assert.True((bool)hooks["enabled"]!);
            hooks = hooks["events"]!;
        }
        Assert.Equal(events, hooks.AsObject().Select(entry => entry.Key));
        Assert.All(hooks.AsObject(), entry =>
        {
            var handler = entry.Value![0]!["hooks"]![0]!;
            Assert.Matches($"^{Regex.Escape(BridgeInCommand)} hook --profile [a-z-]+ --url http://127.0.0.1:9000$", (string?)handler["command"]);
            Assert.Equal(entry.Key == "PermissionRequest" ? 600 : 10, (int)handler["timeout"]!);
        });
    }

    /// <summary>The guide has a section for each Agent with the text the app copies, so neither can change alone.</summary>
    [Fact]
    public void The_guide_shows_what_the_app_copies()
    {
        string guide = File.ReadAllText(Path.Combine(Repository(), "docs", "integrations.md")).ReplaceLineEndings("\n");
        foreach (var agent in AgentCatalog.All.Where(agent => setup.KindOf(agent.Key) is SetupKind.Manual or SetupKind.Launcher))
        {
            string section = guide.Split($"\n### {agent.DisplayName}\n")[1].Split("\n### ")[0];
            Assert.Contains("\n" + setup.Snippet(agent.Key, 8765)!.Replace(BridgeInCommand,
                "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe") + "\n", section);
        }

        static string Repository([CallerFilePath] string thisFile = "") => Path.GetFullPath("../../..", Path.GetDirectoryName(thisFile)!);
    }

    [Fact]
    public void The_bridge_is_updated_only_where_it_is_installed()
    {
        setup.UpdateBridge();
        Assert.False(Directory.Exists(files["bridge"]));
        setup.InstallBridge();
        files.Write("app/atpet-bridge.exe", "bridge 2");
        setup.UpdateBridge();
        Assert.Equal("bridge 2", File.ReadAllText(Bridge));
    }

    [Fact]
    public void A_bridge_folder_with_a_space_is_replaced_by_one_every_shell_can_start()
    {
        Assert.Equal(files["bridge"], AgentSetup.BridgeDirectory(files["bridge"]));
        foreach (string user in (string[])["Jo Doe", "R&D", "a$b", "50%", "(me)"])
        {
            string folder = AgentSetup.BridgeDirectory($@"C:\Users\{user}\AppData\Local\Ni-ShuWu\At-Pet\bridge");
            // Directly in ProgramData, see there.
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Path.GetDirectoryName(folder));
            Assert.Matches(@"^[A-Z]:/ProgramData/At-Pet-S-1-[0-9-]+/x\.exe$", ShellCommand.Program(Path.Combine(folder, "x.exe")));
        }
    }

    [Fact]
    public void Refuses_agents_and_ports_it_cannot_set_up()
    {
        Assert.Throws<ArgumentException>(() => setup.Configure("kimicode", 8765));
        Assert.Throws<ArgumentException>(() => setup.Configure("windsurf", 8765));
        Assert.Throws<ArgumentOutOfRangeException>(() => setup.Configure("claudecode", 0));
    }

    [Fact]
    public void The_bridge_is_installed_beside_the_credentials() => Assert.StartsWith(
        files["Local/At-Pet/bridge/atpet-bridge.exe"].Replace('\\', '/'),
        AgentSetup.ForCurrentUser(files["Local/At-Pet/api-security"], "").Snippet("xiaomimimoagent", 8765));
}
