using System.Collections.Immutable;
using AtPet.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace AtPet.WinUI.Overlay;

/// <summary>Rectangles ordered by row and then by column, measured from <paramref name="Origin"/>.</summary>
internal readonly record struct HitPart(ImmutableArray<PixelRect> Outline, PixelPoint Origin, HitScale Scale = default);

internal readonly record struct HitScale(double X, double Y, double CenterX, double CenterY);

/// <summary>
/// Limits a window to the parts that draw something. For the mouse, everything outside belongs to
/// whatever is behind the window.
/// </summary>
internal static unsafe class HitRegion
{
    public static void Apply(HWND window, params ReadOnlySpan<HitPart> parts)
    {
        var region = PInvoke.CreateRectRgn(0, 0, 0, 0);
        foreach (var part in parts)
        {
            if (part.Outline.IsDefaultOrEmpty) continue;
            var piece = Create(part);
            PInvoke.CombineRgn(region, region, piece, RGN_COMBINE_MODE.RGN_OR);
            PInvoke.DeleteObject(piece);
        }
        // On success the window owns the region.
        if (PInvoke.SetWindowRgn(window, region, true) == 0) PInvoke.DeleteObject(region);
    }

    static HRGN Create(HitPart part)
    {
        var (outline, origin, scale) = part;
        var data = new byte[sizeof(RGNDATAHEADER) + outline.Length * sizeof(RECT)];
        fixed (byte* start = data)
        {
            var header = (RGNDATAHEADER*)start;
            var rectangles = new Span<RECT>(header + 1, outline.Length);
            var bounds = new RECT(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
            for (int i = 0; i < outline.Length; i++)
            {
                var (left, top) = (origin.X + outline[i].X, origin.Y + outline[i].Y);
                rectangles[i] = new(left, top, left + outline[i].Width, top + outline[i].Height);
                bounds = new(Math.Min(bounds.left, left), Math.Min(bounds.top, top),
                    Math.Max(bounds.right, rectangles[i].right), Math.Max(bounds.bottom, rectangles[i].bottom));
            }
            *header = new()
            {
                dwSize = (uint)sizeof(RGNDATAHEADER),
                iType = PInvoke.RDH_RECTANGLES,
                nCount = (uint)outline.Length,
                rcBound = bounds
            };
            // Match the sprite's bottom-centred render transform without retracing its pixels.
            if (scale == default || scale.X == 1 && scale.Y == 1)
                return PInvoke.ExtCreateRegion(null, (uint)data.Length, (RGNDATA*)start);
            XFORM transform = new()
            {
                eM11 = (float)scale.X, eM22 = (float)scale.Y,
                eDx = (float)(scale.CenterX * (1 - scale.X)), eDy = (float)(scale.CenterY * (1 - scale.Y))
            };
            return PInvoke.ExtCreateRegion(&transform, (uint)data.Length, (RGNDATA*)start);
        }
    }
}
