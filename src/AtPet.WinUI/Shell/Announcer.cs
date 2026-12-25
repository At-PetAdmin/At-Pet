using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;

namespace AtPet.WinUI.Shell;

internal static class Announcer
{
    /// <summary>Has a screen reader say why something did not work, when that only shows as text somewhere near.</summary>
    public static void Announce(this UIElement source, string problem) => FrameworkElementAutomationPeer.FromElement(source)?.RaiseNotificationEvent(
        AutomationNotificationKind.ActionAborted, AutomationNotificationProcessing.ImportantMostRecent, problem, nameof(Announcer));
}
