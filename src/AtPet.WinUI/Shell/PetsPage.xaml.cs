using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>The pet library next to a live preview.</summary>
public sealed partial class PetsPage : UserControl
{
    internal PetsPage(PetsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ShowPreview();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PetsViewModel.Preview)) ShowPreview();
            if (e.PropertyName == nameof(PetsViewModel.Selected)) ScrollUp();
        };
        // Scrolling has no effect while another page is shown.
        Loaded += (_, _) => ScrollUp();
        // Deleting a pet can hide the button, and the focus would jump to one that is out of view.
        More.LostFocus += (_, _) => { if (!ViewModel.CanChange) FocusSelected(); };
    }

    internal PetsViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;
    QuotePacks Quotes => ViewModel.Quotes;

    /// <summary>Scrolls the library to the selected pet and moves the focus there.</summary>
    internal void FocusSelected()
    {
        if (ViewModel.Selected is not { } pet) return;
        Library.ScrollIntoView(pet);
        Library.UpdateLayout();
        (Library.ContainerFromItem(pet) as Control)?.Focus(FocusState.Programmatic);
    }

    /// <summary>To the name of the pet and the button that puts it on the desktop.</summary>
    void ScrollUp() => Details.ChangeView(null, 0, null, disableAnimation: true);

    void ShowPreview()
    {
        PreviewPlace.Content = null;
        if (ViewModel.Preview is not { } preview) return;
        var panel = new PetPreviewPanel(preview, ViewModel.Strings);
        panel.Failed += ViewModel.ReportUndrawable;
        PreviewPlace.Content = panel;
    }
}
