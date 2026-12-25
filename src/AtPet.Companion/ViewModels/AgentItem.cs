using System.Collections.Immutable;
using System.Collections.ObjectModel;
using AtPet.Core.Settings;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>A choice for the pet that stands for an Agent. An empty id means the user's own pet.</summary>
public sealed partial class PetChoice(string id, string name) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    public partial string Name { get; internal set; } = name;
}

/// <summary>One Agent: what At-Pet knows about it, how it is shown and how to connect it.</summary>
public sealed partial class AgentItem : ObservableObject
{
    readonly Agent agent;
    readonly CompanionHost host;
    readonly UiStrings strings;
    readonly IShellDialogs dialogs;
    readonly Func<int> port;
    readonly SetupKind kind;

    internal AgentItem(Agent agent, CompanionHost host, UiStrings strings, IShellDialogs dialogs,
        ObservableCollection<PetChoice> pets, Func<int> port)
    {
        (this.agent, this.host, this.strings, this.dialogs, Pets, this.port) = (agent, host, strings, dialogs, pets, port);
        kind = host.Setup.KindOf(agent.Key);
    }

    public string Key => agent.Key;
    public string Name => agent.DisplayName;
    public UiStrings Strings => strings;
    public ObservableCollection<PetChoice> Pets { get; }

    /// <summary>It has an open session.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State))]
    public partial bool IsConnected { get; internal set; }

    /// <summary>Null when it has not been heard since the start.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State)), NotifyPropertyChangedFor(nameof(ConnectText))]
    internal partial DateTimeOffset? LastMessage { get; set; }

    /// <summary>Null until the search has finished.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State))]
    internal partial AgentPresence? Presence { get; set; }

    public string State
    {
        get
        {
            string state = this switch
            {
                { IsConnected: true } => strings.Get("Agent_Connected"),
                { LastMessage.LocalDateTime: var time } =>
                    strings.Format(time.Date == DateTime.Today ? "Agent_LastMessage" : "Agent_LastMessageOn", time),
                { Presence: null } => strings.Get("Agent_Searching"),
                { Presence: AgentPresence.None } => strings.Get("Agent_NotFound"),
                _ => strings.Get("Agent_Installed")
            };
            return ShowsActivity ? state : strings.Format("Agent_Muted", state);
        }
    }

    public bool ShowsActivity
    {
        get => !host.Settings.Current.MutedAgents.Contains(Key);
        set
        {
            host.Settings.Update(s => s with { MutedAgents = value ? s.MutedAgents.Remove(Key) : s.MutedAgents.Add(Key) });
            OnPropertyChanged(nameof(State));
        }
    }

    public PetChoice? Pet
    {
        get => Pets.FirstOrDefault(pet => pet.Id == host.Settings.Current.AgentPets.GetValueOrDefault(Key, "")) ?? Pets.FirstOrDefault();
        set
        {
            // A ComboBox reports null while its list changes.
            if (value == null || value == Pet) return;
            host.Settings.Update(s => s with { AgentPets = value.Id == "" ? s.AgentPets.Remove(Key) : s.AgentPets.SetItem(Key, value.Id) });
        }
    }

    public string ConnectText => strings.Get(LastMessage != null ? "Setup_ConnectAgain" : "Setup_Connect");

    public bool IsAutomatic => kind == SetupKind.Automatic;
    /// <summary>There is something to copy: hooks, or the command that starts the Agent.</summary>
    public bool HasSnippet => kind is SetupKind.Manual or SetupKind.Launcher;

    public bool HasGuide => !IsAutomatic;
    /// <summary>The headings in docs/integrations.md are the names of the Agents.</summary>
    public Uri Guide => new("https://github.com/At-PetAdmin/At-Pet/blob/HEAD/docs/integrations.md#"
        + (HasSnippet ? Name.ToLowerInvariant().Replace(' ', '-') : "mcp"));

    public string SetupTitle => strings.Get(kind switch
    {
        SetupKind.Automatic => "Setup_Automatic",
        SetupKind.Manual => "Setup_Manual",
        SetupKind.Launcher => "Setup_Launcher",
        _ => "Setup_External"
    });

    /// <summary>
    /// For Claude Code with the first version that has the Interrupt hook. Those before 2.1.101 skip a settings file
    /// with a hook they do not know, permission rules included, so this is said before anything is written.
    /// </summary>
    public string SetupText => Key == "claudecode"
        ? SetupSteps + Environment.NewLine + strings.Format("Setup_Version", Name, "2.1.335") : SetupSteps;

    string SetupSteps => kind switch
    {
        SetupKind.Automatic when !File.Exists(TargetFile) => strings.Format("Setup_AutomaticCreates", TargetFile, Name),
        SetupKind.Automatic when host.Setup.OwnsTargetFile(Key) => strings.Format("Setup_AutomaticUpdates", TargetFile, Name),
        SetupKind.Automatic => strings.Format("Setup_AutomaticChanges", TargetFile, Name),
        _ when HasSnippet && Snippet == "" => strings.Get("Setup_Problem_UnusablePath"),
        SetupKind.Manual => strings.Format("Setup_ManualText", Name),
        SetupKind.Launcher => strings.Format("Setup_LauncherText", Name),
        _ => strings.Format("Setup_ExternalText", Name)
    };

    /// <summary>For the user to paste. Empty when At-Pet lives in a folder that a command line cannot name.</summary>
    public string Snippet
    {
        get
        {
            try { return host.Setup.Snippet(Key, port()) ?? ""; }
            catch (SetupException) { return ""; }
        }
    }

    bool CanCopy => Snippet != "";
    string? TargetFile => host.Setup.TargetFile(Key);

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [RelayCommand]
    async Task ConnectAsync()
    {
        int current = port();
        await SetUpAsync(() => host.Setup.Configure(Key, current), backups =>
        {
            List<string> details = [];
            // Codex skips every hook it has not seen before, and says so only when it starts.
            if (Key == "openaicodex") details.Add(strings.Format("Setup_Trust", Name));
            if (!backups.IsEmpty) details.Add(strings.Format("Setup_Backups", string.Join(Environment.NewLine, backups)));
            return new(NoticeKind.Success, strings.Format("Setup_Done", Name), string.Join(Environment.NewLine, details));
        });
    }

    /// <summary>What is copied only works once the bridge is in the place it names.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    async Task CopyAsync()
    {
        string snippet = Snippet;
        await SetUpAsync(() =>
        {
            host.Setup.InstallBridge();
            return [];
        }, _ => dialogs.Copy(snippet) ? new(NoticeKind.Success, strings.Get("Setup_Copied")) : new(NoticeKind.Error, strings.Get("Setup_CopyFailed")));
    }

    async Task SetUpAsync(Func<ImmutableArray<string>> work, Func<ImmutableArray<string>, Notice> succeeded)
    {
        Notice = null;
        try
        {
            Notice = succeeded(await Task.Run(work));
        }
        catch (SetupException error)
        {
            Notice = new(NoticeKind.Error, strings.Get("Setup_Failed"),
                strings.Format("Setup_Problem_" + error.Problem, error.Path ?? TargetFile, Name));
        }
        OnPropertyChanged(nameof(SetupText));
    }

    internal void Refresh() => OnPropertyChanged(string.Empty);
}
