using AtPet.Core.Settings;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace AtPet.WinUI.Interop;

/// <summary>Each top-level window has its own XAML tree, including the menu's invisible owner.</summary>
internal static class WindowTheme
{
    public static void FollowTheme(this Window window, SettingsService settings, bool hasTitleBar = true)
    {
        var root = (FrameworkElement)window.Content;
        AppTheme? applied = null;
        Apply(settings.Current);
        settings.Changed += Apply;
        window.Closed += OnClosed;

        void Apply(AppSettings current)
        {
            if (applied == current.Theme) return;
            var (content, caption) = current.Theme switch
            {
                AppTheme.Light => (ElementTheme.Light, TitleBarTheme.Light),
                AppTheme.Dark => (ElementTheme.Dark, TitleBarTheme.Dark),
                _ => (ElementTheme.Default, TitleBarTheme.UseDefaultAppMode)
            };
            root.RequestedTheme = content;
            if (hasTitleBar) window.AppWindow.TitleBar.PreferredTheme = caption;
            applied = current.Theme;
        }

        void OnClosed(object sender, WindowEventArgs args)
        {
            settings.Changed -= Apply;
            window.Closed -= OnClosed;
        }
    }
}
