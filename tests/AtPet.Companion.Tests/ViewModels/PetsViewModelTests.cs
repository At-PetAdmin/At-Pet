using System.Collections.Specialized;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Pets;
using AtPet.Core.Settings;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class PetsViewModelTests
{
    const string Lines = """{ "en": { "poke": ["Hey"] } }""";

    static void Run(Func<TestShell, PetsViewModel, Task> test) => UiLoop.Run(async ui =>
    {
        await using var shell = await TestShell.OpenAsync(ui);
        await test(shell, shell.Shell.Pets);
    });

    static async Task ImportAsync(TestShell test, string folder)
    {
        test.Dialogs.Picks.Enqueue(folder);
        await test.Shell.Pets.ImportFolderCommand.ExecuteAsync(null);
    }

    static string OnDesktop(TestShell test) => test.Host.Stage.Main.Actor.Pet.Id;

    [Fact]
    public void Lists_all_pets_and_selects_the_one_on_the_desktop() => Run((_, pets) =>
    {
        Assert.Equal(["Clawd", "Octocat", "ChatGPT", "Claude", "DeepSeek", "Gemini"], pets.Pets.Select(pet => pet.Name));
        Assert.Equal(PetLibrary.DefaultPet, pets.Selected!.Id);
        Assert.True(pets.IsSelectedCurrent);
        Assert.Equal(["On your desktop", "Included", "Included", "Included", "Included", "Included"], pets.Pets.Select(pet => pet.Caption));
        Assert.Equal("Clawd, On your desktop", pets.Selected.Summary);
        Assert.False(pets.UseCommand.CanExecute(null));
        Assert.False(pets.CanChange);
        return Task.CompletedTask;
    });

    [Fact]
    public void Selecting_only_previews_and_the_button_changes_the_desktop() => Run((test, pets) =>
    {
        pets.Selected = pets.Pets.Single(pet => pet.Id == "builtin-claude");
        Assert.Equal("builtin-claude", pets.Preview!.Pet.Id);
        Assert.Equal(PetLibrary.DefaultPet, OnDesktop(test));

        pets.UseCommand.Execute(null);
        Assert.Equal("builtin-claude", OnDesktop(test));
        Assert.Equal("builtin-claude", test.Host.Settings.Current.SelectedPet);
        Assert.Equal("builtin-claude", pets.Pets.Single(pet => pet.IsCurrent).Id);
        Assert.False(pets.UseCommand.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public void Follows_a_change_of_pet_from_outside_and_keeps_the_selection() => Run((test, pets) =>
    {
        pets.Selected = pets.Pets[2];
        var before = pets.Pets.ToList();
        test.Host.Stage.SelectPet("builtin-gemini");
        Assert.Equal("builtin-gemini", pets.Pets.Single(pet => pet.IsCurrent).Id);
        Assert.Same(before[2], pets.Selected);
        Assert.Equal(before, pets.Pets);
        return Task.CompletedTask;
    });

    [Fact]
    public void An_imported_folder_is_selected_but_not_used() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Rex"));
        Assert.Equal("Rex", pets.SelectedName);
        Assert.Equal("Imported", pets.Selected!.Caption);
        Assert.Equal(new(NoticeKind.Success, "Rex was imported"), pets.Notice);
        Assert.Equal(PetLibrary.DefaultPet, OnDesktop(test));
        Assert.True(pets.CanChange);
        Assert.False(pets.IsImporting);
    });

    [Fact]
    public void Imports_a_manifest_and_a_separate_picture() => Run(async (test, pets) =>
    {
        string folder = test.Profile.NewPet("Loose");
        test.Dialogs.Picks.Enqueue(Path.Combine(folder, "pet.json"));
        test.Dialogs.Picks.Enqueue(Path.Combine(folder, "spritesheet.png"));
        await pets.ImportFilesCommand.ExecuteAsync(null);
        Assert.Equal("Loose", pets.SelectedName);
    });

    [Fact]
    public void Cancelling_a_picker_changes_nothing() => Run(async (test, pets) =>
    {
        await pets.ImportFolderCommand.ExecuteAsync(null);
        await pets.ImportFilesCommand.ExecuteAsync(null);
        test.Dialogs.Picks.Enqueue(Path.Combine(test.Profile.NewPet("Half"), "pet.json"));
        await pets.ImportFilesCommand.ExecuteAsync(null);
        await pets.Quotes.ImportSharedCommand.ExecuteAsync(null);
        Assert.Null(pets.Notice);
        Assert.Equal(6, pets.Pets.Count);
    });

    [Fact]
    public void A_bad_folder_is_explained() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Broken", "{ \"name\": \"x\",\n oops }"));
        Assert.Equal(NoticeKind.Error, pets.Notice!.Kind);
        Assert.Contains("line 2", pets.Notice.Detail);
        Assert.Equal(6, pets.Pets.Count);
        Assert.False(pets.IsImporting);
    });

    [Fact]
    public void A_pet_that_broke_after_its_import_stays_repairable() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Rex"));
        File.Delete(Path.Combine(test.Profile.Paths.PetsDirectory, "Rex", "spritesheet.png"));
        test.Shell.Close();
        pets.Selected!.Reload();
        test.Shell.Open();
        pets.Selected = pets.Pets[0];
        pets.Selected = pets.Pets.Single(pet => pet.Id == "Rex");

        Assert.Equal("Can't be shown", pets.Selected.Caption);
        Assert.Equal("The picture named in pet.json was not found.", pets.SelectedProblem);
        Assert.Null(pets.Preview);
        Assert.False(pets.UseCommand.CanExecute(null));
        Assert.True(pets.EditCommand.CanExecute(null));
        Assert.True(pets.DeleteCommand.CanExecute(null));
    });

    [Fact]
    public void The_problem_of_a_broken_pet_disappears_with_the_next_selection() => Run((_, pets) =>
    {
        pets.Selected = pets.Pets[1];
        pets.ReportUndrawable(new InvalidDataException());
        Assert.True(pets.HasSelectedProblem);

        bool? shown = null;
        pets.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(pets.HasSelectedProblem)) shown = pets.HasSelectedProblem; };
        pets.Selected = pets.Pets[2];
        Assert.False(shown);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_picture_windows_cannot_decode_is_reported() => Run((_, pets) =>
    {
        pets.Selected = pets.Pets[1];
        pets.ReportUndrawable(new InvalidDataException());
        Assert.Null(pets.Preview);
        Assert.Equal("Windows can't open this picture.", pets.SelectedProblem);
        Assert.False(pets.UseCommand.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public void Editing_shows_mistakes_until_the_manifest_is_valid() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Rex"));
        List<Notice?> problems = [];
        test.Dialogs.Edit = editor =>
        {
            string good = editor.Text;
            Assert.Equal("pet.json of Rex", editor.Title);
            editor.Text = "{\r\"name\": \"Rex\",\r]";
            Assert.False(editor.Save());
            problems.Add(editor.Problem);
            editor.Text = good.Replace("[10, 10]", "[500, 500]");
            Assert.False(editor.Save());
            problems.Add(editor.Problem);
            editor.Text = good.Replace("Rex", "Rexy").Replace("[10, 10]", "[20, 10]");
            Assert.True(editor.Save());
            problems.Add(editor.Problem);
            return true;
        };
        await pets.EditCommand.ExecuteAsync(null);

        Assert.Contains("line 3", problems[0]!.Detail);
        Assert.StartsWith("The cell size", problems[1]!.Detail);
        Assert.Null(problems[2]);
        Assert.Equal("Rexy", pets.SelectedName);
        Assert.Equal(20, pets.Preview!.Pet.Cell.Width);
        Assert.Equal(NoticeKind.Success, pets.Notice!.Kind);
    });

    /// <summary>A screen reader only says it again when the message is shown anew.</summary>
    [Fact]
    public void Another_attempt_that_fails_for_the_same_reason_shows_it_again() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Rex"));
        List<Notice?> shown = [];
        test.Dialogs.Edit = editor =>
        {
            editor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ManifestEditor.Problem)) shown.Add(editor.Problem); };
            editor.Text = "{";
            return editor.Save() || editor.Save();
        };
        await pets.EditCommand.ExecuteAsync(null);
        Assert.Equal([NoticeKind.Error, null, NoticeKind.Error], shown.Select(problem => problem?.Kind));
    });

    [Fact]
    public void A_new_name_moves_the_pet_and_keeps_it_selected() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Zoe"));
        await ImportAsync(test, test.Profile.NewPet("Bob"));
        pets.Selected = pets.Pets[^1];
        // What a ListView does to its selection.
        pets.Pets.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Move) pets.Selected = null;
        };
        test.Dialogs.Edit = editor =>
        {
            editor.Text = editor.Text.Replace("Zoe", "Amy");
            return editor.Save();
        };
        await pets.EditCommand.ExecuteAsync(null);
        Assert.Equal(["Amy", "Bob"], pets.Pets.Where(pet => !pet.IsBundled).Select(pet => pet.Name));
        Assert.Equal("Amy", pets.SelectedName);
    });

    [Fact]
    public void Deleting_needs_a_yes_and_forgets_the_pet_everywhere() => Run(async (test, pets) =>
    {
        await ImportAsync(test, test.Profile.NewPet("Rex"));
        pets.Preview!.Size = 150;
        pets.Preview.Speed = 20;
        pets.UseCommand.Execute(null);
        test.Host.Settings.Update(s => s with { AgentPets = s.AgentPets.Add("kimicode", "Rex").Add("claudecode", "builtin-claude") });

        await pets.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["Delete Rex?"], test.Dialogs.Questions);
        Assert.Equal("Rex", OnDesktop(test));

        test.Dialogs.Confirms = true;
        await pets.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(PetLibrary.DefaultPet, OnDesktop(test));
        Assert.Equal(6, pets.Pets.Count);
        Assert.Equal(PetLibrary.DefaultPet, pets.Selected!.Id);
        Assert.Equal(new(NoticeKind.Success, "Rex was deleted"), pets.Notice);
        var settings = test.Host.Settings.Current;
        Assert.Empty(settings.SizePercent);
        Assert.Empty(settings.ClipFps);
        Assert.Equal(["claudecode"], settings.AgentPets.Keys);
    });

    [Fact]
    public void Lines_can_be_imported_and_reset_for_one_pet_and_for_all() => Run(async (test, pets) =>
    {
        var quotes = pets.Quotes;
        string file = test.Profile.NewFile("lines.json", Lines);
        Assert.Equal("Says the lines it came with", quotes.PetText);
        Assert.False(quotes.ResetPetCommand.CanExecute(null));
        Assert.False(quotes.ResetSharedCommand.CanExecute(null));

        test.Dialogs.Picks.Enqueue(file);
        await quotes.ImportSharedCommand.ExecuteAsync(null);
        Assert.Equal("Says the lines you imported for all pets", quotes.PetText);
        Assert.Equal(["Hey"], test.Host.Stage.Main.Actor.Pet.Quotes[QuoteCategory.Poke]);

        test.Dialogs.Picks.Enqueue(file);
        await quotes.ImportForPetCommand.ExecuteAsync(null);
        Assert.Equal("Says the lines you imported for it", quotes.PetText);

        quotes.ResetPetCommand.Execute(null);
        quotes.ResetSharedCommand.Execute(null);
        Assert.Equal("Says the lines it came with", quotes.PetText);
        Assert.Equal("No file imported", quotes.SharedText);
        Assert.Empty(test.Host.Stage.Main.Actor.Pet.Quotes[QuoteCategory.Poke]);
        Assert.False(quotes.ResetSharedCommand.CanExecute(null));
    });

    [Fact]
    public void A_file_without_lines_is_explained() => Run(async (test, pets) =>
    {
        test.Dialogs.Picks.Enqueue(test.Profile.NewFile("empty.json", "{}"));
        await pets.Quotes.ImportSharedCommand.ExecuteAsync(null);
        Assert.Equal(NoticeKind.Error, pets.Notice!.Kind);
        Assert.StartsWith("The file has no lines", pets.Notice.Detail);
    });

    [Fact]
    public void Follows_the_language() => Run((test, pets) =>
    {
        test.Host.Settings.Update(s => s with { Language = AppLanguage.Chinese });
        Assert.Equal("当前桌宠", pets.Pets[0].Caption);
        Assert.Equal("待机", pets.Preview!.Clip.Label);
        Assert.Equal("使用自带的语录", pets.Quotes.PetText);
        return Task.CompletedTask;
    });
}
