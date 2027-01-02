using System.Collections.Immutable;
using AtPet.Companion.Stage;
using AtPet.Companion.Tests.Stage.Support;
using AtPet.Core.Settings;
using AtPet.Gateway;
using static AtPet.Companion.Tests.Stage.Support.Sessions;

namespace AtPet.Companion.Tests.Stage;

public sealed class StageDirectorTests
{
    const string Claude = "Claude Code";
    const string Bound = "bound/claudecode";

    static AppSettings BindClaude(AppSettings settings, string pet) => settings with { AgentPets = settings.AgentPets.SetItem("claudecode", pet) };

    static AppSettings BindClaude(AppSettings settings) => BindClaude(settings, "builtin-claude");

    // ---- The main pet

    [Fact]
    public async Task The_chosen_pet_is_there_from_the_start()
    {
        await using var test = new TestStage(s => s with { SelectedPet = "builtin-gemini" });
        Assert.Equal(["builtin-gemini"], test.PetIds);
        Assert.Equal((PetRole.Main, null), (test.Stage.Main.Role, test.Main.Frame.Speech));
        Assert.Equal([new("builtin-gemini", "Bundled", "idle", "")], test.Stage.Presence);
    }

    [Fact]
    public async Task A_missing_pet_is_replaced_for_now_but_stays_the_choice()
    {
        await using var test = new TestStage(s => s with { SelectedPet = "Fox" });
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal("I couldn't load that pet.", test.Main.Frame.Speech);
        Assert.Equal("Fox", test.Settings.Current.SelectedPet);
        test.Import("Fox");
        test.Stage.ReloadPets();
        Assert.Equal(["Fox"], test.PetIds);
    }

    [Fact]
    public async Task Selecting_a_pet_saves_it_and_a_broken_one_changes_nothing()
    {
        await using var test = new TestStage();
        Assert.True(test.Stage.SelectPet("builtin-claude"));
        Assert.Equal("builtin-claude", test.Settings.Current.SelectedPet);
        Assert.Equal(["changed"], test.TakeLog());

        Assert.False(test.Stage.SelectPet("../outside"));
        Assert.False(test.Stage.SelectPet("nobody"));
        Assert.Equal(["builtin-claude"], test.PetIds);
        Assert.Equal("builtin-claude", test.Settings.Current.SelectedPet);
        Assert.Equal("I couldn't load that pet.", test.Main.Frame.Speech);
        Assert.Empty(test.TakeLog());
    }

    [Fact]
    public async Task The_language_applies_to_what_pets_say()
    {
        await using var test = new TestStage(BindClaude);
        test.Show(Session("a", "tool", agent: Claude));
        test.Settings.Update(s => s with { Language = AppLanguage.Chinese });
        test.Show(Session("a", "done", agent: Claude), Session("b", "done"));
        Assert.Equal("完工！", test.Main.Frame.Speech);
        Assert.Equal("完工！", test[Bound].Frame.Speech);
    }

    // ---- Sessions

    [Theory]
    [InlineData("done", "Finished!")]
    [InlineData("cancelled", "Never mind.")]
    public async Task Refusing_a_Codex_tool_leaves_the_announcement_to_the_turn_result(string outcome, string quote)
    {
        await using var test = new TestStage();
        test.Show(Session("chat", "cancelled") with { IsRefused = true });
        string? afterRefusal = test.Main.Frame.Speech;
        test.Wait(1);
        test.Show(Session("chat", outcome) with { IsFinished = true });
        Assert.Equal((null, quote), (afterRefusal, test.Main.Frame.Speech));
    }

    [Fact]
    public async Task Shows_what_the_agent_does_and_goes_back_to_normal()
    {
        await using var test = new TestStage();
        test.Show(Session("a", "tool", "Read"));
        Assert.Equal([new("builtin-clawd", "Bundled", "tool", "Read")], test.Stage.Presence);
        test.Wait(1);
        test.Show(Session("a", "done"));
        Assert.Equal([new("builtin-clawd", "Bundled", "done", "Finished!")], test.Stage.Presence);
        test.Wait(5);
        test.Show();
        Assert.Equal([new("builtin-clawd", "Bundled", "idle", "")], test.Stage.Presence);
    }

