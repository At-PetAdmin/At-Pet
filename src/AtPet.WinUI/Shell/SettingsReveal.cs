using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace AtPet.WinUI.Shell;

internal static class SettingsReveal
{
    /// <summary>Opens the setting with this header if it is closed, scrolls to it and moves the focus there.</summary>
    public static void RevealSetting(this UserControl page, string header)
    {
        foreach (var setting in page.FindDescendants())
        {
            if (setting is SettingsExpander section)
            {
                if (section.Header as string == header) Reveal(page, section, section);
                else if (section.Items.OfType<SettingsCard>().FirstOrDefault(card => card.Header as string == header) is { } inside)
                    Reveal(page, section, inside);
                else continue;
                return;
            }
            if (setting is SettingsCard single && single.Header as string == header)
            {
                Reveal(page, single, single);
                return;
            }
        }
    }

    /// <param name="section">What the setting is in, or the setting itself.</param>
    static void Reveal(UserControl page, FrameworkElement section, FrameworkElement setting)
    {
        if (section is SettingsExpander expander) expander.IsExpanded = true;
        // A section takes its settings out of the page while they are out of view, and only layout tells.
        page.UpdateLayout();
        if (setting.IsLoaded) Show();
        else
        {
            setting.Loaded += OnLoaded;
            section.StartBringIntoView();
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            setting.Loaded -= OnLoaded;
            Show();
        }

        void Show()
        {
            // The focus rectangle also shows which one it is. A disabled setting cannot have it, but its section can.
            var target = FocusManager.FindFirstFocusableElement(setting) ?? FocusManager.FindFirstFocusableElement(section);
            (target as Control)?.Focus(FocusState.Keyboard);
            setting.StartBringIntoView(new() { VerticalAlignmentRatio = 0.2 });
        }
    }
}
