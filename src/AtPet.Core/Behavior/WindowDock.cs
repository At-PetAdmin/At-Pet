namespace AtPet.Core.Behavior;

public readonly record struct WindowId(nint Handle, uint ProcessId);

public interface IWindowMap
{
    /// <summary>Top-level windows in front-to-back order.</summary>
    IEnumerable<WindowId> Windows();
    PixelRect? BoundsOf(WindowId window);
}

internal enum Edge { Top, Left, Right }

/// <summary>Keep the same fractional contact point when the host resizes.</summary>
internal readonly record struct WindowDock(WindowId Window, Edge Side, double Fraction)
{
    public static WindowDock? Find(IWindowMap windows, PixelRect pet, PixelSize sprite, int tolerance)
    {
        int x = pet.X + pet.Width / 2, y = pet.Bottom - sprite.Height / 2;
        int left = pet.X + (pet.Width - sprite.Width) / 2;
        List<PixelRect> foreground = [];
        WindowDock? best = null;
        int distance = tolerance + 1;
        foreach (var id in windows.Windows())
        {
            if (windows.BoundsOf(id) is not { } host) continue;
            if (x >= host.X && x < host.Right)
                Consider(Edge.Top, pet.Bottom - host.Y, (double)(x - host.X) / host.Width);
            if (y >= host.Y && y < host.Bottom)
            {
                double fraction = (double)(y - host.Y) / host.Height;
                Consider(Edge.Left, left + sprite.Width - host.X, fraction);
                Consider(Edge.Right, left - host.Right, fraction);
            }
            if (distance == 0) break;
            foreground.Add(host);

            void Consider(Edge side, int gap, double fraction)
            {
                if (Math.Abs(gap) >= distance) return;
                var contact = side == Edge.Top ? new PixelRect(x, host.Y, 1, 1)
                    : new PixelRect(side == Edge.Left ? host.X : host.Right - 1, y, 1, 1);
                if (foreground.Any(rect => rect.Contains(contact))) return;
                distance = Math.Abs(gap);
                best = new(id, side, fraction);
            }
        }
        return best;
    }

    public PixelPoint Contact(PixelRect host) => Side == Edge.Top
        ? new(host.X + (int)Math.Round(host.Width * Fraction), host.Y - 1)
        : new(Side == Edge.Left ? host.X - 1 : host.Right, host.Y + (int)Math.Round(host.Height * Fraction));

    public PixelPoint Position(PixelRect host, PixelSize size, PixelSize sprite)
    {
        var point = Contact(host);
        if (Side == Edge.Top) return new(point.X - size.Width / 2, host.Y - size.Height);
        int left = Side == Edge.Left ? host.X - sprite.Width : host.Right;
        return new(left - (size.Width - sprite.Width) / 2, point.Y + sprite.Height / 2 - size.Height);
    }
}
