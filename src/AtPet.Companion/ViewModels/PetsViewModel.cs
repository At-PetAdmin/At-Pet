using System.Collections.ObjectModel;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>The pet library. Selecting a pet only previews it here; <see cref="UseCommand"/> puts it on the desktop.</summary>
public sealed partial class PetsViewModel : ObservableObject
{
    readonly CompanionHost host;
    readonly IShellDialogs dialogs;

    internal PetsViewModel(CompanionHost host, UiStrings strings, IShellDialogs dialogs)
    {
        (this.host, Strings, this.dialogs) = (host, strings, dialogs);
        Quotes = new(host, strings, dialogs, notice => Notice = notice);
    }

    public UiStrings Strings { get; }
    public ObservableCollection<PetItem> Pets { get; } = [];
    public QuotePacks Quotes { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseCommand)), NotifyCanExecuteChangedFor(nameof(EditCommand)), NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial PetItem? Selected { get; set; }

    /// <summary>Null while nothing is selected or the pet cannot be shown.</summary>
    [ObservableProperty]
    public partial PetPreview? Preview { get; private set; }

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportFolderCommand)), NotifyCanExecuteChangedFor(nameof(ImportFilesCommand))]
    public partial bool IsImporting { get; private set; }

    bool CanImport => !IsImporting;
    bool CanUse => Selected is { IsCurrent: false, Definition: not null };
    /// <summary>Pets that come with At-Pet stay as they are.</summary>
    public bool CanChange => Selected is { IsBundled: false };

    public string SelectedName => Selected?.Name ?? "";
    public string? SelectedProblem => Selected?.Problem;
    public bool HasSelectedProblem => SelectedProblem != null;
    public bool IsSelectedCurrent => Selected is { IsCurrent: true };

    /// <summary>Reads the library again and keeps the selection.</summary>
    internal void Refresh()
    {
        string current = host.Stage.Main.Actor.Pet.Id;
        // A ListView drops its selection when the selected row moves.
        var selected = Selected;
        ListSync.Update(Pets, ListPets(), (item, entry) => item.Id == entry.Id,
            entry => new(entry, host.Library, Strings), (item, entry) => item.Name = entry.DisplayName);
        foreach (var pet in Pets) pet.IsCurrent = pet.Id == current;
        Selected = selected != null && Pets.Contains(selected) ? selected : Pets.FirstOrDefault(pet => pet.IsCurrent) ?? Pets.FirstOrDefault();
        AnnounceSelected();
        Quotes.Refresh();
    }

    /// <summary>The pet that stands for an Agent on the desktop, or the user's own.</summary>
    internal PetDefinition PetOf(string agentKey) =>
        host.Settings.Current.AgentPets.TryGetValue(agentKey, out string? id) && Pets.FirstOrDefault(pet => pet.Id == id)?.Definition is { } own
            ? own : host.Stage.Main.Actor.Pet;

    /// <summary>The selected sheet turned out to be unreadable while drawing it.</summary>
    public void ReportUndrawable(Exception error)
    {
        Selected?.ReportUndrawable(error);
        ShowSelected();
    }

    internal void Relocalize()
    {
        foreach (var pet in Pets) pet.Relocalize();
        Preview?.Relocalize();
        AnnounceSelected();
        Quotes.Refresh();
        Notice = null;
    }

    [RelayCommand(CanExecute = nameof(CanUse))]
    void Use()
    {
        var pet = Selected!;
        Notice = host.Stage.SelectPet(pet.Id) ? null : new(NoticeKind.Error, Strings.Format("Pets_UseFailed", pet.Name));
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanImport))]
    async Task ImportFolderAsync()
    {
        if (await dialogs.PickFolderAsync(Strings.Get("Pets_PickFolder")) is { } folder)
            await ImportAsync(() => host.Library.ImportFolder(folder));
    }

    [RelayCommand(CanExecute = nameof(CanImport))]
    async Task ImportFilesAsync()
    {
        if (await dialogs.PickFileAsync(Strings.Get("Pets_PickManifest"), ".json") is { } manifest
            && await dialogs.PickFileAsync(Strings.Get("Pets_PickPicture"), ".png", ".webp", ".gif", ".jpg", ".jpeg", ".bmp") is { } picture)
            await ImportAsync(() => host.Library.ImportFiles(manifest, picture));
    }

    async Task ImportAsync(Func<string> import)
    {
        IsImporting = true;
        try
        {
            string id = await Task.Run(import);
            host.Stage.ReloadPets();
            Refresh();
            Selected = Pets.FirstOrDefault(pet => pet.Id == id);
            Notice = new(NoticeKind.Success, Strings.Format("Pets_ImportDone", Selected?.Name ?? id));
        }
        catch (Exception error) when (PetProblems.IsExpected(error))
        {
            Notice = new(NoticeKind.Error, Strings.Get("Pets_ImportFailed"), PetProblems.Describe(Strings, error));
        }
        finally { IsImporting = false; }
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    async Task EditAsync()
    {
        var pet = Selected!;
        try
        {
            if (!await dialogs.EditAsync(new ManifestEditor(host.Library, Strings, pet))) return;
        }
        catch (Exception error) when (PetProblems.IsExpected(error))
        {
            Notice = new(NoticeKind.Error, Strings.Format("Editor_OpenFailed", pet.Name), PetProblems.Describe(Strings, error));
            return;
        }
        pet.Reload();
        host.Stage.ReloadPets();
        Refresh();
        if (pet == Selected) ShowSelected();
        Notice = new(NoticeKind.Success, Strings.Format("Editor_Saved", pet.Name));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    async Task DeleteAsync()
    {
        var pet = Selected!;
        if (!await dialogs.ConfirmAsync(Strings.Format("Pets_DeleteTitle", pet.Name), Strings.Get("Pets_DeleteMessage"), Strings.Get("Pets_Delete"))) return;
        try
        {
            host.Library.Delete(pet.Id);
        }
        catch (Exception error) when (PetProblems.IsExpected(error))
        {
            Notice = new(NoticeKind.Error, Strings.Format("Pets_DeleteFailed", pet.Name), PetProblems.Describe(Strings, error));
            return;
        }
        host.Settings.Update(settings => Forget(settings, pet.Id));
        if (pet.IsCurrent) host.Stage.SelectPet(PetLibrary.DefaultPet);
        else host.Stage.ReloadPets();
        Refresh();
        Notice = new(NoticeKind.Success, Strings.Format("Pets_DeleteDone", pet.Name));
    }

    partial void OnSelectedChanged(PetItem? value)
    {
        Quotes.Pet = value;
        Notice = null;
        ShowSelected();
    }

    void ShowSelected()
    {
        Preview = Selected?.Definition is { } pet ? new(pet, host.Settings, Strings) : null;
        AnnounceSelected();
    }

    /// <summary>Something about the selected pet may have changed, or its texts.</summary>
    void AnnounceSelected()
    {
        OnPropertyChanged(nameof(SelectedName));
        OnPropertyChanged(nameof(SelectedProblem));
        OnPropertyChanged(nameof(HasSelectedProblem));
        OnPropertyChanged(nameof(CanChange));
        OnPropertyChanged(nameof(IsSelectedCurrent));
        UseCommand.NotifyCanExecuteChanged();
    }

    IReadOnlyList<PetEntry> ListPets()
    {
        try
        {
            return host.Library.List();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notice = new(NoticeKind.Error, Strings.Get("Pets_ListFailed"), PetProblems.Describe(Strings, error));
            return [];
        }
    }

    /// <summary>A pet imported later under the same id starts with its own defaults.</summary>
    static AppSettings Forget(AppSettings settings, string petId)
    {
        string clips = AppSettings.ClipKey(petId, "");
        return settings with
        {
            SizePercent = settings.SizePercent.Remove(petId),
            ClipFps = settings.ClipFps.RemoveRange(settings.ClipFps.Keys.Where(key => key.StartsWith(clips, StringComparison.Ordinal))),
            AgentPets = settings.AgentPets.RemoveRange(settings.AgentPets.Where(pair => pair.Value == petId).Select(pair => pair.Key))
        };
    }
}
