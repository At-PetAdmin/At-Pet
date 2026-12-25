using AtPet.Companion.ViewModels;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class ClipPlayerTests
{
    static TimeSpan Milliseconds(double value) => TimeSpan.FromMilliseconds(value);

    [Fact]
    public void Shows_every_frame_for_its_time_and_starts_over()
    {
        var player = new ClipPlayer(new("walk", [12, 13, 14], 10));
        List<int> shown = [];
        for (int i = 0; i < 7; i++)
        {
            shown.Add(player.SheetIndex);
            player.Advance(Milliseconds(100), 10);
        }
        Assert.Equal([12, 13, 14, 12, 13, 14, 12], shown);
    }

    [Fact]
    public void Loses_no_time_between_irregular_steps()
    {
        var player = new ClipPlayer(new("walk", [.. Enumerable.Range(0, 30)], 10));
        for (int i = 0; i < 64; i++) player.Advance(Milliseconds(i % 2 == 0 ? 15 : 17), 10);
        Assert.Equal(10, player.SheetIndex);
    }

    [Fact]
    public void Changing_the_speed_keeps_the_frame()
    {
        var player = new ClipPlayer(new("walk", [.. Enumerable.Range(0, 30)], 10));
        player.Advance(Milliseconds(1250), 10);
        player.Advance(TimeSpan.Zero, 30);
        Assert.Equal(12, player.SheetIndex);
    }

    [Fact]
    public void Survives_a_long_pause()
    {
        var player = new ClipPlayer(new("blink", [5, 6], 30));
        player.Advance(TimeSpan.FromDays(3), 30);
        Assert.InRange(player.SheetIndex, 5, 6);
    }
}
