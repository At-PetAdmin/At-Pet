using AtPet.Companion;
using AtPet.Companion.Localization;
using AtPet.Core;
using AtPet.Core.Settings;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtPet.WinUI;

/// <summary>
/// Hears of every error that ends At-Pet and writes it down. When that happens before At-Pet has started, the user is
/// told as well, because it would look as if nothing had been started at all.
/// </summary>
internal sealed class CrashReporter(AppPaths paths, CrashLog log)
{
    bool isStarting = true;

    public void Started() => isStarting = false;

    /// <param name="source">Where the error was noticed.</param>
    public void Report(string source, Exception error)
    {
        string details = log.Write(source, error) ?? error.Message;
        if (!isStarting) return;
        // The same error can be noticed again on its way out.
        isStarting = false;
        var culture = Texts.CultureOf(Language());
        // Not XAML, which may be what has failed.
        PInvoke.MessageBox(default, $"{Texts.Find("App_StartFailed", culture)}\n\n{details}", Texts.Find("App_Name", culture),
            MESSAGEBOX_STYLE.MB_ICONERROR | MESSAGEBOX_STYLE.MB_SETFOREGROUND);
    }

    /// <summary>That of Windows when the settings are what has failed.</summary>
    AppLanguage Language()
    {
        try { return new SettingsService(paths).Current.Language; }
        catch (Exception) { return AppSettings.SystemLanguage; }
    }
}
