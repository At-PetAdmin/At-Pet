using System.Runtime.InteropServices.WindowsRuntime;
using AtPet.Core;
using AtPet.Core.Pets;
using AtPet.WinUI.Interop;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AtPet.WinUI.Rendering;

/// <summary>
/// Draws one cell of a pet's sheet, scaled to fit and standing on the bottom edge. Needs a size from its
/// parent. Set <c>AutomationProperties.Name</c> where the picture is not described by text next to it.
/// </summary>
public sealed partial class SpriteView : Grid
{
    readonly Image image = new()
    {
        Stretch = Stretch.Fill,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Bottom
    };
    PetDefinition? pet, loading;
    int index;
    bool mirrored;
    SpriteSheet? sheet;
    WriteableBitmap? bitmap;
    XamlRoot? root;

    public SpriteView()
    {
        AutomationProperties.SetAccessibilityView(image, AccessibilityView.Raw);
        Children.Add(image);
        SizeChanged += (_, _) => Draw();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>The sheet cannot be shown: the file is gone or Windows cannot decode it.</summary>
    public event Action<PetDefinition, Exception>? LoadFailed;

    /// <summary>What is on screen now, or null before the first frame.</summary>
    internal SpriteFrame? Current { get; private set; }

    /// <summary><see cref="Current"/> changed.</summary>
    internal event Action? Drawn;

    /// <summary>
    /// Pass the same <paramref name="pet"/> instance for every frame; a new instance reads the file again.
    /// The previous picture stays until the first frame of a new pet is ready.
    /// </summary>
    public void Show(PetDefinition pet, int sheetIndex, bool mirrored = false)
    {
        (index, this.mirrored) = (sheetIndex, mirrored);
        if (ReferenceEquals(pet, this.pet))
        {
            Draw();
            return;
        }
        this.pet = pet;
        sheet = null;
        Load(pet);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    async void Load(PetDefinition requested)
    {
        if (ReferenceEquals(requested, loading)) return;
        loading = requested;
        try
        {
            var loaded = await SpriteSheet.LoadAsync(requested);
            if (!ReferenceEquals(requested, pet)) return;
            sheet = loaded;
            Draw();
        }
        // Any decoder may be behind this, so any exception can come out of it.
        catch (Exception error)
        {
            if (!ReferenceEquals(requested, pet)) return;
            Clear();
            LoadFailed?.Invoke(requested, error);
        }
        finally
        {
            if (ReferenceEquals(requested, loading)) loading = null;
        }
    }

    void Draw()
    {
        if (pet == null || sheet == null || XamlRoot is not { RasterizationScale: > 0 and var scale }) return;
        double fit = Math.Min(ActualWidth * scale / pet.Cell.Width, ActualHeight * scale / pet.Cell.Height);
        var size = new PixelSize((int)Math.Round(pet.Cell.Width * fit), (int)Math.Round(pet.Cell.Height * fit));
        if (size.Width < 1 || size.Height < 1) return;

        var frame = sheet.Frame(pet.FrameBounds(index), size, mirrored);
        (image.Width, image.Height) = (size.Width / scale, size.Height / scale);
        if (frame == Current) return;
        if (bitmap?.PixelWidth != size.Width || bitmap.PixelHeight != size.Height)
            image.Source = bitmap = new WriteableBitmap(size.Width, size.Height);
        frame.Pixels.CopyTo(bitmap.PixelBuffer);
        bitmap.Invalidate();
        Current = frame;
        Drawn?.Invoke();
    }

    void Clear()
    {
        image.Source = bitmap = null;
        Current = null;
        Drawn?.Invoke();
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        root = XamlRoot;
        root.Changed += OnRootChanged;
        if (pet != null && sheet == null) Load(pet);
        else Draw();
    }

    void OnUnloaded(object sender, RoutedEventArgs e)
    {
        root?.Changed -= OnRootChanged;
        root = null;
        sheet = null;
    }

    void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => DispatcherUiThread.Current.Run(Draw);

    sealed partial class Peer(SpriteView view) : FrameworkElementAutomationPeer(view)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(SpriteView);
    }
}
