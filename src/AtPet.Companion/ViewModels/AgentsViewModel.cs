using System.Collections.Immutable;
using System.Collections.ObjectModel;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>The gateway and every Agent At-Pet knows.</summary>
public sealed partial class AgentsViewModel : ObservableObject
{
    readonly CompanionHost host;
    readonly Func<ImmutableDictionary<string, AgentPresence>> detect;
    readonly ImmutableArray<AgentItem> all;
    readonly ObservableCollection<PetChoice> pets;

    /// <param name="detect">Runs on a background thread.</param>
    internal AgentsViewModel(CompanionHost host, UiStrings strings, IShellDialogs dialogs, int? lockedPort,
        Func<ImmutableDictionary<string, AgentPresence>> detect)
    {
        (this.host, Strings, this.detect) = (host, strings, detect);
        Gateway = new(host, strings, dialogs, lockedPort);
        pets = [new("", strings.Get("Agent_MainPet"))];
        all = [.. AgentCatalog.All.Select(agent => new AgentItem(agent, host, strings, dialogs, pets, () => Gateway.Port))];
        foreach (var agent in all) Others.Add(agent);
    }

    public UiStrings Strings { get; }
    public GatewayViewModel Gateway { get; }
    public AgentItem[] Plugins => [.. all.Where(item => AgentSetup.UsesPlugin(item.Key))];

    internal IEnumerable<AgentItem> All => all;

    /// <summary>Agents that are installed or have reported something, and the rest. Sorted by name.</summary>
    public ObservableCollection<AgentItem> Installed { get; } = [];
    public ObservableCollection<AgentItem> Others { get; } = [];

    [ObservableProperty]
    public partial bool IsSearching { get; private set; }

    internal async Task DetectAsync()
    {
        if (IsSearching) return;
        IsSearching = true;
        try
        {
            var found = await Task.Run(detect);
            foreach (var agent in all) agent.Presence = found.GetValueOrDefault(agent.Key);
        }
        finally { IsSearching = false; }
        Sort();
    }

    /// <summary>
    /// A newly connected Agent moves up on the next visit. Doing it now would pull its row away from a user who
    /// is just setting it up.
    /// </summary>
    internal void ShowConnections(GatewaySnapshot snapshot)
    {
        foreach (var agent in all)
        {
            agent.IsConnected = snapshot.ConnectedAgents.Contains(agent.Key);
            agent.LastMessage = snapshot.LastMessages.TryGetValue(agent.Key, out var time) ? time : null;
        }
    }

    /// <summary>The library changed, so the choice of dedicated pets does too.</summary>
    internal void ShowPets(IEnumerable<PetItem> library)
    {
        ListSync.Update(pets, [("", Strings.Get("Agent_MainPet")), .. library.Select(pet => (pet.Id, pet.Name))],
            (choice, pet) => choice.Id == pet.Item1, pet => new(pet.Item1, pet.Item2), (choice, pet) => choice.Name = pet.Item2);
        Refresh();
    }

    internal void Refresh()
    {
        Gateway.Refresh();
        foreach (var agent in all) agent.Refresh();
    }

    internal void Relocalize()
    {
        pets[0].Name = Strings.Get("Agent_MainPet");
        foreach (var agent in all) agent.Notice = null;
        Gateway.Notice = null;
        Refresh();
    }

    void Sort()
    {
        var installed = all.Where(agent => agent.LastMessage != null || agent.Presence is not (null or AgentPresence.None)).ToHashSet();
        Show(Installed, installed.Contains);
        Show(Others, agent => !installed.Contains(agent));

        void Show(ObservableCollection<AgentItem> list, Func<AgentItem, bool> belongs) =>
            ListSync.Update(list, [.. all.Where(belongs).OrderBy(agent => agent.Name, StringComparer.OrdinalIgnoreCase)],
                (shown, agent) => shown == agent, agent => agent, (_, _) => { });
    }
}
