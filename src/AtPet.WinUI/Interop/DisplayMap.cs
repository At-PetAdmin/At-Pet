using System.Drawing;
using System.Runtime.CompilerServices;
using AtPet.Core;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace AtPet.WinUI.Interop;

/// <summary>Asks Windows every time, so docking, scaling and taskbar changes need no notification.</summary>
internal sealed class DisplayMap : IDisplayMap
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