    [Fact]
    public async Task A_message_is_spoken_once_and_then_falls_silent()
    {
        await using var test = new TestStage();
        AgentSession a = Session("a", "tool", "Read"), b = Session("b", "thinking");
        test.Show(a, b);
        Assert.Equal("Read", test.Main.Frame.Speech);
        for (int i = 0; i < 80; i++)
        {
            test.Wait(.125);
            test.Show(a, b);
        }
        Assert.Null(test.Main.Frame.Speech);
    }

    [Fact]
    public async Task A_permission_shows_on_the_main_pet_even_when_the_agent_has_its_own()
    {
        await using var test = new TestStage(BindClaude);
        var session = Session("a", "tool", agent: Claude);
        test.Stage.Update(Snapshot([session], Prompt("p")), []);
        Assert.Equal("permission", test.Main.Frame.Clip.Name);
        Assert.Equal("tool", test[Bound].Frame.Clip.Name);
        test.Show(session);
        Assert.Equal("idle", test.Main.Frame.Clip.Name);
    }

    // ---- Agent pets

    [Fact]
    public async Task A_bound_agent_brings_its_pet_while_it_works()
    {
        await using var test = new TestStage(BindClaude);
        test.Show(Session("a", "tool", "Read", Claude));
        Assert.Equal(["builtin-clawd", "builtin-claude"], test.PetIds);
        Assert.Equal(PetRole.Agent, test.Stage.Pets[1].Role);
        Assert.Equal(("tool", "Read"), (test[Bound].Frame.Clip.Name, test[Bound].Frame.Speech));
        Assert.Equal("idle", test.Main.Frame.Clip.Name);

        var gone = test[Bound];
        test.Show();
        Assert.Equal(["+" + Bound, "-" + Bound], test.TakeLog());
        int invalidated = 0;
        gone.Invalidated += () => invalidated++;
        test.Settings.Update(s => s with { SizePercent = s.SizePercent.Add("builtin-claude", 150) });
        Assert.Equal(0, invalidated);
    }

    [Fact]
    public async Task Another_choice_of_pet_or_none_applies_while_the_agent_works()
    {
        await using var test = new TestStage();
        var session = Session("a", "tool", agent: Claude);
        test.Show(session);
        Assert.Single(test.Stage.Pets);

        test.Settings.Update(BindClaude);
        test.Show(session);
        Assert.Equal(["builtin-clawd", "builtin-claude"], test.PetIds);
        Assert.Equal("idle", test.Main.Frame.Clip.Name);

        test.Settings.Update(s => BindClaude(s, "builtin-deepseek"));
        test.Show(session);
        Assert.Equal(["builtin-clawd", "builtin-deepseek"], test.PetIds);
        Assert.Equal("tool", test[Bound].Frame.Clip.Name);

        test.Settings.Update(s => s with { AgentPets = s.AgentPets.Clear() });
        test.Show(session);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal("tool", test.Main.Frame.Clip.Name);
        Assert.Equal(["+" + Bound, "-" + Bound], test.TakeLog());
    }

    [Fact]
    public async Task Subagent_pets_can_be_turned_on_and_off_and_follow_the_main_pet()
    {
        await using var test = new TestStage();
        ImmutableArray<AgentSession> sessions = [Session("a", "thinking"), Session("s", "tool", isSubagent: true)];
        test.Show(sessions);
        Assert.Single(test.Stage.Pets);

        var original = test.Stage.Main.Actor.Frame;
        test.Settings.Update(s => s with { ShowSubagents = true });
        test.Show(sessions);
        Assert.Equal(["builtin-clawd", "builtin-clawd"], test.PetIds);
        var child = test["sub/client/openaicodex/s"];
        Assert.Equal("tool", child.Frame.Clip.Name);
        Assert.Equal(original.Bounds.Height, test.Stage.Main.Actor.Frame.Bounds.Height);
        Assert.Equal(original.SpeechHeight, child.Frame.SpeechHeight);
        Assert.Equal(Math.Ceiling((original.Bounds.Height - original.SpeechHeight) * .75),
            child.Frame.Bounds.Height - child.Frame.SpeechHeight);

        test.Stage.SelectPet("builtin-gemini");
        test.Show(sessions);
        Assert.Equal(["builtin-gemini", "builtin-gemini"], test.PetIds);
        Assert.True(child.Frame.Bounds.Height < test.Stage.Main.Actor.Frame.Bounds.Height);

        test.Settings.Update(s => s with { ShowSubagents = false });
        test.Show(sessions);
        Assert.Single(test.Stage.Pets);
        Assert.Equal(["+sub/client/openaicodex/s", "changed", "-sub/client/openaicodex/s"], test.TakeLog());
    }

