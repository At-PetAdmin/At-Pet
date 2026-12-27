using System.ComponentModel;
using System.Text.Json;
using AtPet.Companion.Updates;
using AtPet.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>Updates run only on request. A completed download always needs a separate exit confirmation.</summary>
public sealed partial class UpdateViewModel : ObservableObject
{
    readonly SettingsService settings;
    readonly UiStrings strings;
    readonly IShellDialogs dialogs;
    readonly ReleaseService releases;
    readonly string version;
    Installer? installer;
    string status = "General_UpdateHint";
    int percent;

    internal UpdateViewModel(SettingsService settings, UiStrings strings, IShellDialogs dialogs, ReleaseService releases, string version) =>
        (this.settings, this.strings, this.dialogs, this.releases, this.version) = (settings, strings, dialogs, releases, version);

    public string Status => strings.Format(status, installer?.Tag, percent, version);
    public bool IsBusy => status is "General_Checking" or "General_Downloading";
    public bool IsReady => !IsBusy;
    public string Button => strings.Get(installer == null ? "General_CheckUpdates" : "General_DownloadUpdate");
    public Uri Notes => new("https://github.com/At-PetAdmin/At-Pet/releases/" + (installer == null ? "latest" : "tag/" + installer.Tag));

    /// <summary>Launch synchronously while the verified installer is locked against changes.</summary>
    public event Action<string>? Install;

    internal void Refresh() => OnPropertyChanged(string.Empty);

    void Show(string key)
    {
        status = key;
        Refresh();
    }

    [RelayCommand(IncludeCancelCommand = true)]
    async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            if (installer == null)
            {
                Show("General_Checking");
                installer = await releases.CheckAsync(version, cancel);
                Show(installer == null ? "General_UpToDate" : "General_UpdateAvailable");
                return;
            }
            await DownloadAsync(installer, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Show(installer == null ? "General_UpdateHint" : "General_UpdateAvailable");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or
            UnauthorizedAccessException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException
            or InvalidDataException or Win32Exception)
        {
            string failure = installer == null ? "General_CheckFailed" : "General_UpdateFailed";
            installer = null;
            Show(failure);
        }
    }

    async Task DownloadAsync(Installer selected, CancellationToken cancel)
    {
        percent = 0;
        Show("General_Downloading");
        var progress = new Progress<int>(value =>
        {
            if (cancel.IsCancellationRequested || status != "General_Downloading") return;
            percent = value;
            OnPropertyChanged(nameof(Status));
        });
        var directory = Directory.CreateTempSubdirectory("AtPet-Update-");
        bool launched = false;
        try
        {
            using var file = await releases.DownloadAsync(selected, directory.FullName, progress, cancel);
            cancel.ThrowIfCancellationRequested();
            Show("General_UpdateAvailable");
            if (!await dialogs.ConfirmAsync(strings.Format("General_InstallVersion", selected.Tag),
                strings.Get("General_KeepSettings"), strings.Get("General_ExitInstall"))) return;

            cancel.ThrowIfCancellationRequested();
            await settings.FlushAsync();
            cancel.ThrowIfCancellationRequested();
            if (settings.SaveError != null)
            {
                Show("General_UpdateSaveError");
                return;
            }
            if (Install == null) throw new InvalidOperationException();
            Install(file.Name);
            launched = true;
        }
        finally
        {
            if (!launched)
            {
                try
                {
                    File.Delete(Path.Combine(directory.FullName, selected.Name));
                    directory.Delete();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
