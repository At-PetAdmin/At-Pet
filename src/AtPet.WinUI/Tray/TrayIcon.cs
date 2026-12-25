using AtPet.Companion;
using AtPet.Core.Settings;
using AtPet.Gateway;
using AtPet.WinUI.Interop;
using AtPet.WinUI.Overlay;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace AtPet.WinUI.Tray;

/// <summary>The icon next to the clock. One for the whole app; dispose it on exit or it lingers there.</summary>
internal sealed partial class TrayIcon : IDisposable
{
    readonly CompanionHost host;
    readonly TaskbarIcon icon;

    public TrayIcon(CompanionHost host, IShell shell, PetMenu menu)
    {
        this.host = host;
        icon = new()
        {
            Icon = AppIcon.Load(16),
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(() => DispatcherUiThread.Current.Run(OpenSettings))
        };
        // Windows asks for the menu in the same way after a right click, so this covers the mouse as well. The
        // library's own menu modes offer a plain Win32 menu or a second window that is still a preview.
        icon.TrayIcon.MessageWindow.KeyboardEventReceived += (_, e) => DispatcherUiThread.Current.Run(() =>
        {
            // The library reads a negative position, left of or above the primary display, as a large one.
            if (e.KeyboardEvent == KeyboardEvent.ContextMenu) menu.Open(host.Stage.Main, new((short)e.Point.X, (short)e.Point.Y));
            else if (e.KeyboardEvent == KeyboardEvent.KeySelect) OpenSettings();
        });
        UpdateToolTip();
        host.Gateway.StatusChanged += UpdateToolTip;
        host.Settings.Changed += OnSettingsChanged;
        try
        {
            icon.ForceCreate(enablesEfficiencyMode: false);
        }
        catch (InvalidOperationException)
        {
            // There is no taskbar yet, for example right after signing in. The icon appears together with it.
        }

        void OpenSettings()
        {
            if (host.Stage.IsHidden) host.Stage.ToggleHidden();
            shell.Open(ShellPage.Pets);
        }
    }

    public void Dispose()
    {
        host.Gateway.StatusChanged -= UpdateToolTip;
        host.Settings.Changed -= OnSettingsChanged;
        icon.Dispose();
    }

    void OnSettingsChanged(AppSettings settings) => UpdateToolTip();

    void UpdateToolTip() => icon.ToolTipText = host.Texts[host.Gateway.Status is GatewayFailure ? "Tray_Offline" : "Tray_Ready"];
}
