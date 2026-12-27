namespace AtPet.Core.Behavior;

/// <summary>Position inside the work area, in pixels and seconds, and the clock of the running clip.</summary>
internal sealed class Motion
{
    /// <summary>Longer gaps mean the computer slept or stalled. The pet must not jump to catch up.</summary>
    const double MaxStep = .25;

    // V1 measured speeds in device-independent pixels per 16 ms tick.
    const double Tick = .016;
    public const double Gravity = .65 / (Tick * Tick);
    const double TerminalSpeed = 18 / Tick, MaxThrow = 30 / Tick, MinThrow = 1.5 / Tick;
    const double MinBounce = 2 / Tick, MaxBounce = 16 / Tick;

    public double X { get; set; }
    public double Y { get; set; }
    public double VelocityX { get; private set; }
    public double VelocityY { get; set; }
    public double Squash { get; private set; }
    /// <summary>1 is right, -1 is left.</summary>
    public int Direction { get; set; } = -1;
    public int Frame { get; private set; }
    /// <summary>Elapsed part of the current frame, so that no time is lost between ticks.</summary>
    public double Phase { get; private set; }

    public void Restart() => (Frame, Phase) = (0, 0);

    public bool IsMoving(double floor) => Y < floor || VelocityY != 0 || VelocityX != 0 || Squash > 0;

    public void Stop() => VelocityX = VelocityY = Squash = 0;

    public void Throw(PixelPoint from, PixelPoint to, double seconds, double scale)
    {
        if (seconds < .010) return;
        double x = (to.X - from.X) / seconds, y = (to.Y - from.Y) / seconds;
        double speed = Math.Sqrt(x * x + y * y);
        if (speed < MinThrow * scale) return;
        double factor = Math.Min(1, MaxThrow * scale / speed);
        VelocityX = x * factor;
        VelocityY = y * factor;
    }

    public void Advance(double seconds, double maxX, double maxY, double speed, double gravity, int frames, int fps, double scale = 1)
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

        if (gravity == 0)
        {
            Stop();
            return;
        }

        // Subdivide slow frames so an impact doesn't consume the rest of a long tick.
        int steps = (int)Math.Ceiling(seconds * 256);
        for (int i = 0; i < steps && IsMoving(maxY); i++)
            Fall(seconds / steps, maxX, maxY, gravity, scale);
    }

    void Fall(double dt, double maxX, double floor, double gravity, double scale)
    {
        Squash = Math.Max(0, Squash - .035 * dt / Tick);
        if (VelocityX != 0)
        {
            VelocityX *= Math.Pow(.965, dt / Tick);
            if (Math.Abs(VelocityX) < .5 / Tick * scale || maxX == 0) VelocityX = 0;
            X += VelocityX * dt;
            if (X < 0 || X > maxX)
            {
                X = Math.Clamp(X, 0, maxX);
                VelocityX = Math.Abs(VelocityX) >= MinThrow * scale ? -.6 * VelocityX : 0;
            }
        }

        if (floor == 0 || Y >= floor && VelocityY >= 0)
        {
            VelocityY = 0;
            return;
        }

        double before = Y;
        double velocity = Math.Min(VelocityY, TerminalSpeed * scale);
        VelocityY = Math.Min(velocity + gravity * dt, TerminalSpeed * scale);
        Y += (velocity + VelocityY) * dt / 2;
        if (Y <= 0)
        {
            Y = 0;
            VelocityY = -VelocityY >= MinThrow * scale ? -.6 * VelocityY : 0;
        }
        else if (Y >= floor)
        {
            // Use speed at contact. Counting acceleration below the floor can sustain tiny bounces.
            double impact = Math.Min(MaxBounce * scale, Math.Sqrt(velocity * velocity + 2 * gravity * (floor - before)));
            Y = floor;
            VelocityY = 0;
            if (impact < MinBounce * scale) return;
            VelocityY = -.74 * impact;
            VelocityX *= .86;
            Squash = Math.Max(Squash, .018 * impact * Tick / scale);
        }
    }
}
