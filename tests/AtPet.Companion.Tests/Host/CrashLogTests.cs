using Microsoft.Extensions.Time.Testing;

namespace AtPet.Companion.Tests.Host;

public sealed class CrashLogTests : IDisposable
{
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("atpet-log-");
    readonly FakeTimeProvider time = new(new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));

    string Folder => Path.Combine(root.FullName, "logs");
    string[] Files => [.. Directory.GetFiles(Folder).Order(StringComparer.Ordinal).Select(file => Path.GetFileName(file))];

    public void Dispose() => root.Delete(recursive: true);

    [Fact]
    public void Writes_down_what_happened_when_and_where()
    {
        new CrashLog(Folder, time).Write("Pet Fox", new InvalidOperationException("No legs"));
        Assert.Equal("crash-20260301-120000-0000000.log", Assert.Single(Files));
        string text = File.ReadAllText(Path.Combine(Folder, Files[0]));
        Assert.StartsWith("2026-03-01T12:00:00", text);
        Assert.Contains("At-Pet ", text);
        Assert.Contains("Pet Fox\nSystem.InvalidOperationException: No legs", text);
    }

    [Fact]
    public void Keeps_the_last_ten_and_leaves_other_files_alone()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "notes.txt"), "");
        var log = new CrashLog(Folder, time);
        for (int i = 1; i <= 12; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            log.Write("Test", new Exception($"Problem {i}"));
        }
        Assert.Equal(11, Files.Length);
        Assert.Equal("crash-20260301-120003-0000000.log", Files[0]);
        Assert.Contains("notes.txt", Files);
    }

    [Fact]
    public void A_problem_that_repeats_is_written_once()
    {
        var log = new CrashLog(Folder, time);
        foreach (string problem in (string[])["A", "A", "A", "B", "A"])
        {
            time.Advance(TimeSpan.FromSeconds(1));
            log.Write("Test", new Exception(problem));
        }
        Assert.Equal(3, Files.Length);
    }

    [Fact]
    public void An_error_noticed_in_several_places_is_written_once()
    {
        var log = new CrashLog(Folder, time);
        var error = new Exception("Problem");
        string? file = log.Write("Start", error);
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(file, log.Write("UI", error));
        Assert.Equal(file, Path.Combine(Folder, Assert.Single(Files)));
    }

    [Fact]
    public void Never_makes_things_worse()
    {
        string file = Path.Combine(root.FullName, "file");
        File.WriteAllText(file, "");
        Assert.Null(new CrashLog(Path.Combine(file, "logs"), time).Write("Test", new Exception("Problem")));
    }
}
