using System.Globalization;
using System.Resources;
using AtPet.Core.Settings;

namespace AtPet.Companion.Localization;

/// <summary>
/// User-visible text in the language chosen in settings. Shell.resx belongs to windows and dialogs,
/// Stage.resx to menus, the tray and what pets say. Follows language changes while running.
/// </summary>
public sealed class Texts(SettingsService settings)
{
    static readonly ResourceManager[] Sources =
    [
        new("AtPet.Companion.Localization.Shell", typeof(Texts).Assembly),
        new("AtPet.Companion.Localization.Stage", typeof(Texts).Assembly)
    ];

    public static CultureInfo CultureOf(AppLanguage language) =>
        CultureInfo.GetCultureInfo(language == AppLanguage.Chinese ? "zh-Hans" : "en");

    public CultureInfo Culture => CultureOf(settings.Current.Language);

    /// <summary>The key itself when no text exists, so a gap is visible instead of fatal.</summary>
    public string this[string key] => Find(key, Culture) ?? key;

    public string Format(string key, params object?[] values) => string.Format(Culture, this[key], values);

    /// <summary>Null when there is no such text.</summary>
    public static string? Find(string key, CultureInfo culture) =>
        Sources.Select(source => source.GetString(key, culture)).FirstOrDefault(text => text != null);
}
