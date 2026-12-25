using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AtPet.WinUI.Interop;

/// <summary>Return a value to answer a message, or null to let the window handle it. Must not throw.</summary>
internal delegate nint? WindowMessageHandler(uint message, nuint wParam, nint lParam);

/// <summary>Sees a window's messages before the window does, until the window is destroyed.</summary>
internal static unsafe class WindowHook
{
    public static void Attach(Window window, WindowMessageHandler handler)
    {
        var keepAlive = GCHandle.Alloc(handler);
        // Also the id of the hook, because a second one with the same id would replace the first.
        nuint data = (nuint)GCHandle.ToIntPtr(keepAlive);
        if (PInvoke.SetWindowSubclass((HWND)window.Handle(), &OnMessage, data, data)) return;
        keepAlive.Free();
        throw new InvalidOperationException("The window cannot be hooked.");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var keepAlive = GCHandle.FromIntPtr((nint)data);
        if (message == PInvoke.WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(window, &OnMessage, id);
            keepAlive.Free();
        }
        else if (((WindowMessageHandler)keepAlive.Target!)(message, wParam.Value, lParam.Value) is { } result)
        {
            return (LRESULT)result;
        }
        return PInvoke.DefSubclassProc(window, message, wParam, lParam);
    }
}
