using System.Text.Json;
using System.Text.Json.Serialization;

namespace AtPet.Gateway;

public sealed record Session(string ClientId, string AgentApp, string SessionId, string Animation,
    string Message, int ActiveToolCount, DateTimeOffset UpdatedAt, string Model, string Source,
    bool IsSubagent, string ParentSessionId, [property: JsonIgnore] bool Terminal)
{
    [JsonIgnore] public string AgentKey => Agent.Normalize(AgentApp);
}

public sealed record TaskResult(string SessionId, string AgentApp, string Animation, string Message, DateTimeOffset UpdatedAt);

internal readonly record struct SessionKey(string Client, string Agent, string Session);

internal sealed class SessionLog(ApiOptions options)
{
    // Kept for 30 minutes even after the five-second completion animation disappears.
    sealed class Guard
    {
        public DateTimeOffset Touched, Occurred;
        public string Run = "";
        public long Sequence = -1;
        public bool Terminal, Closed;
        public readonly HashSet<string> Tools = [], Finished = [];
        public readonly Queue<string> Ids = [], Retired = [];
    }

    readonly Dictionary<SessionKey, Guard> guards = [];
    readonly Dictionary<SessionKey, DateTimeOffset> contacts = [];
    readonly Dictionary<string, (DateTimeOffset Seen, string Status)> last = [];
    readonly Dictionary<SessionKey, Session> visible = [];
    readonly List<TaskResult> results = [];
    public Session[] Active => visible.Values.ToArray();
    public TaskResult[] Results => results.ToArray();
    public bool Connected(string key) => contacts.Keys.Any(k => k.Agent == key);

    public void Hide(string key)
    {
        foreach (var id in visible.Keys.Where(k => k.Agent == key).ToArray()) visible.Remove(id);
    }

    public object[] Sources => Agent.All.Select(a =>
    {
        int count = contacts.Keys.Count(k => k.Agent == a.Key);
        var (seen, status) = last.GetValueOrDefault(a.Key);
        return (object)new
        {
            a.Key, a.DisplayName, a.MonitorType, a.Integration,
            nativeEndpoint = a.Integration == "built_in_adapter" ? "/agent-event/" + a.Key : null,
            connection = new { status = count > 0 ? "connected" : status ?? "not_connected",
                connected = count > 0, sessionCount = count, lastSeen = seen == default ? (DateTimeOffset?)null : seen }
        };
    }).ToArray();

    public void Contact(SessionKey key, DateTimeOffset now, bool closed = false)
    {
        if (closed) contacts.Remove(key);
        else if (contacts.Count < 4096 || contacts.ContainsKey(key)) contacts[key] = now;
        if (Agent.All.Any(a => a.Key == key.Agent)) last[key.Agent] = (now, closed ? "disconnected" : "inactive");
    }

    public bool Expire(DateTimeOffset now)
    {
        var cutoff = now.AddMinutes(-30);
        foreach (var key in guards.Where(x => x.Value.Touched <= cutoff).Select(x => x.Key).ToArray())
            guards.Remove(key);
        var stale = contacts.Where(x => x.Value <= cutoff).Select(x => x.Key).ToArray();
        foreach (var key in stale) contacts.Remove(key);
        var hidden = visible.Where(x => x.Value.UpdatedAt <= (x.Value.Terminal ? now.AddSeconds(-5) : cutoff))
            .Select(x => x.Key).ToArray();
        foreach (var key in hidden) visible.Remove(key);
        return stale.Length + hidden.Length > 0;
    }

