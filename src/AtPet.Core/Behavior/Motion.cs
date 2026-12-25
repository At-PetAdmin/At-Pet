namespace AtPet.Core.Behavior;

/// <summary>Position inside the work area, in pixels and seconds, and the clock of the running clip.</summary>
internal sealed class Motion
{
    /// <summary>Longer gaps mean the computer slept or stalled. The pet must not jump to catch up.</summary>
    const double MaxStep = .25;

    public double X { get; set; }
    public double Y { get; set; }
    public double VelocityY { get; set; }
    /// <summary>1 is right, -1 is left.</summary>
    public int Direction { get; set; } = -1;
    public int Frame { get; private set; }
    /// <summary>Elapsed part of the current frame, so that no time is lost between ticks.</summary>
    public double Phase { get; private set; }

    public void Restart() => (Frame, Phase) = (0, 0);

    public void Advance(double seconds, double maxX, double maxY, double speed, double gravity, int frames, int fps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(fps, 1);
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        seconds = Math.Min(seconds, MaxStep);

        double ticks = Phase + seconds * fps;
        Phase = ticks - Math.Floor(ticks);
        Frame = (Frame + (int)ticks) % frames;

        X = Math.Clamp(X + seconds * speed * Direction, 0, maxX);
        if (X <= 0) Direction = 1;
        if (X >= maxX) Direction = -1;

        if (gravity == 0) VelocityY = 0;
        Y = Math.Clamp(Y + seconds * (VelocityY + gravity * seconds / 2), 0, maxY);
        VelocityY = Y >= maxY ? 0 : VelocityY + gravity * seconds;
    }
}
