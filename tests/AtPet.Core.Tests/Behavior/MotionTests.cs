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
    public void A_throw_is_capped_as_a_vector_and_reflects_off_the_ceiling_and_wall()
    {
        Motion motion = new() { X = 4, Y = 4 };
        motion.Throw(default, new(-300, -400), .05, 2);
        Assert.Equal((-2250, -3000), (motion.VelocityX, motion.VelocityY));
        motion.Advance(.016, 800, 600, 0, Motion.Gravity * 2, 4, 8, 2);
        Assert.InRange(motion.VelocityX, 1200, 1350);
        Assert.InRange(motion.VelocityY, 1750, 1900);
        Assert.True(motion.X > 0 && motion.Y > 0);
    }

    [Theory]
    [InlineData(.1, 30)]
    [InlineData(1, 60)]
    [InlineData(3, 144)]
    [InlineData(3, 4)]
    public void Impacts_lose_energy_and_come_to_rest(double strength, int hz)
    {
        Motion motion = new();
        motion.Throw(default, new(100, 45), .05, 1);
        bool bounced = false;
        for (int i = 0; i < 30 * hz; i++)
        {
            motion.Advance(1d / hz, 900, 740, 0, Motion.Gravity * strength, 4, 8);
            Assert.InRange(motion.X, 0, 900);
            Assert.InRange(motion.Y, 0, 740);
            Assert.InRange(motion.VelocityY, -740, 1125);
            Assert.InRange(motion.Squash, 0, .3);
            if (motion.VelocityY < 0) bounced = true;
        }
        Assert.True(bounced);
        Assert.False(motion.IsMoving(740));
        Assert.Equal(740, motion.Y);
    }

    [Fact]
    public void Short_or_slow_gestures_do_not_throw()
    {
        Motion motion = new();
        motion.Throw(default, new(100, -100), .005, 1);
        motion.Throw(default, new(7, 0), .08, 1);
        Assert.False(motion.IsMoving(0));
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
