using AtPet.Core.Behavior;

namespace AtPet.Core.Tests.Behavior;

public sealed class BeatDetectorTests
{
    const int Rate = 44100;

    [Theory]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(120)]
    [InlineData(137)]
    [InlineData(180)]
    [InlineData(210)]
    [InlineData(240)]
    public void Follows_the_tempo_without_halving_fast_beats(int bpm)
    {
        var detector = new BeatDetector(Rate, 2);
        var music = Drums(bpm);
        MusicBeat? beat = null;
        // Buffers need not align with analysis windows or beats.
        for (int i = 0; i < music.Length; i += 2048)
            beat = detector.Push(music.AsSpan(i, Math.Min(music.Length - i, 2048)));
        Assert.NotNull(beat);
        Assert.InRange(beat.Value.Bpm, bpm - 1, bpm + 1);
        Assert.InRange(beat.Value.Age, .025, .055);
    }

    [Fact]
    public void Quiet_offbeats_do_not_double_the_tempo()
    {
        var detector = new BeatDetector(Rate, 2);
        var beat = detector.Push(Drums(100, offbeats: true));
        Assert.Equal(100, beat?.Bpm);
    }

    [Fact]
    public void Shifting_accents_do_not_snap_the_animation_to_the_opposite_phase()
    {
        var detector = new BeatDetector(Rate, 2);
        var music = Drums(120);
        const int step = 2 * Rate / 100;
        Assert.Null(detector.Push(music.AsSpan(0, 190 * step)));
        var previous = detector.Push(music.AsSpan(190 * step))!.Value;
        // Start the next phrase between the beats of the first.
        for (int i = 25 * step; i < music.Length; i += step)
        {
            var current = detector.Push(music.AsSpan(i, step))!.Value;
            double cycles = current.Age / current.Period - previous.Age / previous.Period;
            Assert.InRange(Math.IEEERemainder(cycles, 1) * current.Period, .0089, .0111);
            previous = current;
        }
        Assert.Equal(120, previous.Bpm);
        Assert.InRange(previous.Age, .025, .055);
    }

    [Fact]
    public void Changes_tempo_and_stops_after_silence()
    {
        var detector = new BeatDetector(Rate, 2);
        Assert.Equal(90, detector.Push(Drums(90))?.Bpm);
        Assert.Equal(180, detector.Push(Drums(180))?.Bpm);
        Assert.Null(detector.Push(new float[2 * Rate]));
    }

    [Fact]
    public void A_single_sound_and_a_sustained_tone_are_not_a_beat()
    {
        var detector = new BeatDetector(Rate, 1);
        var tone = new float[Rate * 4];
        for (int i = 0; i < tone.Length; i++) tone[i] = (float)Math.Sin(2 * Math.PI * 440 * i / Rate);
        Assert.Null(detector.Push(tone));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(210)]
    public void Squeeze_holds_then_snaps_up_and_overshoots_without_a_second_beat(int bpm)
    {
        double period = 60d / bpm;
        double Height(int frame) => 1 - new MusicBeat(period, period * frame / 15).Squash;
        Assert.Equal(.49, Height(0), 3);
        Assert.Equal(.54, Height(3), 3);
        Assert.Equal(.945, Height(4), 3);
        Assert.Equal(1.067, Height(9), 3);
        Assert.Equal(.49, Height(15), 3);
    }

    [Theory]
    [InlineData(90, 3)]
    [InlineData(120, 4)]
    [InlineData(180, 6)]
    public void One_squeeze_per_beat_in_two_seconds(int bpm, int expected)
    {
        int squeezes = 0;
        bool compressed = false;
        for (int i = 0; i < 2000; i++)
        {
            double squash = new MusicBeat(60d / bpm, i / 1000d).Squash;
            Assert.InRange(squash, -.067, .51);
            if (squash >= .1 && !compressed && i != 0) squeezes++;
            compressed = squash >= .1;
        }
        Assert.Equal(expected, squeezes);
    }

    static float[] Drums(int bpm, bool offbeats = false)
    {
        double period = 60d * Rate / bpm;
        int beats = (int)Math.Ceiling(6 * Rate / period);
        var samples = new float[2 * ((int)Math.Round(beats * period) + Rate / 25)];
        for (int n = 0; n <= beats; n++)
        {
            Hit(n * period, 1);
            if (offbeats && n < beats) Hit((n + .5) * period, .23);
        }
        return samples;

        void Hit(double start, double amplitude)
        {
            for (int i = 0; i < Rate / 25; i++)
            {
                double t = (double)i / Rate;
                samples[2 * ((int)Math.Round(start) + i) + 1] =
                    (float)(amplitude * Math.Sin(2 * Math.PI * 80 * t) * Math.Exp(-70 * t));
            }
        }
    }
}
