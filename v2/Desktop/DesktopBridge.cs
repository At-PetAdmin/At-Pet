using System.Text.Json;
using AtPet.Gateway;
using Avalonia.Threading;

namespace AtPet.Desktop;

// Kestrel never touches a Window. The UI reads a bounded batch and reports immutable pet state.
internal sealed class DesktopBridge : IDisposable
{
    readonly PetWindow main;
    readonly LocalApi api;
    readonly ApiOptions options;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    readonly List<PetWindow> summoned = [];
    readonly Dictionary<string, PetWindow> bound = [];
    readonly Dictionary<string, Lane> lanes = [];
    HashSet<string> cachedIds = [];
    long idsRefreshedAt;
    RequestWindow? dialog;
    AgentWindow? agents;
    TasksWindow? tasks;
    bool hidden;

    internal static DesktopBridge? Start(PetWindow main)
    {
        try
        {
            var options = ApiOptions.FromDesktop(main.Settings);
            var api = Task.Run(() => LocalApi.Start(options)).GetAwaiter().GetResult();
            return new DesktopBridge(main, api, options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidDataException or InvalidOperationException or FormatException or ArgumentException or
            System.Security.SecurityException or System.Net.Sockets.SocketException)
        {
            main.Say(main.L("本地 API 未启动，请检查端口和凭据", "Local API unavailable. Check port and credentials."));
            return null;
        }
    }

    internal DesktopBridge(PetWindow main, LocalApi api, ApiOptions options)
    {
        this.main = main;
        this.api = api;
        this.options = options;
        RefreshIds();
        main.Updated += RefreshIds;
        main.OpenAgents = () =>
        {
            if (agents == null)
            {
                agents = new AgentWindow(main, api, options);
                agents.Closed += (_, _) => agents = null;
                agents.Show();
            }
            agents.Activate();
        };
        main.OpenTasks = () =>
        {
            if (tasks == null)
            {
                tasks = new TasksWindow(main, api);
                tasks.Closed += (_, _) => tasks = null;
                tasks.Show();
            }
            tasks.Activate();
        };
        main.SummonAllPets = () => Summon(new PetCommand("summon", "", All: true));
        main.ToggleVisibility = ToggleAllVisibility;
        api.State.ReportPets([main.Snapshot]);
        timer.Tick += (_, _) => Update();
        timer.Start();
    }

    void ToggleAllVisibility()
    {
        hidden = AllPets.Any(w => w.IsVisible);
        foreach (var w in AllPets.ToArray())
        {
            if (hidden) w.Hide();
            else w.Show();
        }
    }

    void RefreshIds()
    {
        cachedIds = main.Ids.ToHashSet();
        idsRefreshedAt = Environment.TickCount64;
    }

    static int Priority(Session s) => s.Animation switch
    {
        "permission" => 3, "error" => 2, "done" or "cancelled" => 1, _ => 0
    };

    // Urgent results interrupt work. Otherwise rotate between active conversations.
    sealed class Lane
    {
        Session? current;
        long selectedAt, presentedAt;

        public void Apply(IEnumerable<Session> candidates, IEnumerable<PetWindow> windows)
        {
            long now = Environment.TickCount64;
            var sorted = candidates.OrderByDescending(Priority).ThenBy(s => s.ClientId)
                .ThenBy(s => s.AgentApp).ThenBy(s => s.SessionId).ToArray();
            if (sorted.Length == 0 && current == null) return;
            var next = sorted.FirstOrDefault();
            if (next != null && current != null)
            {
                int count = sorted.TakeWhile(s => Priority(s) == Priority(next)).Count();
                int index = Array.FindIndex(sorted, 0, count, s => s.ClientId == current.ClientId &&
                    s.AgentApp == current.AgentApp && s.SessionId == current.SessionId);
                if (index >= 0 && now - selectedAt < 1800)
                {
                    next = sorted[index];
                    if (Priority(next) <= Priority(current) && now - presentedAt < 800) return;
                }
                else
                {
                    next = sorted[(index + 1) % count];
                    selectedAt = now;
                }
            }
            else selectedAt = now;
            if (next == current) return;
            presentedAt = now;
            foreach (var window in windows)
            {
                window.Present(next?.Animation);
                if (next is { Message.Length: > 0 } && current?.Message != next.Message) window.Say(next.Message);
                else if (next is { Animation: "done" or "error" or "cancelled" }) window.SayQuote(next.Animation);
            }
            current = next;
        }
    }

    IEnumerable<PetWindow> MainPets => summoned.Prepend(main);
    IEnumerable<PetWindow> AllPets => MainPets.Concat(bound.Values);

    void Summon(PetCommand command)
    {
        if (!command.All && !main.SelectPet(command.Value)) return;
        foreach (var pet in summoned.ToArray()) pet.Close();
        summoned.Clear();
        if (command.All)
        {
            foreach (var pet in bound.Values.ToArray()) pet.Close();
            bound.Clear();
            lanes.Clear();
        }
        else lanes.Remove("main");
        main.Present(null);
        main.Recall();
        if (!command.All) return;
        main.ArrangePet(0);
        foreach (var id in main.Ids.Where(id => id != main.Pet.Id))
        {
            var window = new PetWindow(main.DataDirectory, initialPet: id, primary: main);
            if (window.Pet.Id != id) { window.Close(); continue; }
            window.Closed += (_, _) => summoned.Remove(window);
            summoned.Add(window);
            window.Show();
            window.ArrangePet(summoned.Count);
        }
    }

    void Update()
    {
        if (Environment.TickCount64 - idsRefreshedAt > 5000) RefreshIds();
        var (sessions, request, commands) = api.State.ReadDesktop();
        if (dialog?.RequestId != request?.RequestId)
        {
            dialog?.SuppressDenyOnClose();
            dialog?.Close();
            dialog = null;
            if (request != null)
            {
                dialog = new RequestWindow(main, request, api.State);
                dialog.Show();
            }
        }
        foreach (var command in commands)
        {
            if (command.Action == "summon") Summon(command);
            else foreach (var window in AllPets)
            {
                if (command.Action == "say") window.Say(command.Value);
                else if (command.Value == "idle") window.Present(null);
                else if (window.Pet.Clips.ContainsKey(command.Value)) window.Present(command.Value);
            }
        }

        var groups = new Dictionary<string, List<Session>> { ["main"] = [] };
        foreach (var session in sessions)
        {
            string lane = "main";
            string? id = null;
            if (options.ShowSubagents && session.IsSubagent)
            {
                lane = $"sub/{session.ClientId}/{session.AgentKey}/{session.SessionId}";
                id = main.Pet.Id;
            }
            else if (!session.IsSubagent && options.Bindings.TryGetValue(session.AgentKey, out id))
                lane = "bound/" + session.AgentKey;
            if (id != null && bound.TryGetValue(lane, out var prior) && prior.Pet.Id != id)
            {
                prior.Close();
                bound.Remove(lane);
                lanes.Remove(lane);
            }
            if (id != null && !bound.ContainsKey(lane))
            {
                if (bound.Count >= 16 || !cachedIds.Contains(id)) lane = "main";
                else
                {
                    var window = new PetWindow(main.DataDirectory, initialPet: id, primary: main);
                    if (window.Pet.Id != id) { window.Close(); lane = "main"; }
                    else
                    {
                        bound.Add(lane, window);
                        var key = lane;
                        window.Closed += (_, _) =>
                        {
                            bound.Remove(key);
                            lanes.Remove(key);
                        };
                        window.Show();
                        window.ArrangePet(summoned.Count + bound.Count);
                    }
                }
            }
            if (!groups.TryGetValue(lane, out var items)) groups[lane] = items = [];
            items.Add(session);
        }
        foreach (var key in bound.Keys.Except(groups.Keys).ToArray())
        {
            bound[key].Close();
            bound.Remove(key);
            lanes.Remove(key);
        }

        var primary = groups["main"];
        if (primary.Any(s => !s.IsSubagent)) primary.RemoveAll(s => s.IsSubagent && Priority(s) == 0);
        if (request?.Animation == "permission")
            primary.Add(new Session(request.ClientId, request.AgentApp, request.SessionId, "permission",
                "", 0, request.UpdatedAt, "", "", false, "", false));
        foreach (var (key, items) in groups)
        {
            if (!lanes.TryGetValue(key, out var lane)) lanes[key] = lane = new();
            lane.Apply(items, key == "main" ? MainPets : [bound[key]]);
        }
        api.State.ReportPets(AllPets.Select(p => p.Snapshot).ToArray());
    }

    public void Dispose()
    {
        timer.Stop();
        main.Updated -= RefreshIds;
        main.OpenAgents = null;
        main.OpenTasks = null;
        main.SummonAllPets = null;
        main.ToggleVisibility = null;
        agents?.Close();
        tasks?.Close();
        dialog?.SuppressDenyOnClose();
        dialog?.Close();
        foreach (var pet in summoned.Concat(bound.Values).ToArray()) pet.Close();
        Task.Run(async () => await api.DisposeAsync()).GetAwaiter().GetResult();
    }
}
