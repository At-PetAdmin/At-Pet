using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class AgentsViewModelTests
{
    static void Run(Func<UiLoop, TestShell, AgentsViewModel, Task> test, params string[] installed) => UiLoop.Run(async ui =>
    {
        await using var shell = await TestShell.OpenAsync(ui, detect: () => installed.ToImmutableDictionary(key => key, _ => AgentPresence.Command));
        await ui.Until(() => !shell.Shell.Agents.IsSearching);
        await test(ui, shell, shell.Shell.Agents);
    });

    static AgentItem Find(AgentsViewModel agents, string key) => agents.Installed.Concat(agents.Others).Single(agent => agent.Key == key);

    [Fact]
    public void Installed_agents_come_first_and_every_agent_is_listed() => Run((_, _, agents) =>
    {
        Assert.Equal(["Claude Code", "Qwen Code"], agents.Installed.Select(agent => agent.Name));
        Assert.Equal(AgentCatalog.All.Length - 2, agents.Others.Count);
        Assert.Equal(agents.Others.Select(agent => agent.Name).Order(StringComparer.OrdinalIgnoreCase), agents.Others.Select(agent => agent.Name));
        Assert.Equal("Installed, no messages so far", agents.Installed[0].State);
        Assert.All(agents.Others, agent => Assert.Equal("Not found on this PC", agent.State));
        return Task.CompletedTask;
    }, "qwencode", "claudecode");

    [Fact]
    public void The_search_does_not_hold_up_the_window() => UiLoop.Run(async ui =>
    {
        using var finish = new ManualResetEventSlim();
        await using var test = await TestShell.OpenAsync(ui, detect: () =>
        {
            finish.Wait();
            return [];
        });
        var agents = test.Shell.Agents;
        Assert.True(agents.IsSearching);
        Assert.Equal("Looking for it", agents.Others[0].State);
        finish.Set();
        await ui.Until(() => !agents.IsSearching);
        Assert.Equal("Not found on this PC", agents.Others[0].State);
    });

    [Fact]
    public void An_agent_that_reports_is_connected_and_moves_up_on_the_next_visit() => Run(async (ui, test, agents) =>
    {
        var kimi = Find(agents, "kimicode");
        Assert.Equal("Connect", kimi.ConnectText);
        await test.PostAsync("agent/event", new { sessionId = "s", agentApp = "kimi", @event = "thinking" });
        Assert.Equal("Connected", kimi.State);
        Assert.Equal("Set up again", kimi.ConnectText);
        Assert.Contains(kimi, agents.Others);

        test.Shell.Close();
        test.Shell.Open();
        await ui.Until(() => !agents.IsSearching);
        Assert.Equal([kimi], agents.Installed);
        Assert.DoesNotContain(kimi, agents.Others);
    });

    [Fact]
    public void An_agent_without_an_open_session_says_when_it_was_last_heard() => Run(async (ui, test, agents) =>
    {
        // The first thing At-Pet hears of this one is its end.
        var kimi = Find(agents, "kimicode");
        await test.PostAsync("agent/event", new { sessionId = "s", agentApp = "kimi", @event = "session_end" });
        Assert.False(kimi.IsConnected);
        Assert.Equal($"Last message at {UiStrings.Time(kimi.LastMessage!.Value)}", kimi.State);
        Assert.Equal("Set up again", kimi.ConnectText);
        test.Host.Settings.Update(s => s with { Language = AppLanguage.Chinese });
        Assert.Equal($"上次收到消息：{UiStrings.Time(kimi.LastMessage!.Value)}", kimi.State);

        test.Shell.Close();
        test.Shell.Open();
        await ui.Until(() => !agents.IsSearching);
        Assert.Equal([kimi], agents.Installed);
    });

    [Theory]
    [InlineData(AppLanguage.English, "Last message on March 5 at 04:12")]
    [InlineData(AppLanguage.Chinese, "上次收到消息：3月5日 04:12")]
    public void Another_day_is_named(AppLanguage language, string state) => Run((_, test, agents) =>
    {
        test.Host.Settings.Update(s => s with { Language = language });
        var kimi = Find(agents, "kimicode");
        kimi.LastMessage = new DateTime(2026, 3, 5, 4, 12, 0, DateTimeKind.Local);
        Assert.Equal(state, kimi.State);
        return Task.CompletedTask;
    });

    [Fact]
    public void Activity_and_dedicated_pet_are_saved_per_agent() => Run((_, test, agents) =>
    {
        var kimi = Find(agents, "kimicode");
        Assert.True(kimi.ShowsActivity);
        kimi.ShowsActivity = false;
        Assert.Equal(["kimicode"], test.Host.Settings.Current.MutedAgents);
        Assert.Equal("Not found on this PC, activity hidden", kimi.State);
        kimi.ShowsActivity = true;
        Assert.Empty(test.Host.Settings.Current.MutedAgents);

        Assert.Equal("Main pet", kimi.Pet!.Name);
        kimi.Pet = kimi.Pets.Single(pet => pet.Name == "DeepSeek");
        Assert.Equal("builtin-deepseek", test.Host.Settings.Current.AgentPets["kimicode"]);
        // What a ComboBox reports while its list is being replaced.
        kimi.Pet = null;
        Assert.Equal("DeepSeek", kimi.Pet!.Name);
        kimi.Pet = kimi.Pets[0];
        Assert.Empty(test.Host.Settings.Current.AgentPets);
        return Task.CompletedTask;
    });

    [Fact]
    public void Newly_imported_pets_can_be_chosen() => Run(async (_, test, agents) =>
    {
        test.Dialogs.Picks.Enqueue(test.Profile.NewPet("Rex"));
        await test.Shell.Pets.ImportFolderCommand.ExecuteAsync(null);
        Assert.Contains("Rex", Find(agents, "kimicode").Pets.Select(pet => pet.Name));
    });

    [Fact]
    public void Automatic_setup_names_the_file_and_the_backup() => Run(async (_, test, agents) =>
    {
        var claude = Find(agents, "claudecode");
        string file = Path.Combine(test.Profile.UserProfile, ".claude", "settings.json");
        Assert.True(claude.IsAutomatic);
        Assert.StartsWith($"At-Pet creates {file}. Restart Claude Code afterwards.{Environment.NewLine}", claude.SetupText);
        Assert.Contains("If your Claude Code is older than version 2.1.335, update it first.", claude.SetupText);
        await claude.ConnectCommand.ExecuteAsync(null);
        Assert.Equal((NoticeKind.Success, "Claude Code is set up. Restart it to finish."), (claude.Notice!.Kind, claude.Notice.Title));
        Assert.Contains("--profile claude-code", File.ReadAllText(file));
        Assert.True(File.Exists(test.Profile.InstalledBridge));

        File.WriteAllText(file, """{ "model": "mine" }""");
        Assert.StartsWith($"At-Pet adds its entries to {file} and first saves a copy", claude.SetupText);
        await claude.ConnectCommand.ExecuteAsync(null);
        string backup = claude.Notice!.Detail.Split(Environment.NewLine.ToCharArray(), StringSplitOptions.RemoveEmptyEntries)[^1];
        Assert.Equal("""{ "model": "mine" }""", File.ReadAllText(backup));
        Assert.Contains("mine", File.ReadAllText(file));
    });

    [Fact]
    public void A_configuration_that_cannot_be_merged_stays_untouched() => Run(async (_, test, agents) =>
    {
        string file = Path.Combine(test.Profile.UserProfile, ".claude", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "not json");
        var claude = Find(agents, "claudecode");
        await claude.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(NoticeKind.Error, claude.Notice!.Kind);
        Assert.StartsWith($"{file} was left unchanged, because", claude.Notice.Detail);
        Assert.Equal("not json", File.ReadAllText(file));
    });

    [Theory]
    [InlineData("not json", "{0} 不是有效的 JSON 设置文件，因此未被修改。")]
    [InlineData("""{ "hooks": [] }""", "{0} 中钩子的格式不符合 Claude Code 的要求，因此未被修改。")]
    [InlineData("in use", "At-Pet 无法读写 {0}。它可能正被其他程序使用或被写保护，也可能是磁盘已满。")]
    public void Says_in_the_language_of_the_user_why_setup_did_not_work(string content, string detail) => Run(async (_, test, agents) =>
    {
        test.Host.Settings.Update(s => s with { Language = AppLanguage.Chinese });
        string file = Path.Combine(test.Profile.UserProfile, ".claude", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        using var user = content == "in use" ? File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        var claude = Find(agents, "claudecode");
        await claude.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(new(NoticeKind.Error, "配置未成功", string.Format(detail, file)), claude.Notice);
    });

    [Fact]
    public void Every_problem_of_the_setup_is_explained() => Run((_, test, _) =>
    {
        Assert.All(Enum.GetNames<SetupProblem>(), problem => Assert.NotNull(test.Shell.Strings.Find("Setup_Problem_" + problem)));
        return Task.CompletedTask;
    });

    [Fact]
    public void A_file_of_its_own_is_updated_and_not_added_to() => Run(async (_, test, agents) =>
    {
        var copilot = Find(agents, "githubcopilot");
        string file = Path.Combine(test.Profile.UserProfile, ".copilot", "hooks", "atpet.json");
        Assert.StartsWith($"At-Pet creates {file}.", copilot.SetupText);
        await copilot.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("--hook agentStop", File.ReadAllText(file));
        Assert.StartsWith($"At-Pet updates its own file {file}.", copilot.SetupText);
    });

    [Fact]
    public void Codex_users_learn_that_they_have_to_trust_the_hooks() => Run(async (_, _, agents) =>
    {
        var codex = Find(agents, "openaicodex");
        await codex.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("/hooks", codex.Notice!.Detail);
    });

    [Theory]
    [InlineData("kimicode", "--profile kimi-code")]
    [InlineData("penguinharness", "\"penguin-harness\"")]
    [InlineData("xiaomimimoagent", "run-mimoagent")]
    public void What_the_user_copies_works_at_once(string key, string expected) => Run(async (_, test, agents) =>
    {
        var agent = Find(agents, key);
        Assert.True(agent.HasSnippet);
        Assert.False(agent.IsAutomatic);
        Assert.Contains(expected, agent.Snippet);
        await agent.CopyCommand.ExecuteAsync(null);
        Assert.Equal(agent.Snippet, test.Dialogs.Copied);
        Assert.True(File.Exists(test.Profile.InstalledBridge));
        Assert.Equal(new(NoticeKind.Success, "Copied"), agent.Notice);

        test.Dialogs.ClipboardIsBusy = true;
        await agent.CopyCommand.ExecuteAsync(null);
        Assert.Equal(NoticeKind.Error, agent.Notice!.Kind);
    });

    [Fact]
    public void Other_agents_get_an_explanation() => Run((_, _, agents) =>
    {
        var gemini = Find(agents, "geminicli");
        Assert.False(gemini.HasSnippet);
        Assert.Equal("", gemini.Snippet);
        Assert.Contains("MCP or the local API", gemini.SetupText);
        Assert.EndsWith("/docs/integrations.md#mcp", gemini.Guide.AbsoluteUri);
        return Task.CompletedTask;
    });

    [Fact]
    public void The_guide_has_a_section_for_everything_the_user_has_to_do() => Run((_, _, agents) =>
    {
        // The way GitHub makes links out of headings.
        var sections = File.ReadLines(Path.Combine(Repository(), "docs", "integrations.md")).Where(line => line.StartsWith('#'))
            .Select(line => "#" + line.TrimStart('#', ' ').ToLowerInvariant().Replace(' ', '-')).ToHashSet();
        var withGuide = agents.Installed.Concat(agents.Others).Where(agent => agent.HasGuide).ToList();
        Assert.Equal(11, withGuide.Count);
        Assert.All(withGuide, agent => Assert.Contains(agent.Guide.Fragment, sections));
        return Task.CompletedTask;

        static string Repository([CallerFilePath] string thisFile = "") => Path.GetFullPath("../../..", Path.GetDirectoryName(thisFile)!);
    });

    [Fact]
    public void Follows_the_language() => Run((_, test, agents) =>
    {
        test.Host.Settings.Update(s => s with { Language = AppLanguage.Chinese });
        Assert.Equal("主桌宠", agents.Others[0].Pets[0].Name);
        Assert.Equal("未检测到", agents.Others[0].State);
        return Task.CompletedTask;
    });
}
