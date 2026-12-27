namespace AtPet.Core.Behavior;

/// <summary>One cycle per beat. Zero is full height, positive values compress towards the feet.</summary>
public readonly record struct MusicBeat(double Period, double Age)
{
    public int Bpm => (int)Math.Round(60 / Period);

    public double Squash
    {
        get
        {
            // A quick squeeze into the downbeat and a longer release. Scale both with the tempo.
            double phase = Age / Period;
            phase -= Math.Floor(phase);
            double distance = Math.Min(phase / .65, (1 - phase) / .35);
            return .1 * (1 + Math.Cos(Math.PI * distance));
        }
    }
}

/// <summary>Estimates a beat grid from short rises in bass and overall level. Times are in seconds.</summary>
public sealed class BeatDetector
{
    const double MinPeriod = 60d / 240, MaxPeriod = 60d / 55;
    readonly int channels, sampleRate, window;
    readonly double filter;
    readonly List<(double Time, double Strength)> hits = [];
    int frames;
    double bass, energy, lowEnergy, previousLevel, averageRise, previousRise;
    long processed;
    double period, beat, lastSound;

    public BeatDetector(int sampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 100);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        (this.sampleRate, this.channels) = (sampleRate, channels);
        window = sampleRate / 100;
        filter = 1 - Math.Exp(-2 * Math.PI * 160 / sampleRate);
    }

    /// <summary>Feed interleaved float samples, in whole frames. No audio is retained.</summary>
    public MusicBeat? Push(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length; i += channels)
        {
            double mono = 0;
            for (int c = 0; c < channels; c++)
            {
                double value = samples[i + c];
                mono += value;
                energy += value * value;
            }
            bass += filter * (mono / channels - bass);
            lowEnergy += bass * bass;
            if (++frames < window) continue;
            processed += frames;
            double level = Math.Sqrt(energy / channels / frames) + 2 * Math.Sqrt(lowEnergy / frames);
            Observe((double)processed / sampleRate, level);
            frames = 0;
            energy = lowEnergy = 0;
        }

        double now = (double)(processed + frames) / sampleRate;
        if (period == 0 || now - beat > 2.25 * period || now - lastSound > period) return null;
        return new(period, now - beat);
    }

    void Observe(double time, double level)
    {
        if (level > .001) lastSound = time;
        double rise = Math.Max(0, level - previousLevel);
        double onset = time - 2d * window / sampleRate;
        if (previousRise > rise && previousRise > Math.Max(.001, 3 * averageRise) && previousRise > .09 * previousLevel
            && (hits.Count == 0 || onset - hits[^1].Time >= .09))
        {
            if (hits.Count > 0 && onset - hits[^1].Time > 1.5)
            {
                hits.Clear();
                period = 0;
            }
            while (hits.Count > 0 && onset - hits[0].Time > 5) hits.RemoveAt(0);
            hits.Add((onset, previousRise));
            Estimate();
        }
        averageRise += .025 * (rise - averageRise);
        previousRise = rise;
        previousLevel = level;
    }

    void Estimate()
    {
        if (hits.Count < 3) return;
        // Fit equally spaced peaks, allowing for missed beats and quieter subdivisions.
        // Score the recent grid as a whole so a stray offbeat cannot reset the phase.
        double best = 0;
        for (int i = hits.Count - 1; i >= 2; i--)
        {
            double end = hits[i].Time;
            if (hits[^1].Time - end > MaxPeriod) break;
            for (int j = 0; j < i - 1; j++)
            {
                double span = end - hits[j].Time;
                for (int steps = 2; steps <= (i - j) + 1; steps++)
                {
                    double interval = span / steps;
                    if (interval < MinPeriod - .005) break;
                    if (interval > MaxPeriod + .005) continue;
                    double score = Score(end, interval);
                    if (score <= best) continue;
                    best = score;
                    period = Math.Clamp(interval, MinPeriod, MaxPeriod);
                    beat = end;
                }
            }
        }
    }

    double Score(double end, double interval)
    {
        const double tolerance = .035;
        double score = 0;
        int count = 0;
        foreach (var (time, strength) in hits)
        {
            double age = end - time;
            double error = Math.Abs(age - Math.Round(age / interval) * interval);
            if (error > tolerance) continue;
            score += strength * (1 - .5 * error / tolerance) / (1 + hits[^1].Time - time);
            count++;
        }
        // Normalize by grid length so faint halfway notes don't always win at twice the BPM.
        double expected = 1 + (hits[^1].Time - hits[0].Time) / interval;
        return count < 3 ? 0 : score / Math.Sqrt(expected);
    }
}
