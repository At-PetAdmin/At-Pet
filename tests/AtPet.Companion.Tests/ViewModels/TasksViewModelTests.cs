using System.Collections.Immutable;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class TasksViewModelTests : IDisposable
{
    // Local, because the offset of that day can differ from today's.
    static readonly DateTimeOffset Noon = new DateTime(2026, 5, 4, 12, 0, 0, DateTimeKind.Local);

    readonly TestProfile profile = new();
    readonly SettingsService settings;
    readonly TasksViewModel tasks;

    public TasksViewModelTests()
    {
        (settings, var strings) = profile.OpenSettings();
        var pet = new PetLibrary(profile.Paths).Load(PetLibrary.DefaultPet, AppLanguage.English);
        tasks = new(strings, _ => pet);
    }

    public void Dispose()
    {
        settings.DisposeAsync().AsTask().GetAwaiter().GetResult();
        profile.Dispose();
    }

    static AgentSession Session(string id, string animation = "tool", string message = "") =>
        new("claudecode", "Claude Code", id, animation, message, 1, Noon, "", "", false, "");
    static TaskResult Result(string id, string animation = "done") => new(id, "Claude Code", animation, "All good", Noon);
    static AgentPrompt Prompt(string id, string tool = "Bash") => new(id, PromptKind.Permission, "claudecode", "Claude Code", "s1", tool,
        "", "ls\n-la", "", "", [], Noon, false);

    void Show(ImmutableArray<AgentSession> sessions = default, ImmutableArray<AgentPrompt> prompts = default, ImmutableArray<TaskResult> results = default) =>
        tasks.Show(new(sessions.IsDefault ? [] : sessions, prompts.IsDefault ? [] : prompts, results.IsDefault ? [] : results, []));

    [Fact]
    public void Explains_itself_while_there_is_nothing()
    {
        Show();
        Assert.True(tasks.IsEmpty);
        Assert.Equal(3, tasks.RestingPet.SheetIndex);
        Show(results: [Result("s1")]);
        Assert.False(tasks.IsEmpty);
        Assert.False(tasks.HasSessions);
    }

    [Fact]
    public void Shows_what_an_agent_does()
    {
        Show(sessions: [Session("s1", message: "Read\nfile\u202E") with { Model = "opus", IsSubagent = true, ActiveToolCount = 3 }]);
        var item = tasks.Sessions.Single();
        Assert.Equal("Claude Code", item.Title);
        Assert.Equal("Using 3 tools", item.State);
        Assert.Equal("Read file[U+202E]", item.Message);
        Assert.Equal("Subagent · opus · Session s1", item.Detail);
        Assert.Equal("12:00", item.Time);
        Assert.Equal("Claude Code, Using 3 tools, Read file[U+202E], 12:00", item.Summary);
        Assert.Equal(4, item.Pose!.SheetIndex);
    }

    [Fact]
    public void Shows_what_waits_for_the_user()
    {
        Show(prompts: [Prompt("p1"), Prompt("p2", tool: ""), Prompt("p3") with { Kind = PromptKind.Question, Question = "Which one?" }]);
        Assert.Equal(["Permission for Bash", "Permission", "Question"], tasks.Prompts.Select(item => item.State));
        Assert.Equal(["ls -la", "ls -la", "Which one?"], tasks.Prompts.Select(item => item.Message));
        Assert.Equal(3, tasks.Waiting);
    }

    [Fact]
    public void Updates_a_row_in_place()
    {
        Show(sessions: [Session("s1"), Session("s2")]);
        var first = tasks.Sessions[0];
        List<string?> changed = [];
        first.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        tasks.Sessions.CollectionChanged += (_, _) => Assert.Fail("The list was rebuilt.");

        Show(sessions: [Session("s1"), Session("s2")]);
        Assert.Empty(changed);
        Show(sessions: [Session("s1", "thinking"), Session("s2")]);
        Assert.Same(first, tasks.Sessions[0]);
        Assert.Equal("Thinking", first.State);
        Assert.Contains(nameof(TaskItem.State), changed);
        Assert.DoesNotContain(nameof(TaskItem.Title), changed);
    }

    [Fact]
    public void Finished_sessions_are_only_among_the_results()
    {
        Show(sessions: [Session("s1", "done") with { IsFinished = true }, Session("s2")], results: [Result("s1")]);
        Assert.Equal(["Session s2"], tasks.Sessions.Select(item => item.Detail));
        Assert.Equal(["Done"], tasks.Results.Select(item => item.State));
    }

    [Fact]
    public void New_results_push_the_oldest_out_and_move_nothing_else()
    {
        Show(results: [Result("s2"), Result("s1")]);
        var kept = tasks.Results[0];
        Show(results: [Result("s3", "error"), Result("s2")]);
        Assert.Equal(["Failed", "Done"], tasks.Results.Select(item => item.State));
        Assert.Same(kept, tasks.Results[1]);
    }

    [Fact]
    public void Follows_the_language()
    {
        var snapshot = new GatewaySnapshot([Session("s1")], [], [], []);
        tasks.Show(snapshot);
        settings.Update(s => s with { Language = AppLanguage.Chinese });
        tasks.Show(snapshot);
        Assert.Equal("正在使用工具", tasks.Sessions[0].State);
    }
}
