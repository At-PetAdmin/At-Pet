using System.Collections.ObjectModel;
using AtPet.Core.Pets;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>What Agents are doing, what they wait for and what they finished since At-Pet started.</summary>
public sealed partial class TasksViewModel : ObservableObject
{
    const string NoAgent = "";
    readonly Func<string, PetDefinition> petOf;

    /// <param name="petOf">The pet that stands for an Agent key.</param>
    internal TasksViewModel(UiStrings strings, Func<string, PetDefinition> petOf) => (Strings, this.petOf) = (strings, petOf);

    public UiStrings Strings { get; }
    public ObservableCollection<TaskItem> Prompts { get; } = [];
    public ObservableCollection<TaskItem> Sessions { get; } = [];
    public ObservableCollection<TaskItem> Results { get; } = [];

    public bool HasPrompts => Prompts.Count > 0;
    public bool HasSessions => Sessions.Count > 0;
    public bool HasResults => Results.Count > 0;
    /// <summary>Nothing has happened yet, so the page explains itself instead of showing three empty lists.</summary>
    public bool IsEmpty => !HasPrompts && !HasSessions && !HasResults;
    public bool HasContent => !IsEmpty;
    public int Waiting => Prompts.Count;

    public PetPose RestingPet => PetPose.Of(petOf(NoAgent), "sleep");

    internal void Show(GatewaySnapshot snapshot)
    {
        ListSync.Update(Prompts, snapshot.Prompts, (item, prompt) => item.Key.Equals(prompt.RequestId),
            prompt => Create(prompt.RequestId, item => Show(item, prompt)), Show);
        // Finished ones stay in the snapshot for a moment, so that the pet can show how they ended.
        ListSync.Update(Sessions, snapshot.Sessions.RemoveAll(session => session.IsFinished), (item, session) => item.Key.Equals(KeyOf(session)),
            session => Create(KeyOf(session), item => Show(item, session)), Show);
        ListSync.Update(Results, snapshot.Results, (item, result) => item.Key.Equals(result),
            result => Create(result, item => Show(item, result)), Show);
        OnPropertyChanged(string.Empty);
    }

    static (string, string, string) KeyOf(AgentSession session) => (session.ClientId, session.AgentKey, session.SessionId);

    static TaskItem Create(object key, Action<TaskItem> show)
    {
        var item = new TaskItem(key);
        show(item);
        return item;
    }

    void Show(TaskItem item, AgentPrompt prompt) => item.Show(prompt, PetOf(prompt.AgentApp), Strings);
    void Show(TaskItem item, AgentSession session) => item.Show(session, PetOf(session.AgentApp), Strings);
    void Show(TaskItem item, TaskResult result) => item.Show(result, PetOf(result.AgentApp), Strings);
    PetDefinition PetOf(string agentApp) => petOf(AgentCatalog.Normalize(agentApp));
}
