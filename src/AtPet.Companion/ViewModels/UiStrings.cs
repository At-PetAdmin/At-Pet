using System.ComponentModel;
using System.Globalization;
using AtPet.Companion.Localization;
using AtPet.Core.Settings;

namespace AtPet.Companion.ViewModels;

/// <summary>
/// Text for XAML. <c>{x:Bind Strings.Get('Key'), Mode=OneWay}</c> follows the language while a window is open.
/// </summary>
public sealed class UiStrings : INotifyPropertyChanged, IDisposable
{
    readonly Texts texts;
    readonly SettingsService settings;
    AppLanguage language;

    public UiStrings(Texts texts, SettingsService settings)
    {
        (this.texts, this.settings, language) = (texts, settings, settings.Current.Language);
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// The language changed. <see cref="Get"/> is no property, but x:Bind listens for its name.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Lets Windows choose Chinese rather than Japanese or Korean letter forms.</summary>
    public string LanguageTag => texts.Culture.Name;

    public string Get(string key) => texts[key];
    public string Format(string key, params object?[] values) => texts.Format(key, values);

    /// <summary>Null when there is no such text.</summary>
    public string? Find(string key) => Texts.Find(key, texts.Culture);

    /// <summary>Without words such as "AM", which would come in the language of Windows instead of At-Pet's.</summary>
    public static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    public void Dispose() => settings.Changed -= OnSettingsChanged;

    void OnSettingsChanged(AppSettings changed)
    {
        if (changed.Language == language) return;
        language = changed.Language;
        PropertyChanged?.Invoke(this, new(nameof(LanguageTag)));
        PropertyChanged?.Invoke(this, new(nameof(Get)));
    }
}
