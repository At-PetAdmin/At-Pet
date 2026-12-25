using AtPet.Companion.ViewModels;
using AtPet.WinUI.Rendering;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>A <see cref="SpriteView"/> for x:Bind. Decoration, so assistive technology skips it.</summary>
public sealed partial class PetPicture : Grid
{
    readonly SpriteView sprite = new();

    public PetPicture()
    {
        AutomationProperties.SetAccessibilityView(sprite, AccessibilityView.Raw);
        Children.Add(sprite);
        sprite.LoadFailed += (_, error) =>
        {
            sprite.Opacity = 0;
            Failed?.Invoke(error);
        };
    }

    /// <summary>The picture exists but cannot be drawn.</summary>
    public event Action<Exception>? Failed;

    public PetPose? Pose
    {
        get;
        set
        {
            if (field?.Pet != value?.Pet) sprite.Opacity = value == null ? 0 : 1;
            field = value;
            if (value != null) sprite.Show(value.Pet, value.SheetIndex);
        }
    }
}
