using AtPet.Core.Behavior;

namespace AtPet.Core.Tests.Behavior;

/// <summary>The exact cases the native library of the previous version was tested with.</summary>
public sealed class MotionTests
{
    static (double X, double Y, double VelocityY, int Direction, int Frame, double Phase) StateOf(Motion motion) =>
        (motion.X, motion.Y, motion.VelocityY, motion.Direction, motion.Frame, motion.Phase);

    [Fact]
    public void Walking_and_falling_stop_at_the_edges()
    {
        Motion motion = new() { X = 99, Direction = 1 };
        motion.Advance(.125, 100, 20, 20, 256, 4, 8);
        Assert.Equal((100, 2, 32, -1, 1, 0), StateOf(motion));
        for (int i = 0; i < 3; i++) motion.Advance(.125, 100, 20, 20, 256, 4, 8);
        Assert.Equal((92.5, 20, 0, -1, 0, 0), StateOf(motion));
    }

    [Fact]
    public void Fractions_of_a_frame_are_kept()
    {
        Motion motion = new() { X = 3 };
        motion.Advance(.0625, 100, 20, 0, 0, 4, 8);
        Assert.Equal((3, 0, 0, -1, 0, .5), StateOf(motion));
        motion.Advance(.0625, 100, 20, 0, 0, 4, 8);
        Assert.Equal((3, 0, 0, -1, 1, 0), StateOf(motion));
    }

    [Fact]
    public void Time_spent_suspended_is_discarded()
    {
        Motion motion = new() { X = 99, Direction = 1 };
        motion.Advance(.125, 100, 20, 20, 256, 4, 8);
        motion.Advance(60, 100, 20, 20, 256, 4, 8);
        Assert.Equal((95, 18, 96, -1, 3, 0), StateOf(motion));
    }

    [Fact]
    public void Direction_turns_at_the_left_edge_and_velocity_ends_with_gravity()
    {
        Motion motion = new() { X = 1, Y = 5, VelocityY = 40 };
        motion.Advance(.25, 100, 20, 20, 0, 4, 8);
        Assert.Equal((0, 5, 0, 1, 2, 0), StateOf(motion));
    }

    [Theory]
    [InlineData(double.NaN, 1, 1)]
    [InlineData(double.PositiveInfinity, 1, 1)]
    [InlineData(-.1, 1, 1)]
    [InlineData(.1, 0, 8)]
    [InlineData(.1, 4, 0)]
    public void Invalid_input_changes_nothing(double seconds, int frames, int fps)
    {
        Motion motion = new() { X = 7, Y = 3 };
        var before = StateOf(motion);
        Assert.Throws<ArgumentOutOfRangeException>(() => motion.Advance(seconds, 100, 20, 20, 0, frames, fps));
        Assert.Equal(before, StateOf(motion));
    }
}
