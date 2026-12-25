using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Settings;

/// <summary>Files that are damaged, or that another program keeps closed for longer than a start can wait.</summary>
public sealed class UnreadSettingsTests : IDisposable
{
    const string Damaged = "{\"selectedPet\":\"par";

    readonly TestProfile profile = new();

    string File => profile.Paths.SettingsFile;
    string Backup => File + ".bak";
    string Legacy => profile.Paths.LegacySettingsFile;
    string[] SetAside => Directory.GetFiles(profile.Paths.DataDirectory, "*.unread-*");

    public void Dispose() => profile.Dispose();

    void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
    }

    static string Json(string pet) => $$"""{"selectedPet":"{{pet}}"}""";
    static string LegacyJson(string pet) => $$"""{"Selected":"{{pet}}"}""";

    /// <param name="locked">A file that nobody else can open meanwhile.</param>
    SettingsService Open(string? locked = null)
    {
        using var other = locked == null ? null : new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
        return new(profile.Paths);
    }

    static Task SelectAsync(SettingsService settings, string pet)
    {
        settings.Update(current => current with { SelectedPet = pet });
        return settings.FlushAsync();
    }

    [Fact]
    public async Task The_previous_versions_file_is_tried_again_at_the_next_start()
    {
        Write(Legacy, LegacyJson("beta"));
        await using (var settings = Open(locked: Legacy))
        {
            Assert.Equal(PetLibrary.DefaultPet, settings.Current.SelectedPet);
            Assert.Equal([Legacy], settings.UnreadFiles);
        }
        Assert.False(System.IO.File.Exists(File));

        await using (var settings = Open())
        {
            Assert.Equal("beta", settings.Current.SelectedPet);
            Assert.Empty(settings.UnreadFiles);
        }
        Assert.True(System.IO.File.Exists(File));
    }

    [Fact]
    public async Task A_backup_is_tried_again_at_the_next_start_and_never_overwritten()
    {
        Write(File, Damaged);
        Write(Backup, Json("backup"));
        await using (var settings = Open(locked: Backup)) Assert.Equal([File, Backup], settings.UnreadFiles);
        await using (var settings = Open()) Assert.Equal("backup", settings.Current.SelectedPet);

        await using (var settings = Open(locked: Backup))
            foreach (string pet in (string[])["first", "second"]) await SelectAsync(settings, pet);
        Assert.Contains("second", System.IO.File.ReadAllText(File));
        Assert.Contains("first", System.IO.File.ReadAllText(Backup));
        Assert.Equal(new[] { Damaged, Json("backup") }.Order(), SetAside.Select(System.IO.File.ReadAllText).Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_a_change_by_the_user_replaces_a_file_that_could_not_be_read(bool isDamaged)
    {
        string content = isDamaged ? Damaged : Json("mine");
        Write(File, content);
        Write(Legacy, LegacyJson("beta"));
        await using var settings = Open(locked: isDamaged ? null : File);
        await settings.FlushAsync();
        Assert.Equal(content, System.IO.File.ReadAllText(File));

        await SelectAsync(settings, "new");
        Assert.Contains("new", System.IO.File.ReadAllText(File));
        Assert.Equal(content, System.IO.File.ReadAllText(Assert.Single(SetAside)));
    }

    [Fact]
    public async Task Says_where_the_file_is_after_a_save()
    {
        Write(File, Damaged);
        await using var settings = Open();
        List<Exception?> states = [];
        settings.SaveStateChanged += states.Add;
        Assert.Equal([File], settings.UnreadFiles);

        await SelectAsync(settings, "first");
        Assert.Equal(SetAside, settings.UnreadFiles);
        Assert.Equal(Damaged, System.IO.File.ReadAllText(Assert.Single(SetAside)));
        await SelectAsync(settings, "second");
        Assert.Equal(SetAside, settings.UnreadFiles);
        Assert.Equal([null], states);
    }

    [Fact]
    public async Task A_file_that_the_user_removed_needs_no_protection()
    {
        Write(File, Damaged);
        await using var settings = Open();
        System.IO.File.Delete(File);
        foreach (string pet in (string[])["first", "second"]) await SelectAsync(settings, pet);
        Assert.Empty(settings.UnreadFiles);
        Assert.Empty(SetAside);
        Assert.Contains("first", System.IO.File.ReadAllText(Backup));
    }
}
