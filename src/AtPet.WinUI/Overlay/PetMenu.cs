using AtPet.Companion;
using AtPet.Companion.Stage;
using AtPet.Core;
using AtPet.Core.Pets;
using AtPet.WinUI.Interop;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtPet.WinUI.Overlay;

/// <summary>The menu of the pets and the tray icon. One for the whole app; dispose it on exit.</summary>
internal sealed partial class PetMenu : IDisposable
{
    readonly CompanionHost host;
    readonly IShell shell;
    readonly MusicBounce music;
    readonly Window anchor = new() { Content = new Grid() };
    readonly HWND handle;
    MenuFlyout? open;
    StagePet? holding;
    HWND activeBefore;
    bool isDisposed;

    // A pet window never gets focus, and without focus a menu can neither see Esc nor notice a click
    // elsewhere. The menu therefore opens from an invisible window of its own.
    public PetMenu(CompanionHost host, IShell shell, MusicBounce music)
    {
        (this.host, this.shell) = (host, shell);
        this.music = music;
        handle = (HWND)anchor.Handle();
        anchor.Title = host.Texts["App_Name"];
        anchor.FollowTheme(host.Settings, hasTitleBar: false);
        OverlayChrome.Apply(anchor, takesFocus: true);
        // Alt+F4 goes to this window while the menu is open, but it is needed again until Dispose.
        anchor.AppWindow.Closing += (_, e) => DispatcherUiThread.Current.Run(() =>
        {
            e.Cancel = true;
            // Without a menu, only taskkill and the like can reach this window, for example while the pets are hidden.
            if (open == null) DispatcherUiThread.Current.Post(shell.Quit);
            else Close();
        });
        anchor.Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) Close();
        };
    }

    /// <param name="at">Screen position in physical pixels.</param>
    public void Open(StagePet pet, PixelPoint at)
    {
        Close();
        holding = pet;
        pet.Actor.Paused = true;

        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        // WinUI picks touch spacing whenever the last click went to another window, which is always the case here.
        var spacing = (Thickness)Application.Current.Resources["MenuFlyoutItemThemePaddingNarrow"];
        foreach (var item in pet.Role == PetRole.Main ? MainItems(pet) : OtherItems(pet))
        {
            if (item is not MenuFlyoutSeparator) item.Padding = spacing;
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) =>
        {
            if (open == menu) Close();
        };
        open = menu;

        activeBefore = PInvoke.GetForegroundWindow();
        PInvoke.SetWindowPos(handle, HWND.HWND_TOPMOST, at.X, at.Y, 1, 1, SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
        PInvoke.SetForegroundWindow(handle);
        var root = (FrameworkElement)anchor.Content;
        if (root.IsLoaded) Show();
        else root.Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= OnLoaded;
            if (open == menu) Show();
        }
        void Show() => menu.ShowAt(root, new FlyoutShowOptions { Position = new(0, 0), Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
    }

    public void Close()
    {
        LetGo();
        GiveFocusBack();
    }

    public void Dispose()
    {
        Close();
        isDisposed = true;
        anchor.Close();
    }

    /// <summary>Lets go of the pet before the action, so that the action finds it able to move.</summary>
    void Run(Action action)
    {
        LetGo();
        action();
        GiveFocusBack();
    }

    void LetGo()
    {
        holding?.Actor.Paused = false;
        holding = null;
        var menu = open;
        open = null;
        menu?.Hide();
    }

    // Left to itself, Windows would bring up another At-Pet window instead of what the user was working in.
    void GiveFocusBack()
    {
        // The action was to quit.
        if (isDisposed) return;
        if (PInvoke.GetForegroundWindow() == handle) PInvoke.SetForegroundWindow(activeBefore);
        anchor.AppWindow.Hide();
    }

    IEnumerable<MenuFlyoutItemBase> MainItems(StagePet pet)
    {
        var (stage, settings) = (host.Stage, host.Settings);
        yield return Command("Menu_Settings", () => shell.Open(ShellPage.Pets));
        yield return Command("Menu_Tasks", () => shell.Open(ShellPage.Tasks));
        yield return Command("Menu_Agents", () => shell.Open(ShellPage.Agents));
        yield return new MenuFlyoutSeparator();
        yield return PetChoices(pet);
        yield return SummonOrDismiss();
        yield return Toggle("Menu_Roam", settings.Current.FreeMovement, on => settings.Update(s => s with { FreeMovement = on }));
        yield return Toggle("Menu_Gravity", settings.Current.Gravity, on => settings.Update(s => s with { Gravity = on }));
        var bounce = Toggle("Menu_MusicBounce", music.Enabled, music.SetEnabled);
        if (music.Current is { } beat) bounce.Text += $" · {beat.Bpm} BPM";
        yield return bounce;
        yield return new MenuFlyoutSeparator();
        yield return SleepOrWake(pet);
        yield return Command("Menu_Recall", stage.Recall);
        yield return Command(stage.IsHidden ? "Menu_Show" : "Menu_Hide", stage.ToggleHidden);
        yield return new MenuFlyoutSeparator();
        yield return Command("Menu_Quit", shell.Quit);
    }

    IEnumerable<MenuFlyoutItemBase> OtherItems(StagePet pet)
    {
        yield return Command("Menu_Settings", () => shell.Open(ShellPage.Pets));
        yield return Command("Menu_Tasks", () => shell.Open(ShellPage.Tasks));
        yield return Command("Menu_Agents", () => shell.Open(ShellPage.Agents));
        yield return new MenuFlyoutSeparator();
        yield return SleepOrWake(pet);
        if (pet.Role == PetRole.Summoned) yield return SummonOrDismiss();
    }

    MenuFlyoutItem SleepOrWake(StagePet pet) =>
        Command(pet.Actor.IsSleeping ? "Menu_Wake" : "Menu_Sleep", pet.Actor.ToggleSleep);

    MenuFlyoutItem SummonOrDismiss() => host.Stage.HasSummoned
        ? Command("Menu_DismissAll", host.Stage.DismissSummoned)
        : Command("Menu_SummonAll", host.Stage.SummonAll);

    MenuFlyoutSubItem PetChoices(StagePet pet)
    {
        var choices = new MenuFlyoutSubItem { Text = host.Texts["Menu_SwitchPet"] };
        foreach (var entry in ListPets())
        {
            var choice = new RadioMenuFlyoutItem { Text = entry.DisplayName, IsChecked = entry.Id == pet.Actor.Pet.Id };
            choice.Click += (_, _) => Run(() => host.Stage.SelectPet(entry.Id));
            choices.Items.Add(choice);
        }
        choices.IsEnabled = choices.Items.Count > 0;
        return choices;
    }

    IReadOnlyList<PetEntry> ListPets()
    {
        try
        {
            return host.Library.List();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    MenuFlyoutItem Command(string text, Action action)
    {
        var item = new MenuFlyoutItem { Text = host.Texts[text] };
        item.Click += (_, _) => Run(action);
        return item;
    }

    ToggleMenuFlyoutItem Toggle(string text, bool isOn, Action<bool> change)
    {
        var item = new ToggleMenuFlyoutItem { Text = host.Texts[text], IsChecked = isOn };
        item.Click += (_, _) => Run(() => change(!isOn));
        return item;
    }
}
