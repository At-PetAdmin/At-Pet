using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>What Agents are doing right now, updated live.</summary>
public sealed partial class TasksPage : UserControl
{
    readonly Action connect;

    /// <param name="connect">Leads to the page where Agents are connected.</param>
    internal TasksPage(TasksViewModel viewModel, Action connect)
    {
        (ViewModel, this.connect) = (viewModel, connect);
        InitializeComponent();
    }

    internal TasksViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;

    void OnConnect(object sender, RoutedEventArgs e) => connect();
}
