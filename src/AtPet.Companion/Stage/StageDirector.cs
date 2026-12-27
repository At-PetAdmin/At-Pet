using System.Collections.Immutable;
using AtPet.Companion.Localization;
using AtPet.Core;
using AtPet.Core.Behavior;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Stage;

/// <summary>Decides which pets are on the desktop and what each one shows. UI thread only.</summary>
public sealed class StageDirector
{
    public const int MaxAgentPets = 16;

    readonly PetLibrary library;
    readonly SettingsService settings;
    readonly IDisplayMap displays;
    readonly Texts texts;
    readonly TimeProvider time;
    readonly Random random;

    readonly List<StagePet> summoned = [];
    readonly OrderedDictionary<string, AgentPet> agents = [];
    /// <summary>Not tried again while the sessions that ask for them last, or every reading would try.</summary>
    readonly HashSet<Part> unavailable = [];
    readonly Spotlight mainSpotlight;
    AppLanguage language;
    /// <summary>For keys that stay unique when pets change places.</summary>
    int summons;
    /// <summary>Takes over when the sheet of the main pet turns out to be broken. Null until a pet is selected.</summary>
    string? understudy;

    /// <param name="Place">Counts from 0 in the part of the row that follows the summoned pets.</param>
    sealed record AgentPet(StagePet Pet, Spotlight Spotlight, int Place);

    /// <exception cref="PetException">Not even the pet that comes with At-Pet can be loaded.</exception>
    public StageDirector(PetLibrary library, SettingsService settings, IDisplayMap displays, Texts texts,
        TimeProvider time, Random random)
    {
        (this.library, this.settings, this.displays, this.texts, this.time, this.random) = (library, settings, displays, texts, time, random);
        language = settings.Current.Language;
        mainSpotlight = new(time);
        var chosen = TryLoad(settings.Current.SelectedPet);
        Main = new("main", PetRole.Main, NewActor(chosen ?? library.Load(PetLibrary.DefaultPet, language)));
        // The choice is kept, because the pet may only be missing for now.
        if (chosen == null) Main.Actor.Say(texts["Pet_LoadFailed"]);
        settings.Changed += OnSettingsChanged;
    }

    public StagePet Main { get; }
    /// <summary>Main first.</summary>
    public IReadOnlyList<StagePet> Pets => [Main, .. summoned, .. agents.Values.Select(agent => agent.Pet)];
    public bool IsHidden { get; private set; }
    public bool HasSummoned => summoned.Count > 0;

    public ImmutableArray<PetPresence> Presence => [.. Pets.Select(pet =>
    {
        var frame = pet.Actor.Frame;
        return new PetPresence(pet.Actor.Pet.Id, pet.Actor.Pet.Name, frame.Clip.Name, frame.Speech ?? "");
    })];

    public event Action<StagePet>? Entered;
    public event Action<StagePet>? Left;
    /// <summary>The main pet, visibility or the library changed.</summary>
    public event Action? Changed;

    /// <summary>Applies one gateway reading: commands first, then sessions.</summary>
    public void Update(GatewaySnapshot snapshot, ImmutableArray<PetCommand> commands)
    {
        foreach (var command in commands) Run(command);

        Cast cast;
        do cast = Casting.Assign(snapshot, settings.Current, Main.Actor.Pet.Id, agents.Keys, unavailable);
        while (!TryStage(cast));
        unavailable.IntersectWith(Casting.Wanted(snapshot, settings.Current, Main.Actor.Pet.Id));

        Perform(mainSpotlight, cast.Main, [Main, .. summoned]);
        foreach (var (part, sessions) in cast.Agents) Perform(agents[part.Key].Spotlight, sessions, [agents[part.Key].Pet]);

        if (!IsHidden) return;
        // Without a window nobody else ends what they say. The menu wakes its pet up when it closes.
        foreach (var pet in Pets)
        {
            pet.Actor.Paused = true;
            pet.Actor.Tick();
        }
    }

    /// <summary>Makes this the main pet and saves the choice. The current pet stays when loading fails.</summary>
    public bool SelectPet(string id)
    {
        if (TryLoad(id) is not { } pet)
        {
            Main.Actor.Say(texts["Pet_LoadFailed"]);
            return false;
        }
        understudy = Main.Actor.Pet.Id;
        Choose(pet);
        return true;
    }

