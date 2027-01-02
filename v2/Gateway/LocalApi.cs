using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AtPet.Gateway;

public sealed class LocalApi : IAsyncDisposable
{
    const int MaxBody = 1024 * 1024;
    readonly ApiOptions options;
    readonly Client[] clients;
    readonly WebApplication app;
    readonly CancellationTokenSource stopping = new();
    readonly SemaphoreSlim streams = new(8, 8);
    static readonly Client Local = new("local", "", true, "");
    public AgentState State { get; }
    public Uri Address => new(app.Urls.Single());

    LocalApi(ApiOptions options, string directory, TimeProvider? time)
    {
        this.options = options;
        clients = options.AuthenticationRequired ? Credentials.Open(directory) : [];
        State = new(options, time);

        // Embedded server: no host configuration, additional listeners, or request logging.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
            { ApplicationName = typeof(LocalApi).Assembly.GetName().Name });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.WebHost.UseKestrel(server =>
        {
            server.AddServerHeader = false;
            server.Limits.MaxConcurrentConnections = 64;
            server.Limits.MaxRequestBodySize = MaxBody;
            server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            server.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(10);
            server.Listen(IPAddress.Loopback, options.Port, listen => listen.Protocols = HttpProtocols.Http1);
        });
        app = builder.Build();
        app.Run(Handle);
    }

    public static async Task<LocalApi> Start(ApiOptions options, string? directory = null, TimeProvider? time = null)
    {
        var server = new LocalApi(options, directory ?? Credentials.DirectoryPath, time);
        try
        {
            await server.app.StartAsync().ConfigureAwait(false);
            return server;
        }
        catch
        {
            await server.app.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await app.StopAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        await app.DisposeAsync().ConfigureAwait(false);
        stopping.Dispose();
        streams.Dispose();
    }

    static IResult Error(int status, string error) => Results.Json(new { error, accepted = false }, statusCode: status);
    static IResult Accepted() => Results.Json(new { accepted = true }, statusCode: 202);
    static IResult EmptyHook() => Results.Json(new { });

    async Task Handle(HttpContext context)
    {
        try
        {
            var result = await Route(context);
            if (result != null) await result.ExecuteAsync(context);
        }
        catch (OperationCanceledException) { context.Abort(); }
        catch (IOException) { context.Abort(); }
    }

    Client? Authenticate(string auth)
    {
        if (!options.AuthenticationRequired) return Local;
        if (!auth.StartsWith("Bearer ", StringComparison.Ordinal)) return null;
        var candidate = Encoding.UTF8.GetBytes(auth[7..]);
        Client? result = null;
        foreach (var client in clients)
            if (client.Matches(candidate)) result = client;
        return result;
    }

    async Task<IResult?> Route(HttpContext context)
    {
        var req = context.Request;
        string method = req.Method;
        string path = req.Path.Value ?? "";
        var headers = req.Headers;
        string host = headers.Host.ToString().ToLowerInvariant();
        if (headers.ContainsKey("Origin") || headers.Authorization.Count > 1 || headers.ContentType.Count > 1 ||
            !new[] { "localhost", "127.0.0.1", "[::1]" }.Any(n => host == n || host == $"{n}:{context.Connection.LocalPort}"))
            return Error(403, "untrusted request");
        if (method == "GET" && path == "/health") return Results.Json(new { ok = true, options.AuthenticationRequired });
        if (method == "POST" && req.ContentType is { Length: > 0 } type &&
            !type.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase))
            return Error(415, "expected application/json");
        var client = Authenticate(headers.Authorization.ToString());
        if (client == null) return Error(401, "valid bearer credentials required");
        if (method == "GET" && path == "/agent")
            return Results.Json(new { options.Enabled, permissionForwardingEnabled = options.Permissions });
        if (path.StartsWith("/agent/", StringComparison.Ordinal))
        {
            path = path[6..];
            if (path.StartsWith("/native/", StringComparison.Ordinal)) path = "/agent-event/" + path[8..];
            else if (path is not ("/event" or "/permission" or "/question") &&
                !path.StartsWith("/permission/", StringComparison.Ordinal) && !path.StartsWith("/question/", StringComparison.Ordinal))
                return Error(404, "unknown agent endpoint");
        }
        if (!client.Admin && path is "/state" or "/events" or "/animation" or "/say" or "/summon")
            return Error(403, "administrator required");
        if (method == "GET" && path == "/state") return Results.Json(State.Snapshot().State);
        if (method == "GET" && path == "/events") return await StreamEvents(context);
        if (method is "GET" or "DELETE" && path.Split('/') is ["", var kind, var id] && kind is "permission" or "question")
            return State.Poll(client, kind, id, method == "DELETE");
        if (method == "OPTIONS")
        {
            context.Response.Headers.Allow = "GET, POST, OPTIONS";
            return Results.NoContent();
        }
        if (method != "POST") return Error(405, "method not allowed");
        if (req.ContentLength > MaxBody) return Error(413, "request too large");
        JsonElement body;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping.Token))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try { body = await JsonSerializer.DeserializeAsync<JsonElement>(req.Body, cancellationToken: timeout.Token); }
            catch (JsonException) { return Error(400, "invalid JSON"); }
            catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex) { return Error(ex.StatusCode, "invalid request"); }
            catch (OperationCanceledException) { return Error(408, "request timeout"); }
        }
        if (body.ValueKind != JsonValueKind.Object) return Error(400, "expected object");
        if (path is "/animation" or "/say" or "/summon")
        {
            bool all = path == "/summon" && body.Flag("all");
            var value = body.Text(path switch { "/animation" => "name", "/say" => "text", _ => "petId" });
            if (path == "/summon" && value == "") value = PetLibrary.DefaultId;
            if (value == "" || !all && path == "/summon" && !PetLibrary.SafeName(value))
                return Error(400, "invalid command value");
            return State.Enqueue(new(path[1..], value.Limit(4000), all)) ? Accepted() : Error(429, "too many commands");
        }
        return await Submit(context, client, path, body);
    }

    async Task<IResult> Submit(HttpContext context, Client client, string path, JsonElement body)
    {
        string native = "";
        string agent = body.Text("agentApp");
        string session = body.Text("sessionId");
        string kind = body.Text("event");
        if (path.StartsWith("/agent-event/", StringComparison.Ordinal))
        {
            native = Agent.Normalize(path[13..]);
            if (native is not ("claudecode" or "opencode")) return Error(404, "unknown agent adapter");
            agent = native;
            path = "/event";
        }
        if (path is not ("/event" or "/permission" or "/question")) return Error(404, "unknown endpoint");
        if (agent == "" && path == "/event" && !client.Admin) agent = client.AgentKey;
        if (!client.Admin && Agent.Normalize(agent) != client.AgentKey) return Error(403, "agent not owned");
        bool claude = native == "claudecode";
        if (!options.Enabled) return claude ? EmptyHook() : Error(409, "agent_gateway_disabled");

        if (native != "")
        {
            session = body.Text(claude ? "session_id" : "sessionID");
            var source = body.Text(claude ? "hook_event_name" : "sourceEvent");
            if (session == "" || source == "") return Error(400, "invalid native event");
            if (claude && source.StartsWith("Subagent", StringComparison.Ordinal) && body.Text("agent_id") is { Length: > 0 } sub)
                session += ":" + sub;
            if (claude && source == "PermissionRequest") path = "/permission";
            kind = claude ? source switch
            {
                "SessionStart" => "connected", "UserPromptSubmit" or "SubagentStart" => "thinking",
                "PreToolUse" => "tool_start", "PostToolUse" => "tool_end", "PostToolUseFailure" => "error",
                "Stop" or "SubagentStop" => "completed", "SessionEnd" => "session_end", _ => ""
            } : source switch
            {
                "session.created" => "started", "session.deleted" => "session_end", "session.idle" => "idle",
                "session.status" when body.Text("statusType") == "idle" => "idle",
                "session.status" when body.Text("statusType") is "busy" or "retry" => "thinking",
                "tool.execute.before" => "tool_start",
                "tool.execute.after" => body.Text("statusType") == "error" ? "error" : "tool_end",
                _ => ""
            };
            if (kind == "" && path == "/event") return claude ? EmptyHook() : Accepted();
        }
        if (session.Length > 256 || agent.Length > 128 || kind.Length > 256) return Error(400, "identifier too long");
        if (path == "/event")
        {
            if (session == "" || kind == "") return Error(400, "sessionId and event required");
            State.Accept(client, agent, session, kind, body, native);
            return claude ? EmptyHook() : Accepted();
        }
        if (path == "/permission" && !options.Permissions)
            return claude ? EmptyHook() : Error(409, "permission_forwarding_disabled");
        var tool = claude ? body.Text("tool_name") : body.Text("toolName", "tool", "permission");
        if (agent == "" || (path == "/permission" ? tool == "" || session == "" : body.Text("question") == ""))
            return Error(400, "missing prompt fields");
        string description = claude && body.TryGetProperty("tool_input", out var input)
            ? input.ToString() : body.Text("description", "command", "input");
        var ticket = State.Submit(client, agent, session, path[1..], tool, description, body, claude);
        if (ticket == null) return Error(429, "too many pending requests");
        var requestId = ticket.Prompt.RequestId;
        if (!claude) return Results.Json(new { accepted = true, requestId, status = "pending" }, statusCode: 202);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping.Token);
        try
        {
            var decision = await ticket.Decision.Task.WaitAsync(TimeSpan.FromMinutes(10), cancel.Token);
            if (decision == "expired") return Error(408, "request expired");
            var behavior = decision == "allowed_once" ? "allow" : "deny";
            return Results.Json(new { hookSpecificOutput = new { hookEventName = "PermissionRequest", decision = new { behavior } } });
        }
        catch (TimeoutException) { return Error(408, "request expired"); }
        finally { State.Remove(requestId); }
    }

    async Task<IResult?> StreamEvents(HttpContext context)
    {
        if (!streams.Wait(0)) return Error(429, "too many event streams");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping.Token);
        try
        {
            context.Response.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            while (!cancel.IsCancellationRequested)
            {
                var (snapshot, changed) = State.Snapshot();
                string data = "data: " + JsonSerializer.Serialize(snapshot, JsonSerializerOptions.Web) + "\n\n";
                if (Encoding.UTF8.GetByteCount(data) > MaxBody) { context.Abort(); break; }
                cancel.CancelAfter(TimeSpan.FromSeconds(10));
                await context.Response.WriteAsync(data, cancel.Token);
                await context.Response.Body.FlushAsync(cancel.Token);
                cancel.CancelAfter(Timeout.InfiniteTimeSpan);
                await changed.WaitAsync(cancel.Token);
            }
        }
        finally { streams.Release(); }
        return null;
    }
}
