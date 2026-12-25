using System.Collections.Concurrent;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Pets;

public sealed class PetLibraryTests : IDisposable
{
    const string Cat = """{"name":"Imported Cat","sprite":"cat.png","cell":[32,32],"animations":{"idle":{"row":0,"frames":2}}}""";

    readonly TestProfile profile = new();

    PetLibrary Library => profile.Library;

    public void Dispose() => profile.Dispose();

    PetDefinition Load(string id) => Library.Load(id, AppLanguage.English);

    IEnumerable<string> CustomIds => Library.List().Where(pet => !pet.IsBundled).Select(pet => pet.Id);

    static PetProblem ProblemOf(Action action) => Assert.Throws<PetException>(action).Problem;

    /// <summary>Nothing of a failed import may stay behind.</summary>
    void AssertLibraryIsEmpty() =>
        Assert.True(!Directory.Exists(profile.Paths.PetsDirectory) || !Directory.EnumerateFileSystemEntries(profile.Paths.PetsDirectory).Any());

    [Fact]
    public void Importing_a_folder_copies_the_pet_and_numbers_duplicates()
    {
        string source = profile.WriteSource("src", Cat);
        File.WriteAllText(Path.Combine(source, "quotes.json"), """{"en":{"done":["purr"]}}""");
        File.WriteAllText(Path.Combine(source, "notes.txt"), "not part of a pet");
        Assert.Equal("Imported Cat", Library.ImportFolder(source));
        Assert.Equal("Imported Cat-2", Library.ImportFolder(source + Path.DirectorySeparatorChar));

        var pet = Load("Imported Cat");
        Assert.Equal(("Imported Cat", new PixelSize(64, 32), new PixelSize(32, 32)), (pet.Name, pet.Sheet, pet.Cell));
        Assert.Equal(["purr"], pet.Quotes[QuoteCategory.Done]);
        string folder = Path.Combine(profile.Paths.PetsDirectory, "Imported Cat");
        Assert.Equal(Path.Combine(folder, "cat.png"), pet.SheetPath);
        Assert.Equal(["cat.png", "pet.json", "quotes.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
        Assert.Equal(2, Directory.GetFileSystemEntries(profile.Paths.PetsDirectory).Length);
    }

    [Fact]
    public void The_examples_of_the_guide_work()
    {
        string[] examples = [.. File.ReadAllText(TestProfile.PetGuide).ReplaceLineEndings("\n")
            .Split("```json\n").Skip(1).Select(rest => rest[..rest.IndexOf("```", StringComparison.Ordinal)])];
        Assert.Equal(2, examples.Length);
        string source = profile.WriteSource("src", examples[0], "spritesheet.png", Images.Png(640, 576));
        File.WriteAllText(Path.Combine(source, "quotes.json"), examples[1]);

        var pet = Load(Library.ImportFolder(source));
        Assert.Equal(("Chestnut", new PixelSize(160, 192), 1.25, "idle"), (pet.Name, pet.Cell, pet.Scale, pet.DefaultClip.Name));
        Assert.Equal(["idle 4: 0 1 2 3", "walk 8: 4 5 6 7", "tool 8: 8 9 10 9", "done 8: 10 11"],
            pet.Clips.Select(clip => $"{clip.Name} {clip.FramesPerSecond}: {string.Join(' ', clip.Frames)}"));
        Assert.All(Enum.GetValues<QuoteCategory>(), category => Assert.NotEmpty(pet.Quotes[category]));
    }

    [Fact]
    public void Importing_files_renames_the_sheet_after_its_real_format()
    {
        string source = profile.WriteSource("src", """{"name":"栗子","spriteSheet":"old.png","sprite":"x.png","cell":[32,32],"scale":2}""",
            "Sheet.PNG", Images.WebPExtended(64, 32));
        string id = Library.ImportFiles(Path.Combine(source, "pet.json"), Path.Combine(source, "Sheet.PNG"));
        Assert.Equal("栗子", id);
        Assert.Equal(("spritesheet.webp", 2d), (Path.GetFileName(Load(id).SheetPath), Load(id).Scale));
        string manifest = Library.ReadManifest(id);
        Assert.Contains("栗子", manifest);
        Assert.DoesNotContain("spriteSheet", manifest);
    }

    [Theory]
    [InlineData("""{"sprite":"cat.png","cell":[32,32]}""", "cat")]
    [InlineData("""{"name":42,"sprite":"cat.png","cell":[32,32]}""", "cat")]
    [InlineData("""{"name":"a/b:c ","sprite":"cat.png","cell":[32,32]}""", "a-b-c")]
    [InlineData("""{"name":"..","sprite":"cat.png","cell":[32,32]}""", "custom-pet")]
    [InlineData("""{"name":"CON","sprite":"cat.png","cell":[32,32]}""", "custom-pet")]
    [InlineData("""{"name":"Default","sprite":"cat.png","cell":[32,32]}""", "Default-2")]
    public void Ids_are_safe_folder_names(string manifest, string expected)
    {
        string source = profile.WriteSource("src", manifest);
        Assert.Equal(expected, Library.ImportFiles(Path.Combine(source, "pet.json"), Path.Combine(source, "cat.png")));
        Assert.Equal(expected, Load(expected).Id);
    }

    [Fact]
    public void Long_names_still_allow_own_quotes()
    {
        string source = profile.WriteSource("src", $$"""{"name":"{{new string('猫', 90)}}","sprite":"cat.png","cell":[32,32]}""");
        string id = Library.ImportFolder(source);
        Library.ImportQuotes(profile.WriteText("q.json", """{"en":{"poke":["mew"]}}"""), id);
        Assert.True(Library.HasOwnQuotes(id));
        Assert.Equal(["mew"], Load(id).Quotes[QuoteCategory.Poke]);
    }

    [Fact]
    public async Task Parallel_imports_never_share_a_folder()
    {
        string source = profile.WriteSource("src", Cat);
        ConcurrentBag<string> ids = [];
        // Separate libraries, as in two processes: only the file system can keep them apart.
        await Parallel.ForAsync(0, 12, TestContext.Current.CancellationToken, (_, _) =>
        {
            ids.Add(new PetLibrary(profile.Paths).ImportFolder(source));
            return ValueTask.CompletedTask;
        });
        Assert.Equal(12, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal("Imported Cat", Load(id).Name));
        Assert.Equal(12, Directory.GetFileSystemEntries(profile.Paths.PetsDirectory).Length);
    }

    [Theory]
    [InlineData("{broken", PetProblem.InvalidJson)]
    [InlineData("[1]", PetProblem.InvalidJson)]
    [InlineData("""{"cell":[32,32]}""", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":"../cat.png"}""", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":"dog.png"}""", PetProblem.SpriteMissing)]
    [InlineData("""{"sprite":"pet.json"}""", PetProblem.UnsupportedImage)]
    [InlineData("""{"sprite":"cat.png","cell":[65,32]}""", PetProblem.InvalidAtlasSize)]
    public void A_rejected_folder_leaves_nothing_behind(string manifest, PetProblem expected)
    {
        string source = profile.WriteSource("src", manifest);
        Assert.Equal(expected, ProblemOf(() => Library.ImportFolder(source)));
        AssertLibraryIsEmpty();
    }

    [Fact]
    public void Missing_and_oversized_sources_are_rejected()
    {
        string source = profile.WriteSource("src", Cat);
        string manifest = Path.Combine(source, "pet.json"), sprite = Path.Combine(source, "cat.png");
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Library.ImportFolder(profile.PathOf("nowhere"))));
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Library.ImportFiles(profile.PathOf("no.json"), sprite)));
        Assert.Equal(PetProblem.SpriteMissing, ProblemOf(() => Library.ImportFiles(manifest, profile.PathOf("no.png"))));
        Assert.Equal(PetProblem.UnsupportedImage, ProblemOf(() => Library.ImportFiles(manifest, manifest)));

        using (var stream = File.OpenWrite(sprite)) stream.SetLength((64 << 20) + 1);
        Assert.Equal(PetProblem.TooLarge, ProblemOf(() => Library.ImportFolder(source)));
        Assert.Equal(PetProblem.TooLarge, ProblemOf(() => Library.ImportFiles(manifest, sprite)));
        File.WriteAllText(manifest, new string(' ', (2 << 20) + 1));
        Assert.Equal(PetProblem.TooLarge, ProblemOf(() => Library.ImportFolder(source)));
        AssertLibraryIsEmpty();
    }

    [Fact]
    public void A_sheet_that_was_cut_off_is_refused_when_importing_and_loading()
    {
        byte[] cut = File.ReadAllBytes(Path.Combine(TestProfile.BundledPets, "spritesheet.png"))[..20_000];
        string source = profile.WriteSource("src", Cat, image: cut);
        Assert.Equal(PetProblem.IncompleteImage, ProblemOf(() => Library.ImportFolder(source)));
        Assert.Equal(PetProblem.IncompleteImage, ProblemOf(() => Library.ImportFiles(Path.Combine(source, "pet.json"), Path.Combine(source, "cat.png"))));
        AssertLibraryIsEmpty();

        profile.WritePet("cat", Cat, image: cut);
        Assert.Equal(PetProblem.IncompleteImage, ProblemOf(() => Load("cat")));
    }

    [Fact]
    public void Links_are_never_followed()
    {
        string source = profile.WriteSource("src", Cat), link = profile.PathOf("sources", "link");
        TestProfile.Link(link, source);
        Assert.Equal(PetProblem.LinkedPath, ProblemOf(() => Library.ImportFolder(link)));

        string linkedPet = Path.Combine(profile.Paths.PetsDirectory, "linked");
        TestProfile.Link(linkedPet, source);
        Assert.Empty(CustomIds);
        Assert.Equal(PetProblem.LinkedPath, ProblemOf(() => Load("linked")));
        Assert.Equal(PetProblem.LinkedPath, ProblemOf(() => Library.SaveManifest("linked", Cat)));
        Assert.False(Library.Delete("linked"));
        Assert.True(File.Exists(Path.Combine(source, "pet.json")));
        Directory.Delete(linkedPet);
    }

    [Fact]
    public void A_linked_library_is_ignored_and_never_written()
    {
        string elsewhere = Directory.CreateDirectory(profile.PathOf("elsewhere")).FullName;
        TestProfile.Link(profile.Paths.PetsDirectory, elsewhere);
        Assert.Empty(CustomIds);
        Assert.Equal(PetProblem.LinkedPath, ProblemOf(() => Library.ImportFolder(profile.WriteSource("src", Cat))));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
        Directory.Delete(profile.Paths.PetsDirectory);
    }

    [Fact]
    public void Listing_shows_readable_names_and_skips_foreign_folders()
    {
        profile.WritePet("zebra", Cat);
        profile.WritePet("zebra-2", Cat);
        profile.WritePet("broken", "{");
        profile.WritePet(".staging-left-by-a-crash", Cat);
        Directory.CreateDirectory(Path.Combine(profile.Paths.PetsDirectory, "empty"));
        Assert.Equal([new("broken", "broken", false), new("zebra", "Imported Cat", false), new("zebra-2", "zebra-2", false)],
            Library.List().Where(pet => !pet.IsBundled));
    }

    [Fact]
    public void Saving_a_manifest_applies_only_valid_content()
    {
        string id = Library.ImportFolder(profile.WriteSource("src", Cat));
        Library.SaveManifest(id, Cat.Replace("Imported", "Edited"));
        Assert.Equal("Edited Cat", Load(id).Name);

        foreach (var (json, problem) in new[]
        {
            ("{invalid", PetProblem.InvalidJson), ("""{"sprite":"other.png"}""", PetProblem.SpriteMissing),
            ("""{"sprite":"cat.png","cell":[32.5,32]}""", PetProblem.InvalidAtlasSize),
            ("\"" + new string('猫', 1 << 20) + "\"", PetProblem.TooLarge)
        })
            Assert.Equal(problem, ProblemOf(() => Library.SaveManifest(id, json)));
        Assert.Equal("Edited Cat", Load(id).Name);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(profile.Paths.PetsDirectory, id)).Length);
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Library.SaveManifest("nobody", Cat)));
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Library.ReadManifest("nobody")));
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Load("nobody")));
        Assert.Equal(PetProblem.InvalidId, ProblemOf(() => Load("../data")));
    }

    [Fact]
    public void Read_only_sources_become_editable_and_deletable()
    {
        string source = profile.WriteSource("src", Cat);
        foreach (string file in Directory.GetFiles(source)) File.SetAttributes(file, FileAttributes.ReadOnly);
        string id = Library.ImportFolder(source);
        Library.SaveManifest(id, Cat);
        // Older versions kept the attribute.
        File.SetAttributes(Load(id).SheetPath, FileAttributes.ReadOnly);
        Assert.True(Library.Delete(id));
        AssertLibraryIsEmpty();
    }

    [Fact]
    public void Deleting_removes_the_pet_and_its_quotes()
    {
        string id = Library.ImportFolder(profile.WriteSource("src", Cat));
        Library.ImportQuotes(profile.WriteText("q.json", """{"en":{"error":["custom"]}}"""), id);
        Assert.True(Library.Delete(id));
        Assert.False(Library.HasOwnQuotes(id));
        Assert.Empty(CustomIds);
        Assert.False(Library.Delete(id));
        Assert.False(Library.Delete(".."));
        AssertLibraryIsEmpty();
    }

    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public void A_pet_in_use_is_deleted_completely_or_not_at_all(FileShare share)
    {
        string id = Library.ImportFolder(profile.WriteSource("src", Cat));
        using (new FileStream(Load(id).SheetPath, FileMode.Open, FileAccess.Read, share))
        {
            Assert.ThrowsAny<IOException>(() => Library.Delete(id));
            Assert.Equal("Imported Cat", Load(id).Name);
        }
        Assert.True(Library.Delete(id));
        AssertLibraryIsEmpty();
    }

    [Fact]
    public void Abandoned_staging_folders_are_cleaned_up_by_the_next_import()
    {
        string old = profile.WritePet(".staging-old", Cat), recent = profile.WritePet(".staging-recent", Cat);
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));
        Library.ImportFolder(profile.WriteSource("src", Cat));
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(recent));
    }

    [Fact]
    public void Own_quotes_beat_shared_quotes_beat_the_pets_own_file()
    {
        string folder = profile.WritePet("My Pet", """{"sprite":"cat.png","cell":[32,32],"quotes":["manifest"],"pokeQuotes":["other"]}""");
        Assert.Equal(["manifest"], Load("My Pet").Quotes[QuoteCategory.Poke]);
        File.WriteAllText(Path.Combine(folder, "quotes.json"), """{"en":{"poke":["file"],"idle":["file idle"],"error":["file error"]}}""");
        Assert.Equal(["file"], Load("My Pet").Quotes[QuoteCategory.Poke]);
        Library.ImportQuotes(profile.WriteText("all.json", """{"en":{"poke":["all"],"waiting":["all idle"]}}"""), null);
        Assert.Equal(["all"], Load("My Pet").Quotes[QuoteCategory.Poke]);
        Library.ImportQuotes(profile.WriteText("own.json", """{"en":{"poke":[{"text":"own"}]}}"""), "My Pet");

        var quotes = Load("My Pet").Quotes;
        Assert.Equal(["own"], quotes[QuoteCategory.Poke]);
        Assert.Equal(["all idle"], quotes[QuoteCategory.Idle]);
        Assert.Equal(["file error"], quotes[QuoteCategory.Error]);
        Assert.True(File.Exists(Path.Combine(profile.Paths.PetQuotesDirectory, "My%20Pet.json")));

        Assert.True(Library.ResetQuotes("My Pet"));
        Assert.False(Library.ResetQuotes("My Pet"));
        Assert.Equal(["all"], Load("My Pet").Quotes[QuoteCategory.Poke]);
    }

    [Fact]
    public void A_broken_quote_file_does_not_hide_the_pet_or_the_other_files()
    {
        profile.WritePet("cat", """{"sprite":"cat.png","cell":[32,32],"pokeQuotes":"manifest"}""");
        Directory.CreateDirectory(profile.Paths.PetQuotesDirectory);
        File.WriteAllText(Path.Combine(profile.Paths.PetQuotesDirectory, "cat.json"), "{");
        File.WriteAllText(profile.Paths.GlobalQuotesFile, """{"en":{"idle":["all"]}}""");
        Assert.Equal(["all"], Load("cat").Quotes[QuoteCategory.Idle]);
        Assert.Equal(["manifest"], Load("cat").Quotes[QuoteCategory.Poke]);
    }

    [Fact]
    public void Useless_quote_files_keep_the_previous_ones()
    {
        Library.ImportQuotes(profile.WriteText("good.json", """{"en":{"poke":["good"]}}"""), null);
        Assert.Equal(PetProblem.NoQuotes, ProblemOf(() => Library.ImportQuotes(profile.WriteText("a.json", """{"en":{}}"""), null)));
        Assert.Equal(PetProblem.InvalidJson, ProblemOf(() => Library.ImportQuotes(profile.WriteText("b.json", "nope"), null)));
        Assert.Equal(PetProblem.NotFound, ProblemOf(() => Library.ImportQuotes(profile.PathOf("none.json"), null)));
        Assert.Equal(PetProblem.InvalidId, ProblemOf(() => Library.ImportQuotes(profile.PathOf("good.json"), "a/b")));
        Assert.Contains("good", File.ReadAllText(profile.Paths.GlobalQuotesFile));
    }

    [Fact]
    public void Text_files_may_use_any_unicode_encoding()
    {
        string folder = profile.WritePet("cat", Cat);
        File.WriteAllText(Path.Combine(folder, "pet.json"), Cat, System.Text.Encoding.Unicode);
        Assert.Equal("Imported Cat", Load("cat").Name);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("A/B")]
    [InlineData(@"A\B")]
    [InlineData("A:B")]
    [InlineData("A.")]
    [InlineData("A ")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    [InlineData("a*")]
    [InlineData("NUL")]
    [InlineData("con.png")]
    [InlineData("Lpt1 .txt")]
    [InlineData("com²")]
    public void Unsafe_names(string? name) => Assert.False(PetLibrary.IsSafeName(name));

    [Theory]
    [InlineData("My Pet")]
    [InlineData("栗子")]
    [InlineData(".hidden")]
    [InlineData("console.png")]
    [InlineData("a.b.c")]
    public void Safe_names(string name) => Assert.True(PetLibrary.IsSafeName(name));
}
