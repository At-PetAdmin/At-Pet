using System.Diagnostics;
using AtPet.Companion.ViewModels;
using AtPet.WinUI.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>One pet, playing on a checkerboard, with its animation, speed and size.</summary>
public sealed partial class PetPreviewPanel : UserControl
{
    readonly DispatcherQueueTimer clock;
    readonly Stopwatch sinceLastStep = new();

    internal PetPreviewPanel(PetPreview preview, UiStrings strings)
    {
        (Preview, Strings) = (preview, strings);
        InitializeComponent();
        Stage.Failed += error => Failed?.Invoke(error);

        clock = DispatcherQueue.CreateTimer();
        Loaded += (_, _) =>
        {
            sinceLastStep.Restart();
            clock.Interval = Preview.FrameTime;
            clock.Tick += OnTick;
            clock.Start();
        };
        // The native timer would keep its handler, and with it this panel, for as long as the app runs.
        Unloaded += (_, _) =>
        {
            clock.Stop();
            clock.Tick -= OnTick;
        };
    }

    /// <summary>The picture cannot be drawn.</summary>
    public event Action<Exception>? Failed;

    internal PetPreview Preview { get; }
    internal UiStrings Strings { get; }

    void OnTick(DispatcherQueueTimer sender, object args) => DispatcherUiThread.Current.Run(ShowNextFrame);

    void ShowNextFrame()
    {
        Preview.Advance(sinceLastStep.Elapsed);
        sinceLastStep.Restart();
        // The speed may have changed, and setting the interval starts it anew.
        if (clock.Interval != Preview.FrameTime) clock.Interval = Preview.FrameTime;
    }

    string PlayGlyph(bool isPlaying) => isPlaying ? "\uE769" : "\uE768";
    string PlayText(bool isPlaying) => Strings.Get(isPlaying ? "Pets_Pause" : "Pets_Play");
}