    /// <summary>Call after a pet, quote pack or the language changed on disk.</summary>
    public void ReloadPets()
    {
        unavailable.Clear();
        var chosen = TryLoad(settings.Current.SelectedPet);
        if ((chosen ?? TryLoad(PetLibrary.DefaultPet)) is { } main) Recast(main);
        if (chosen == null) Main.Actor.Say(texts["Pet_LoadFailed"]);
        foreach (var pet in Pets.Skip(1).ToArray())
        {
            if (TryLoad(pet.Actor.Pet.Id) is { } definition) pet.Actor.Become(definition);
            else Dismiss(pet);
        }
        Changed?.Invoke();
    }

    /// <summary>Puts every other pet of the library next to the main pet. Shows the pets if they were hidden.</summary>
    public void SummonAll()
    {
        if (IsHidden) ToggleHidden();
        Gather();
    }

    public void DismissSummoned()
    {
        foreach (var pet in summoned.ToArray()) Leave(pet);
    }

    public void Recall() => Main.Actor.Recall();

    public void ToggleHidden()
    {
        IsHidden = !IsHidden;
        foreach (var pet in Pets) pet.Actor.Paused = IsHidden;
        Changed?.Invoke();
    }

    /// <summary>
    /// Call when the client cannot decode a sheet that looked fine. The main pet becomes the previous one again, or
    /// at the start the default one for now; others leave, and the main pet takes over their sessions.
    /// </summary>
    /// <param name="definition">What the client tried to draw. By now the pet may have become another one.</param>
    public void ReportUndrawable(StagePet pet, PetDefinition definition)
    {
        if (!ReferenceEquals(pet.Actor.Pet, definition)) return;
        if (pet != Main)
        {
            Dismiss(pet);
            return;
        }
        bool wasSelected = understudy != null;
        string next = understudy is { } previous && previous != definition.Id ? previous : PetLibrary.DefaultPet;
        // If that one is broken as well, only the default pet is left.
        if (wasSelected) understudy = PetLibrary.DefaultPet;
        if (next != definition.Id && (TryLoad(next) ?? TryLoad(PetLibrary.DefaultPet)) is { } fallback)
        {
            // Only a selection is taken back. An older choice is kept, as it is for a pet that is missing.
            if (wasSelected) Choose(fallback);
            else
            {
                Recast(fallback);
                Changed?.Invoke();
            }
        }
        Main.Actor.Say(texts["Pet_LoadFailed"]);
    }

    void Run(PetCommand command)
    {
        switch (command)
        {
            case SummonAllCommand:
                Gather();
                break;
            case SummonCommand summon:
                if (!SelectPet(summon.PetId)) break;
                DismissSummoned();
                mainSpotlight.Restart();
                Present(Main, null);
                Main.Actor.Recall();
                break;
            case SayCommand say:
                foreach (var pet in Pets) pet.Actor.Say(say.Text);
                break;
            case AnimateCommand { Animation: "idle" }:
                foreach (var pet in Pets) Present(pet, null);
                break;
            case AnimateCommand { Animation: var animation }:
                foreach (var pet in Pets)
                    if (pet.Actor.Pet.Find(animation) != null) Present(pet, animation);
                break;
        }
    }

    /// <summary>One of each pet, side by side, and everybody back to what the sessions ask for.</summary>
    void Gather()
    {
        var others = ListPets().Where(id => id != Main.Actor.Pet.Id).ToArray();
        foreach (var pet in summoned.Where(pet => !others.Contains(pet.Actor.Pet.Id)).ToArray()) Leave(pet);
        foreach (string id in others)
        {
            if (summoned.Any(pet => pet.Actor.Pet.Id == id) || TryLoad(id) is not { } definition) continue;
            var pet = new StagePet($"summoned/{++summons}", PetRole.Summoned, NewActor(definition));
            summoned.Add(pet);
            Enter(pet, summoned.Count);
        }

        mainSpotlight.Restart();
        int slot = 0;
        foreach (var pet in (IEnumerable<StagePet>)[Main, .. summoned])
        {
            Present(pet, null);
            pet.Actor.Arrange(slot++);
        }
        foreach (var (_, agent) in agents) agent.Pet.Actor.Arrange(slot + agent.Place);
    }

