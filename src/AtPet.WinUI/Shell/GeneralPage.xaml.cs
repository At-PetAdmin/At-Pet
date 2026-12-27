using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>Movement, language and where things are.</summary>
public sealed partial class GeneralPage : UserControl
{
    internal GeneralPage(GeneralViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    internal GeneralViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;
    UpdateViewModel Updates => ViewModel.Updates;
}
