using AtPet.Companion;
using AtPet.Companion.ViewModels;
using AtPet.WinUI.Interop;
using CommunityToolkit.WinUI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AtPet.WinUI.Shell;

/// <summary>
/// The settings window: pets, Agents, tasks and general settings. Create one for the whole run of the app. The
/// user can only hide it; Close it on exit.
/// </summary>
public sealed partial class ShellWindow : Window
{
    const double InitialWidth = 1000, InitialHeight = 720, SmallestWidth = 720, SmallestHeight = 480;

    readonly ShellDialogs dialogs;
    readonly Dictionary<ShellPage, UserControl> pages = [];

    public ShellWindow(CompanionHost host)
    {
        dialogs = new(this);
        ViewModel = new(host, dialogs, DispatcherUiThread.Current);
        InitializeComponent();
        // Otherwise a window binds when it is activated, which is after it has been drawn once.
        Bindings.Initialize();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Caption);
        // The search box makes the title bar 48 high, and the system's buttons should fill it.
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        Strings.PropertyChanged += (_, _) => NameTitleBarParts();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        UseMaterial(MicaController.IsSupported(), DesktopAcrylicController.IsSupported());

        PlaceInCentre();
        LimitSize();
        // A button that is disabled by its own action would lose the focus, and the next key press would go nowhere or to
        // another setting. Only while it has the focus, because Tab would stop at every disabled control otherwise.
        Root.GotFocus += (_, e) => (e.OriginalSource as FrameworkElement)?.AllowFocusWhenDisabled = true;
        Root.LostFocus += (_, e) => (e.OriginalSource as FrameworkElement)?.AllowFocusWhenDisabled = false;
        Root.Loaded += (_, _) =>
        {
            NameTitleBarParts();
            LeaveRoomForButtons();
            Root.XamlRoot.Changed += (_, _) => DispatcherUiThread.Current.Run(() =>
            {
                LimitSize();
                LeaveRoomForButtons();
            });
        };
        AppWindow.Closing += (_, e) => DispatcherUiThread.Current.Run(() =>
        {
            e.Cancel = true;
            Leave();
        });
        Closed += (_, _) =>
        {
            if (pages.GetValueOrDefault(ShellPage.Tokens) is TokensPage tokens) tokens.Stop();
            ViewModel.Dispose();
        };
    }

    public ShellViewModel ViewModel { get; }
    UiStrings Strings => ViewModel.Strings;
    TasksViewModel Tasks => ViewModel.Tasks;

    /// <summary>Brings the window to the front on the given page.</summary>
    public void Open(ShellPage page)
    {
        ViewModel.Open();
        Select(page);
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        if (!AppWindow.IsVisible) ForgetPointer();
        // The request usually comes from the tray or a pet, and neither belongs to an active window. Coming to the
        // front before being activated keeps TitleBar from staying dimmed (microsoft-ui-xaml#12359).
        AppWindow.Show(activateWindow: false);
        PInvoke.SetForegroundWindow((HWND)this.Handle());
        Activate();
    }

    /// <summary>
    /// Mica on Windows 11, acrylic on Windows 10. Both turn into a plain colour by themselves while the window is
    /// inactive and when the user has switched transparency off.
    /// </summary>
    internal void UseMaterial(bool hasMica, bool hasAcrylic)
    {
        if (!hasMica && !hasAcrylic) return;
        SystemBackdrop = hasMica ? new MicaBackdrop() : new DesktopAcrylicBackdrop();
        Root.Background = null;
        if (!hasMica) Navigation.Resources.MergedDictionaries.Add(new() { Source = new("ms-appx:///Shell/AcrylicPages.xaml") });
    }

    void Select(ShellPage page)
    {
        var item = ItemOf(page);
        if (item.IsSelected) Show(page);
        else Navigation.SelectedItem = item;
    }

    /// <summary>
    /// The close button that hid the window would still be red when it comes back (microsoft-ui-xaml#12232).
    /// Telling it that the pointer is elsewhere clears that.
    /// </summary>
    void ForgetPointer()
    {
        PInvoke.GetCursorPos(out var pointer);
        PInvoke.SendMessage((HWND)this.Handle(), PInvoke.WM_NCMOUSEMOVE, PInvoke.HTNOWHERE, (pointer.Y << 16) | (pointer.X & 0xFFFF));
    }

    void Leave()
    {
        dialogs.Dismiss();
        AppWindow.Hide();
        // Unloading the page stops its animation and releases the pictures.
        Navigation.Content = null;
        ViewModel.Close();
    }

    void OnPaneToggleRequested(TitleBar sender, object args) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    void NameTitleBarParts()
    {
        // AutoSuggestBox hands its name to the text box inside, which gets the focus, only once.
        if (SearchBox.FindDescendant<TextBox>() is { } box) AutomationProperties.SetName(box, Strings.Get("Shell_Search"));
        // TitleBar names the menu button in the language of Windows, which need not be At-Pet's.
        if (Caption.FindDescendant("PART_PaneToggleButton") is not { } button) return;
        string name = Strings.Get("Shell_Navigation");
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }

    /// <summary>
    /// TitleBar takes the width of the system's buttons for device-independent pixels, although it is in physical
    /// ones, and never updates it. At 200% that keeps twice the room free.
    /// </summary>
    void LeaveRoomForButtons()
    {
        if (VisualTreeHelper.GetChildrenCount(Caption) == 0 || VisualTreeHelper.GetChild(Caption, 0) is not Grid { ColumnDefinitions: [.., var last] }) return;
        double width = AppWindow.TitleBar.RightInset / this.Scale();
        if (last.Width.Value != width) last.Width = new(width);
    }

    void OnSearchRequested(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Programmatic);
        // So that typing replaces what an earlier search left there.
        SearchBox.FindDescendant<TextBox>()?.SelectAll();
    }

    void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) sender.ItemsSource = ViewModel.Search(sender.Text);
    }

    void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var result = args.ChosenSuggestion as SearchResult ?? ViewModel.Search(args.QueryText).FirstOrDefault();
        if (result == null) return;
        if (result.Page is not { } page)
        {
            sender.Announce(result.Name);
            return;
        }
        sender.Text = "";
        sender.ItemsSource = null;
        Select(page);
        if (result.Pet is { } pet) ViewModel.Pets.Selected = pet;
        // A page that has just been put in place still has to be laid out.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => DispatcherUiThread.Current.Run(() =>
        {
            if (pages[page] is PetsPage pets) pets.FocusSelected();
            else pages[page].RevealSetting(result.Name);
        }));
    }

    void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        foreach (var page in Enum.GetValues<ShellPage>())
            if (ItemOf(page).IsSelected) Show(page);
    }

    void Show(ShellPage page)
    {
        if (!pages.TryGetValue(page, out var content)) pages.Add(page, content = Create(page));
        Navigation.Content = content;
    }

    UserControl Create(ShellPage page) => page switch
    {
        ShellPage.Pets => new PetsPage(ViewModel.Pets),
        ShellPage.Agents => new AgentsPage(ViewModel.Agents),
        ShellPage.Tasks => new TasksPage(ViewModel.Tasks, () => Open(ShellPage.Agents)),
        ShellPage.Tokens => new TokensPage(Strings, dialogs),
        ShellPage.Plugins => new PluginsPage(ViewModel.Agents),
        _ => new GeneralPage(ViewModel.General)
    };

    NavigationViewItem ItemOf(ShellPage page) => page switch
    {
        ShellPage.Pets => PetsItem,
        ShellPage.Agents => AgentsItem,
        ShellPage.Tasks => TasksItem,
        ShellPage.Tokens => TokensItem,
        ShellPage.Plugins => PluginsItem,
        _ => GeneralItem
    };

    void PlaceInCentre()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = this.Scale();
        int width = Math.Min(area.Width, (int)(InitialWidth * scale)), height = Math.Min(area.Height, (int)(InitialHeight * scale));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    /// <summary>In physical pixels, so it changes with the display the window is on.</summary>
    void LimitSize()
    {
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        double scale = this.Scale();
        (int width, int height) = ((int)(SmallestWidth * scale), (int)(SmallestHeight * scale));
        if (presenter.PreferredMinimumWidth == width) return;
        (presenter.PreferredMinimumWidth, presenter.PreferredMinimumHeight) = (width, height);
    }
}
