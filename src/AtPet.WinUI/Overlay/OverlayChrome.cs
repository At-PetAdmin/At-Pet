using AtPet.WinUI.Interop;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtPet.WinUI.Overlay;

/// <summary>
/// Turns a WinUI window into a borderless overlay that is transparent wherever nothing is drawn, stays
/// above other windows and is missing from the taskbar and Alt+Tab.
/// </summary>
internal static unsafe class OverlayChrome
{
    /// <param name="takesFocus">False keeps the window from ever becoming the active window.</param>
    /// <param name="handler">Sees every message the overlay does not handle itself.</param>
    public static void Apply(Window window, bool takesFocus, WindowMessageHandler? handler = null)
    {
        window.SystemBackdrop = new ClearBackdrop();
        window.AppWindow.IsShownInSwitchers = false;
        var presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        window.AppWindow.SetPresenter(presenter);

        var handle = (HWND)window.Handle();
        var extended = WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | (takesFocus ? 0 : WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
        PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
            PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) | (nint)(uint)extended);

        // The window's own surface sits behind the XAML content. Glass turns its black pixels transparent.
        var everywhere = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        PInvoke.DwmExtendFrameIntoClientArea(handle, &everywhere);
        uint noBorder = PInvoke.DWMWA_COLOR_NONE;
        PInvoke.DwmSetWindowAttribute(handle, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noBorder, sizeof(uint));
        var square = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        PInvoke.DwmSetWindowAttribute(handle, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &square, sizeof(int));

        WindowHook.Attach(window, (message, wParam, lParam) => message switch
        {
            PInvoke.WM_ERASEBKGND => Blacken(handle, (HDC)(nint)wParam),
            PInvoke.WM_MOUSEACTIVATE when !takesFocus => (nint)PInvoke.MA_NOACTIVATE,
            _ => handler?.Invoke(message, wParam, lParam)
        });
    }

    static nint Blacken(HWND window, HDC canvas)
    {
        RECT area;
        PInvoke.GetClientRect(window, &area);
        PInvoke.FillRect(canvas, &area, (HBRUSH)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value);
        return 1;
    }
}
