using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace AtPet.WinUI.Shell;

/// <summary>The usual sign for "nothing here" behind a transparent picture.</summary>
public sealed partial class Checkerboard : Grid
{
    const double Square = 8;

    // A dependency property, because only those accept a ThemeResource.
    public static readonly DependencyProperty SquaresProperty = DependencyProperty.Register(
        nameof(Squares), typeof(Brush), typeof(Checkerboard), new PropertyMetadata(null, (board, e) => ((Checkerboard)board).Paint((Brush?)e.NewValue)));

    // Dashed lines as thick as a square need two shapes instead of several hundred.
    readonly Path even = Lines(offset: 0), odd = Lines(offset: 1);

    public Checkerboard()
    {
        Children.Add(even);
        Children.Add(odd);
        SizeChanged += (_, e) => Draw(e.NewSize);
    }

    public Brush? Squares
    {
        get => (Brush?)GetValue(SquaresProperty);
        set => SetValue(SquaresProperty, value);
    }

    static Path Lines(double offset) => new() { StrokeThickness = Square, StrokeDashArray = [1, 1], StrokeDashOffset = offset };

    void Paint(Brush? brush) => even.Stroke = odd.Stroke = brush;

    void Draw(Size size)
    {
        Clip = new RectangleGeometry { Rect = new(default, size) };
        (even.Data, odd.Data) = (Rows(0), Rows(1));

        GeometryGroup Rows(int first)
        {
            var rows = new GeometryGroup();
            for (double y = (first + 0.5) * Square; y - Square / 2 < size.Height; y += 2 * Square)
                rows.Children.Add(new LineGeometry { StartPoint = new(0, y), EndPoint = new(size.Width, y) });
            return rows;
        }
    }
}
