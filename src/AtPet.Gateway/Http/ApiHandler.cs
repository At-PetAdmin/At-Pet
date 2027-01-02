using System.Diagnostics;
using System.Text.Json;
using AtPet.Gateway.Prompts;
using AtPet.Gateway.Security;
using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

/// <summary>Answers one HTTP request. The order of the checks is part of the contract.</summary>
/// <param name="authenticator">Null when the user allows access without a key.</param>
/// <param name="stopping">Ends event streams and waiting hooks when the gateway stops.</param>
internal sealed class ApiHandler(Authenticator? authenticator, GatewayState state, TimeProvider time, CancellationToken stopping)
{
    static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(10);
    readonly EventStream events = new(state, time, stopping);
    readonly AgentEndpoints agents = new(state, time, stopping);

    public async Task HandleAsync(HttpContext context)
    {
        try
        {
            if (await RouteAsync(context).ConfigureAwait(false) is not { } reply) return;
            context.Response.StatusCode = reply.Status;
            if (reply.Body is not null)
                await context.Response.WriteAsJsonAsync(reply.Body, reply.Body.GetType(), WireJson.Readable).ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException or IOException)
        {
            context.Abort();
        }
    }

    /// <returns>Null when the response has already been written.</returns>
    async Task<ApiResponse?> RouteAsync(HttpContext context)
    {
        var request = context.Request;
        string method = request.Method;
        if (!RequestGuard.IsTrusted(context)) return ApiResponse.Error(403, "untrusted request");
        var route = ApiRoute.Parse(request.Path.Value ?? "");
        if (method == "GET" && route.Endpoint == Endpoint.Health) return ApiResponse.Ok(new HealthBody(true, authenticator is not null));
        if (method == "POST" && !RequestGuard.HasJsonContentType(request)) return ApiResponse.Error(415, "expected application/json");
        var client = authenticator is null ? ApiClient.Anonymous : authenticator.Authenticate(request.Headers.Authorization.ToString());
        if (client is null) return ApiResponse.Error(401, "valid bearer credentials required");
        if (route.Endpoint == Endpoint.Unknown) return ApiResponse.Error(404, "unknown endpoint");
        if (route.RequiresAdministrator && !client.IsAdministrator) return ApiResponse.Error(403, "administrator required");
        if (method == "OPTIONS" || !route.Methods.Split(", ").Contains(method))
        {
            context.Response.Headers.Allow = route.Methods;
            return method == "OPTIONS" ? new(StatusCodes.Status204NoContent, null) : ApiResponse.Error(405, "method not allowed");
        }

        switch (route.Endpoint)
        {
            case Endpoint.GatewayStatus:
                return ApiResponse.Ok(new GatewayStatusBody(state.Policy.Enabled, state.Policy.AcceptsPermissions));
            case Endpoint.State:
                return ApiResponse.Ok(state.ReadForAdministrator().Body);
            case Endpoint.EventStream:
                return await events.ServeAsync(context).ConfigureAwait(false);
            case Endpoint.PermissionById:
                return agents.ReadPrompt(client, PromptKind.Permission, route.Argument, withdraw: method == "DELETE");
            case Endpoint.QuestionById:
                return agents.ReadPrompt(client, PromptKind.Question, route.Argument, withdraw: method == "DELETE");
        }

        if (request.ContentLength > BodyReader.MaxBytes) return ApiResponse.Error(413, "request too large");
        using var timeout = new CancellationTokenSource(BodyTimeout, time);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping, timeout.Token);
        JsonDocument document;
        try { document = await BodyReader.ReadAsync(request, cancel.Token).ConfigureAwait(false); }
        catch (JsonException) { return ApiResponse.Error(400, "invalid JSON"); }
        catch (BadHttpRequestException error) { return ApiResponse.Error(error.StatusCode, "invalid request"); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { return ApiResponse.Error(408, "request timeout"); }
        using (document)
        {
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object) return ApiResponse.Error(400, "expected object");
            return route.Endpoint switch
            {
                Endpoint.Animation => Enqueue(body.Text("name"), name => new AnimateCommand(name)),
                Endpoint.Say => Enqueue(body.Text("text"), text => new SayCommand(text)),
                Endpoint.Summon => Summon(body),
                Endpoint.Event => agents.SubmitEvent(client, body),
                Endpoint.NativeEvent => await agents.SubmitNativeAsync(context, client, route.Argument, body).ConfigureAwait(false),
                Endpoint.Permission => agents.SubmitPrompt(client, PromptKind.Permission, body),
                Endpoint.Question => agents.SubmitPrompt(client, PromptKind.Question, body),
                _ => throw new UnreachableException()
            };
        }
    }

    ApiResponse Summon(JsonElement body)
    {
        if (body.IsTrue("all")) return Enqueue(new SummonAllCommand());
        string pet = body.Text("petId") is { Length: > 0 } id ? id : "builtin-clawd";
        return RequestGuard.IsPlainName(pet) ? Enqueue(new SummonCommand(pet)) : InvalidCommand;
    }

    ApiResponse Enqueue(string value, Func<string, PetCommand> create) =>
        value == "" ? InvalidCommand : Enqueue(create(value.Truncate(4000)));

    ApiResponse Enqueue(PetCommand command) => state.Enqueue(command) ? ApiResponse.Accepted : ApiResponse.Error(429, "too many commands");

    static ApiResponse InvalidCommand => ApiResponse.Error(400, "invalid command value");
}
