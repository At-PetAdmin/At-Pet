namespace AtPet.Core.Behavior;

/// <summary>One cycle per beat. Positive values compress towards the feet, negative ones stretch up.</summary>
public readonly record struct MusicBeat(double Period, double Age)
{
    // One cycle sampled at 30 fps at 120 BPM. Hold the squeeze, snap back in one
    // frame, then stretch a little past full height before the next downbeat.
    static ReadOnlySpan<double> Cycle =>
        [.51, .51, .50, .46, .055, .012, .004, 0, -.02, -.067, .004, .17, .405, .475, .50];

    public int Bpm => (int)Math.Round(60 / Period);

    public double Squash
    {
        get
        {
            double phase = Age / Period;
            if (!double.IsFinite(phase)) return 0;
            double position = (phase - Math.Floor(phase)) * Cycle.Length;
            int i = (int)position;
            return double.Lerp(Cycle[i], Cycle[(i + 1) % Cycle.Length], position - i);
        }
    }
}

/// <summary>Estimates a beat grid from short rises in bass, treble and overall level. Times are in seconds.</summary>
public sealed class BeatDetector
{
    const double MinPeriod = 60d / 240, MaxPeriod = 60d / 55;
    readonly int channels, sampleRate, window;
    readonly float[] previousSamples;
    readonly double filter;
    readonly List<(double Time, double Strength)> hits = [];
    int frames;
    double bass, energy, lowEnergy, previousLevel, averageRise, previousRise;
    double highEnergy, previousHigh;
    long processed;
    double period, beat, lastSound, visualAge;

    public BeatDetector(int sampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 100);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        (this.sampleRate, this.channels) = (sampleRate, channels);
        previousSamples = new float[channels];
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
                // First differences pick up percussion even under a sustained bass line.
                double delta = value - previousSamples[c];
                previousSamples[c] = samples[i + c];
                highEnergy += delta * delta;
                mono += value;
                energy += value * value;
            }
            bass += filter * (mono / channels - bass);
            lowEnergy += bass * bass;
            if (++frames < window) continue;
            processed += frames;
            double level = Math.Sqrt(energy / channels / frames) + 2 * Math.Sqrt(lowEnergy / frames);
            Observe((double)processed / sampleRate, level, Math.Sqrt(highEnergy / channels / frames));
            frames = 0;
            energy = lowEnergy = highEnergy = 0;
        }

        if (period == 0) return null;
        return new(period, visualAge + (double)frames / sampleRate);
    }

    void Observe(double time, double level, double high)
    {
        double oldPeriod = period;
        if (level > .001) lastSound = time;
        double rise = Math.Max(0, level - previousLevel) + 10 * Math.Max(0, high - previousHigh);
        previousHigh = high;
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

        if (period == 0) return;
        if (time - hits[^1].Time > 2.25 * period || time - lastSound > period || time - beat > 5)
        {
            period = 0;
            return;
        }

        // A louder offbeat can move the estimated grid by half a beat. Keep the
        // animation continuous and catch up by at most 10% per analysis window.
        double step = (double)window / sampleRate;
        double target = time - beat;
        if (oldPeriod == 0) visualAge = target;
        else
        {
            visualAge = visualAge / oldPeriod * period + step;
            double error = Math.IEEERemainder(target - visualAge, period);
            visualAge += Math.Clamp(error, -.1 * step, .1 * step);
        }
        visualAge %= period;
    }

    void Estimate()
    {
        // Short introductions often look like a much faster beat. Collect two seconds first.
        if (hits.Count < 4 || hits[^1].Time - hits[0].Time < 2) return;
        // Fit equally spaced peaks, allowing for missed beats and quieter subdivisions.
        // Score the recent grid as a whole so a stray offbeat cannot reset the phase.
        double best = 0, oldPeriod = period, oldBeat = beat;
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
                    // Keep the same phase through brief fills, but allow a sustained tempo change.
                    if (Math.Abs(interval - oldPeriod) < .025
                        && Math.Abs(Math.IEEERemainder(end - oldBeat, interval)) < .05)
                        score *= 1.55;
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
        return count < 4 ? 0 : score / Math.Sqrt(expected);
    }
}
