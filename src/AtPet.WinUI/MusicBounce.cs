using System.Diagnostics;
using AtPet.Core.Behavior;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace AtPet.WinUI;

/// <summary>One opt-in playback stream shared by all pets for the session.</summary>
internal sealed class MusicBounce : IDisposable
{
    Playback? playback;
    public event Action<Exception>? Failed;
    public bool Enabled => playback != null;
    public MusicBeat? Current => playback?.Current;

    public void SetEnabled(bool enabled)
    {
        if (enabled == Enabled) return;
        if (enabled) Start();
        else Stop();
    }

    async void Start()
    {
        using var stream = new Playback();
        playback = stream;
        try
        {
            // WASAPI activation, packet reads and COM cleanup all belong to the same worker.
            await Task.Factory.StartNew(stream.Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        catch (Exception error)
        {
            if (playback != stream) return;
            playback = null;
            Failed?.Invoke(error);
        }
    }

    void Stop()
    {
        playback?.Cancel();
        playback = null;
    }

    public void Dispose() => Stop();

    sealed class Playback : IDisposable
    {
        const int Rate = 48000, Channels = 2;
        readonly ManualResetEvent stop = new(false);
        sealed record Reading(long Timestamp, MusicBeat Beat);
        volatile Reading? latest;

        public MusicBeat? Current
        {
            get
            {
                if (latest is not { } reading) return null;
                double elapsed = Stopwatch.GetElapsedTime(reading.Timestamp).TotalSeconds;
                // When playback stops there may be no more packets, not even silence.
                return elapsed > .3 ? null : reading.Beat with { Age = reading.Beat.Age + elapsed };
            }
        }

        public void Cancel() => stop.Set();
        public void Dispose() => stop.Dispose();

        public unsafe void Run()
        {
            using var ready = new AutoResetEvent(false);
            IMMDeviceEnumerator* devices = null;
            IMMDevice* device = null;
            IAudioClient* client = null;
            IAudioCaptureClient* capture = null;
            PInvoke.CoInitializeEx(COINIT.COINIT_MULTITHREADED).ThrowOnFailure();
            try
            {
                MMDeviceEnumerator.CreateInstance(out devices).ThrowOnFailure();
                devices->GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, &device);
                device->Activate(IAudioClient.IID_Guid, CLSCTX.CLSCTX_ALL, null, out void* audio);
                client = (IAudioClient*)audio;
                WAVEFORMATEX format = new()
                {
                    wFormatTag = (ushort)PInvoke.WAVE_FORMAT_IEEE_FLOAT, nChannels = Channels, nSamplesPerSec = Rate,
                    wBitsPerSample = 32, nBlockAlign = Channels * sizeof(float), nAvgBytesPerSec = Rate * Channels * sizeof(float)
                };
                client->Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED,
                    PInvoke.AUDCLNT_STREAMFLAGS_LOOPBACK | PInvoke.AUDCLNT_STREAMFLAGS_EVENTCALLBACK |
                    PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM, 0, 0, &format, null);
                client->SetEventHandle((HANDLE)ready.SafeWaitHandle.DangerousGetHandle());
                client->GetService(out capture);
                client->Start();
                Read(capture, [stop, ready]);
                client->Stop();
            }
            finally
            {
                if (capture != null) capture->Release();
                if (client != null) client->Release();
                if (device != null) device->Release();
                if (devices != null) devices->Release();
                PInvoke.CoUninitialize();
            }
        }

        unsafe void Read(IAudioCaptureClient* capture, WaitHandle[] signals)
        {
            var detector = new BeatDetector(Rate, Channels);
            float[] silence = [];
            long last = Stopwatch.GetTimestamp();
            while (WaitHandle.WaitAny(signals) == 1)
            {
                capture->GetNextPacketSize(out uint size);
                while (size != 0 && !stop.WaitOne(0))
                {
                    capture->GetBuffer(out byte* data, out uint frames, out uint flags);
                    try
                    {
                        long now = Stopwatch.GetTimestamp();
                        if (Stopwatch.GetElapsedTime(last, now).TotalSeconds > .3)
                            detector = new(Rate, Channels);
                        last = now;
                        // Silent packets still count towards the time between drum hits.
                        int length = checked((int)frames * Channels);
                        bool silent = (flags & (uint)_AUDCLNT_BUFFERFLAGS.AUDCLNT_BUFFERFLAGS_SILENT) != 0;
                        if (silent && silence.Length < length) silence = new float[length];
                        var beat = detector.Push(silent ? silence.AsSpan(0, length) : new ReadOnlySpan<float>(data, length));
                        latest = beat is { } value ? new(now, value) : null;
                    }
                    finally
                    {
                        capture->ReleaseBuffer(frames);
                    }
                    capture->GetNextPacketSize(out size);
                }
            }
        }
    }
}