    [Fact]
    public async Task Crowds_are_limited_and_the_rest_shows_on_the_main_pet()
    {
        await using var test = new TestStage(s => s with { ShowSubagents = true });
        ImmutableArray<AgentSession> sessions = [.. Enumerable.Range(1, 17).Select(i => Session($"s{i}", "tool", isSubagent: true))];
        test.Show(sessions);
        Assert.Equal(1 + StageDirector.MaxAgentPets, test.Stage.Pets.Count);
        Assert.Equal("tool", test.Main.Frame.Clip.Name);
        Assert.Equal(17, test.Stage.Pets.Select(pet => pet.Actor.Frame.Bounds).Distinct().Count());

        // The one that waited takes the place that becomes free.
        var place = test["sub/client/openaicodex/s3"].Frame.Bounds;
        test.Show(sessions.RemoveAt(2));
        Assert.Equal(place, test["sub/client/openaicodex/s17"].Frame.Bounds);
        Assert.Equal("idle", test.Main.Frame.Clip.Name);
    }

    [Fact]
    public async Task A_broken_agent_pet_is_tried_once_per_occasion()
    {
        await using var test = new TestStage(s => BindClaude(s, "Fox"));
        var session = Session("a", "tool", agent: Claude);
        test.Show(session);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal("tool", test.Main.Frame.Clip.Name);

        // Would work now, but nobody said that something changed.
        test.Import("Fox");
        test.Show(session);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        test.Show();
        test.Show(session);
        Assert.Equal(["builtin-clawd", "Fox"], test.PetIds);
    }

    [Fact]
    public async Task A_change_of_the_library_is_reason_to_try_again()
    {
        await using var test = new TestStage(s => BindClaude(s, "Fox"));
        var session = Session("a", "tool", agent: Claude);
        test.Show(session);
        test.Import("Fox");
        test.Stage.ReloadPets();
        test.Show(session);
        Assert.Equal(["builtin-clawd", "Fox"], test.PetIds);

        test.Library.Delete("Fox");
        test.Stage.ReloadPets();
        test.Show(session);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal("tool", test.Main.Frame.Clip.Name);
        Assert.Equal(["changed", "+" + Bound, "-" + Bound, "changed"], test.TakeLog());
    }

    [Fact]
    public async Task Sheets_that_cannot_be_drawn_are_replaced()
    {
        await using var test = new TestStage(BindClaude);
        var session = Session("a", "tool", agent: Claude);
        test.Stage.SelectPet("builtin-gemini");
        test.Show(session);

        var agent = test.Stage.Pets[1];
        test.Stage.ReportUndrawable(agent, agent.Actor.Pet);
        test.Show(session);
        test.Show(session);
        Assert.Equal(["builtin-gemini"], test.PetIds);
        Assert.Equal("tool", test.Main.Frame.Clip.Name);

        // The main pet goes back to the one before, and if need be to the default pet.
        test.Stage.SelectPet("builtin-claude");
        var broken = test.Main.Pet;
        test.Stage.ReportUndrawable(test.Stage.Main, broken);
        Assert.Equal(["builtin-gemini"], test.PetIds);
        Assert.Equal("builtin-gemini", test.Settings.Current.SelectedPet);
        Assert.Equal("I couldn't load that pet.", test.Main.Frame.Speech);
        test.Stage.ReportUndrawable(test.Stage.Main, test.Main.Pet);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        test.Stage.ReportUndrawable(test.Stage.Main, test.Main.Pet);
        Assert.Equal(["builtin-clawd"], test.PetIds);

        // Late news about a pet that is not there any more.
        test.Stage.ReportUndrawable(test.Stage.Main, broken);
        Assert.Equal(["builtin-clawd"], test.PetIds);
    }

    [Fact]
    public async Task A_sheet_that_cannot_be_drawn_at_the_start_stays_the_choice()
    {
        await using var test = new TestStage(s => s with { SelectedPet = "builtin-gemini" });
        test.Stage.ReportUndrawable(test.Stage.Main, test.Main.Pet);
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal(["changed"], test.TakeLog());
        Assert.Equal("I couldn't load that pet.", test.Main.Frame.Speech);
        Assert.Equal("builtin-gemini", test.Settings.Current.SelectedPet);

        test.Stage.SelectPet("builtin-claude");
        test.Stage.ReportUndrawable(test.Stage.Main, test.Main.Pet);
        Assert.Equal("builtin-clawd", test.Settings.Current.SelectedPet);
    }

