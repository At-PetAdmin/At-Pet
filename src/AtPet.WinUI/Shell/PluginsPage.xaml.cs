using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

public sealed partial class PluginsPage : UserControl
{
    internal PluginsPage(AgentsViewModel model)
    {
        Model = model;
        InitializeComponent();
    }

    AgentsViewModel Model { get; }
    UiStrings Strings => Model.Strings;
}
