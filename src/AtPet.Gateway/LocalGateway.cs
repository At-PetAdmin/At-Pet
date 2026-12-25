using System.Collections.Immutable;
using System.Net.Sockets;
using AtPet.Gateway.Http;
using AtPet.Gateway.Security;

namespace AtPet.Gateway;

/// <summary>The loopback HTTP API described in docs/local-api.md. All members are thread safe.</summary>
public sealed class LocalGateway : IAsyncDisposable
{
    readonly GatewayState state;
    readonly HttpServer server;

    LocalGateway(GatewayState state, HttpServer server) => (this.state, this.server) = (state, server);

    /// <summary>Expected startup problems come back as a <see cref="GatewayFailure"/>, never as an exception.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancel"/> was signalled.</exception>
    public static Task<GatewayStart> StartAsync(GatewayOptions options, GatewayPolicy policy,
        TimeProvider? time = null, CancellationToken cancel = default) =>
        // Reading credentials and starting the server block for a moment, and the caller is usually a UI thread.
        Task.Run(() => StartInBackgroundAsync(options, policy, time ?? TimeProvider.System, cancel), cancel);

    static async Task<GatewayStart> StartInBackgroundAsync(GatewayOptions options, GatewayPolicy policy, TimeProvider time, CancellationToken cancel)
    {
        Authenticator? authenticator = null;
        try
        {
            if (options.RequireKey)
            {
                var store = new CredentialStore(options.CredentialsDirectory);
                authenticator = new(await store.OpenAsync(cancel).ConfigureAwait(false));
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new GatewayFailure(GatewayFailureReason.CredentialsUnusable, options.Port, error);
        }
        var state = new GatewayState(policy, time);
        try
        {
            return new LocalGateway(state, await HttpServer.StartAsync(options.Port,
                stopping => new ApiHandler(authenticator, state, time, stopping).HandleAsync, time, cancel).ConfigureAwait(false));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new GatewayFailure(IsPortProblem(error) ? GatewayFailureReason.PortUnavailable : GatewayFailureReason.Unexpected,
                options.Port, error);
        }
    }

    public Uri Address => server.Address;
    public GatewayPolicy Policy { get => state.Policy; set => state.Policy = value; }

    /// <summary>Raised on any thread, outside locks, after sessions, prompts, commands or policy changed.</summary>
    public event Action? Changed { add => state.Changed += value; remove => state.Changed -= value; }

    /// <summary>Also expires stale sessions and prompts.</summary>
    public GatewaySnapshot Read() => state.Read();
    public ImmutableArray<PetCommand> TakeCommands() => state.TakeCommands();

    /// <summary>The only way to answer a prompt; no HTTP route can.</summary>
    /// <returns>False when the prompt is gone or already decided.</returns>
    /// <exception cref="ArgumentException">A permission was answered with text, or a question with permission.</exception>
    public bool Decide(string requestId, PromptAnswer answer) => state.Decide(requestId, answer);
    public void ReportPets(ImmutableArray<PetPresence> pets) => state.ReportPets(pets);

    /// <summary>Hooks that still wait for a decision are told to continue without At-Pet.</summary>
    public ValueTask DisposeAsync() => server.DisposeAsync();

    /// <summary>Windows denies access to ports it has reserved, for example for Hyper-V.</summary>
    static bool IsPortProblem(Exception? error) => error switch
    {
        null => false,
        SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse or SocketError.AccessDenied } => true,
        _ => IsPortProblem(error.InnerException)
    };
}