    // ---- Commands

    [Fact]
    public async Task Summon_all_brings_one_of_each_side_by_side()
    {
        await using var test = new TestStage(prepare: test => test.Import("Fox"));
        Assert.False(test.Stage.HasSummoned);
        test.Command(new SummonAllCommand(), Session("a", "tool", "Read"));
        Assert.True(test.Stage.HasSummoned);
        Assert.Equal(["builtin-clawd", "default", "builtin-chatgpt", "builtin-claude", "builtin-deepseek", "builtin-gemini", "Fox"], test.PetIds);
        Assert.Equal([0, 200, 400, 600, 800, 1000, 1200], test.Stage.Pets.Select(pet => pet.Actor.Frame.Bounds.X));
        Assert.All(test.Stage.Pets, pet => Assert.Equal(TestStage.Desktop.Bottom, pet.Actor.Frame.Bounds.Bottom));
        // They all take part, each as well as it can: Fox only has one clip.
        Assert.All(test.Stage.Pets.SkipLast(1), pet => Assert.Equal("tool", pet.Actor.Frame.Clip.Name));
        Assert.All(test.Stage.Pets, pet => Assert.Equal("Read", pet.Actor.Frame.Speech));

        test.TakeLog();
        test.Command(new SummonAllCommand());
        Assert.Empty(test.TakeLog());
        test.Stage.DismissSummoned();
        Assert.Equal(["builtin-clawd"], test.PetIds);
        Assert.Equal(6, test.TakeLog().Length);
    }

    [Fact]
    public async Task Summon_all_leaves_agent_pets_and_broken_pets_out_of_it()
    {
        await using var test = new TestStage(BindClaude, test => test.Import("Fox"));
        File.WriteAllText(Path.Combine(test.Profile.Paths.PetsDirectory, "Fox", "pet.json"), "{");
        var session = Session("a", "tool", agent: Claude);
        test.Show(session);
        var agent = test[Bound];
        test.Command(new SummonAllCommand(), session);
        Assert.Same(agent, test[Bound]);
        Assert.Equal(7, test.Stage.Pets.Count);
        Assert.Equal(1200, agent.Frame.Bounds.X);
        Assert.Equal("tool", agent.Frame.Clip.Name);
        Assert.Equal("idle", test.Main.Frame.Clip.Name);
    }

    [Fact]
    public async Task Summoning_one_sends_the_others_home()
    {
        await using var test = new TestStage();
        var session = Session("a", "tool", "Read");
        var corner = test.Main.Frame.Bounds;
        test.Command(new SummonAllCommand(), session);
        test.Command(new SummonCommand("nobody"), session);
        Assert.Equal(6, test.Stage.Pets.Count);
        test.Wait(6);
        test.Command(new SummonCommand("builtin-claude"), session);
        Assert.Equal(["builtin-claude"], test.PetIds);
        Assert.Equal("builtin-claude", test.Settings.Current.SelectedPet);
        Assert.Equal(corner, test.Main.Frame.Bounds);
        // Still at work, but it has said so already.
        Assert.Equal(("tool", null), (test.Main.Frame.Clip.Name, test.Main.Frame.Speech));
    }

    [Fact]
    public async Task Choosing_a_summoned_pet_makes_the_two_change_places()
    {
        await using var test = new TestStage();
        test.Stage.SummonAll();
        test.Stage.SelectPet("builtin-deepseek");
        Assert.Equal(["builtin-deepseek", "default", "builtin-chatgpt", "builtin-claude", "builtin-clawd", "builtin-gemini"], test.PetIds);
        test.Stage.SummonAll();
        Assert.Equal(["builtin-chatgpt", "builtin-claude", "builtin-clawd", "builtin-deepseek", "builtin-gemini", "default"], test.PetIds.Order());
        Assert.Equal(6, test.Stage.Pets.Select(pet => pet.Key).Distinct().Count());
    }

