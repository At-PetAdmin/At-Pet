using System.Collections.Concurrent;
using System.Text.Json;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Settings;

public sealed class SettingsServiceTests : IDisposable
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    static readonly byte[] Truncated = [.. "{\"selectedPet\":\"partial"u8];

    readonly TestProfile profile = new();
    readonly SignallingTime time = new();

    string File => profile.Paths.SettingsFile;
    string Backup => File + ".bak";

    public void Dispose() => profile.Dispose();

    SettingsService Open() => new(profile.Paths, time);

    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    AppSettings Reopen() => Open().Current;

    void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
    }

    /// <summary>Has its own clock, because its timers must not be taken for those of the service under test.</summary>
    async Task SaveAsync(Func<AppSettings, AppSettings> change)
    {
        await using SettingsService settings = new(profile.Paths);
        settings.Update(change);
    }

    [Fact]
    public async Task Everything_survives_a_restart()
    {
        AppSettings expected = new()
        {
            SelectedPet = "My Pet", Language = AppLanguage.Chinese, Theme = AppTheme.Dark,
            FreeMovement = false, WindowDocking = false, Gravity = true, GravityScale = 1.75,
            ApiPort = 18765, RequireApiKey = false, GatewayEnabled = false, ForwardPermissions = false, ShowSubagents = true
        };
        expected = expected with
        {
            SizePercent = expected.SizePercent.Add("My Pet", 155),
            ClipFps = expected.ClipFps.Add(AppSettings.ClipKey("My Pet", "a/b"), 9),
            MutedAgents = expected.MutedAgents.Add("trae"),
            AgentPets = expected.AgentPets.Add("kimicode", "builtin-deepseek")
        };
        await SaveAsync(_ => expected);

        var actual = Reopen();
        Assert.Equal(expected with { SizePercent = actual.SizePercent, ClipFps = actual.ClipFps, MutedAgents = actual.MutedAgents,
            AgentPets = actual.AgentPets }, actual);
        Assert.Equal(expected.SizePercent, actual.SizePercent);
        Assert.Equal(expected.ClipFps, actual.ClipFps);
        Assert.Equal(expected.MutedAgents, actual.MutedAgents);
        Assert.Equal(expected.AgentPets, actual.AgentPets);
        Assert.Equal(9, actual.FpsOf("My Pet", new("a/b", [0], 4)));

        string json = System.IO.File.ReadAllText(File);
        Assert.Contains("\n  \"selectedPet\": \"My Pet\"", json);
        Assert.Contains("\"language\": \"Chinese\"", json);
        Assert.Contains("\"theme\": \"Dark\"", json);
    }

    [Theory]
    [InlineData("""{"gravity":true}""")]
    [InlineData("""{"gravity":true,"theme":99}""")]
    public void Old_or_undefined_theme_uses_the_system_setting(string json)
    {
        Write(File, json);
        var current = Reopen();
        Assert.Equal(AppTheme.System, current.Theme);
        Assert.True(current.Gravity);
    }

    [Fact]
    public async Task Updates_apply_at_once_and_are_written_together()
    {
        await SaveAsync(settings => settings);
        await using var settings = Open();
        List<(int Thread, double Gravity)> changes = [];
        settings.Changed += current => changes.Add((Environment.CurrentManagedThreadId, current.GravityScale));

        for (int i = 1; i <= 20; i++)
        {
            settings.Update(current => current with { GravityScale = i / 10d });
            Assert.Equal(i / 10d, settings.Current.GravityScale);
        }
        settings.Update(current => current);
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (Environment.CurrentManagedThreadId, i / 10d)), changes);

        // Written by the timer alone, once.
        while (await time.NextTimerAsync() != TimeSpan.FromMilliseconds(250)) { }
        Assert.Equal(1, Reopen().GravityScale);
        time.Advance(TimeSpan.FromMilliseconds(250));
        // Reading the file here would get in the way of the save, so watch for the backup it leaves.
        Assert.True(SpinWait.SpinUntil(() => System.IO.File.Exists(Backup), Patience));
        await settings.FlushAsync();
        Assert.Equal(2, Reopen().GravityScale);
        Assert.Contains("\"gravityScale\": 1,", System.IO.File.ReadAllText(Backup));
    }

    [Fact]
    public async Task The_first_start_saves_the_defaults()
    {
        await using (var settings = Open()) Assert.Equal(PetLibrary.DefaultPet, settings.Current.SelectedPet);
        Assert.True(System.IO.File.Exists(File));
        Assert.False(System.IO.File.Exists(Backup));
    }

    [Theory]
    [InlineData(FileShare.None)]
    [InlineData(FileShare.Read)]
    public async Task A_file_opened_by_another_program_delays_the_save_of_the_newest_state(FileShare share)
    {
        await SaveAsync(settings => settings);
        await using var settings = Open();
        List<Exception?> states = [];
        settings.SaveStateChanged += states.Add;
        Task flush;
        using (new FileStream(File, FileMode.Open, FileAccess.Read, share))
        {
            settings.Update(current => current with { SelectedPet = "first" });
            flush = settings.FlushAsync();
            while (await time.NextTimerAsync() != TimeSpan.FromMilliseconds(50)) { }
            settings.Update(current => current with { SelectedPet = "second" });
            time.Advance(TimeSpan.FromMilliseconds(50));
            while (await time.NextTimerAsync() != TimeSpan.FromMilliseconds(100)) { }
            Assert.False(flush.IsCompleted);
        }
        settings.Update(current => current with { SelectedPet = "third" });
        time.Advance(TimeSpan.FromMilliseconds(100));
        await flush.WaitAsync(Patience, Cancel);
        Assert.Equal("third", Reopen().SelectedPet);
        Assert.Empty(states);
        Assert.Null(settings.SaveError);
    }

    [Fact]
    public async Task A_save_that_failed_is_repeated_without_a_new_change()
    {
        await SaveAsync(settings => settings);
        await using var settings = Open();
        ConcurrentQueue<Exception?> states = [];
        settings.SaveStateChanged += states.Enqueue;
        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            settings.Update(current => current with { SelectedPet = "patient" });
            var flush = settings.FlushAsync();
            foreach (int wait in (int[])[50, 100, 200, 400, 800])
            {
                while (await time.NextTimerAsync() != TimeSpan.FromMilliseconds(wait)) { }
                Assert.False(flush.IsCompleted);
                time.Advance(TimeSpan.FromMilliseconds(wait));
            }
            await flush.WaitAsync(Patience, Cancel);
            Assert.IsAssignableFrom<IOException>(settings.SaveError);
            Assert.Same(settings.SaveError, Assert.Single(states));
            Assert.Equal("patient", settings.Current.SelectedPet);
        }
        while (await time.NextTimerAsync() != TimeSpan.FromSeconds(10)) { }
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(SpinWait.SpinUntil(() => states.Count == 2, Patience));
        Assert.Null(states.Last());
        Assert.Null(settings.SaveError);
        Assert.Equal("patient", Reopen().SelectedPet);
    }

    [Fact]
    public async Task An_unwritable_folder_only_costs_persistence()
    {
        Write(profile.Paths.DataDirectory, "a file where the folder should be");
        await using var settings = Open();
        settings.Update(current => current with { SelectedPet = "builtin-claude" });
        // Nobody holds a file open, so this fails at once instead of waiting for the clock.
        await settings.FlushAsync().WaitAsync(Patience, Cancel);
        Assert.NotNull(settings.SaveError);
        Assert.Equal("builtin-claude", settings.Current.SelectedPet);

        System.IO.File.Delete(profile.Paths.DataDirectory);
        await settings.FlushAsync().WaitAsync(Patience, Cancel);
        Assert.Null(settings.SaveError);
        Assert.Equal("builtin-claude", Reopen().SelectedPet);
    }

    [Fact]
    public async Task A_damaged_file_is_replaced_by_the_backup_and_kept_aside()
    {
        await SaveAsync(settings => settings with { SelectedPet = "good" });
        await SaveAsync(settings => settings with { SelectedPet = "newer" });
        System.IO.File.WriteAllBytes(File, Truncated);
        string good = System.IO.File.ReadAllText(Backup);

        await using (var settings = Open())
        {
            Assert.Equal("good", settings.Current.SelectedPet);
            await settings.FlushAsync();
            Assert.Equal(Truncated, System.IO.File.ReadAllBytes(File));
            settings.Update(current => current with { SelectedPet = "repaired" });
        }
        Assert.Equal("repaired", Reopen().SelectedPet);
        Assert.Equal(good, System.IO.File.ReadAllText(Backup));
        string unread = Assert.Single(Directory.GetFiles(profile.Paths.DataDirectory, "settings.json.unread-*"));
        Assert.Equal(Truncated, System.IO.File.ReadAllBytes(unread));
        Assert.Equal(3, Directory.GetFiles(profile.Paths.DataDirectory).Length);
    }

    [Fact]
    public async Task A_file_that_is_in_use_at_the_start_is_waited_for()
    {
        await SaveAsync(settings => settings with { SelectedPet = "older" });
        await SaveAsync(settings => settings with { SelectedPet = "mine" });
        Task<AppSettings> opening;
        await using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            opening = Task.Run(Reopen, Cancel);
            await Task.Delay(TimeSpan.FromMilliseconds(500), Cancel);
            Assert.False(opening.IsCompleted);
        }
        Assert.Equal("mine", (await opening).SelectedPet);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_that_could_not_be_read_is_never_lost(bool hasBackup)
    {
        await SaveAsync(settings => settings with { SelectedPet = "older" });
        await SaveAsync(settings => settings with { SelectedPet = "mine" });
        if (!hasBackup) System.IO.File.Delete(Backup);
        string mine = System.IO.File.ReadAllText(File);

        SettingsService settings;
        await using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None)) settings = Open();
        await using (settings)
        {
            Assert.Equal(hasBackup ? "older" : PetLibrary.DefaultPet, settings.Current.SelectedPet);
            foreach (string pet in (string[])["first", "second", "third"])
            {
                settings.Update(current => current with { SelectedPet = pet });
                await settings.FlushAsync();
            }
        }
        Assert.Equal("third", Reopen().SelectedPet);
        string unread = Assert.Single(Directory.GetFiles(profile.Paths.DataDirectory, "settings.json.unread-*"));
        Assert.Equal(mine, System.IO.File.ReadAllText(unread));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"gravity":"yes"}""")]
    public void Unusable_files_without_a_backup_mean_defaults(string content)
    {
        Write(File, content);
        Assert.Equal(PetLibrary.DefaultPet, Reopen().SelectedPet);
        Assert.Equal(content, System.IO.File.ReadAllText(File));
    }

    [Fact]
    public void Stored_values_are_repaired_one_by_one()
    {
        Write(File, """
            {"version":9,"selectedPet":"../x","language":7,"gravity":true,"gravityScale":1e999,"apiPort":80,"future":{},
             "sizePercent":{"a":500,"b":-3,"c/d":100,"e":120},"clipFps":{"a/idle":99,"":5},"mutedAgents":["trae",null," "],
             "agentPets":{"zcode":"builtin-claude","trae":"..","":"x","qoder":null}}
            """);
        var settings = Reopen();
        Assert.Equal((1, PetLibrary.DefaultPet, AppSettings.SystemLanguage, true, 1d, AppSettings.DefaultPort),
            (settings.Version, settings.SelectedPet, settings.Language, settings.Gravity, settings.GravityScale, settings.ApiPort));
        Assert.Equal([new("a", 200), new("b", 50), new("e", 120)], settings.SizePercent);
        Assert.Equal([new("a/idle", 30)], settings.ClipFps);
        Assert.Equal(["trae"], settings.MutedAgents);
        Assert.Equal([new("zcode", "builtin-claude")], settings.AgentPets);

        Write(File, """{"selectedPet":null,"sizePercent":null,"clipFps":null,"mutedAgents":null,"agentPets":null,"gravityScale":-4}""");
        settings = Reopen();
        Assert.Equal((PetLibrary.DefaultPet, .1, true, true), (settings.SelectedPet, settings.GravityScale, settings.FreeMovement, settings.RequireApiKey));
        Assert.True(settings.SizePercent.IsEmpty && settings.ClipFps.IsEmpty && settings.MutedAgents.IsEmpty && settings.AgentPets.IsEmpty);
    }

    [Fact]
    public async Task The_previous_versions_file_is_imported_once_and_never_changed()
    {
        const string Legacy = """
            {"Selected":"My Pet","FreeMovement":false,"Gravity":true,"GravityScale":9,"ApiPort":18765,"AuthenticationRequired":false,
             "ShowSubagents":true,"AgentGateway":false,"PermissionForwarding":null,"MonitorAgents":{"trae":false,"zcode":true},
             "AgentPets":{"kimicode":"builtin-deepseek","trae":""},"Language":"zh_CN","SizePercent":{"My Pet":155},
             "AnimationFps":{"My%20Pet/idle":2}}
            """;
        Write(profile.Paths.LegacySettingsFile, Legacy);
        await using (var settings = Open())
        {
            var current = settings.Current;
            Assert.Equal(("My Pet", false, true, 3d, 18765, false, true, false, true, AppLanguage.Chinese),
                (current.SelectedPet, current.FreeMovement, current.Gravity, current.GravityScale, current.ApiPort, current.RequireApiKey,
                    current.ShowSubagents, current.GatewayEnabled, current.ForwardPermissions, current.Language));
            Assert.Equal(["trae"], current.MutedAgents);
            Assert.Equal([new("kimicode", "builtin-deepseek")], current.AgentPets);
            Assert.Equal((155, 2), (current.SizeOf("My Pet"), current.FpsOf("My Pet", new("idle", [0], 8))));
        }
        Assert.Equal(Legacy, System.IO.File.ReadAllText(profile.Paths.LegacySettingsFile));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(profile.Paths.LegacySettingsFile)!));

        Write(profile.Paths.LegacySettingsFile, """{"Selected":"changed later"}""");
        Assert.Equal("My Pet", Reopen().SelectedPet);
    }

    [Theory]
    [InlineData("""{"Language":"fr"}""", AppLanguage.English)]
    [InlineData("""{"Language":"en"}""", AppLanguage.English)]
    [InlineData("""{"Language":"zh_CN"}""", AppLanguage.Chinese)]
    public void Legacy_languages_are_mapped(string json, AppLanguage expected)
    {
        Write(profile.Paths.LegacySettingsFile, "{damaged");
        Write(profile.Paths.LegacySettingsFile + ".bak", json);
        Assert.Equal((expected, AppSettings.DefaultPort), (Reopen().Language, Reopen().ApiPort));
    }

    [Fact]
    public async Task Undoing_a_change_while_it_is_being_written_is_not_lost()
    {
        await SaveAsync(settings => settings);
        for (int i = 0; i < 40; i++)
        {
            await using (SettingsService settings = new(profile.Paths))
            {
                settings.Update(current => current with { Gravity = true });
                _ = settings.FlushAsync();
                if (i % 2 == 0) await Task.Yield();
                settings.Update(current => current with { Gravity = false });
            }
            Assert.False(Reopen().Gravity);
        }
    }

    [Fact]
    public async Task Concurrent_updates_all_count()
    {
        await using (SettingsService settings = new(profile.Paths))
            await Parallel.ForAsync(0, 400, Cancel, (_, _) =>
            {
                settings.Update(current => current with { ApiPort = current.ApiPort + 1 });
                return ValueTask.CompletedTask;
            });
        Assert.Equal(AppSettings.DefaultPort + 400, Reopen().ApiPort);
    }

    [Fact]
    public void A_blocked_ui_thread_can_wait_for_the_last_save()
    {
        Exception? failure = null;
        Thread ui = new(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new NeverPumped());
            try
            {
                SettingsService settings = new(profile.Paths);
                settings.Update(current => current with { SelectedPet = "flushed" });
                Assert.True(settings.FlushAsync().Wait(Patience));
                Assert.Equal("flushed", Reopen().SelectedPet);
                settings.Update(current => current with { SelectedPet = "disposed" });
                Assert.True(settings.DisposeAsync().AsTask().Wait(Patience));
            }
            catch (Exception ex) { failure = ex; }
        });
        ui.Start();
        Assert.True(ui.Join(Patience * 2));
        Assert.Null(failure);
        Assert.Equal("disposed", Reopen().SelectedPet);
    }

    [Fact]
    public async Task Closing_ends_updates_but_not_reading()
    {
        var settings = Open();
        settings.Update(current => current with { SelectedPet = "last" });
        await settings.DisposeAsync();
        await settings.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => settings.Update(current => current with { SelectedPet = "late" }));
        Assert.Equal("last", settings.Current.SelectedPet);
    }

    [Fact]
    public async Task Failing_callbacks_break_nothing()
    {
        await using var settings = Open();
        Assert.Throws<InvalidTimeZoneException>(() => settings.Update(_ => throw new InvalidTimeZoneException()));
        Assert.Equal(PetLibrary.DefaultPet, settings.Current.SelectedPet);

        await settings.FlushAsync();
        settings.SaveStateChanged += _ => throw new InvalidTimeZoneException();
        using (new FileStream(Backup, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            System.IO.File.SetAttributes(File, FileAttributes.ReadOnly);
            settings.Update(current => current with { SelectedPet = "kept" });
            await settings.FlushAsync().WaitAsync(Patience, Cancel);
            Assert.NotNull(settings.SaveError);
            System.IO.File.SetAttributes(File, FileAttributes.Normal);
        }
        await settings.FlushAsync().WaitAsync(Patience, Cancel);
        Assert.Equal("kept", Reopen().SelectedPet);
    }

    [Fact]
    public void Defaults_and_limits()
    {
        AppSettings settings = new();
        Assert.Equal((100, 8), (settings.SizeOf("any"), settings.FpsOf("any", new("idle", [0], 8))));
        settings = settings with { SizePercent = settings.SizePercent.Add("big", 900), ClipFps = settings.ClipFps.Add("big/idle", 0) };
        Assert.Equal((200, 1), (settings.SizeOf("big"), settings.FpsOf("big", new("idle", [0], 8))));
        Assert.Equal("My%20Pet/a%2Fb", AppSettings.ClipKey("My Pet", "a/b"));
        Assert.True(settings.SizePercent.KeyComparer == StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("caf\u00E9", "cafe\u0301")]
    [InlineData("fox", "fox\uFE0F")]
    public async Task Pets_whose_names_only_look_the_same_keep_their_own_settings(string one, string other)
    {
        await SaveAsync(settings => settings with
        {
            SizePercent = settings.SizePercent.Add(one, 60).Add(other, 180),
            AgentPets = settings.AgentPets.Add(one, "a").Add(other, "b")
        });
        var settings = Reopen();
        Assert.Equal((60, 180), (settings.SizeOf(one), settings.SizeOf(other)));
        Assert.Equal(("a", "b"), (settings.AgentPets[one], settings.AgentPets[other]));

        System.IO.File.Delete(File);
        System.IO.File.Delete(Backup);
        Write(profile.Paths.LegacySettingsFile, JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["SizePercent"] = new Dictionary<string, int> { [one] = 60, [other] = 180 }
        }));
        Assert.Equal((60, 180), (Reopen().SizeOf(one), Reopen().SizeOf(other)));
    }

    [Fact]
    public async Task Saved_files_never_contain_values_that_cannot_be_loaded()
    {
        await SaveAsync(settings => settings with { GravityScale = double.NaN, ApiPort = 0 });
        using var json = JsonDocument.Parse(System.IO.File.ReadAllText(File));
        Assert.Equal((1, AppSettings.DefaultPort),
            (json.RootElement.GetProperty("gravityScale").GetInt32(), json.RootElement.GetProperty("apiPort").GetInt32()));
    }

    sealed class NeverPumped : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) { }
        public override void Send(SendOrPostCallback callback, object? state) => throw new NotSupportedException();
    }
}
