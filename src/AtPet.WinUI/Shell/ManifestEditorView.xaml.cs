using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>The text of a pet.json and why it could not be saved.</summary>
public sealed partial class ManifestEditorView : UserControl
{
    internal ManifestEditorView(ManifestEditor editor)
    {
        Editor = editor;
        InitializeComponent();
    }

    internal ManifestEditor Editor { get; }
}
