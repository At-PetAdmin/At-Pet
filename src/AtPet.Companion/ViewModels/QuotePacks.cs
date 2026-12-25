using AtPet.Core.Pets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>The imported lines: one file for a single pet and one for all of them.</summary>
public sealed partial class QuotePacks : ObservableObject
{
    readonly CompanionHost host;
    readonly UiStrings strings;
    readonly IShellDialogs dialogs;
    readonly Action<Notice?> report;

    internal QuotePacks(CompanionHost host, UiStrings strings, IShellDialogs dialogs, Action<Notice?> report) =>
        (this.host, this.strings, this.dialogs, this.report) = (host, strings, dialogs, report);

    /// <summary>The pet whose own lines are shown.</summary>
    internal PetItem? Pet
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    }

    public string PetText => strings.Get(HasOwn ? "Quotes_PetImported" : HasShared ? "Quotes_PetUsesShared" : "Quotes_PetIncluded");
    public string SharedText => strings.Get(HasShared ? "Quotes_SharedImported" : "Quotes_SharedNone");

    bool HasOwn => Pet != null && host.Library.HasOwnQuotes(Pet.Id);
    bool HasShared => File.Exists(host.Paths.GlobalQuotesFile);
    bool HasPet => Pet != null;

    [RelayCommand(CanExecute = nameof(HasPet))]
    Task ImportForPetAsync() => ImportAsync(Pet!.Id, "Quotes_PetDone");

    [RelayCommand]
    Task ImportSharedAsync() => ImportAsync(null, "Quotes_SharedDone");

    [RelayCommand(CanExecute = nameof(HasOwn))]
    void ResetPet() => Change(() => host.Library.ResetQuotes(Pet!.Id), "Quotes_PetReset");

    [RelayCommand(CanExecute = nameof(HasShared))]
    void ResetShared() => Change(() => File.Delete(host.Paths.GlobalQuotesFile), "Quotes_SharedReset");

    async Task ImportAsync(string? petId, string done)
    {
        if (await dialogs.PickFileAsync(strings.Get("Quotes_Pick"), ".json") is { } file)
            Change(() => host.Library.ImportQuotes(file, petId), done);
    }

    void Change(Action change, string done)
    {
        try
        {
            change();
            host.Stage.ReloadPets();
            report(new(NoticeKind.Success, strings.Get(done)));
        }
        catch (Exception error) when (PetProblems.IsExpected(error))
        {
            report(new(NoticeKind.Error, strings.Get("Quotes_Failed"), PetProblems.Describe(strings, error)));
        }
        Refresh();
    }

    internal void Refresh()
    {
        OnPropertyChanged(string.Empty);
        ImportForPetCommand.NotifyCanExecuteChanged();
        ResetPetCommand.NotifyCanExecuteChanged();
        ResetSharedCommand.NotifyCanExecuteChanged();
    }
}
