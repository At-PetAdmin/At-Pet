using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Settings;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class ShellViewModelTests
{
    static void Run(Func<UiLoop, TestShell, Task> test, Action<TestProfile>? prepare = null) => UiLoop.Run(async ui =>
    {
        await using var shell = await TestShell.OpenAsync(ui, prepare: prepare);
        await test(ui, shell);
    });

    [Fact]
    public void The_pet_stays_put_while_the_window_is_open() => Run((_, test) =>
    {
        var pet = test.Host.Stage.Main.Actor;
        Assert.True(pet.Anchored);
        test.Host.Stage.SelectPet("builtin-claude");
        Assert.True(test.Host.Stage.Main.Actor.Anchored);
        test.Shell.Close();
        Assert.False(test.Host.Stage.Main.Actor.Anchored);
        test.Shell.Close();
        test.Shell.Open();
        Assert.True(test.Host.Stage.Main.Actor.Anchored);
        return Task.CompletedTask;
    });

    [Fact]
    public void Shows_live_what_the_gateway_reports() => Run(async (_, test) =>
    {
        var tasks = test.Shell.Tasks;
        Assert.True(tasks.IsEmpty);
        await test.PostAsync("agent/event", new { sessionId = "s1", agentApp = "claude-code", @event = "tool_start", message = "Read" });
        await test.PostAsync("agent/permission", new { sessionId = "s1", agentApp = "claude-code", toolName = "Bash", description = "ls" });
        Assert.Equal("Read", tasks.Sessions.Single().Message);
        Assert.Equal("Permission for Bash", tasks.Prompts.Single().State);
        Assert.Equal("Tasks, 1 waiting for you", test.Shell.TasksName);
    });

    [Fact]
    public void A_closed_window_does_no_work_and_catches_up_when_opened() => Run(async (_, test) =>
    {
        test.Shell.Close();
        await test.PostAsync("agent/event", new { sessionId = "s1", agentApp = "claude-code", @event = "thinking" });
        test.Host.Stage.SelectPet("builtin-claude");
        Assert.Empty(test.Shell.Tasks.Sessions);
        test.Shell.Open();
        Assert.Single(test.Shell.Tasks.Sessions);
        Assert.Equal("builtin-claude", test.Shell.Pets.Pets.Single(pet => pet.IsCurrent).Id);
    });

    [Fact]
    public void The_dedicated_pet_stands_for_its_agent() => Run(async (_, test) =>
    {
        test.Host.Settings.Update(s => s with { AgentPets = s.AgentPets.Add("claudecode", "builtin-gemini") });
        await test.PostAsync("agent/event", new { sessionId = "s1", agentApp = "claude-code", @event = "thinking" });
        await test.PostAsync("agent/event", new { sessionId = "s2", agentApp = "codex", @event = "thinking" });
        Assert.Equal(["builtin-gemini", "builtin-clawd"], test.Shell.Tasks.Sessions.Select(item => item.Pose!.Pet.Id));
    });

    [Fact]
    public void Everything_follows_the_language() => Run(async (_, test) =>
    {
        await test.PostAsync("agent/event", new { sessionId = "s1", agentApp = "claude-code", @event = "thinking" });
        List<string?> changed = [];
        test.Shell.Strings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        test.Shell.General.Language = (int)AppLanguage.Chinese;
        Assert.Contains(nameof(UiStrings.Get), changed);
        Assert.Equal("zh-Hans", test.Shell.Strings.LanguageTag);
        Assert.Equal("任务", test.Shell.TasksName);
        Assert.Equal("思考中", test.Shell.Tasks.Sessions[0].State);
        Assert.Equal("当前桌宠", test.Shell.Pets.Pets[0].Caption);
        Assert.StartsWith("已就绪", test.Shell.Agents.Gateway.Summary);
        Assert.StartsWith("版本", test.Shell.General.VersionText);
    });

    [Fact]
    public void Says_so_while_settings_cannot_be_saved() => Run(async (ui, test) =>
    {
        await test.Host.Settings.FlushAsync();
        string file = test.Profile.Paths.SettingsFile;
        List<string?> changed = [];
        test.Shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            test.Shell.General.Roams = false;
            await ui.Until(() => changed.Contains(nameof(ShellViewModel.SettingsProblem)));
            Assert.True(test.Shell.HasSettingsProblem);
            Assert.Contains(file, test.Shell.SettingsProblem);
        }
        await test.Host.Settings.FlushAsync();
        await ui.Until(() => !test.Shell.HasSettingsProblem);
    });

    [Fact]
    public void Says_that_settings_could_not_be_read_and_where_they_are_now() => Run(async (_, test) =>
    {
        // The test itself changes a setting before the window opens.
        await test.Host.Settings.FlushAsync();
        Assert.True(test.Shell.HasSettingsProblem);
        string kept = Assert.Single(Directory.GetFiles(test.Profile.Paths.DataDirectory, "*.unread-*"));
        Assert.Equal("damaged", File.ReadAllText(kept));
        Assert.EndsWith("kept here:\n" + kept, test.Shell.SettingsProblem);
    }, prepare: profile => profile.DamageSettings());

    [Fact]
    public void General_settings_change_the_real_ones() => Run(async (_, test) =>
    {
        var general = test.Shell.General;
        general.Roams = false;
        Assert.True(general.WindowDocking);
        general.WindowDocking = false;
        Assert.False(test.Host.Settings.Current.WindowDocking);
        general.HasGravity = true;
        general.GravityStrength = 2.4499;
        Assert.True(test.Host.Settings.Current is { FreeMovement: false, Gravity: true, GravityScale: 2.4 });
        Assert.Equal("2.4×", general.GravityStrengthText);
        general.Language = -1;
        Assert.Equal(AppLanguage.English, test.Host.Settings.Current.Language);
        Assert.DoesNotContain('+', general.VersionText);

        await general.OpenDataFolderCommand.ExecuteAsync(null);
        Assert.Equal(test.Profile.Paths.DataDirectory, test.Dialogs.Opened);
    });

    [Fact]
    public void Theme_follows_the_picker_and_survives_relocalization() => Run((_, test) =>
    {
        var general = test.Shell.General;
        Assert.Equal((int)AppTheme.System, general.Theme);
        general.Theme = 2;
        general.Language = (int)AppLanguage.Chinese;
        general.Theme = -1;
        Assert.Equal(AppTheme.Dark, test.Host.Settings.Current.Theme);
        Assert.Equal(2, general.Theme);
        general.Theme = 1;
        Assert.Equal(AppTheme.Light, test.Host.Settings.Current.Theme);
        general.Theme = 0;
        Assert.Equal(AppTheme.System, test.Host.Settings.Current.Theme);
        return Task.CompletedTask;
    });

    [Fact]
    public void General_settings_follow_the_menu_of_the_pet() => Run((_, test) =>
    {
        int refreshed = 0;
        test.Shell.General.PropertyChanged += (_, _) => refreshed++;
        test.Host.Settings.Update(s => s with { Gravity = true });
        Assert.True(test.Shell.General.HasGravity);
        Assert.True(refreshed > 0);
        return Task.CompletedTask;
    });
}
