using Microsoft.UI.Xaml;

namespace AtPet.WinUI.Shell;

/// <summary>
/// Conditions for x:Bind. A bool property becomes a Visibility by itself, but the XAML compiler generates
/// broken code when a function returns the bool. Nothing here takes a value that can be null: x:Bind does not call
/// a function for a property that has become null, so the last result would stay.
/// </summary>
internal static class When
{
    public static bool Not(bool value) => !value;
    public static Visibility VisibleUnless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
}
