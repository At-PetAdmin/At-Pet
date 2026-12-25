using AtPet.Companion.ViewModels;

namespace AtPet.Companion.Tests.ViewModels.Support;

/// <summary>Answers like a user who has decided beforehand.</summary>
internal sealed class FakeDialogs : IShellDialogs
{
    /// <summary>Handed out one after the other. Without any left, the user cancels.</summary>
    public Queue<string> Picks { get; } = [];
    public bool Confirms { get; set; }
    public Func<ManifestEditor, bool> Edit { get; set; } = _ => false;
    public bool ClipboardIsBusy { get; set; }

    public List<string> Questions { get; } = [];
    public string? Copied { get; private set; }
    public string? Opened { get; private set; }

    public Task<string?> PickFolderAsync(string title) => Task.FromResult(Picks.TryDequeue(out string? pick) ? pick : null);
    public Task<string?> PickFileAsync(string title, params string[] extensions) => PickFolderAsync(title);
    public Task<bool> EditAsync(ManifestEditor editor) => Task.FromResult(Edit(editor));

    public Task<bool> ConfirmAsync(string title, string message, string action)
    {
        Questions.Add(title);
        return Task.FromResult(Confirms);
    }

    public bool Copy(string text)
    {
        if (ClipboardIsBusy) return false;
        Copied = text;
        return true;
    }

    public Task OpenFolderAsync(string folder)
    {
        Opened = folder;
        return Task.CompletedTask;
    }
}
