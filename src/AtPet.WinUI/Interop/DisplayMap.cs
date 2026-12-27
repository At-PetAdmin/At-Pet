using System.Drawing;
using System.Runtime.CompilerServices;
using AtPet.Core;
using AtPet.Core.Behavior;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtPet.WinUI.Interop;

/// <summary>Asks Windows every time, so docking, scaling and taskbar changes need no notification.</summary>
internal sealed class DisplayMap : IDisplayMap, IWindowMap
{
    // While docking or waking up there can be no monitor at all. Pets then stay where they were.
    Display primary = new(new PixelRect(0, 0, 1920, 1040), 1);
    Display? nearest;

    public Display Primary =>
        primary = Read(PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY)) ?? primary;

    public Display Nearest(PixelPoint point)
    {
        var monitor = PInvoke.MonitorFromPoint(new Point(point.X, point.Y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        nearest = Read(monitor) ?? nearest;
        return nearest ?? Primary;
    }

    public IEnumerable<WindowId> Windows()
    {
        // Z order can change during traversal. Never revisit a handle.
        HashSet<HWND> seen = [];
        for (var hwnd = PInvoke.GetTopWindow(default); !hwnd.IsNull && seen.Add(hwnd);
            hwnd = PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_HWNDNEXT))
        {
            uint pid = ProcessOf(hwnd);
            if (pid != 0 && pid != Environment.ProcessId) yield return new(hwnd, pid);
        }
    }

    static unsafe uint ProcessOf(HWND hwnd)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        return pid;
    }

    public unsafe PixelRect? BoundsOf(WindowId window)
    {
        var hwnd = (HWND)window.Handle;
        if (!PInvoke.IsWindowVisible(hwnd) || PInvoke.IsIconic(hwnd) || ProcessOf(hwnd) != window.ProcessId) return null;
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if ((style & (WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE)) != 0) return null;
        uint cloaked;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded
            && cloaked != 0) return null;
        RECT rect;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &rect, (uint)sizeof(RECT)).Failed
            && !PInvoke.GetWindowRect(hwnd, &rect)) return null;
        return rect.Width > 0 && rect.Height > 0 ? new(rect.left, rect.top, rect.Width, rect.Height) : null;
    }

    static unsafe Display? Read(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)Unsafe.SizeOf<MONITORINFO>() };
        if (monitor.IsNull || !PInvoke.GetMonitorInfo(monitor, &info)) return null;
        var area = info.rcWork;
        if (area.Width <= 0 || area.Height <= 0) return null;
        bool scaled = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded;
        return new(new PixelRect(area.left, area.top, area.Width, area.Height), scaled && dpi > 0 ? dpi / 96d : 1);
    }
}
