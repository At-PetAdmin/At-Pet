using AtPet.Companion.Localization;
using AtPet.Companion.Stage;
using AtPet.Core;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion;

/// <summary>Everything behind the windows. A client creates one, draws <see cref="Stage"/> and shows prompts.</summary>
public sealed class CompanionHost : IAsyncDisposable
{
    bool saidUnread, saidUnsaved, saidOffline;
    Task bridgeUpdate = Task.CompletedTask;

    /// <exception cref="PetException">Not even the pet that comes with At-Pet can be loaded.</exception>
    public CompanionHost(AppPaths paths, AgentSetup setup, IDisplayMap displays, IUiThread ui, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        (Paths, Setup) = (paths, setup);
        Settings = new(paths, time);
        Library = new(paths);
        Texts = new(Settings);
        Gateway = new(paths, Settings, ui, time);
        Stage = new(Library, Settings, displays, Texts, time, new Random());
        Gateway.StatusChanged += Tick;
        Gateway.ActivityChanged += Tick;
    }

    public AppPaths Paths { get; }
    public SettingsService Settings { get; }
    public PetLibrary Library { get; }
    public Texts Texts { get; }
    public AgentSetup Setup { get; }
    public GatewayController Gateway { get; }
    public StageDirector Stage { get; }

    /// <summary>Latest reading, also what the Tasks page shows.</summary>
    public GatewaySnapshot Snapshot { get; private set; } = GatewaySnapshot.Empty;
    public event Action? SnapshotChanged;

    /// <summary>The prompt to show, oldest first, or null. Closing its window must answer <see cref="Refuse"/>.</summary>
    public AgentPrompt? CurrentPrompt { get; private set; }
    /// <summary>
    /// The prompt shown before this is answered, withdrawn by its sender or expired. Its window must close
    /// without answering.
    /// </summary>
    public event Action? CurrentPromptChanged;

    /// <summary>Never raises an event before it returns, so it can be called from a window that is closing.</summary>
    /// <returns>False when nobody waits for the answer any more.</returns>
    public bool Decide(string requestId, PromptAnswer answer) => Gateway.Gateway?.Decide(requestId, answer) ?? false;

    /// <summary>Starts the gateway. Problems end up in <see cref="GatewayController.Status"/>.</summary>
    public async Task StartAsync()
    {
        bridgeUpdate = Task.Run(UpdateBridge);
        await Gateway.RestartAsync();
    }

    void UpdateBridge()
    {
        try { Setup.UpdateBridge(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Hooks go on with the bridge they have, and the next start tries again.
        }
    }

    /// <summary>
    /// Reads the gateway and updates the stage. Call about eight times a second for everything that depends on
    /// time; news from the gateway is handled at once.
    /// </summary>
    public void Tick()
    {
        var gateway = Gateway.Gateway;
        var before = Snapshot;
        Snapshot = gateway?.Read() ?? GatewaySnapshot.Empty;
        Stage.Update(Snapshot, gateway?.TakeCommands() ?? []);
        gateway?.ReportPets(Stage.Presence);
        SpeakUp();
        if (!IsSame(before, Snapshot)) SnapshotChanged?.Invoke();

        var next = Snapshot.Prompts.FirstOrDefault();
        if (next?.RequestId == CurrentPrompt?.RequestId) return;
        CurrentPrompt = next;
        CurrentPromptChanged?.Invoke();
    }

    /// <summary>
    /// Saves the settings and stops the gateway, which takes less than two seconds. Works while the UI thread is
    /// blocked, unless the gateway is just being restarted.
    /// </summary>
    public async ValueTask DisposeAsync() =>
        await Task.WhenAll(Gateway.DisposeAsync().AsTask(), Settings.DisposeAsync().AsTask(), bridgeUpdate).ConfigureAwait(false);

    /// <summary>The main pet mentions each problem once, until it is solved.</summary>
    void SpeakUp()
    {
        Mention(ref saidUnread, !Settings.UnreadFiles.IsEmpty, "Pet_SettingsUnread");
        Mention(ref saidUnsaved, Settings.SaveError != null, "Pet_SaveFailed");
        // While it restarts, nobody knows yet.
        if (Gateway.Status is not GatewayStarting) Mention(ref saidOffline, Gateway.Status is GatewayFailure, "Pet_GatewayOffline");
    }

    void Mention(ref bool said, bool isProblem, string text)
    {
        if (!isProblem || said)
        {
            said = isProblem;
            return;
        }
        var pet = Stage.Main.Actor;
        // Wait until somebody can read it, and until the pet has finished what it was saying.
        if (Stage.IsHidden || pet.Frame.Speech != null) return;
        pet.Say(Texts[text]);
        said = true;
    }

    static bool IsSame(GatewaySnapshot one, GatewaySnapshot other) =>
        one.Sessions.SequenceEqual(other.Sessions) && one.Prompts.SequenceEqual(other.Prompts)
        && one.Results.SequenceEqual(other.Results) && one.ConnectedAgents.SetEquals(other.ConnectedAgents)
        && one.LastMessages.SequenceEqual(other.LastMessages);
}
