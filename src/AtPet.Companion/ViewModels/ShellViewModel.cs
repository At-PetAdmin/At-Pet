using System.Collections.Immutable;
using System.ComponentModel;
using AtPet.Core.Behavior;
using AtPet.Core.Settings;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>
/// The settings window. It outlives its visits: <see cref="Open"/> brings everything up to date and keeps the
/// main pet in place, <see cref="Close"/> lets go of it and stops following changes.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    readonly CompanionHost host;
    readonly IUiThread ui;
    PetActor? anchored;
    bool isOpen;

    public ShellViewModel(CompanionHost host, IShellDialogs dialogs, IUiThread ui)
        : this(host, dialogs, ui, GatewayOptions.PortOverride, AgentSetup.Detect) { }

    internal ShellViewModel(CompanionHost host, IShellDialogs dialogs, IUiThread ui, int? lockedPort,
        Func<ImmutableDictionary<string, AgentPresence>> detect)
    {
        (this.host, this.ui) = (host, ui);
        Strings = new(host.Texts, host.Settings);
        Pets = new(host, Strings, dialogs);
        Agents = new(host, Strings, dialogs, lockedPort, detect);
        Tasks = new(Strings, Pets.PetOf);
        General = new(host, Strings, dialogs);
    }

    public UiStrings Strings { get; }
    public PetsViewModel Pets { get; }
    public AgentsViewModel Agents { get; }
    public TasksViewModel Tasks { get; }
    public GeneralViewModel General { get; }

    public bool IsOffline => host.Gateway.Status is GatewayFailure;
    /// <summary>Navigation entries by name, including what their badge shows.</summary>
    public string AgentsName => Strings.Get(IsOffline ? "Shell_AgentsOffline" : "Shell_Agents");
    public string TasksName => Tasks.HasPrompts ? Strings.Format("Shell_TasksWaiting", Tasks.Waiting) : Strings.Get("Shell_Tasks");

    /// <summary>The settings cannot be saved, or some could not be read at the start.</summary>
    public bool HasSettingsProblem => host.Settings.SaveError != null || !host.Settings.UnreadFiles.IsEmpty;
    public string SettingsProblem => host.Settings.SaveError != null
        ? Strings.Format("Shell_SaveProblem", host.Paths.SettingsFile)
        : Strings.Format("Shell_UnreadSettings", string.Join('\n', host.Settings.UnreadFiles));

    /// <summary>What the search box suggests. Never empty unless <paramref name="text"/> is.</summary>
    public IReadOnlyList<SearchResult> Search(string text) => ShellSearch.Find(this, text);

    public void Open()
    {
        if (isOpen) return;
        isOpen = true;
        Strings.PropertyChanged += OnLanguageChanged;
        host.Settings.Changed += OnSettingsChanged;
        host.Settings.SaveStateChanged += OnSaveStateChanged;
        host.Stage.Changed += OnStageChanged;
        host.Gateway.StatusChanged += OnGatewayChanged;
        host.SnapshotChanged += OnSnapshotChanged;

        OnStageChanged();
        Agents.Gateway.Reset();
        General.Refresh();
        OnSnapshotChanged();
        OnPropertyChanged(string.Empty);
        _ = Agents.DetectAsync();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        General.Updates.RunCommand.Cancel();
        Strings.PropertyChanged -= OnLanguageChanged;
        host.Settings.Changed -= OnSettingsChanged;
        host.Settings.SaveStateChanged -= OnSaveStateChanged;
        host.Stage.Changed -= OnStageChanged;
        host.Gateway.StatusChanged -= OnGatewayChanged;
        host.SnapshotChanged -= OnSnapshotChanged;
        Anchor(null);
    }

    public void Dispose()
    {
        Close();
        Strings.Dispose();
    }

    void OnStageChanged()
    {
        Anchor(host.Stage.Main.Actor);
        Pets.Refresh();
        Agents.ShowPets(Pets.Pets);
    }

    void Anchor(PetActor? pet)
    {
        if (pet == anchored) return;
        anchored?.Anchored = false;
        pet?.Anchored = true;
        anchored = pet;
    }

    void OnSettingsChanged(AppSettings settings) => General.Refresh();

    void OnSnapshotChanged()
    {
        Tasks.Show(host.Snapshot);
        Agents.ShowConnections(host.Snapshot);
        OnPropertyChanged(nameof(TasksName));
    }

    void OnGatewayChanged()
    {
        Agents.Refresh();
        OnPropertyChanged(nameof(IsOffline));
        OnPropertyChanged(nameof(AgentsName));
    }

    /// <summary>Raised on a background thread.</summary>
    void OnSaveStateChanged(Exception? error) => ui.Post(() =>
    {
        OnPropertyChanged(nameof(HasSettingsProblem));
        OnPropertyChanged(nameof(SettingsProblem));
    });

    void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        Pets.Relocalize();
        Agents.Relocalize();
        General.Refresh();
        Tasks.Show(host.Snapshot);
        OnPropertyChanged(string.Empty);
    }
}
