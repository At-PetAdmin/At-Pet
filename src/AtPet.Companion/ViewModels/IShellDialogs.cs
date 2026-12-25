namespace AtPet.Companion.ViewModels;

/// <summary>What the view models need from the window they are shown in.</summary>
public interface IShellDialogs
{
    /// <returns>Null when the user cancelled. The same holds for <see cref="PickFileAsync"/>.</returns>
    Task<string?> PickFolderAsync(string title);

    /// <param name="extensions">With the dot, for example ".json".</param>
    Task<string?> PickFileAsync(string title, params string[] extensions);

    /// <param name="action">What the confirming button says. The other one cancels and is the default.</param>
    Task<bool> ConfirmAsync(string title, string message, string action);

    /// <returns>True when the user saved a valid manifest.</returns>
    Task<bool> EditAsync(ManifestEditor editor);

    /// <returns>False when another program is using the clipboard.</returns>
    bool Copy(string text);

    Task OpenFolderAsync(string folder);
}
