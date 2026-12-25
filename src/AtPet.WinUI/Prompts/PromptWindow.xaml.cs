using System.ComponentModel;
using AtPet.Companion;
using AtPet.Companion.ViewModels;
using AtPet.Core;
using AtPet.Gateway;
using AtPet.WinUI.Interop;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Icon = System.Drawing.Icon;

namespace AtPet.WinUI.Prompts;

/// <summary>
/// Asks the user to decide one <see cref="AgentPrompt"/>, next to the pet and above other windows. Call
/// <see cref="Appear"/> instead of Activate, because it never takes focus on its own. Closing it refuses.
/// </summary>
public sealed partial class PromptWindow : Window
{
    const double Width = 480, Gap = 8;
    // AppWindow.SetIcon(string) loads the file again for every window and never frees it.
    static readonly Icon Icon = AppIcon.Load(32);

    readonly CompanionHost host;
    readonly PromptViewModel viewModel;
    readonly PromptView view;
    readonly DisplayMap displays = new();
    bool isPlaced;

    public PromptWindow(CompanionHost host, AgentPrompt prompt)
    {
        this.host = host;
        viewModel = new(host, prompt, DispatcherUiThread.Current);
        InitializeComponent();
        Content = view = new(viewModel);

        AppWindow.SetIcon(Win32Interop.GetIconIdFromIcon(Icon.Handle));
        AppWindow.SetPresenter(CreatePresenter());
        // The default title bar stays light even when apps are dark.
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        view.HeightWanted += Fit;
        Title = viewModel.Title;
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.Decided += Close;
        Closed += OnClosed;
    }

    /// <summary>Shows the prompt without taking focus.</summary>
    public void Appear()
    {
        // The height is only known once the content has been laid out, and that needs a visible window.
        Cloak(true);
        this.ResizeClient(Width, Width);
        AppWindow.Show(activateWindow: false);
    }

    /// <summary>Closes because the prompt is no longer pending, without answering it.</summary>
    public void Withdraw()
    {
        viewModel.Withdraw();
        Close();
    }

    static OverlappedPresenter CreatePresenter()
    {
        var presenter = OverlappedPresenter.Create();
        presenter.IsAlwaysOnTop = true;
        presenter.IsMinimizable = presenter.IsMaximizable = presenter.IsResizable = false;
        return presenter;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Title != viewModel.Title) Title = viewModel.Title;
    }

    // A window takes no part in XAML's cycle detection, so everything that points back to it has to let go.
    void OnClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnClosed;
        viewModel.Decided -= Close;
        viewModel.PropertyChanged -= OnViewModelChanged;
        view.HeightWanted -= Fit;
        viewModel.Dispose();
    }

    /// <param name="height">Of the whole content in device-independent pixels.</param>
    void Fit(double height)
    {
        PixelRect? pet = host.Stage.IsHidden ? null : host.Stage.Main.Actor.Frame.Bounds;
        var display = (isPlaced ? Area : pet) is { } near
            ? displays.Nearest(new(near.X + near.Width / 2, near.Y + near.Height / 2)) : displays.Primary;
        var area = display.WorkArea;
        // Moving first gives the window the scale of the display it is going to be on.
        if (!isPlaced) AppWindow.Move(new(area.X, area.Y));

        int bottom = Area.Bottom, frame = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        double available = (area.Height - frame) / display.Scale - 2 * Gap;
        this.ResizeClient(Width, Math.Min(height, available));

        var size = new PixelSize(AppWindow.Size.Width, AppWindow.Size.Height);
        // Later changes grow upwards, so that the buttons stay where they are.
        var corner = isPlaced ? area.Clamp(new(AppWindow.Position.X, bottom - size.Height), size)
            : PromptPlacement.Choose(area, pet, size, (int)(Gap * display.Scale));
        AppWindow.Move(new PointInt32(corner.X, corner.Y));
        if (isPlaced) return;

        isPlaced = true;
        Cloak(false);
        viewModel.Appeared();
    }

    PixelRect Area => new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);

    unsafe void Cloak(bool isCloaked)
    {
        BOOL value = isCloaked;
        PInvoke.DwmSetWindowAttribute((HWND)this.Handle(), DWMWINDOWATTRIBUTE.DWMWA_CLOAK, &value, (uint)sizeof(BOOL));
    }
}
