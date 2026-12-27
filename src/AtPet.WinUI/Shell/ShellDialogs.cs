using System.Runtime.InteropServices;
using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace AtPet.WinUI.Shell;

internal sealed class ShellDialogs(ShellWindow window) : IShellDialogs
{
    ContentDialog? open;

    public async Task<string?> PickFolderAsync(string title)
    {
        var picker = new FolderPicker(window.AppWindow.Id) { Title = title };
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    public async Task<string?> PickFileAsync(string title, params string[] extensions)
    {
        var picker = new FileOpenPicker(window.AppWindow.Id) { Title = title };
        foreach (string extension in extensions) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string action) => await ShowAsync(new()
    {
        Title = title,
        Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
        PrimaryButtonText = action,
        DefaultButton = ContentDialogButton.Close
    }) == ContentDialogResult.Primary;

    public async Task<bool> EditAsync(ManifestEditor editor)
    {
        var dialog = new ContentDialog
        {
            Title = editor.Title,
            Content = new ManifestEditorView(editor),
            PrimaryButtonText = Strings.Get("Editor_Save")
        };
        // Wide enough for a line of JSON.
        dialog.Resources["ContentDialogMaxWidth"] = 720d;
        dialog.PrimaryButtonClick += (_, e) => e.Cancel = !editor.Save();
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public bool Copy(string text)
    {
        var content = new DataPackage();
        content.SetText(text);
        try
        {
            Clipboard.SetContent(content);
            // Without this the text would be gone once At-Pet quits.
            Clipboard.Flush();
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    public async Task OpenFolderAsync(string folder) => await Launcher.LaunchFolderPathAsync(folder);

    /// <summary>Cancels a dialog that is still open.</summary>
    public void Dismiss() => open?.Hide();

    UiStrings Strings => window.ViewModel.Strings;

    async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        // A second dialog would end the app. The mouse cannot ask for one, but a screen reader reaches the buttons behind the first.
        if (open != null) return ContentDialogResult.None;
        dialog.XamlRoot = window.Content.XamlRoot;
        dialog.Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        dialog.RequestedTheme = ((FrameworkElement)window.Content).RequestedTheme;
        dialog.Language = Strings.LanguageTag;
        dialog.CloseButtonText = Strings.Get("Dialog_Cancel");
        open = dialog;
        try { return await dialog.ShowAsync(); }
        finally { open = null; }
    }
}
