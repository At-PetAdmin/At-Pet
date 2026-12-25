using AtPet.Core.Pets;
using AtPet.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>A pet in the library list.</summary>
public sealed partial class PetItem : ObservableObject
{
    readonly PetLibrary library;
    readonly UiStrings strings;
    bool isLoaded;
    PetDefinition? definition;
    Exception? problem;

    internal PetItem(PetEntry entry, PetLibrary library, UiStrings strings)
    {
        (this.library, this.strings) = (library, strings);
        (Id, Name, IsBundled) = entry;
    }

    public string Id { get; }
    public bool IsBundled { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))]
    public partial string Name { get; internal set; }

    /// <summary>This is the user's pet on the desktop.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Caption)), NotifyPropertyChangedFor(nameof(Summary))]
    public partial bool IsCurrent { get; internal set; }

    /// <summary>Read from disk when first asked for, which for a list row is when it scrolls into view.</summary>
    public PetDefinition? Definition
    {
        get
        {
            Load();
            return definition;
        }
    }

    public PetPose? Pose => Definition is { } pet ? PetPose.Of(pet, pet.DefaultClip.Name) : null;

    /// <summary>Null when the pet can be used.</summary>
    public string? Problem
    {
        get
        {
            Load();
            return problem == null ? null : PetProblems.Describe(strings, problem);
        }
    }

    public string Caption => strings.Get(this switch
    {
        { Problem: not null } => "Pets_CannotBeShown",
        { IsCurrent: true } => "Pets_OnDesktop",
        { IsBundled: true } => "Pets_Included",
        _ => "Pets_Imported"
    });

    /// <summary>What a screen reader says for the whole row.</summary>
    public string Summary => $"{Name}, {Caption}";

    /// <summary>Only drawing the sheet shows whether Windows can decode it.</summary>
    public void ReportUndrawable(Exception error)
    {
        (definition, problem) = (null, error);
        OnPropertyChanged(string.Empty);
    }

    internal void Reload()
    {
        isLoaded = false;
        OnPropertyChanged(string.Empty);
    }

    internal void Relocalize() => OnPropertyChanged(string.Empty);

    void Load()
    {
        if (isLoaded) return;
        isLoaded = true;
        (definition, problem) = (null, null);
        // The quotes, the only part that depends on the language, are not shown in the library.
        try { definition = library.Load(Id, AppLanguage.English); }
        catch (Exception error) when (PetProblems.IsExpected(error)) { problem = error; }
    }
}
