using System.Reflection;
using AtPet.Companion.Updates;
using AtPet.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>How pets move, language, appearance and where things are.</summary>
public sealed partial class GeneralViewModel : ObservableObject
{
    readonly CompanionHost host;
    readonly IShellDialogs dialogs;

    internal GeneralViewModel(CompanionHost host, UiStrings strings, IShellDialogs dialogs)
    {
        (this.host, Strings, this.dialogs) = (host, strings, dialogs);
        Updates = new(host.Settings, strings, dialogs, ReleaseService.Default, Version);
    }

    public UpdateViewModel Updates { get; }

    public UiStrings Strings { get; }

    public bool Roams
    {
        get => host.Settings.Current.FreeMovement;
        set => host.Settings.Update(s => s with { FreeMovement = value });
    }

    public bool WindowDocking
    {
        get => host.Settings.Current.WindowDocking;
        set => host.Settings.Update(s => s with { WindowDocking = value });
    }

    public bool HasGravity
    {
        get => host.Settings.Current.Gravity;
        set => host.Settings.Update(s => s with { Gravity = value });
    }

    public double GravityStrength
    {
        get => Math.Round(host.Settings.Current.GravityScale, 1);
        set => host.Settings.Update(s => s with { GravityScale = Math.Round(value, 1) });
    }

    public string GravityStrengthText => Strings.Format("General_GravityValue", GravityStrength);

    /// <summary>Index in the theme picker, in the order of <see cref="AppTheme"/>.</summary>
    public int Theme
    {
        get => (int)host.Settings.Current.Theme;
        set
        {
            if (Enum.IsDefined((AppTheme)value)) host.Settings.Update(s => s with { Theme = (AppTheme)value });
        }
    }

    /// <summary>Each in its own language, so that a wrong choice can be undone. In the order of <see cref="AppLanguage"/>.</summary>
    public IReadOnlyList<string> Languages { get; } = ["English", "简体中文"];

    public int Language
    {
        get => (int)host.Settings.Current.Language;
        // A ComboBox reports -1 while its list is being replaced.
        set => host.Settings.Update(s => value < 0 ? s : s with { Language = (AppLanguage)value });
    }

    public string DataFolder => host.Paths.DataDirectory;

    public string VersionText => Strings.Format("General_Version", Version);

    static readonly string Version =
        typeof(GeneralViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    [RelayCommand]
    async Task OpenDataFolderAsync()
    {
        Directory.CreateDirectory(DataFolder);
        await dialogs.OpenFolderAsync(DataFolder);
    }

    internal void Refresh()
    {
        Updates.Refresh();
        OnPropertyChanged(string.Empty);
    }
}
