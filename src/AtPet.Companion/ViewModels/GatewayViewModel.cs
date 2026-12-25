using System.Globalization;
using AtPet.Core.Settings;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>The local API: whether it runs, how to get it running again, and what it accepts.</summary>
public sealed partial class GatewayViewModel : ObservableObject
{
    const int LowestPort = 1024, HighestPort = 65535;

    readonly CompanionHost host;
    readonly UiStrings strings;
    readonly IShellDialogs dialogs;
    readonly int? lockedPort;

    /// <param name="lockedPort">Set when AT_PET_PORT decides the port instead of the user.</param>
    internal GatewayViewModel(CompanionHost host, UiStrings strings, IShellDialogs dialogs, int? lockedPort)
    {
        (this.host, this.strings, this.dialogs, this.lockedPort) = (host, strings, dialogs, lockedPort);
        PortText = Digits(Port);
    }

    /// <summary>The port in use, or the one that was tried.</summary>
    internal int Port => lockedPort ?? (host.Gateway.Status is GatewayOnline online ? online.Address.Port : host.Settings.Current.ApiPort);

    public bool IsOnline => host.Gateway.Status is GatewayOnline;
    public bool IsOffline => host.Gateway.Status is GatewayFailure;

    public string Summary => host.Gateway.Status switch
    {
        GatewayStarting => strings.Get("Gateway_Starting"),
        GatewayOnline online => strings.Format(host.Settings.Current.RequireApiKey ? "Gateway_Online" : "Gateway_OnlineWithoutKey", online.Address.Authority),
        GatewayFailure => strings.Get("Gateway_Offline")
    };

    /// <summary>What a screen reader says for the closed settings.</summary>
    public string SpokenSummary => $"{strings.Get("Gateway_Title")}, {Summary}";

    /// <summary>Why the gateway is offline and what to do about it.</summary>
    public string Problem => host.Gateway.Status is GatewayFailure failure ? Explain(failure) : "";

    /// <summary>The last port or key change did not work out, and the gateway went back to its old settings.</summary>
    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    public bool ReceiveEvents
    {
        get => host.Settings.Current.GatewayEnabled;
        set
        {
            host.Settings.Update(s => s with { GatewayEnabled = value });
            OnPropertyChanged();
        }
    }

    public bool ForwardPermissions
    {
        get => host.Settings.Current.ForwardPermissions;
        set => host.Settings.Update(s => s with { ForwardPermissions = value });
    }

    public bool ShowSubagents
    {
        get => host.Settings.Current.ShowSubagents;
        set => host.Settings.Update(s => s with { ShowSubagents = value });
    }

    public bool RequireKey
    {
        get => host.Settings.Current.RequireApiKey;
        set
        {
            if (value != RequireKey) _ = ChangeRequireKeyAsync(value);
        }
    }

    public bool CanEditPort => lockedPort == null && !IsRestarting;
    public string PortHint => lockedPort == null ? strings.Get("Gateway_PortHint") : strings.Format("Gateway_PortLocked", Digits(lockedPort.Value));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PortProblem)), NotifyPropertyChangedFor(nameof(HasPortProblem)), NotifyCanExecuteChangedFor(nameof(ApplyPortCommand))]
    public partial string PortText { get; set; }

    public bool HasPortProblem => EnteredPort == null;
    public string PortProblem => HasPortProblem ? strings.Format("Gateway_PortInvalid", Digits(LowestPort), Digits(HighestPort)) : "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditPort))]
    [NotifyCanExecuteChangedFor(nameof(ApplyPortCommand)), NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    public partial bool IsRestarting { get; private set; }

    bool CanRestart => !IsRestarting;
    bool CanApplyPort => CanEditPort && EnteredPort is { } port && port != Port;

    int? EnteredPort => int.TryParse(PortText, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int port)
        && port is >= LowestPort and <= HighestPort ? port : null;

    [RelayCommand(CanExecute = nameof(CanRestart))]
    Task RetryAsync() => RestartAsync();

    [RelayCommand(CanExecute = nameof(CanApplyPort))]
    Task ApplyPortAsync() => RestartAsync(port: EnteredPort);

    internal async Task ChangeRequireKeyAsync(bool require)
    {
        if (!IsRestarting && (require || await dialogs.ConfirmAsync(strings.Get("Gateway_KeyOffTitle"),
            strings.Get("Gateway_KeyOffMessage"), strings.Get("Gateway_KeyOffConfirm"))))
            await RestartAsync(requireKey: require);
        // The switch already moved, so a refusal has to move it back.
        OnPropertyChanged(nameof(RequireKey));
    }

    async Task RestartAsync(int? port = null, bool? requireKey = null)
    {
        IsRestarting = true;
        Notice = null;
        try
        {
            var result = await host.Gateway.RestartAsync(port, requireKey);
            // When nothing runs at all, the page explains the problem anyway.
            if (result is GatewayFailure failure && !IsOffline)
                Notice = new(NoticeKind.Error, strings.Format("Gateway_KeptOld", Digits(Port)), Explain(failure));
        }
        finally
        {
            IsRestarting = false;
        }
        Refresh();
    }

    internal void Refresh()
    {
        OnPropertyChanged(string.Empty);
        ApplyPortCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Drops an edited but never applied port.</summary>
    internal void Reset()
    {
        PortText = Digits(Port);
        Notice = null;
        Refresh();
    }

    string Explain(GatewayFailure failure) => failure.Reason switch
    {
        GatewayFailureReason.PortUnavailable => strings.Format("Gateway_PortUnavailable", Digits(failure.Port)),
        GatewayFailureReason.CredentialsUnusable when failure.Error is IOException or UnauthorizedAccessException =>
            strings.Format("Gateway_CredentialsInaccessible", host.Paths.CredentialsDirectory),
        GatewayFailureReason.CredentialsUnusable => strings.Format("Gateway_CredentialsUnusable",
            Path.Combine(host.Paths.CredentialsDirectory, "clients.json")),
        _ => strings.Format("Gateway_Unexpected", failure.Error.Message)
    };

    static string Digits(int number) => number.ToString(CultureInfo.InvariantCulture);
}