    void Choose(PetDefinition next)
    {
        Recast(next);
        settings.Update(s => s with { SelectedPet = next.Id });
        Changed?.Invoke();
    }

    /// <summary>Changes the main pet. If the new one was summoned, the two change places, so that nobody is there twice.</summary>
    void Recast(PetDefinition next)
    {
        string previous = Main.Actor.Pet.Id;
        Main.Actor.Become(next);
        if (next.Id == previous || summoned.Find(pet => pet.Actor.Pet.Id == next.Id) is not { } twin) return;
        // The previous pet may be the one that was just deleted.
        if (TryLoad(previous) is { } definition) twin.Actor.Become(definition);
        else Leave(twin);
    }

    /// <summary>Lets the Agent pets come and go.</summary>
    /// <returns>False when one could not be loaded, so that its sessions need another pet.</returns>
    bool TryStage(Cast cast)
    {
        foreach (string key in agents.Keys.Except(cast.Agents.Select(entry => entry.Part.Key)).ToArray()) Leave(agents[key].Pet);
        foreach (var (part, sessions) in cast.Agents)
        {
            var known = agents.GetValueOrDefault(part.Key);
            if (known?.Pet.Actor.Pet.Id == part.PetId) continue;
            if (TryLoad(part.PetId) is not { } definition)
            {
                unavailable.Add(part);
                return false;
            }
            if (known != null)
            {
                known.Pet.Actor.Become(definition);
                continue;
            }
            int place = Enumerable.Range(0, MaxAgentPets).First(free => agents.Values.All(agent => agent.Place != free));
            var pet = new StagePet(part.Key, PetRole.Agent, NewActor(definition, sessions[0].IsSubagent));
            agents.Add(part.Key, new(pet, new(time), place));
            Enter(pet, 1 + summoned.Count + place);
        }
        return true;
    }

    void Perform(Spotlight spotlight, ImmutableArray<AgentSession> sessions, ReadOnlySpan<StagePet> pets)
    {
        if (spotlight.Advance(sessions) is not { } cue) return;
        foreach (var pet in pets)
        {
            Present(pet, cue.Animation);
            if (cue.Message != null) pet.Actor.Say(cue.Message);
            else if (cue.Quote is { } quote) pet.Actor.SayQuote(quote);
        }
    }

    void Present(StagePet pet, string? animation)
    {
        // A frozen pet keeps its picture, but GET /state has to tell what it is doing. Update freezes it again.
        if (IsHidden) pet.Actor.Paused = false;
        pet.Actor.Present(animation);
    }

    void Enter(StagePet pet, int slot)
    {
        pet.Actor.Arrange(slot);
        pet.Actor.Paused = IsHidden;
        Entered?.Invoke(pet);
    }

    /// <summary>Sends away a pet that cannot be shown. The main pet takes over from an Agent pet.</summary>
    void Dismiss(StagePet pet)
    {
        if (pet.Role == PetRole.Agent) unavailable.Add(new(pet.Key, pet.Actor.Pet.Id));
        Leave(pet);
    }

    void Leave(StagePet pet)
    {
        if (!summoned.Remove(pet) && !agents.Remove(pet.Key)) return;
        Left?.Invoke(pet);
        pet.Actor.Dispose();
    }

    PetActor NewActor(PetDefinition pet, bool miniature = false) => new(pet, settings, displays, time, random, miniature);

    PetDefinition? TryLoad(string id)
    {
        try { return library.Load(id, language); }
        catch (Exception error) when (IsExpected(error)) { return null; }
    }

    IEnumerable<string> ListPets()
    {
        try { return library.List().Select(pet => pet.Id); }
        catch (Exception error) when (IsExpected(error)) { return []; }
    }

    /// <summary>What the library reports about bad or inaccessible files.</summary>
    static bool IsExpected(Exception error) => error is PetException or IOException or UnauthorizedAccessException;

    void OnSettingsChanged(AppSettings changed)
    {
        if (changed.Language == language) return;
        language = changed.Language;
        ReloadPets();
    }
}
