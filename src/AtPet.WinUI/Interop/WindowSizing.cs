using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AtPet.WinUI.Interop;

internal static class WindowSizing
{
    public static nint Handle(this Window window) => WinRT.Interop.WindowNative.GetWindowHandle(window);

    /// <summary>1.0 at 96 DPI. Correct before the window is shown, unlike XamlRoot.RasterizationScale.</summary>
    public static double Scale(this Window window) => PInvoke.GetDpiForWindow((HWND)window.Handle()) / 96d;

    public static void ResizeClient(this Window window, double width, double height)
    {
        double scale = window.Scale();
        window.AppWindow.ResizeClient(new SizeInt32((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)));
    }
}