    [Fact]
    public async Task A_deleted_pet_does_not_live_on_among_the_summoned()
    {
        await using var test = new TestStage(s => s with { SelectedPet = "Fox" }, test => test.Import("Fox"));
        test.Stage.SummonAll();
        Assert.Equal(7, test.Stage.Pets.Count);
        test.Library.Delete("Fox");
        test.Stage.SelectPet("builtin-clawd");
        Assert.Equal(["builtin-chatgpt", "builtin-claude", "builtin-clawd", "builtin-deepseek", "builtin-gemini", "default"], test.PetIds.Order());

        test.Import("Fox");
        test.Stage.SelectPet("Fox");
        test.Stage.SummonAll();
        test.Library.Delete("Fox");
        test.Stage.ReloadPets();
        Assert.Equal(["builtin-chatgpt", "builtin-claude", "builtin-clawd", "builtin-deepseek", "builtin-gemini", "default"], test.PetIds.Order());
    }

    [Fact]
    public async Task Say_and_animate_reach_every_pet()
    {
        await using var test = new TestStage(BindClaude, test => test.Import("Fox"));
        var session = Session("a", "tool", agent: Claude);
        test.Command(new SummonAllCommand(), session);
        test.Command(new SayCommand("Hello"), session);
        Assert.All(test.Stage.Pets, pet => Assert.Equal("Hello", pet.Actor.Frame.Speech));

        test.Command(new AnimateCommand("wiggle"), session);
        Assert.Equal(["Fox"], test.Stage.Pets.Where(pet => pet.Actor.Frame.Clip.Name != "wiggle").Select(pet => pet.Actor.Pet.Id));
        test.Command(new AnimateCommand("no such clip"), session);
        Assert.Equal("wiggle", test.Main.Frame.Clip.Name);
        test.Command(new AnimateCommand("idle"), session);
        Assert.DoesNotContain(test.Stage.Pets, pet => pet.Actor.Frame.Clip.Name == "wiggle");
        // The next thing the Agent does is shown again.
        test.Wait(1);
        test.Show(Session("a", "thinking", agent: Claude));
        Assert.Equal("thinking", test[Bound].Frame.Clip.Name);
    }

    // ---- Hiding

    [Fact]
    public async Task Pets_that_arrive_while_hidden_wait_with_the_others()
    {
        await using var test = new TestStage(BindClaude);
        test.Stage.ToggleHidden();
        Assert.True(test.Stage.IsHidden);
        test.Show(Session("a", "tool", agent: Claude));
        test.Command(new SummonAllCommand(), Session("a", "tool", agent: Claude));
        Assert.True(test.Stage.IsHidden);
        Assert.Equal(7, test.Stage.Pets.Count);
        Assert.All(test.Stage.Pets, pet => Assert.True(pet.Actor.Paused));
        Assert.Equal("tool", test.Stage.Presence[^1].Animation);
        test.Command(new AnimateCommand("wiggle"), Session("a", "tool", agent: Claude));
        Assert.All(test.Stage.Presence, pet => Assert.Equal("wiggle", pet.Animation));
        Assert.All(test.Stage.Pets, pet => Assert.True(pet.Actor.Paused));

        test.Stage.ToggleHidden();
        Assert.False(test.Stage.IsHidden);
        Assert.All(test.Stage.Pets, pet => Assert.False(pet.Actor.Paused));
    }

    [Fact]
    public async Task Hidden_pets_do_not_talk_to_themselves()
    {
        await using var test = new TestStage();
        test.Library.ImportQuotes(test.Profile.NewFile("idle.json", """{ "en": { "idle": ["So quiet."] } }"""), null);
        test.Stage.ReloadPets();
        test.Command(new SayCommand("Hello"));
        test.Stage.ToggleHidden();
        // What the tray menu does when it closes.
        test.Main.Paused = false;
        for (int i = 0; i < 400; i++)
        {
            test.Time.Advance(TimeSpan.FromSeconds(1));
            test.Show();
            Assert.NotEqual("So quiet.", test.Main.Frame.Speech);
        }
        Assert.Null(test.Main.Frame.Speech);
    }

    [Fact]
    public async Task Summoning_from_the_menu_shows_hidden_pets()
    {
        await using var test = new TestStage();
        test.Stage.ToggleHidden();
        test.Stage.SummonAll();
        Assert.False(test.Stage.IsHidden);
        Assert.All(test.Stage.Pets, pet => Assert.False(pet.Actor.Paused));
    }
}
