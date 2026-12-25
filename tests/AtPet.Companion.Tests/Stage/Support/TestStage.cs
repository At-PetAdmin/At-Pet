using System.Collections.Immutable;
using AtPet.Companion.Localization;
using AtPet.Companion.Stage;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Core;
using AtPet.Core.Behavior;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Companion.Tests.Stage.Support;

/// <summary>A stage with invented pets of 120 x 156 pixels, one display and a clock that the test moves.</summary>
internal sealed class TestStage : IAsyncDisposable
{
    public static readonly PixelRect Desktop = new(0, 0, 1920, 1040);

    public TestStage(Func<AppSettings, AppSettings>? settings = null, Action<TestStage>? prepare = null)
    {
        Settings = new(Profile.Paths, Time);
        Settings.Update(s => (settings ?? (same => same))(s with { Language = AppLanguage.English, FreeMovement = false }));
        Library = new(Profile.Paths);
        Library.ImportQuotes(Profile.NewFile("quotes.json", """
            { "en": { "done": ["Finished!"], "error": ["Oh no!"], "cancel": ["Never mind."] }, "zh_CN": { "done": ["完工！"] } }
            """), null);
        prepare?.Invoke(this);
        Stage = new(Library, Settings, new OneDisplay(), new Texts(Settings), Time, new Random(1));
        Stage.Entered += pet => Log.Add("+" + pet.Key);
        Stage.Left += pet => Log.Add("-" + pet.Key);
        Stage.Changed += () => Log.Add("changed");
    }

    public TestProfile Profile { get; } = new();
    public FakeTimeProvider Time { get; } = new();
    public SettingsService Settings { get; }
    public PetLibrary Library { get; }
    public StageDirector Stage { get; }

    /// <summary>Pets that came (+) and went (-), and "changed".</summary>
    public List<string> Log { get; } = [];

    public PetActor Main => Stage.Main.Actor;
    public IEnumerable<string> PetIds => Stage.Pets.Select(pet => pet.Actor.Pet.Id);
    public PetActor this[string key] => Stage.Pets.Single(pet => pet.Key == key).Actor;

    /// <summary>One reading of a gateway that has these sessions.</summary>
    public void Show(params ImmutableArray<AgentSession> sessions) => Stage.Update(Sessions.Snapshot(sessions), []);

    public void Command(PetCommand command, params ImmutableArray<AgentSession> sessions) => Stage.Update(Sessions.Snapshot(sessions), [command]);

    public void Wait(double seconds)
    {
        Time.Advance(TimeSpan.FromSeconds(seconds));
        foreach (var pet in Stage.Pets) pet.Actor.Tick();
    }

    public string Import(string name, string? manifest = null) => Library.ImportFolder(Profile.NewPet(name, manifest));

    /// <summary>What the client saw since the last call.</summary>
    public string[] TakeLog()
    {
        string[] entries = [.. Log];
        Log.Clear();
        return entries;
    }

    public async ValueTask DisposeAsync()
    {
        await Settings.DisposeAsync();
        Profile.Dispose();
    }

    sealed class OneDisplay : IDisplayMap
    {
        public Display Primary { get; } = new(Desktop, 1);
        public Display Nearest(PixelPoint point) => Primary;
    }
}
