using AtPet.Bridge.Packing;

namespace AtPet.Bridge.Tests.Packing;

public sealed class ResamplerTests
{
    static RgbaImage Paint(int side, Func<int, int, (byte R, byte G, byte B, byte A)> color)
    {
        var image = new RgbaImage(side, side);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                var (r, g, b, a) = color(x, y);
                ((ReadOnlySpan<byte>)[r, g, b, a]).CopyTo(image.Row(y)[(x * 4)..]);
            }
        }
        return image;
    }

    [Theory]
    [InlineData(400)]
    [InlineData(160)]
    [InlineData(50)]
    public void A_plain_colour_stays_the_same(int side)
    {
        var scaled = Resampler.Lanczos(Paint(side, (_, _) => (200, 100, 50, 180)), 160, 160);
        Assert.All(scaled.Pixels.Chunk(4), pixel => Assert.Equal([200, 100, 50, 180], pixel));
    }

    [Fact]
    public void The_hidden_colour_of_transparent_pixels_does_not_show()
    {
        var scaled = Resampler.Lanczos(Paint(320, (x, y) => x is > 90 and < 230 && y is > 90 and < 230 ? ((byte)0, (byte)0, (byte)255, (byte)255) : ((byte)255, (byte)0, (byte)0, (byte)0)), 100, 100);
        Assert.Contains(scaled.Pixels.Chunk(4), pixel => pixel[3] is > 20 and < 235);
        Assert.All(scaled.Pixels.Chunk(4).Where(pixel => pixel[3] > 0), pixel => Assert.Equal([0, 0, 255], pixel[..3]));
    }

    [Fact]
    public void Scaling_does_not_move_the_picture()
    {
        var source = Paint(300, (x, y) => ((byte)(x % 256), (byte)(y % 256), 0, (byte)(Math.Abs(x - 149.5) + Math.Abs(y - 149.5) < 100 ? 255 : 0)));
        var scaled = Resampler.Lanczos(source, 160, 160);
        Assert.Equal(Alpha(scaled), Alpha(scaled.Mirror()));

        static byte[] Alpha(RgbaImage image) => [.. image.Pixels.Chunk(4).Select(pixel => pixel[3])];
    }

    [Fact]
    public void Pixel_art_keeps_its_exact_colours()
    {
        var source = Paint(64, (x, y) => ((byte)(x * 4), (byte)(y * 4), 7, 255));
        var scaled = Resampler.Nearest(source, 160, 160);
        for (int i = 0; i < 160; i++)
        {
            int from = (int)((i + 0.5) * 64 / 160);
            Assert.Equal([(byte)(from * 4), (byte)(from * 4), 7, 255], scaled.Row(i).Slice(i * 4, 4).ToArray());
        }
    }
}
