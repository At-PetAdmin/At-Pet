using AtPet.Core.Pets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>Edits the pet.json of an imported pet. Nothing is written until it is valid.</summary>
public sealed partial class ManifestEditor : ObservableObject
{
    readonly PetLibrary library;
    readonly UiStrings strings;
    readonly string petId, lineEnding;

    /// <exception cref="PetException">The manifest cannot be read, see <see cref="PetProblems.IsExpected"/>.</exception>
    internal ManifestEditor(PetLibrary library, UiStrings strings, PetItem pet)
    {
        (this.library, this.strings, petId) = (library, strings, pet.Id);
        Title = strings.Format("Editor_Title", pet.Name);
        Text = library.ReadManifest(petId);
        lineEnding = Text.Contains("\r\n") ? "\r\n" : "\n";
    }

    public string Title { get; }

    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>Why the last attempt to save failed.</summary>
    [ObservableProperty]
    public partial Notice? Problem { get; private set; }

    public bool Save()
    {
        // The next problem may be the same one, and has to be noticed again.
        Problem = null;
        try
        {
            // A WinUI text box separates lines by a lone \r, which JSON does not count as a line.
            library.SaveManifest(petId, Text.ReplaceLineEndings(lineEnding));
            return true;
        }
        catch (Exception error) when (PetProblems.IsExpected(error))
        {
            Problem = new(NoticeKind.Error, strings.Get("Editor_NotSaved"), PetProblems.Describe(strings, error));
            return false;
        }
    }
}
