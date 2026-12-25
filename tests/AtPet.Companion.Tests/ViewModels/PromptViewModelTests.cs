using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class PromptViewModelTests : IDisposable
{
    sealed class DirectUi : IUiThread
    {
        public void Post(Action action) => action();
    }

    static readonly AgentPrompt Permission = new("p1", PromptKind.Permission, "claudecode", "Claude Code", "session-1", "Bash",
        "Clean up", "rm -rf ./build", "", "", [], DateTimeOffset.UnixEpoch, IsDangerous: true);
    static readonly AgentPrompt Question = new("q1", PromptKind.Question, "kimicode", "Kimi Code", "", "", "", "", "Database",
        "Which one?", ["PostgreSQL", "SQLite"], DateTimeOffset.UnixEpoch, IsDangerous: false);

    readonly TestProfile profile = new();
    readonly SettingsService settings;
    readonly UiStrings strings;
    readonly FakeTimeProvider time = new();
    readonly List<PromptAnswer> answers = [];

    public PromptViewModelTests() => (settings, strings) = profile.OpenSettings();

    PromptViewModel Open(AgentPrompt prompt, bool isReady = true)
    {
        var pet = new PetLibrary(profile.Paths).Load(PetLibrary.DefaultPet, AppLanguage.English);
        var viewModel = new PromptViewModel(prompt, pet, strings, answer =>
        {
            answers.Add(answer);
            return true;
        }, new DirectUi(), time);
        viewModel.Appeared();
        if (isReady) time.Advance(TimeSpan.FromSeconds(1));
        return viewModel;
    }

    public void Dispose()
    {
        settings.DisposeAsync().AsTask().GetAwaiter().GetResult();
        profile.Dispose();
    }

    [Fact]
    public void Nothing_can_be_pressed_right_after_it_appeared()
    {
        var prompt = Open(Permission, isReady: false);
        time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(prompt.AcceptCommand.CanExecute(null));
        Assert.False(prompt.RefuseCommand.CanExecute(null));

        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(prompt.AcceptCommand.CanExecute(null));
        Assert.True(prompt.RefuseCommand.CanExecute(null));
    }

    [Fact]
    public void Says_when_it_does_not_show_everything()
    {
        Assert.False(Open(Permission).IsCut);
        var prompt = Open(Permission with { DescriptionLength = 23456 });
        Assert.True(prompt.IsCut);
        Assert.StartsWith("These are the first 14 of 23,456 characters.", prompt.CutText);
    }

    [Fact]
    public void Buttons_answer_once_and_close()
    {
        int closed = 0;
        var prompt = Open(Permission);
        prompt.Decided += () => closed++;
        prompt.AcceptCommand.Execute(null);
        prompt.AcceptCommand.Execute(null);
        prompt.RefuseCommand.Execute(null);
        prompt.Dispose();
        Assert.Equal([new AllowOnce()], answers);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void Closing_refuses()
    {
        Open(Permission, isReady: false).Dispose();
        Open(Question).Dispose();
        Assert.Equal([new Refuse(), new Refuse()], answers);
    }

    [Fact]
    public void A_withdrawn_prompt_is_not_answered()
    {
        var prompt = Open(Permission);
        prompt.Withdraw();
        prompt.Dispose();
        Assert.Empty(answers);
    }

    [Fact]
    public void A_choice_is_answered_with_exactly_what_the_agent_offered()
    {
        var prompt = Open(Question with { Choices = ["yes\u200B", "no"] });
        Assert.Equal(["yes[U+200B]", "no", "Something else"], prompt.Choices.Select(choice => choice.Label));
        Assert.False(prompt.AcceptCommand.CanExecute(null));
        Assert.False(prompt.IsOwnAnswer);

        prompt.Choice = prompt.Choices[0];
        prompt.AcceptCommand.Execute(null);
        Assert.Equal([new Reply("yes\u200B")], answers);
    }

    [Fact]
    public void Own_words_count_only_while_they_are_chosen()
    {
        var prompt = Open(Question);
        prompt.Choice = prompt.Choices[^1];
        Assert.True(prompt.IsOwnAnswer);
        Assert.False(prompt.AcceptCommand.CanExecute(null));
        prompt.Answer = "  \r ";
        Assert.False(prompt.AcceptCommand.CanExecute(null));
        prompt.Answer = "MariaDB";
        Assert.True(prompt.AcceptCommand.CanExecute(null));

        prompt.Choice = prompt.Choices[1];
        prompt.AcceptCommand.Execute(null);
        Assert.Equal([new Reply("SQLite")], answers);
    }

    [Fact]
    public void Without_choices_the_text_box_is_there_at_once()
    {
        var prompt = Open(Question with { Choices = [] });
        Assert.False(prompt.HasChoices);
        Assert.True(prompt.IsOwnAnswer);
        prompt.Answer = "first\rsecond ";
        prompt.AcceptCommand.Execute(null);
        Assert.Equal([new Reply("first\nsecond")], answers);
    }

    [Fact]
    public void Shows_who_asks_for_what()
    {
        var prompt = Open(Permission);
        Assert.Equal("Permission request", prompt.Title);
        Assert.Equal("Claude Code wants to use Bash", prompt.Heading);
        Assert.Equal("Clean up", prompt.Topic);
        Assert.Equal("rm -rf ./build", prompt.Description.Text);
        Assert.Equal("Client claudecode · Session session-1", prompt.Origin);
        Assert.True(prompt.IsDangerous);
        Assert.False(prompt.HasHiddenCharacters);
        Assert.Equal(7, prompt.Pose.SheetIndex);
        Assert.Equal("Client kimicode", Open(Question).Origin);
    }

    [Fact]
    public void A_permission_without_a_title_leaves_no_gap()
    {
        var prompt = Open(Permission with { Title = "" });
        Assert.False(prompt.HasTopic);
        Assert.Equal("Claude Code wants to use Bash", prompt.Heading);
        Assert.Equal("rm -rf ./build", prompt.Description.Text);
    }

    [Fact]
    public void Nothing_from_the_agent_can_hide()
    {
        var prompt = Open(Permission with
        {
            AgentApp = "Cl\u200Baude", ToolName = "Re\u202Ead", Title = "a\nb", SessionId = "s\u0007", Description = "ls\u202E"
        });
        Assert.Equal("Cl[U+200B]aude wants to use Re[U+202E]ad", prompt.Heading);
        Assert.Equal("a[U+000A]b", prompt.Topic);
        Assert.Contains("s[U+0007]", prompt.Origin);
        Assert.True(prompt.HasHiddenCharacters);
    }

    [Fact]
    public void Says_so_when_the_agent_gave_no_details()
    {
        Assert.True(Open(Permission with { Description = "" }).HasNoDetails);
        Assert.False(Open(Question with { Question = "" }).HasNoDetails);
        Assert.Equal("Claude Code asks for permission", Open(Permission with { ToolName = "" }).Heading);
    }

    [Fact]
    public void Follows_the_language_and_keeps_the_choice()
    {
        var prompt = Open(Question);
        prompt.Choice = prompt.Choices[^1];
        settings.Update(s => s with { Language = AppLanguage.Chinese });
        Assert.Equal("提问", prompt.Title);
        Assert.Equal("其他回答", prompt.Choices[^1].Label);
        Assert.True(prompt.IsOwnAnswer);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_list_that_drops_its_selection_with_its_items_does_not_undo_the_choice(int? index)
    {
        var prompt = Open(Question);
        prompt.Choice = index is { } chosen ? prompt.Choices[chosen] : null;
        prompt.Answer = "MariaDB";
        // What a ListView with a two-way binding does when it gets new items.
        prompt.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName)) prompt.Choice = null;
        };
        settings.Update(s => s with { Language = AppLanguage.Chinese });
        Assert.Equal(index is { } expected ? prompt.Choices[expected] : null, prompt.Choice);
        Assert.Equal((index == 2, index != null), (prompt.IsOwnAnswer, prompt.AcceptCommand.CanExecute(null)));
    }
}
