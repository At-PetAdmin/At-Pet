using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway;

public record PetState(string Id, string Name, string Animation, string Speech);
public record PetCommand(string Action, string Value, bool All = false);
public record Prompt(string RequestId, string ClientId, string AgentApp, string SessionId, string Animation,
    string ToolName, string Title, string Description, string Header, string Question, string[] Choices,
    DateTimeOffset UpdatedAt)
{
    public string Message => Animation == "question" ? Question : Description;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Dangerous { get; init; }

    internal static bool IsRisky(string tool, string description, JsonElement body)
    {
        if (body.Flag("dangerous") || body.Flag("isDangerous") ||
            body.Text("riskLevel").Equals("high", StringComparison.OrdinalIgnoreCase) ||
            tool.Contains("shell", StringComparison.OrdinalIgnoreCase) ||
            tool.ToLowerInvariant() is "bash" or "terminal" or "cmd") return true;
        var context = string.Join(' ', description, body.Text("command"), body.Text("input"));
        string[] patterns = ["rm -rf", "remove-item", "delete", "drop table", "format disk",
            "overwrite", "chmod 777", "sudo "];
        return patterns.Any(p => context.Contains(p, StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed class Ticket(Prompt prompt, bool native)
{
    public Prompt Prompt { get; } = prompt;
    public bool Native { get; } = native;
    public string Status { get; set; } = "pending";
    public string Answer { get; set; } = "";
    public TaskCompletionSource<string> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class AgentState(ApiOptions options, TimeProvider? time = null)
{
    readonly Lock gate = new();
    readonly SessionLog log = new(options);
    readonly Dictionary<string, Ticket> tickets = [];
    readonly Queue<PetCommand> commands = [];
    readonly TimeProvider clock = time ?? TimeProvider.System;
    PetState[] pets = [];
    TaskCompletionSource changed = Signal();
    static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    void Publish()
    {
        changed.TrySetResult();
        changed = Signal();
    }

    public void ReportPets(PetState[] snapshot)
    {
        lock (gate)
        {
            if (pets.SequenceEqual(snapshot)) return;
            pets = snapshot;
            Publish();
        }
    }

    public void SetForwarding(bool enabled, bool permissions)
    {
        lock (gate)
        {
            options.Enabled = enabled;
            options.AllowPermissions = permissions;
            Publish();
        }
    }

    public bool Connected(string agentKey)
    {
        lock (gate) return log.Connected(agentKey);
    }

    public void SetMonitor(string agentKey, bool enabled)
    {
        lock (gate)
        {
            if (enabled) options.Muted.Remove(agentKey);
            else
            {
                options.Muted.Add(agentKey);
                log.Hide(agentKey);
            }
            Publish();
        }
    }

    public (Session[] Sessions, Prompt? Prompt, PetCommand[] Commands) ReadDesktop()
    {
        lock (gate)
        {
            Expire();
            var items = commands.ToArray();
            commands.Clear();
            return (log.Active, Pending().FirstOrDefault(), items);
        }
    }

    public (Session[] Sessions, Prompt[] Pending, TaskResult[] Recent) ReadDashboard()
    {
        lock (gate)
        {
            Expire();
            return (log.Active, Pending().ToArray(), log.Results);
        }
    }

    internal bool Enqueue(PetCommand command)
    {
        lock (gate)
        {
            if (commands.Count >= 128) return false;
            commands.Enqueue(command);
            return true;
        }
    }

    internal void Accept(Client client, string agent, string session, string kind, JsonElement body, string native)
    {
        lock (gate)
        {
            if (log.Accept(client, agent, session, kind, body, clock.GetUtcNow(), native)) Publish();
        }
    }

    IEnumerable<Prompt> Pending() => tickets.Values.Where(x => x.Status == "pending")
        .Select(x => x.Prompt).OrderBy(p => p.UpdatedAt);

    static readonly string AppVersion =
        (typeof(AgentState).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion?.Split('+')[0]) ?? "2.0.0";

    internal (object State, Task Changed) Snapshot()
    {
        lock (gate)
        {
            Expire();
            return (new
            {
                app = "At-Pet", version = AppVersion, pets,
                agentGatewayEnabled = options.Enabled, permissionForwardingEnabled = options.Permissions,
                sessions = log.Active, recentResults = log.Results, pendingRequests = Pending().ToArray(),
                supportedAgentApps = Agent.All.Select(a => a.DisplayName).ToArray(), agentSources = log.Sources
            }, changed.Task);
        }
    }

    internal Ticket? Submit(Client owner, string agent, string session, string kind,
        string tool, string description, JsonElement body, bool native)
    {
        lock (gate)
        {
            Expire();
            if (tickets.Count >= 128 || tickets.Values.Count(t => t.Prompt.ClientId == owner.Id) >= 16) return null;
            var choices = body.TryGetProperty("choices", out var values) && values.ValueKind == JsonValueKind.Array
                ? values.EnumerateArray().Take(20).Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetString()!.Trim().Limit(200)).Where(x => x.Length > 0).ToArray() : [];
            var now = clock.GetUtcNow();
            var prompt = new Prompt(Guid.NewGuid().ToString(), owner.Id, Agent.Display(agent), session,
                kind, tool.Limit(160), body.Text("title").Limit(160), description.Limit(2000),
                body.Text("header").Limit(160), body.Text("question").Limit(2000), choices, now)
            {
                Dangerous = kind == "permission" && Prompt.IsRisky(tool, description, body)
            };
            var ticket = new Ticket(prompt, native);
            tickets.Add(prompt.RequestId, ticket);
            log.Contact(new(owner.Id, Agent.Normalize(agent), session), now);
            Publish();
            return ticket;
        }
    }

    // Only the desktop invokes this method. No HTTP route can submit an answer.
    public bool Decide(string id, bool accepted, string answer = "")
    {
        lock (gate)
        {
            Expire();
            if (!tickets.TryGetValue(id, out var ticket) || ticket.Status != "pending") return false;
            if (ticket.Prompt.Animation == "permission")
            {
                ticket.Status = accepted ? "allowed_once" : "denied";
                log.Decision(ticket.Prompt, accepted, clock.GetUtcNow());
            }
            else
            {
                ticket.Status = accepted ? "answered" : "cancelled";
                if (accepted) ticket.Answer = answer.Limit(4000);
            }
            ticket.Decision.TrySetResult(ticket.Status);
            if (ticket.Native) tickets.Remove(id);
            Publish();
            return true;
        }
    }

    internal IResult Poll(Client owner, string kind, string id, bool delete)
    {
        lock (gate)
        {
            Expire();
            if (!tickets.TryGetValue(id, out var ticket) || ticket.Prompt.Animation != kind ||
                !owner.Admin && ticket.Prompt.ClientId != owner.Id)
                return Results.NotFound(new { error = "request not found" });
            if (delete && ticket.Native) return Results.Conflict(new { error = "Claude hook cannot be cancelled here" });
            if (delete || ticket.Status != "pending") Remove(id);
            if (delete) return Results.Json(new { cancelled = ticket.Status == "pending" }, statusCode: 202);
            return ticket.Status == "answered"
                ? Results.Json(new { requestId = id, ticket.Status, ticket.Answer })
                : Results.Json(new { requestId = id, ticket.Status });
        }
    }

    internal void Remove(string id)
    {
        lock (gate)
        {
            if (!tickets.Remove(id, out var ticket)) return;
            ticket.Decision.TrySetResult("expired");
            Publish();
        }
    }

    internal void Expire()
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var ticket in tickets.Values.Where(t => t.Prompt.UpdatedAt <= now.AddMinutes(-10)).ToArray())
                Remove(ticket.Prompt.RequestId);
            if (log.Expire(now)) Publish();
        }
    }
}
