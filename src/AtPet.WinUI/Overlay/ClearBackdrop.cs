using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Compositor = Windows.UI.Composition.Compositor;

namespace AtPet.WinUI.Overlay;

/// <summary>Replaces the opaque window background with nothing at all.</summary>
internal sealed partial class ClearBackdrop : SystemBackdrop
{
    static Compositor? compositor;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        if (compositor == null)
        {
            DispatcherQueue.GetForCurrentThread().EnsureSystemDispatcherQueue();
            compositor = new();
        }
        target.SystemBackdrop = compositor.CreateColorBrush(default);
    }

    // Called when the theme changes. The base method fails because this backdrop has no configuration.
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root) { }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        target.SystemBackdrop = null;
    }
}
