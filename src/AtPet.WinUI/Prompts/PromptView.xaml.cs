using AtPet.Companion.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace AtPet.WinUI.Prompts;

/// <summary>The contents of a <see cref="PromptWindow"/>.</summary>
public sealed partial class PromptView : UserControl
{
    internal PromptView(PromptViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        foreach (var part in viewModel.Description.Parts) Description.Inlines.Add(new Run { Text = part.Text });
        EmphasizeRevealed();
        ActualThemeChanged += (_, _) => EmphasizeRevealed();
        if (viewModel.IsPermission) Description.FontFamily = new("Cascadia Mono, Consolas");
        // Nothing about a dangerous request may suggest that allowing it is the normal thing to do.
        if (!viewModel.IsDangerous) Accept.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
    }

    /// <summary>The height at which nothing needs to scroll, in device-independent pixels.</summary>
    public event Action<double>? HeightWanted;

    internal PromptViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;

    /// <summary>A Run cannot use a ThemeResource, so it borrows the brush of an element that can.</summary>
    void EmphasizeRevealed()
    {
        foreach (var (part, run) in ViewModel.Description.Parts.Zip(Description.Inlines))
            if (part.IsRevealed) (run.Foreground, run.FontWeight) = (Emphasis.Foreground, FontWeights.Bold);
    }

    /// <summary>Ctrl+Enter answers. A keyboard accelerator would not do, because the text box and the list take the key first.</summary>
    protected override void OnPreviewKeyDown(KeyRoutedEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != VirtualKey.Enter || !ViewModel.IsQuestion || !ViewModel.AcceptCommand.CanExecute(null)
            || !InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down)) return;
        e.Handled = true;
        ViewModel.AcceptCommand.Execute(null);
    }

    void OnBodySizeChanged(object sender, SizeChangedEventArgs e) => HeightWanted?.Invoke(e.NewSize.Height);
    void OnDescriptionScrolled(object? sender, ScrollViewerViewChangedEventArgs e) => ShowWhetherThereIsMore();
    void OnDescriptionResized(object sender, SizeChangedEventArgs e) => ShowWhetherThereIsMore();

    void ShowWhetherThereIsMore() => MoreHint.Visibility =
        DescriptionScroller.VerticalOffset < DescriptionScroller.ScrollableHeight - 1 ? Visibility.Visible : Visibility.Collapsed;
}
