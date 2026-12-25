using System.Collections.Immutable;
using AtPet.Core;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion;

public sealed record GatewayStarting;
public sealed record GatewayOnline(Uri Address);

public union GatewayStatus(GatewayStarting, GatewayOnline, GatewayFailure);

/// <summary>
/// Keeps the gateway running with the current settings. Port and key changes apply by restarting it, and a
/// failed start stays recoverable from the UI. UI thread only.
/// </summary>
public sealed class GatewayController : IAsyncDisposable
{
    readonly AppPaths paths;
    readonly SettingsService settings;
    readonly IUiThread ui;
    readonly TimeProvider time;
    readonly int? lockedPort;
    readonly SemaphoreSlim turn = new(1);
    readonly CancellationTokenSource closing = new();

    /// <summary>What <see cref="Gateway"/> was started with.</summary>
    GatewayOptions? options;
    PolicySettings policy;
    bool isActivityQueued;

    /// <summary>The settings behind a <see cref="GatewayPolicy"/>. Unlike the policy, they are cheap to compare.</summary>
    readonly record struct PolicySettings(bool Enabled, bool ForwardPermissions, ImmutableSortedSet<string> MutedAgents)
    {
        public static PolicySettings Of(AppSettings settings) =>
            new(settings.GatewayEnabled, settings.ForwardPermissions, settings.MutedAgents);

        public GatewayPolicy ToPolicy() => new(Enabled, ForwardPermissions) { MutedAgents = [.. MutedAgents] };
    }

    public GatewayController(AppPaths paths, SettingsService settings, IUiThread ui, TimeProvider time)
        : this(paths, settings, ui, time, GatewayOptions.PortOverride) { }

    /// <param name="lockedPort">Set when AT_PET_PORT decides the port instead of the user.</param>
    internal GatewayController(AppPaths paths, SettingsService settings, IUiThread ui, TimeProvider time, int? lockedPort)
    {
        (this.paths, this.settings, this.ui, this.time, this.lockedPort) = (paths, settings, ui, time, lockedPort);
        policy = PolicySettings.Of(settings.Current);
        settings.Changed += OnSettingsChanged;
    }

    public GatewayStatus Status { get; private set; } = new GatewayStarting();
    /// <summary>Null unless <see cref="Status"/> is <see cref="GatewayOnline"/>.</summary>
    public LocalGateway? Gateway { get; private set; }
    public event Action? StatusChanged;
    /// <summary>Sessions, prompts, commands or policy changed. Coalesced, raised on the UI thread.</summary>
    public event Action? ActivityChanged;

    /// <summary>
    /// Starts or restarts. A new port or key requirement is saved only once the gateway is running with it;
    /// otherwise the previous gateway comes back.
    /// </summary>
    /// <returns>Why the change did not work out, or the new <see cref="Status"/>.</returns>
    public async Task<GatewayStatus> RestartAsync(int? port = null, bool? requireKey = null)
    {
        await turn.WaitAsync();
        try
        {
            var current = settings.Current;
            var wanted = new GatewayOptions(paths.CredentialsDirectory, lockedPort ?? port ?? current.ApiPort, requireKey ?? current.RequireApiKey);
            var failure = await ReplaceAsync(wanted);
            if (failure != null) return failure;
            // While AT_PET_PORT is set, the gateway is not running with the port that was asked for.
            settings.Update(s => s with
            {
                ApiPort = lockedPort == null ? port ?? s.ApiPort : s.ApiPort,
                RequireApiKey = requireKey ?? s.RequireApiKey
            });
            StatusChanged?.Invoke();
            return Status;
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            return Status;
        }
        finally { turn.Release(); }
    }

    /// <summary>Stops the gateway without needing the UI thread, which may be blocked while Windows signs out.</summary>
    public async ValueTask DisposeAsync()
    {
        settings.Changed -= OnSettingsChanged;
        await closing.CancelAsync().ConfigureAwait(false);
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Gateway is not { } gateway) return;
            Gateway = null;
            await StopAsync(gateway).ConfigureAwait(false);
        }
        finally { turn.Release(); }
    }

    /// <returns>Null when the gateway now runs with the options.</returns>
    async Task<GatewayFailure?> ReplaceAsync(GatewayOptions wanted)
    {
        closing.Token.ThrowIfCancellationRequested();
        var (old, oldOptions) = (Gateway, options);
        // On another port, the old gateway can go on until the new one is known to work. Stopping it loses
        // everything it knows and lets go of the Agents that wait for a decision.
        bool isInTheWay = old != null && (wanted.Port == oldOptions!.Port || wanted.Port == old.Address.Port);
        if (isInTheWay)
        {
            GoOffline(new GatewayStarting());
            await StopAsync(old!);
        }

        var failure = await TryUseAsync(wanted);
        if (failure == null)
        {
            if (old != null && !isInTheWay) await StopAsync(old);
        }
        else if (old == null || wanted == oldOptions)
        {
            GoOffline(failure);
        }
        else if (isInTheWay)
        {
            if (await TryUseAsync(oldOptions! with { Port = old.Address.Port }) is { } final) GoOffline(final);
            else StatusChanged?.Invoke();
        }
        return failure;
    }

    /// <returns>Null when it started. <see cref="StatusChanged"/> is up to the caller.</returns>
    async Task<GatewayFailure?> TryUseAsync(GatewayOptions wanted)
    {
        var started = await LocalGateway.StartAsync(wanted, policy.ToPolicy(), time, closing.Token);
        if (started is GatewayFailure failure) return failure;
        var gateway = (LocalGateway)started.Value!;
        if (closing.IsCancellationRequested)
        {
            await StopAsync(gateway);
            throw new OperationCanceledException(closing.Token);
        }
        Gateway?.Changed -= QueueActivity;
        (Gateway, options, Status) = (gateway, wanted, new GatewayOnline(gateway.Address));
        gateway.Changed += QueueActivity;
        // It may have changed while the gateway was starting.
        gateway.Policy = policy.ToPolicy();
        return null;
    }

    void GoOffline(GatewayStatus status)
    {
        Gateway?.Changed -= QueueActivity;
        (Gateway, options, Status) = (null, null, status);
        StatusChanged?.Invoke();
    }

    /// <summary>Closing connections takes a moment, so it happens in the background.</summary>
    static Task StopAsync(LocalGateway gateway) => Task.Run(() => gateway.DisposeAsync().AsTask());

    void OnSettingsChanged(AppSettings changed)
    {
        var next = PolicySettings.Of(changed);
        if (next == policy) return;
        policy = next;
        Gateway?.Policy = next.ToPolicy();
    }

    /// <summary>Raised on any thread. However many events arrive, at most one notification waits for the UI thread.</summary>
    void QueueActivity()
    {
        if (!Interlocked.Exchange(ref isActivityQueued, true)) ui.Post(AnnounceActivity);
    }

    void AnnounceActivity()
    {
        // Reset first, so that whatever changes from here on is announced again.
        Interlocked.Exchange(ref isActivityQueued, false);
        ActivityChanged?.Invoke();
    }
}