    static string Animation(string name) => name switch
    {
        "thinking" or "modelthinking" or "started" or "sessionstart" or "sessionstarted" or "turnstart" or
            "turnstarted" or "userpromptsubmit" or "assistantmessage" or "permissionapproved" or "approvalapproved" => "thinking",
        "toolstart" or "toolrunning" or "tool" or "tooluse" or "pretooluse" or "toolcall" => "tool",
        "toolend" or "toolcomplete" or "toolcompleted" or "posttooluse" => "thinking",
        "permissionrequest" or "permissionrequested" or "approvalrequest" or "approvalrequested" => "permission",
        "work" => "work",
        "review" or "reflection" => "review",
        "completed" or "completion" or "done" or "stop" or "turncomplete" or "agentturncomplete" => "done",
        "cancelled" or "canceled" or "aborted" or "interrupt" or "interrupted" or "permissiondenied" or "approvaldenied" => "cancelled",
        "error" or "failed" or "exception" or "apierror" => "error",
        "idle" or "sessionend" or "sessionended" or "disconnect" or "disconnected" => "idle",
        _ => ""
    };

    public bool Accept(Client client, string app, string session, string kind, JsonElement body,
        DateTimeOffset now, string native = "")
    {
        var name = Agent.Token(kind);
        var key = new SessionKey(client.Id, Agent.Normalize(app), session);
        // Only Interrupt cancels a Codex turn. A refusal or failure closes just the tool.
        if (key.Agent == "openaicodex" && name is "permissiondenied" or "approvaldenied") name = "toolend";
        bool toolFailed = key.Agent == "openaicodex" && name == "toolfailed";
        var animation = toolFailed ? "error" : Animation(name);
        var hook = body.Text("hook_event_name");
        string run = body.Text("runId"), id = body.Text("eventId"), tool = body.Text("toolCallId");
        if (native != "")
        {
            if (run == "") run = body.Text("prompt_id");
            if (tool == "") tool = body.Text("tool_use_id");
        }
        foreach (string field in new[] { "runId", "eventId", "toolCallId" })
            if (body.TryGetProperty(field, out var value) &&
                (value.ValueKind != JsonValueKind.String || value.GetString()!.Length > 256)) return false;
        if (run.Length > 256 || tool.Length > 256) return false;
        if (native == "claudecode" && run != "" && id == "")
            id = JsonSerializer.Serialize(new[] { run, hook, tool });

        long sequence = -1;
        if (body.TryGetProperty("sequence", out var seq) &&
            (run.Length == 0 || seq.ValueKind != JsonValueKind.Number || !seq.TryGetInt64(out sequence) ||
             sequence is < 0 or > 9007199254740991)) return false;
        DateTimeOffset occurred = default;
        if (body.TryGetProperty("occurredAt", out var stamp) &&
            (stamp.ValueKind != JsonValueKind.String || !stamp.TryGetDateTimeOffset(out occurred) ||
             occurred > now.AddMinutes(5))) return false;

        if (!guards.TryGetValue(key, out var state))
        {
            if (guards.Count >= 4096) return false;
            state = new();
        }
        bool open = body.Flag("turnStart") || name is "started" or "sessionstart" or "sessionstarted" or "turnstart"
            or "turnstarted" or "userpromptsubmit" || native == "claudecode" && hook is "SessionStart" or "UserPromptSubmit" or "SubagentStart";
        bool close = name is "sessionend" or "sessionended" or "disconnect" or "disconnected";
        bool start = name is "toolstart" or "pretooluse" or "toolcall";
        bool end = name is "toolend" or "toolcomplete" or "toolcompleted" or "posttooluse";
        bool failure = animation == "error";
        bool terminal = close || animation is "done" or "cancelled" || failure && !toolFailed && tool == "";
        bool newRun = run != "" && run != state.Run;
        bool independent = tool != "" && (start || end || failure) && !state.Terminal && !open && !newRun;
        if (state.Ids.Contains(id) || state.Retired.Contains(run) ||
            state.Run != "" && run == "" || state.Touched != default && newRun && !open ||
            state.Terminal && open && state.Run != "" && !newRun ||
            state.Closed && (!open || !newRun && occurred <= state.Occurred) ||
            state.Terminal && !open && !close && name != "idle" ||
            !newRun && (state.Sequence >= 0 && sequence < 0 || state.Occurred != default && occurred == default) ||
            !independent && (occurred != default && occurred < state.Occurred ||
                !newRun && sequence >= 0 && sequence <= state.Sequence)) return false;

        if (open)
        {
            if (newRun)
            {
                if (state.Run != "") state.Retired.Enqueue(state.Run);
                if (state.Retired.Count > 64) state.Retired.Dequeue();
                state.Sequence = -1;
            }
            state.Closed = state.Terminal = false;
            state.Tools.Clear();
            state.Finished.Clear();
        }
        if (tool != "" && start)
        {
            if (state.Finished.Contains(tool) || state.Tools.Count >= 256 || !state.Tools.Add(tool)) return false;
        }
        if (tool != "" && (end || failure))
        {
            if (state.Finished.Count >= 256 || !state.Finished.Add(tool)) return false;
            state.Tools.Remove(tool);
        }
        if (terminal)
        {
            state.Terminal = true;
            state.Tools.Clear();
        }
        if (close) state.Closed = true;
        if (newRun) state.Run = run;
        if (id != "") state.Ids.Enqueue(id);
        if (state.Ids.Count > 256) state.Ids.Dequeue();
        state.Sequence = Math.Max(state.Sequence, sequence);
        if (occurred > state.Occurred) state.Occurred = occurred;
        state.Touched = now;
        guards[key] = state;

        var previous = visible.GetValueOrDefault(key);
        var parent = body.Text("parentSessionId", "parent_session_id", "parentID", "parentSessionID").Limit(256);
        if (native == "claudecode" && session != body.Text("session_id")) parent = body.Text("session_id").Limit(256);
        if (parent == "") parent = previous?.ParentSessionId ?? "";
        Contact(parent == "" ? key : key with { Session = parent }, now, close && parent == "");
        if (options.Muted.Contains(key.Agent) || animation == "idle") visible.Remove(key);
        else if (animation != "")
        {
            if (end && state.Tools.Count > 0) animation = "tool";
            var message = body.Text("message", "statusMessage");
            if (message == "" && start) message = body.Text("toolName", "tool_name", "tool");
            if (native == "claudecode" && failure)
            {
                message = body.Text("error");
                if (message == "" && body.TryGetProperty("error", out var errProp) &&
                    errProp.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                    message = errProp.ToString();
            }
            var item = new Session(client.Id, Agent.Display(app), session, animation, message.Limit(180),
                state.Tools.Count, now, body.Text("model").Limit(120), body.Text("source").Limit(40),
                body.Flag("isSubagent") || body.Flag("subagent") || parent != "" || previous?.IsSubagent == true,
                parent, terminal);
            visible[key] = item;
            if (terminal)
            {
                results.Insert(0, new TaskResult(item.SessionId, item.AgentApp, item.Animation, item.Message, item.UpdatedAt));
                if (results.Count > 50) results.RemoveAt(50);
            }
        }
        return true;
    }

    // Local decisions have no sender sequence number and never reopen a finished turn.
    public void Decision(Prompt prompt, bool allow, DateTimeOffset now)
    {
        var key = new SessionKey(prompt.ClientId, Agent.Normalize(prompt.AgentApp), prompt.SessionId);
        if (guards.TryGetValue(key, out var state))
        {
            if (state.Terminal || state.Touched > prompt.UpdatedAt) return;
        }
        else
        {
            state = new Guard { Touched = now };
            guards[key] = state;
        }
        state.Touched = now;
        var current = visible.GetValueOrDefault(key);
        if (!allow)
        {
            state.Tools.Clear();
            state.Terminal = key.Agent != "openaicodex";
            if (!state.Terminal && current == null) return;
        }
        string animation = state.Terminal ? "cancelled" : "thinking";
        visible[key] = current != null
            ? current with
            {
                Animation = animation,
                UpdatedAt = now,
                Terminal = state.Terminal,
                ActiveToolCount = state.Tools.Count
            }
            : new Session(prompt.ClientId, Agent.Display(prompt.AgentApp), prompt.SessionId,
                animation, "", state.Tools.Count, now, "", "", false, "", state.Terminal);
    }
}
