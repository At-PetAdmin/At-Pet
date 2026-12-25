using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace AtPet.WinUI.Shell;

/// <summary>The gateway and how to connect each Agent to it.</summary>
public sealed partial class AgentsPage : UserControl
{
    bool wasOffline, hadPortProblem;

    internal AgentsPage(AgentsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Loaded += (_, _) => OfferSettings();
        Gateway.PropertyChanged += (_, e) =>
        {
            OfferSettings();
            if (Gateway.HasPortProblem && !hadPortProblem) PortBox.Announce(Gateway.PortProblem);
            hadPortProblem = Gateway.HasPortProblem;
            // The bar announces itself only when it opens, not when another attempt fails.
            if (e.PropertyName == nameof(Gateway.IsRestarting) && Gateway is { IsRestarting: false, IsOffline: true })
                Offline.Announce(Gateway.Problem);
        };
    }

    internal AgentsViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;
    GatewayViewModel Gateway => ViewModel.Gateway;

    /// <summary>Another port is often the way out, but the user may close the settings again.</summary>
    void OfferSettings()
    {
        if (Gateway.IsOffline && !wasOffline) Api.IsExpanded = true;
        wasOffline = Gateway.IsOffline;
    }

    void OnPortKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        if (Gateway.HasPortProblem) PortBox.Announce(Gateway.PortProblem);
        else if (Gateway.ApplyPortCommand.CanExecute(null)) Gateway.ApplyPortCommand.Execute(null);
    }

    /// <summary>What a screen reader says for a row that can be opened.</summary>
    internal static string Spoken(string title, string state) => $"{title}, {state}";
}
