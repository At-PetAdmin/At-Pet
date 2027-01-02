using System.Text.Json;
using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal sealed class Preferences : Window
{
    static readonly string[] PersonalityKeys = ["balanced", "lively", "quiet", "focused"];
    static readonly string[] ThemeKeys = ["system", "light", "dark"];
    static readonly string[] MaterialKeys = ["solid", "frosted", "acrylic", "mica"];

    readonly PetWindow pet;
    readonly SettingsTitleBar titleBar;
    readonly Border outerFrame;
    readonly StackPanel tabBar = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Border tabPane = new() { BorderThickness = new Thickness(1) };
    readonly Button[] tabButtons = new Button[6];
    readonly Border[] tabIndicators = new Border[6];
    readonly TextBlock[] tabLabels = new TextBlock[6];
    readonly Control[] tabPages = new Control[6];
    readonly Button closeBtn = new();
    int activeTabIndex;

    // Tab 0: Pet Library & Preview
    readonly TextBlock installedPetsLabel = new() { FontSize = 14, FontWeight = FontWeight.SemiBold };
    readonly Border petListFrame = new() { BorderThickness = new Thickness(1), Padding = new Thickness(6) };
    readonly StackPanel petListStack = new() { Spacing = 3 };
    readonly List<PetListRow> petRows = [];
    readonly List<Bitmap> portraitBitmaps = [];
    readonly TextBlock libraryStatusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false };
    readonly Button importFilesBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button importFolderBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button editJsonBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button deletePetBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    readonly TextBlock previewHeaderLabel = new() { FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox animCombo = new() { MinWidth = 158 };
    readonly Border previewPanelFrame = new() { BorderThickness = new Thickness(1), ClipToBounds = true };
    readonly PetPreviewCanvas previewCanvas = new() { MinHeight = 160 };
    readonly TextBlock fpsLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Slider fpsSlider = new() { Minimum = 1, Maximum = 30, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 5, VerticalAlignment = VerticalAlignment.Center, MinHeight = 28 };
    readonly TextBox fpsInput = new() { Width = 78, Height = 28, MinHeight = 28, Padding = new Thickness(6, 3), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, FontWeight = FontWeight.SemiBold };
    readonly ResetCircleButton resetFpsBtn;
    readonly TextBlock sizeLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Slider sizeSlider = new() { Minimum = 50, Maximum = 200, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 5, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center, MinHeight = 28 };
    readonly TextBox sizeInput = new() { Width = 78, Height = 28, MinHeight = 28, Padding = new Thickness(6, 3), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, FontWeight = FontWeight.SemiBold };
    readonly ResetCircleButton resetSizeBtn;

    readonly DisclosureArrow detailsArrow = new();
    readonly TextBlock detailsToggleLabel = new() { FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
    readonly Border detailsToggleBtn = new() { Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(6), Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Border petInfoFrame = new() { BorderThickness = new Thickness(1), Padding = new Thickness(10, 8), IsVisible = false };
    readonly SelectableTextBlock petInfoText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };

    readonly Border petQuotesFrame;
    readonly Border petQuotesBadge;
    readonly TextBlock petQuotesTitle;
    readonly TextBlock petQuotesStatusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    readonly Button importPetQuotesBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button resetPetQuotesBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    readonly TextBlock personalityLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox personalityCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button applyPetBtn = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    Pet? previewedPet;
    Bitmap? previewedSheet;
    string selectedPetId = PetLibrary.DefaultId;
    List<string> clipKeys = [];

    // Tab 1: Agent Monitoring
    readonly TextBlock agentIntroLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    readonly CheckBox agentGatewayCheck = new();
    readonly TextBlock agentEndpointBadge = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
    readonly Button scanAgentsBtn = new();
    readonly Button tokensUsageBtn = new();
    readonly TextBlock agentDiscoveryLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false };
    readonly TextBox agentSearchBox = new();
    readonly TextBlock agentSummaryLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
    readonly Button configureSelectedAgentsBtn = new();
    readonly StackPanel agentCardsPanel = new() { Spacing = 10 };
    readonly TextBlock agentSearchEmptyLabel = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(4, 8) };
    readonly List<AgentCardEntry> agentCards = [];
    readonly SelectableTextBlock agentSetupResultLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false };
    readonly CheckBox subagentPetsCheck = new();
    readonly CheckBox permissionForwardingCheck = new();
    readonly Button saveAgentsBtn = new();
    HashSet<string> detectedAgents = [];
    bool scanningAgents, agentsScannedOnce;
    List<string> bindingPetIds = [""];

    // Tab 2: General Settings
    readonly Border prefsGroupFrame;
    readonly Border prefsGroupBadge;
    readonly TextBlock prefsGroupTitle;
    readonly TextBlock languageLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox languageCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock themeLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox themeCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock materialLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Button[] materialButtons = new Button[4];
    readonly CheckBox freeMovementCheck = new();
    readonly CheckBox autoDndCheck = new();
    readonly CheckBox gravityCheck = new();
    readonly TextBlock gravityScaleLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Slider gravityScaleSlider = new() { Minimum = 0.1, Maximum = 3.0, TickFrequency = 0.1, IsSnapToTickEnabled = true, SmallChange = 0.1, VerticalAlignment = VerticalAlignment.Center, MinHeight = 28 };
    readonly TextBox gravityScaleInput = new() { Width = 78, Height = 28, MinHeight = 28, Padding = new Thickness(6, 3), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    readonly CheckBox completionSoundCheck = new();
    readonly TextBlock apiPortLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox apiPortInput = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 5 };

    readonly Border securityGroupFrame;
    readonly Border securityGroupBadge;
    readonly TextBlock securityGroupTitle;
    readonly CheckBox apiAuthCheck = new();
    readonly TextBlock apiAuthHintLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };

    readonly Border globalQuotesGroupFrame;
    readonly Border globalQuotesGroupBadge;
    readonly TextBlock globalQuotesGroupTitle;
    readonly TextBlock globalQuotesDescLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    readonly Button importGlobalQuotesBtn = new();
    readonly TextBlock globalQuotesStatusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    readonly Button applyGeneralBtn = new();
    readonly TextBlock generalStatusLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };

    // Tab 3: Tasks
    readonly TextBlock tasksNoteLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    readonly TextBlock tasksSummaryLabel = new() { FontWeight = FontWeight.SemiBold, FontSize = 13 };
    readonly Border tasksTableFrame = new() { BorderThickness = new Thickness(1), ClipToBounds = true };
    readonly Border tasksHeaderRow = new() { Padding = new Thickness(12, 8), BorderThickness = new Thickness(0, 0, 0, 1) };
    readonly TextBlock[] tasksHeaderCells = new TextBlock[5];
    readonly StackPanel tasksRowsPanel = new() { Spacing = 0 };
    readonly TextBlock tasksEmptyLabel = new() { Margin = new Thickness(14, 18), FontSize = 13 };

    // Tab 4 & 5: Updates & Chat
    readonly UpdatesTab updatesTab;
    readonly ChatSettingsTab chatTab;

    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    readonly DispatcherTimer liveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    bool syncing, dirty;
    UiPalette palette;

    sealed class PetListRow : Border
    {
        public string PetId { get; }
        public string LabelText { get; private set; }
        readonly Border indicator = new() { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2, 10, 2) };
        readonly TextBlock textBlock = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        bool selected, hovered;
        UiPalette? currentPalette;

        public PetListRow(string id, string label, IImage? icon, Action<string> onSelect)
        {
            PetId = id;
            LabelText = label;
            Padding = new Thickness(6, 7, 10, 7);
            CornerRadius = new CornerRadius(6);
            Cursor = new Cursor(StandardCursorType.Hand);
            Focusable = true;

            var row = new Grid { ColumnDefinitions = new("Auto,Auto,*") };
            Grid.SetColumn(indicator, 0);
            row.Children.Add(indicator);

            var iconHost = new Border
            {
                Width = 42,
                Height = 42,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = icon != null
                    ? new Image { Source = icon, Width = 42, Height = 42, Stretch = Stretch.Uniform }
                    : null
            };
            Grid.SetColumn(iconHost, 1);
            row.Children.Add(iconHost);

            textBlock.Text = label;
            Grid.SetColumn(textBlock, 2);
            row.Children.Add(textBlock);
            Child = row;

            PointerEntered += (_, _) => { hovered = true; RefreshVisual(); };
            PointerExited += (_, _) => { hovered = false; RefreshVisual(); };
            PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                {
                    onSelect(PetId);
                    Focus();
                    e.Handled = true;
                }
            };
        }

        public void SetSelected(bool isSelected)
        {
            selected = isSelected;
            RefreshVisual();
        }

        public void ApplyPalette(UiPalette p)
        {
            currentPalette = p;
            CornerRadius = new CornerRadius(p.ControlRadius);
            RefreshVisual();
        }

        void RefreshVisual()
        {
            if (currentPalette is not { } p) return;
            indicator.Background = selected ? new SolidColorBrush(p.Accent) : Brushes.Transparent;
            Background = selected
                ? new SolidColorBrush(p.SelectionBg)
                : hovered
                    ? new SolidColorBrush(p.Hover)
                    : Brushes.Transparent;
            textBlock.Foreground = new SolidColorBrush(selected ? p.SelectionText : p.Text);
            textBlock.FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    sealed class AgentCardEntry
    {
        public required Agent Agent { get; init; }
        public required Border Card { get; init; }
        public required CheckBox MonitorCheck { get; init; }
        public required TextBlock ConnectionLabel { get; init; }
        public required TextBlock DescriptionLabel { get; init; }
        public required ComboBox PetBindingCombo { get; init; }
        public required Button GuideButton { get; init; }
        public Button? SetupButton { get; init; }
    }

    public Preferences(PetWindow window, int initialTab = 0)
    {
        pet = window;
        palette = UiTheme.Resolve(pet.Settings);

        WindowDecorations = WindowDecorations.None;
        Width = 960;
        Height = 896;
        MinWidth = 760;
        MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var screen = Screens.ScreenFromWindow(pet) ?? Screens.Primary;
        if (screen != null)
        {
            double maxW = screen.WorkingArea.Width / screen.Scaling - 48;
            double maxH = screen.WorkingArea.Height / screen.Scaling - 48;
            if (maxW >= MinWidth) Width = Math.Min(960, maxW);
            if (maxH >= MinHeight) Height = Math.Min(896, maxH);
        }

        titleBar = new SettingsTitleBar(this);
        resetFpsBtn = new ResetCircleButton(ResetCurrentFps);
        resetSizeBtn = new ResetCircleButton(ResetCurrentSize);

        // Build all 6 tab pages
        tabPages[0] = BuildLibraryTab(out petQuotesFrame, out petQuotesBadge, out petQuotesTitle);
        tabPages[1] = BuildAgentsTab();
        tabPages[2] = BuildGeneralTab(
            out prefsGroupFrame, out prefsGroupBadge, out prefsGroupTitle,
            out securityGroupFrame, out securityGroupBadge, out securityGroupTitle,
            out globalQuotesGroupFrame, out globalQuotesGroupBadge, out globalQuotesGroupTitle);
        tabPages[3] = BuildTasksTab();
        updatesTab = new UpdatesTab(pet);
        tabPages[4] = updatesTab;
        chatTab = new ChatSettingsTab(pet, pet.ReloadOpenChats);
        tabPages[5] = chatTab;

        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            var label = new TextBlock { FontSize = 13.5, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            var indicator = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 7, 0, 0) };
            var content = new StackPanel
            {
                Children = { label, indicator }
            };
            var btn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 8, 16, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = content
            };
            btn.Click += (_, _) => SelectTab(idx);
            tabLabels[i] = label;
            tabIndicators[i] = indicator;
            tabButtons[i] = btn;
            tabBar.Children.Add(btn);
        }

        closeBtn.Click += (_, _) => Close();
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
            Children = { closeBtn }
        };

        var mainGrid = new Grid
        {
            Margin = new Thickness(18, 9, 18, 14),
            RowDefinitions = new("Auto,Auto,*,Auto"),
            RowSpacing = 8
        };
        Grid.SetRow(titleBar, 0);
        Grid.SetRow(tabBar, 1);
        Grid.SetRow(tabPane, 2);
        Grid.SetRow(footer, 3);
        mainGrid.Children.Add(titleBar);
        mainGrid.Children.Add(tabBar);
        mainGrid.Children.Add(tabPane);
        mainGrid.Children.Add(footer);

        outerFrame = new Border
        {
            BorderThickness = new Thickness(1),
            Child = mainGrid
        };
        Content = WrapWithResizeHandles(outerFrame);

        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            if (!dirty) return;
            dirty = false;
            pet.Save();
        };
        liveTimer.Tick += (_, _) =>
        {
            if (activeTabIndex == 1) UpdateAgentStatuses();
            else if (activeTabIndex == 3) RefreshTasksTable();
        };

        selectedPetId = pet.Pet.Id;
        RetranslateAll();
        LoadGeneralControls();
        RefreshPetsList(selectedPetId);
        RefreshGlobalQuoteStatus();
        RefreshAgentControls();
        RefreshTasksTable();
        ApplyPalette();
        SelectTab(initialTab);

        pet.Updated += OnExternalPetUpdated;
        Opened += (_, _) =>
        {
            liveTimer.Start();
            _ = ScanLocalAgentsAsync(silent: true);
        };
        Closed += (_, _) =>
        {
            liveTimer.Stop();
            saveTimer.Stop();
            previewCanvas.Stop();
            if (dirty)
            {
                dirty = false;
                pet.Save();
            }
            pet.Updated -= OnExternalPetUpdated;
            DisposePreviewSheet();
            DisposePortraitBitmaps();
        };
    }

    string L(string zh, string en) => pet.L(zh, en);

    Grid WrapWithResizeHandles(Control body)
    {
        var host = new Grid();
        host.Children.Add(body);

        Border Grip(WindowEdge edge, StandardCursorType cursor, HorizontalAlignment ha, VerticalAlignment va, double w = double.NaN, double h = double.NaN)
        {
            var grip = new Border
            {
                Background = Brushes.Transparent,
                Cursor = new Cursor(cursor),
                HorizontalAlignment = ha,
                VerticalAlignment = va,
                Width = w,
                Height = h
            };
            grip.PointerPressed += (_, e) =>
            {
                if (WindowState == WindowState.Normal && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
                {
                    BeginResizeDrag(edge, e);
                    e.Handled = true;
                }
            };
            return grip;
        }

        const double edge = 5, corner = 10;
        host.Children.Add(Grip(WindowEdge.North, StandardCursorType.TopSide, HorizontalAlignment.Stretch, VerticalAlignment.Top, h: edge));
        host.Children.Add(Grip(WindowEdge.South, StandardCursorType.BottomSide, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, h: edge));
        host.Children.Add(Grip(WindowEdge.West, StandardCursorType.LeftSide, HorizontalAlignment.Left, VerticalAlignment.Stretch, w: edge));
        host.Children.Add(Grip(WindowEdge.East, StandardCursorType.RightSide, HorizontalAlignment.Right, VerticalAlignment.Stretch, w: edge));
        host.Children.Add(Grip(WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Top, corner, corner));
        host.Children.Add(Grip(WindowEdge.NorthEast, StandardCursorType.TopRightCorner, HorizontalAlignment.Right, VerticalAlignment.Top, corner, corner));
        host.Children.Add(Grip(WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner));
        host.Children.Add(Grip(WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner));
        return host;
    }

    public int ActiveTabIndex => activeTabIndex;
    internal string PreviewedPetId => selectedPetId;
    internal void SelectLibraryPet(string id) => OnPetRowSelected(id);
    internal void ClickApplyActivePet() => applyPetBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    internal void SelectPreviewAnimation(string clipKey)
    {
        int idx = clipKeys.IndexOf(clipKey);
        if (idx < 0) return;
        if (animCombo.SelectedIndex == idx) OnAnimationSelected(clipKey);
        else animCombo.SelectedIndex = idx;
    }
    internal Slider PreviewFpsSlider => fpsSlider;
    internal Slider PreviewSizeSlider => sizeSlider;
    internal TextBox PreviewFpsBox => fpsInput;
    internal TextBox PreviewSizeBox => sizeInput;
    internal void TogglePetDetails()
    {
        detailsArrow.Expanded = !detailsArrow.Expanded;
        petInfoFrame.IsVisible = detailsArrow.Expanded;
    }
    internal bool IsPetDetailsExpanded => petInfoFrame.IsVisible;
    internal string PetDetailsText => petInfoText.Text ?? "";
    internal CheckBox SubagentPetsCheck => subagentPetsCheck;
    internal string? GetAgentBoundPetId(string agentKey)
    {
        var card = agentCards.FirstOrDefault(c => c.Agent.Key == agentKey);
        if (card == null || card.PetBindingCombo.SelectedIndex < 0 || card.PetBindingCombo.SelectedIndex >= bindingPetIds.Count)
            return null;
        return bindingPetIds[card.PetBindingCombo.SelectedIndex];
    }
    internal void SyncFromSettings()
    {
        RetranslateAll();
        LoadGeneralControls();
        RefreshPetsList(selectedPetId);
        RefreshGlobalQuoteStatus();
        RefreshAgentControls();
        RefreshTasksTable();
        ApplyPalette();
    }

    public void SelectTab(int index)
    {
        activeTabIndex = Math.Clamp(index, 0, tabPages.Length - 1);
        tabPane.Child = tabPages[activeTabIndex];
        StyleTabButtons();
        if (activeTabIndex == 1)
        {
            UpdateAgentStatuses();
            if (!agentsScannedOnce && !scanningAgents)
                _ = ScanLocalAgentsAsync(silent: true);
        }
        else if (activeTabIndex == 3)
        {
            RefreshTasksTable();
        }
    }

    public void ShowChatForPet(string petId)
    {
        chatTab.SelectPet(petId);
        SelectTab(5);
    }

    internal void UpdatePreview() { }

    void ScheduleSave()
    {
        dirty = true;
        saveTimer.Stop();
        saveTimer.Start();
    }

    static Bitmap? LoadUnlockedBitmap(string path)
    {
        using var stream = File.OpenRead(path);
        return new Bitmap(stream);
    }

    void DisposePreviewSheet()
    {
        previewCanvas.SetPet(null, null);
        previewedSheet?.Dispose();
        previewedSheet = null;
    }

    void DisposePortraitBitmaps()
    {
        foreach (var bmp in portraitBitmaps) bmp.Dispose();
        portraitBitmaps.Clear();
    }

    // ---------------- TAB 0: Pet Library & Preview ----------------

    Control BuildLibraryTab(out Border quotesFrame, out Border quotesBadge, out TextBlock quotesTitle)
    {
        petListFrame.Child = new ScrollViewer { Content = petListStack };
        petListStack.KeyDown += (_, e) =>
        {
            if (petRows.Count == 0) return;
            int idx = petRows.FindIndex(r => r.PetId == selectedPetId);
            if (e.Key == Key.Down && idx + 1 < petRows.Count)
            {
                OnPetRowSelected(petRows[idx + 1].PetId);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && idx > 0)
            {
                OnPetRowSelected(petRows[idx - 1].PetId);
                e.Handled = true;
            }
        };

        var importButtonsGrid = new Grid
        {
            ColumnDefinitions = new("*,*"),
            ColumnSpacing = 9
        };
        Grid.SetColumn(importFilesBtn, 0);
        Grid.SetColumn(importFolderBtn, 1);
        importButtonsGrid.Children.Add(importFilesBtn);
        importButtonsGrid.Children.Add(importFolderBtn);

        var actionButtonsGrid = new Grid
        {
            ColumnDefinitions = new("*,*"),
            ColumnSpacing = 9
        };
        Grid.SetColumn(editJsonBtn, 0);
        Grid.SetColumn(deletePetBtn, 1);
        actionButtonsGrid.Children.Add(editJsonBtn);
        actionButtonsGrid.Children.Add(deletePetBtn);

        var leftCol = new Grid
        {
            RowDefinitions = new("*,Auto,Auto,Auto"),
            RowSpacing = 9
        };
        Grid.SetRow(petListFrame, 0);
        Grid.SetRow(libraryStatusLabel, 1);
        Grid.SetRow(importButtonsGrid, 2);
        Grid.SetRow(actionButtonsGrid, 3);
        leftCol.Children.Add(petListFrame);
        leftCol.Children.Add(libraryStatusLabel);
        leftCol.Children.Add(importButtonsGrid);
        leftCol.Children.Add(actionButtonsGrid);

        var rightHeader = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 12
        };
        Grid.SetColumn(previewHeaderLabel, 0);
        Grid.SetColumn(animCombo, 1);
        rightHeader.Children.Add(previewHeaderLabel);
        rightHeader.Children.Add(animCombo);

        var controlsGrid = new Grid
        {
            Margin = new Thickness(16, 8, 12, 8),
            ColumnDefinitions = new("Auto,*,Auto,Auto"),
            RowDefinitions = new("32,32"),
            ColumnSpacing = 12,
            RowSpacing = 4
        };
        Grid.SetRow(fpsLabel, 0); Grid.SetColumn(fpsLabel, 0);
        Grid.SetRow(fpsSlider, 0); Grid.SetColumn(fpsSlider, 1);
        Grid.SetRow(fpsInput, 0); Grid.SetColumn(fpsInput, 2);
        Grid.SetRow(resetFpsBtn, 0); Grid.SetColumn(resetFpsBtn, 3);
        Grid.SetRow(sizeLabel, 1); Grid.SetColumn(sizeLabel, 0);
        Grid.SetRow(sizeSlider, 1); Grid.SetColumn(sizeSlider, 1);
        Grid.SetRow(sizeInput, 1); Grid.SetColumn(sizeInput, 2);
        Grid.SetRow(resetSizeBtn, 1); Grid.SetColumn(resetSizeBtn, 3);
        controlsGrid.Children.Add(fpsLabel);
        controlsGrid.Children.Add(fpsSlider);
        controlsGrid.Children.Add(fpsInput);
        controlsGrid.Children.Add(resetFpsBtn);
        controlsGrid.Children.Add(sizeLabel);
        controlsGrid.Children.Add(sizeSlider);
        controlsGrid.Children.Add(sizeInput);
        controlsGrid.Children.Add(resetSizeBtn);

        var previewPanelInner = new Grid { RowDefinitions = new("*,Auto") };
        Grid.SetRow(previewCanvas, 0);
        Grid.SetRow(controlsGrid, 1);
        previewPanelInner.Children.Add(previewCanvas);
        previewPanelInner.Children.Add(controlsGrid);
        previewPanelFrame.Child = previewPanelInner;

        detailsToggleBtn.Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { detailsArrow, detailsToggleLabel }
        };
        detailsToggleBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(detailsToggleBtn).Properties.IsLeftButtonPressed) return;
            detailsArrow.Expanded = !detailsArrow.Expanded;
            petInfoFrame.IsVisible = detailsArrow.Expanded;
            e.Handled = true;
        };
        petInfoFrame.Child = petInfoText;

        var petQuoteButtons = new Grid
        {
            ColumnDefinitions = new("*,*"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(importPetQuotesBtn, 0);
        Grid.SetColumn(resetPetQuotesBtn, 1);
        petQuoteButtons.Children.Add(importPetQuotesBtn);
        petQuoteButtons.Children.Add(resetPetQuotesBtn);

        var petQuoteBody = new StackPanel
        {
            Spacing = 10,
            Children = { petQuotesStatusLabel, petQuoteButtons }
        };
        var petQuotesCard = UiTheme.CreateGroupCard("", petQuoteBody, out quotesFrame, out quotesBadge, out quotesTitle);

        var personalityRow = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(personalityLabel, 0);
        Grid.SetColumn(personalityCombo, 1);
        personalityRow.Children.Add(personalityLabel);
        personalityRow.Children.Add(personalityCombo);

        var rightCol = new Grid
        {
            RowDefinitions = new("*,Auto,Auto,Auto,Auto,Auto"),
            RowSpacing = 9
        };
        Grid.SetRow(previewPanelFrame, 0);
        Grid.SetRow(detailsToggleBtn, 1);
        Grid.SetRow(petInfoFrame, 2);
        Grid.SetRow(petQuotesCard, 3);
        Grid.SetRow(personalityRow, 4);
        Grid.SetRow(applyPetBtn, 5);
        rightCol.Children.Add(previewPanelFrame);
        rightCol.Children.Add(detailsToggleBtn);
        rightCol.Children.Add(petInfoFrame);
        rightCol.Children.Add(petQuotesCard);
        rightCol.Children.Add(personalityRow);
        rightCol.Children.Add(applyPetBtn);

        var page = new Grid
        {
            Margin = new Thickness(16),
            ColumnDefinitions = new("2*,3*"),
            RowDefinitions = new("Auto,*"),
            ColumnSpacing = 20,
            RowSpacing = 10
        };
        Grid.SetRow(installedPetsLabel, 0); Grid.SetColumn(installedPetsLabel, 0);
        Grid.SetRow(leftCol, 1); Grid.SetColumn(leftCol, 0);
        Grid.SetRow(rightHeader, 0); Grid.SetColumn(rightHeader, 1);
        var previewScroll = new ScrollViewer { Content = rightCol };
        Grid.SetRow(previewScroll, 1); Grid.SetColumn(previewScroll, 1);
        page.Children.Add(installedPetsLabel);
        page.Children.Add(leftCol);
        page.Children.Add(rightHeader);
        page.Children.Add(previewScroll);

        WireLibraryEvents();
        return page;
    }

    static int? ParseLeadingInt(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string digits = new(raw.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out int n) ? n : null;
    }

    string FormatFpsText(int fps) => pet.Chinese ? $"{fps} 帧/秒" : $"{fps} fps";

    void WireLibraryEvents()
    {
        animCombo.SelectionChanged += (_, _) =>
        {
            if (syncing || animCombo.SelectedIndex < 0 || animCombo.SelectedIndex >= clipKeys.Count) return;
            OnAnimationSelected(clipKeys[animCombo.SelectedIndex]);
        };

        fpsSlider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            ApplyFpsValue((int)Math.Round(fpsSlider.Value));
        };
        fpsInput.LostFocus += (_, _) => CommitFpsInput();
        fpsInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) { CommitFpsInput(); e.Handled = true; } };

        sizeSlider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            ApplySizeValue((int)Math.Round(sizeSlider.Value));
        };
        sizeInput.LostFocus += (_, _) => CommitSizeInput();
        sizeInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) { CommitSizeInput(); e.Handled = true; } };

        personalityCombo.SelectionChanged += (_, _) =>
        {
            if (syncing || personalityCombo.SelectedIndex < 0 || personalityCombo.SelectedIndex >= PersonalityKeys.Length) return;
            string pKey = PersonalityKeys[personalityCombo.SelectedIndex];
            if (pKey == "balanced") pet.Settings.Personalities.Remove(selectedPetId);
            else pet.Settings.Personalities[selectedPetId] = pKey;
            pet.Save();
        };

        applyPetBtn.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(selectedPetId)) return;
            if (pet.SelectPet(selectedPetId))
            {
                string label = petRows.FirstOrDefault(r => r.PetId == selectedPetId)?.LabelText ?? selectedPetId;
                ShowLibraryNotice(L($"已成功切换为 {label}！", $"Successfully switched to {label}!"), isError: false);
            }
            else
            {
                ShowLibraryNotice(L("资源无效，已保留原来的桌宠。", "Invalid resource. Kept the previous pet."), isError: true);
            }
        };

        importFolderBtn.Click += async (_, _) =>
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = L("导入桌宠文件夹", "Import a pet folder"),
                AllowMultiple = false
            });
            var dir = picked.FirstOrDefault()?.TryGetLocalPath();
            if (dir == null) return;
            try
            {
                string id = pet.Library.ImportFolder(dir, Sprite.Dimensions);
                pet.SelectPet(id);
                RefreshPetsList(id);
                ShowLibraryNotice(L($"已导入并启用：{id}", $"Imported and activated: {id}"), isError: false);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ShowLibraryNotice(L("导入失败：", "Import failed: ") + ex.Message, isError: true);
            }
        };

        importFilesBtn.Click += async (_, _) =>
        {
            var jsonPicked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = L("选择 pet.json", "Select pet.json"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            var jsonPath = jsonPicked.FirstOrDefault()?.TryGetLocalPath();
            if (jsonPath == null) return;
            var imgPicked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = L("选择精灵图", "Select spritesheet"),
                AllowMultiple = false,
                FileTypeFilter = [FilePickerFileTypes.ImageAll]
            });
            var imgPath = imgPicked.FirstOrDefault()?.TryGetLocalPath();
            if (imgPath == null) return;
            try
            {
                string id = pet.Library.ImportFiles(jsonPath, imgPath, Sprite.Dimensions);
                pet.SelectPet(id);
                RefreshPetsList(id);
                ShowLibraryNotice(L($"已导入并启用：{id}", $"Imported and activated: {id}"), isError: false);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ShowLibraryNotice(L("导入失败：", "Import failed: ") + ex.Message, isError: true);
            }
        };

        editJsonBtn.Click += (_, _) =>
        {
            if (PetLibrary.IsBundled(selectedPetId)) return;
            var editor = new PetEditorWindow(pet, selectedPetId, () =>
            {
                if (pet.Pet.Id == selectedPetId) pet.ReloadCurrentPet();
                RefreshPetsList(selectedPetId);
                ShowLibraryNotice(L("已保存 pet.json，桌宠会自动重新加载。",
                    "Saved pet.json. The pet reloads automatically."), isError: false);
            });
            editor.Show(this);
        };

        deletePetBtn.Click += async (_, _) =>
        {
            string id = selectedPetId;
            if (PetLibrary.IsBundled(id)) return;
            string label = petRows.FirstOrDefault(r => r.PetId == id)?.LabelText ?? id;
            bool ok = await ConfirmWindow.AskAsync(this, pet,
                L("删除桌宠", "Delete pet"),
                L($"确定从桌宠库中删除 {label} 吗？此操作无法撤销。",
                  $"Remove {label} from your pet library? This cannot be undone."),
                L("删除桌宠", "Delete Pet"),
                isDanger: true);
            if (!ok) return;

            DisposePreviewSheet();
            bool wasActive = pet.Pet.Id == id;
            if (pet.Library.DeletePet(id))
            {
                if (wasActive) pet.SelectOrFallback(PetLibrary.DefaultId);
                RefreshPetsList(pet.Pet.Id);
                ShowLibraryNotice(L($"已删除桌宠：{id}", $"Deleted pet: {id}"), isError: false);
            }
            else
            {
                LoadSelectedPetIntoPreview(id);
                ShowLibraryNotice(L("无法删除该桌宠。", "Could not delete pet."), isError: true);
            }
        };

        importPetQuotesBtn.Click += async (_, _) => await PickAndImportQuotesAsync(selectedPetId);
        resetPetQuotesBtn.Click += (_, _) =>
        {
            if (pet.Library.ResetPetQuotes(selectedPetId))
            {
                if (pet.Pet.Id == selectedPetId) pet.ReloadCurrentPet();
                RefreshPetQuoteStatus();
                ShowLibraryNotice(L("已恢复使用全局语录。", "Restored global quotes."), isError: false);
            }
        };
    }

    async Task PickAndImportQuotesAsync(string? targetPetId)
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = targetPetId != null ? L("导入独立语录", "Import pet quotes") : L("导入语录包", "Import quote pack"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        var file = picked.FirstOrDefault()?.TryGetLocalPath();
        if (file == null) return;
        try
        {
            pet.Library.ImportQuotePack(file, targetPetId);
            pet.ReloadCurrentPet();
            if (targetPetId != null)
            {
                RefreshPetQuoteStatus();
                ShowLibraryNotice(L("独立语录包已导入并生效。", "Pet quote pack imported."), isError: false);
            }
            else
            {
                RefreshGlobalQuoteStatus();
                generalStatusLabel.Foreground = new SolidColorBrush(palette.StatusOk);
                generalStatusLabel.Text = L("语录包已导入。", "Quote pack imported.");
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            if (targetPetId != null)
                ShowLibraryNotice(L("语录包导入失败：", "Quote pack import failed: ") + ex.Message, isError: true);
            else
            {
                generalStatusLabel.Foreground = new SolidColorBrush(palette.StatusError);
                generalStatusLabel.Text = L("语录包导入失败：", "Quote pack import failed: ") + ex.Message;
            }
        }
    }

    void ShowLibraryNotice(string message, bool isError)
    {
        libraryStatusLabel.Foreground = new SolidColorBrush(isError ? palette.StatusError : palette.StatusOk);
        libraryStatusLabel.Text = message;
        libraryStatusLabel.IsVisible = true;
    }

    void CommitFpsInput()
    {
        if (previewedPet == null || animCombo.SelectedIndex < 0 || animCombo.SelectedIndex >= clipKeys.Count) return;
        var clip = previewedPet.Clips[clipKeys[animCombo.SelectedIndex]];
        int current = pet.Settings.Fps(selectedPetId, clip);
        int next = Math.Clamp(ParseLeadingInt(fpsInput.Text) ?? current, 1, 30);
        ApplyFpsValue(next);
    }

    void CommitSizeInput()
    {
        int current = pet.Settings.Size(selectedPetId);
        int next = Math.Clamp(ParseLeadingInt(sizeInput.Text) ?? current, 50, 200);
        ApplySizeValue(next);
    }

    void ApplyFpsValue(int fps)
    {
        if (previewedPet == null || animCombo.SelectedIndex < 0 || animCombo.SelectedIndex >= clipKeys.Count) return;
        fps = Math.Clamp(fps, 1, 30);
        string anim = clipKeys[animCombo.SelectedIndex];
        var clip = previewedPet.Clips[anim];
        string key = DesktopSettings.Key(selectedPetId, anim);
        if (fps == clip.Fps) pet.Settings.AnimationFps.Remove(key);
        else pet.Settings.AnimationFps[key] = fps;

        syncing = true;
        fpsSlider.Value = fps;
        fpsInput.Text = FormatFpsText(fps);
        resetFpsBtn.IsEnabled = fps != clip.Fps;
        syncing = false;

        previewCanvas.SetFps(fps);
        UpdatePetInfoDetails();
        ScheduleSave();
    }

    void ApplySizeValue(int percent)
    {
        percent = Math.Clamp(percent, 50, 200);
        if (percent == 100) pet.Settings.SizePercent.Remove(selectedPetId);
        else pet.Settings.SizePercent[selectedPetId] = percent;

        syncing = true;
        sizeSlider.Value = percent;
        sizeInput.Text = $"{percent}%";
        resetSizeBtn.IsEnabled = percent != 100;
        syncing = false;

        previewCanvas.SetSizePercent(percent);
        if (pet.Pet.Id == selectedPetId) pet.ResizePet();
        ScheduleSave();
    }

    void ResetCurrentFps()
    {
        if (previewedPet == null || animCombo.SelectedIndex < 0 || animCombo.SelectedIndex >= clipKeys.Count) return;
        ApplyFpsValue(previewedPet.Clips[clipKeys[animCombo.SelectedIndex]].Fps);
        pet.Save();
    }

    void ResetCurrentSize()
    {
        ApplySizeValue(100);
        pet.Save();
    }

    string PetLibraryLabel(string id)
    {
        if (id == PetLibrary.DefaultId)
            return L($"{PetWindow.DisplayName(id)}（内置默认桌宠）", $"{PetWindow.DisplayName(id)} (Built-in Default)");
        if (PetLibrary.IsBundled(id))
            return L($"{PetWindow.DisplayName(id)}（内置）", $"{PetWindow.DisplayName(id)} (Built-in)");
        string name = pet.Library.CustomPetName(id) ?? id;
        return $"{name} ({id})";
    }

    IImage? CreatePortrait(string id)
    {
        var (spritePath, fw, fh) = pet.Library.PeekPortrait(id);
        if (spritePath == null || fw <= 0 || fh <= 0) return null;
        try
        {
            var bmp = LoadUnlockedBitmap(spritePath);
            if (bmp == null) return null;
            portraitBitmaps.Add(bmp);
            int cropW = Math.Min(fw, bmp.PixelSize.Width);
            int cropH = Math.Min(fh, bmp.PixelSize.Height);
            return new CroppedBitmap(bmp, Sprite.Viewport(id, cropW, cropH));
        }
        catch
        {
            return null;
        }
    }

    void RefreshPetsList(string? preferredId = null)
    {
        DisposePortraitBitmaps();
        petListStack.Children.Clear();
        petRows.Clear();

        var ids = pet.Ids.ToList();
        var chatEntries = new List<(string Id, string Label)>(ids.Count);
        foreach (var id in ids)
        {
            string label = PetLibraryLabel(id);
            chatEntries.Add((id, label));
            var row = new PetListRow(id, label, CreatePortrait(id), OnPetRowSelected);
            row.ApplyPalette(palette);
            petRows.Add(row);
            petListStack.Children.Add(row);
        }

        string target = preferredId != null && ids.Contains(preferredId)
            ? preferredId
            : ids.Contains(pet.Pet.Id)
                ? pet.Pet.Id
                : ids.FirstOrDefault() ?? PetLibrary.DefaultId;

        chatTab.RefreshPets(chatEntries, target);
        RefreshAgentPetCombos(chatEntries);
        OnPetRowSelected(target);
    }

    void OnExternalPetUpdated()
    {
        if (syncing) return;
        if (!petRows.Any(r => r.PetId == pet.Pet.Id) || petRows.Count != pet.Ids.Count)
            RefreshPetsList(pet.Pet.Id);
    }

    void OnPetRowSelected(string id)
    {
        selectedPetId = id;
        foreach (var row in petRows)
            row.SetSelected(row.PetId == id);

        bool custom = !PetLibrary.IsBundled(id);
        editJsonBtn.IsEnabled = custom;
        deletePetBtn.IsEnabled = custom;

        LoadSelectedPetIntoPreview(id);
        RefreshPetQuoteStatus();
    }

    void LoadSelectedPetIntoPreview(string id)
    {
        DisposePreviewSheet();
        previewedPet = null;

        try
        {
            previewedPet = pet.Library.Load(id, pet.Settings.Language, Sprite.Dimensions);
            previewedSheet = LoadUnlockedBitmap(previewedPet.Sprite);
        }
        catch
        {
            previewedPet = null;
            previewedSheet = null;
        }

        syncing = true;
        int size = pet.Settings.Size(id);
        sizeSlider.Value = size;
        sizeInput.Text = $"{size}%";
        resetSizeBtn.IsEnabled = size != 100;
        previewCanvas.SetSizePercent(size);

        string pKey = pet.Settings.Personality(id);
        personalityCombo.SelectedIndex = Math.Max(0, Array.IndexOf(PersonalityKeys, pKey));

        clipKeys = previewedPet != null ? previewedPet.Clips.Keys.ToList() : [];
        animCombo.ItemsSource = clipKeys.Select(LocalizedAnimationName).ToList();
        int defIdx = previewedPet != null ? Math.Max(0, clipKeys.IndexOf(previewedPet.Default)) : -1;
        animCombo.SelectedIndex = defIdx;
        syncing = false;

        previewCanvas.SetPet(previewedPet, previewedSheet, previewedPet?.Default);
        if (defIdx >= 0 && defIdx < clipKeys.Count)
            OnAnimationSelected(clipKeys[defIdx]);
        else
            UpdatePetInfoDetails();
    }

    void OnAnimationSelected(string animKey)
    {
        if (previewedPet == null || !previewedPet.Clips.TryGetValue(animKey, out var clip)) return;
        previewCanvas.SetAnimation(animKey);
        int fps = pet.Settings.Fps(selectedPetId, clip);

        syncing = true;
        fpsSlider.Value = fps;
        fpsInput.Text = FormatFpsText(fps);
        resetFpsBtn.IsEnabled = fps != clip.Fps;
        syncing = false;

        previewCanvas.SetFps(fps);
        if (pet.Pet.Id == selectedPetId)
            pet.Preview(animKey);
        UpdatePetInfoDetails();
    }

    void UpdatePetInfoDetails()
    {
        if (previewedPet == null)
        {
            petInfoText.Text = L("无法读取桌宠详细信息。", "Pet details are unavailable.");
            return;
        }
        string spriteFile = Path.GetFileName(previewedPet.Sprite);
        string baseInfo = L(
            $"名称：{previewedPet.Name}\nID：{previewedPet.Id}\n精灵图：{spriteFile}\n单帧尺寸：{previewedPet.Width}×{previewedPet.Height}\n默认帧率：{previewedPet.DefaultFps} 帧/秒",
            $"Name: {previewedPet.Name}\nID: {previewedPet.Id}\nSpritesheet: {spriteFile}\nCell Size: {previewedPet.Width}x{previewedPet.Height}\nDefault FPS: {previewedPet.DefaultFps}");

        if (animCombo.SelectedIndex >= 0 && animCombo.SelectedIndex < clipKeys.Count)
        {
            string animKey = clipKeys[animCombo.SelectedIndex];
            string animDisplay = LocalizedAnimationName(animKey);
            int fps = pet.Settings.Fps(selectedPetId, previewedPet.Clips[animKey]);
            baseInfo += "\n" + L(
                $"所选动画“{animDisplay}”的帧率：{fps} 帧/秒（该动画播放时生效）",
                $"Selected animation {animDisplay}: {fps} fps (used when this animation plays)");
        }
        petInfoText.Text = baseInfo;
    }

    void RefreshPetQuoteStatus()
    {
        string customPath = pet.Library.PetQuotesPath(selectedPetId);
        var (exists, count, langs) = pet.Library.InspectQuotePack(customPath);
        resetPetQuotesBtn.IsEnabled = exists;

        if (exists && count > 0)
        {
            petQuotesStatusLabel.Text = L(
                $"独立语录：{count} 条，共 {langs} 种语言。未配置的分类使用全局语录。",
                $"Pet quotes: {count} lines across {langs} languages. Missing categories use global quotes.");
        }
        else if (!exists && PetLibrary.IsBundled(selectedPetId))
        {
            var (bExists, bCount, bLangs) = pet.Library.InspectQuotePack(pet.Library.BundledQuotesPath(selectedPetId));
            petQuotesStatusLabel.Text = bExists && bCount > 0
                ? L($"内置语录：{bCount} 条，覆盖 {bLangs} 种语言。独立语录和全局语录优先使用。",
                    $"Built-in quotes: {bCount} lines across {bLangs} languages. Custom pet and global quotes take priority.")
                : L("未配置可用的独立语录，使用全局语录。",
                    "No usable pet quotes configured; global quotes are used.");
        }
        else
        {
            petQuotesStatusLabel.Text = L(
                "未配置可用的独立语录，使用全局语录。",
                "No usable pet quotes configured; global quotes are used.");
        }
    }

    string LocalizedAnimationName(string name) => pet.Chinese
        ? name switch
        {
            "idle" => "待机",
            "walk" => "走动",
            "walkLeft" or "walk_left" or "walk-left" => "向左走",
            "walkRight" or "walk_right" or "walk-right" => "向右走",
            "sleep" => "睡觉",
            "rest" => "休息",
            "thinking" => "思考",
            "work" => "工作中",
            "review" => "复核",
            "error" => "错误",
            "done" => "已完成",
            "cancelled" => "已取消",
            "tool" => "使用工具",
            "interact" => "互动",
            "permission" => "等待授权",
            "lookA" => "张望 A",
            "lookB" => "张望 B",
            _ => name
        }
        : name switch
        {
            "idle" => "Idle",
            "walk" => "Walk",
            "walkLeft" or "walk_left" or "walk-left" => "Walk left",
            "walkRight" or "walk_right" or "walk-right" => "Walk right",
            "sleep" => "Sleep",
            "rest" => "Rest",
            "thinking" => "Thinking",
            "work" => "Working",
            "review" => "Review",
            "error" => "Error",
            "done" => "Completed",
            "cancelled" => "Cancelled",
            "tool" => "Using tools",
            "interact" => "Interact",
            "permission" => "Permission",
            "lookA" => "Look A",
            "lookB" => "Look B",
            _ => name
        };

    // ---------------- TAB 1: Agent Monitoring ----------------

    Control BuildAgentsTab()
    {
        var setup = AgentSetup.Current();

        var gatewayRow = new Grid
        {
            ColumnDefinitions = new("*,Auto,Auto,Auto"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(agentGatewayCheck, 0);
        Grid.SetColumn(agentEndpointBadge, 1);
        Grid.SetColumn(scanAgentsBtn, 2);
        Grid.SetColumn(tokensUsageBtn, 3);
        gatewayRow.Children.Add(agentGatewayCheck);
        gatewayRow.Children.Add(agentEndpointBadge);
        gatewayRow.Children.Add(scanAgentsBtn);
        gatewayRow.Children.Add(tokensUsageBtn);

        var toolbar = new Grid
        {
            ColumnDefinitions = new("*,Auto,Auto"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(agentSearchBox, 0);
        Grid.SetColumn(agentSummaryLabel, 1);
        Grid.SetColumn(configureSelectedAgentsBtn, 2);
        toolbar.Children.Add(agentSearchBox);
        toolbar.Children.Add(agentSummaryLabel);
        toolbar.Children.Add(configureSelectedAgentsBtn);

        foreach (var agent in Agent.All)
        {
            var chk = new CheckBox { Content = agent.DisplayName, FontWeight = FontWeight.SemiBold };
            var connLabel = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            var header = new DockPanel();
            DockPanel.SetDock(connLabel, Dock.Right);
            header.Children.Add(connLabel);
            header.Children.Add(chk);

            var desc = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            var binding = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            var guideBtn = new Button();
            Button? setupBtn = setup.Target(agent.Key) != null ? new Button() : null;

            var actions = new Grid
            {
                ColumnDefinitions = setupBtn != null ? new("*,Auto,Auto") : new("*,Auto"),
                ColumnSpacing = 8
            };
            Grid.SetColumn(binding, 0);
            Grid.SetColumn(guideBtn, 1);
            actions.Children.Add(binding);
            actions.Children.Add(guideBtn);
            if (setupBtn != null)
            {
                Grid.SetColumn(setupBtn, 2);
                actions.Children.Add(setupBtn);
            }

            var cardBody = new StackPanel
            {
                Spacing = 8,
                Children = { header, desc, actions }
            };
            var card = new Border
            {
                Padding = new Thickness(14, 11),
                BorderThickness = new Thickness(1),
                Child = cardBody
            };

            var entry = new AgentCardEntry
            {
                Agent = agent,
                Card = card,
                MonitorCheck = chk,
                ConnectionLabel = connLabel,
                DescriptionLabel = desc,
                PetBindingCombo = binding,
                GuideButton = guideBtn,
                SetupButton = setupBtn
            };
            agentCards.Add(entry);
            agentCardsPanel.Children.Add(card);

            chk.IsCheckedChanged += (_, _) =>
            {
                if (syncing) return;
                bool on = chk.IsChecked == true;
                pet.Settings.MonitorAgents[agent.Key] = on;
                pet.ActiveApi?.State.SetMonitor(agent.Key, on);
                pet.Save();
                UpdateAgentSummary();
            };
            binding.SelectionChanged += (_, _) =>
            {
                if (syncing || binding.SelectedIndex < 0 || binding.SelectedIndex >= bindingPetIds.Count) return;
                string petId = bindingPetIds[binding.SelectedIndex];
                if (string.IsNullOrEmpty(petId))
                {
                    pet.Settings.AgentPets.Remove(agent.Key);
                    pet.ActiveApiOptions?.Bindings.Remove(agent.Key);
                }
                else
                {
                    pet.Settings.AgentPets[agent.Key] = petId;
                    if (pet.ActiveApiOptions != null) pet.ActiveApiOptions.Bindings[agent.Key] = petId;
                }
                pet.Save();
            };
            guideBtn.Click += (_, _) =>
            {
                int port = pet.ActiveApi?.Address.Port ?? pet.Settings.ApiPort;
                new AgentGuideWindow(pet, agent, setup.Target(agent.Key), port).ShowDialog(this);
            };
            if (setupBtn != null)
            {
                setupBtn.Click += (_, _) => ConfigureAgents([agent]);
            }
        }
        agentCardsPanel.Children.Add(agentSearchEmptyLabel);

        var scroll = new ScrollViewer { Content = agentCardsPanel };

        var bottomRow = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 12
        };
        var bottomChecks = new StackPanel
        {
            Spacing = 6,
            Children = { subagentPetsCheck, permissionForwardingCheck }
        };
        Grid.SetColumn(bottomChecks, 0);
        Grid.SetColumn(saveAgentsBtn, 1);
        saveAgentsBtn.VerticalAlignment = VerticalAlignment.Bottom;
        bottomRow.Children.Add(bottomChecks);
        bottomRow.Children.Add(saveAgentsBtn);

        var page = new Grid
        {
            Margin = new Thickness(20, 16),
            RowDefinitions = new("Auto,Auto,Auto,Auto,*,Auto,Auto"),
            RowSpacing = 10
        };
        Grid.SetRow(agentIntroLabel, 0);
        Grid.SetRow(gatewayRow, 1);
        Grid.SetRow(agentDiscoveryLabel, 2);
        Grid.SetRow(toolbar, 3);
        Grid.SetRow(scroll, 4);
        Grid.SetRow(agentSetupResultLabel, 5);
        Grid.SetRow(bottomRow, 6);
        page.Children.Add(agentIntroLabel);
        page.Children.Add(gatewayRow);
        page.Children.Add(agentDiscoveryLabel);
        page.Children.Add(toolbar);
        page.Children.Add(scroll);
        page.Children.Add(agentSetupResultLabel);
        page.Children.Add(bottomRow);

        agentGatewayCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncing) return;
            ApplyGatewayForwarding();
        };
        permissionForwardingCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncing) return;
            ApplyGatewayForwarding();
        };
        subagentPetsCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncing) return;
            bool show = subagentPetsCheck.IsChecked == true;
            pet.Settings.ShowSubagents = show;
            if (pet.ActiveApiOptions is { } options) options.ShowSubagents = show;
            pet.Save();
        };
        scanAgentsBtn.Click += async (_, _) => await ScanLocalAgentsAsync(silent: false);
        tokensUsageBtn.Click += (_, _) => new TokensWindow(pet).ShowDialog(this);
        agentSearchBox.TextChanged += (_, _) => FilterAgentCards();
        configureSelectedAgentsBtn.Click += (_, _) =>
        {
            var targets = agentCards
                .Where(c => c.MonitorCheck.IsChecked == true && c.SetupButton != null)
                .Select(c => c.Agent)
                .ToArray();
            ConfigureAgents(targets);
        };
        saveAgentsBtn.Click += (_, _) =>
        {
            ApplyGatewayForwarding();
            pet.Save();
            agentSetupResultLabel.Foreground = new SolidColorBrush(palette.StatusOk);
            agentSetupResultLabel.Text = L("Agent 事件筛选设置已更新。", "Agent monitoring preferences have been updated.");
            agentSetupResultLabel.IsVisible = true;
        };

        return page;
    }

    void ApplyGatewayForwarding()
    {
        bool gw = agentGatewayCheck.IsChecked == true;
        bool perm = permissionForwardingCheck.IsChecked == true;
        permissionForwardingCheck.IsEnabled = gw;
        pet.Settings.AgentGateway = gw;
        pet.Settings.PermissionForwarding = perm;
        pet.ActiveApi?.State.SetForwarding(gw, perm);
        pet.Save();
    }

    void RefreshAgentControls()
    {
        syncing = true;
        bool gw = pet.ActiveApiOptions?.Enabled ?? (pet.Settings.AgentGateway ?? true);
        bool perm = pet.ActiveApiOptions?.AllowPermissions ?? (pet.Settings.PermissionForwarding ?? true);
        agentGatewayCheck.IsChecked = gw;
        permissionForwardingCheck.IsChecked = perm;
        permissionForwardingCheck.IsEnabled = gw;
        subagentPetsCheck.IsChecked = pet.Settings.ShowSubagents;

        foreach (var entry in agentCards)
        {
            bool monitored = pet.ActiveApiOptions != null
                ? !pet.ActiveApiOptions.Muted.Contains(entry.Agent.Key)
                : pet.Settings.MonitorAgents.GetValueOrDefault(entry.Agent.Key, true);
            entry.MonitorCheck.IsChecked = monitored;

            string boundPet = pet.ActiveApiOptions != null && pet.ActiveApiOptions.Bindings.TryGetValue(entry.Agent.Key, out var b)
                ? b
                : pet.Settings.AgentPets.GetValueOrDefault(entry.Agent.Key, "");
            int idx = bindingPetIds.IndexOf(boundPet);
            entry.PetBindingCombo.SelectedIndex = Math.Max(0, idx);
        }
        syncing = false;
        UpdateAgentStatuses();
        FilterAgentCards();
    }

    void RefreshAgentPetCombos(IReadOnlyList<(string Id, string Label)> entries)
    {
        syncing = true;
        bindingPetIds = entries.Select(e => e.Id).Prepend("").ToList();
        var items = entries.Select(e => e.Label).Prepend(L("使用当前桌宠", "Use current pet")).ToList();
        foreach (var card in agentCards)
        {
            card.PetBindingCombo.ItemsSource = items;
            string saved = pet.ActiveApiOptions != null && pet.ActiveApiOptions.Bindings.TryGetValue(card.Agent.Key, out var b)
                ? b
                : pet.Settings.AgentPets.GetValueOrDefault(card.Agent.Key, "");
            card.PetBindingCombo.SelectedIndex = Math.Max(0, bindingPetIds.IndexOf(saved));
        }
        syncing = false;
    }

    async Task ScanLocalAgentsAsync(bool silent)
    {
        if (scanningAgents) return;
        scanningAgents = true;
        scanAgentsBtn.IsEnabled = false;
        if (!silent)
        {
            agentDiscoveryLabel.Text = L("正在检测本机 Agent…", "Detecting local Agents…");
            agentDiscoveryLabel.IsVisible = true;
        }

        var found = await Task.Run(() =>
        {
            var set = DesktopAgents.Installed();
            foreach (var a in Agent.All)
            {
                if (AgentSetup.OnPath(a.Key)) set.Add(a.Key);
            }
            return set;
        });

        detectedAgents = found;
        scanningAgents = false;
        agentsScannedOnce = true;
        scanAgentsBtn.IsEnabled = true;

        agentDiscoveryLabel.Text = detectedAgents.Count == 0
            ? L("未检测到当前用户全局安装的 Agent（仍可手动勾选或配置）。",
                "No globally installed Agents detected for this user (manual setup remains available).")
            : L($"已检测到 {detectedAgents.Count} 款本机 Agent。",
                $"Detected {detectedAgents.Count} local Agent(s).");
        agentDiscoveryLabel.IsVisible = !silent || detectedAgents.Count > 0;

        UpdateAgentStatuses();
    }

    void UpdateAgentStatuses()
    {
        var api = pet.ActiveApi;
        var opts = pet.ActiveApiOptions;
        if (api != null)
        {
            string authText = (opts?.AuthenticationRequired ?? pet.Settings.AuthenticationRequired)
                ? L("密钥鉴权", "Key required")
                : L("免密模式", "No key");
            agentEndpointBadge.Text = $"127.0.0.1:{api.Address.Port} · {authText}";
        }
        else
        {
            agentEndpointBadge.Text = L($"端口 {pet.Settings.ApiPort}", $"Port {pet.Settings.ApiPort}");
        }

        foreach (var entry in agentCards)
        {
            bool connected = api?.State.Connected(entry.Agent.Key) == true;
            bool local = detectedAgents.Contains(entry.Agent.Key);
            string connText = connected ? L("● 已连接", "● Connected") : L("● 未连接", "● Not connected");
            if (local) connText = L("已检测 · ", "Detected · ") + connText;
            entry.ConnectionLabel.Text = connText;
            entry.ConnectionLabel.Foreground = new SolidColorBrush(
                connected ? palette.StatusOk : local ? palette.TextSecondary : palette.TextFaint);
        }
        UpdateAgentSummary();
    }

    void UpdateAgentSummary()
    {
        var api = pet.ActiveApi;
        int selected = agentCards.Count(c => c.MonitorCheck.IsChecked == true);
        int configurableSelected = agentCards.Count(c => c.MonitorCheck.IsChecked == true && c.SetupButton != null);
        int connected = api != null ? agentCards.Count(c => api.State.Connected(c.Agent.Key)) : 0;
        agentSummaryLabel.Text = L($"已选 {selected} 项 · 已连接 {connected} 项", $"{selected} selected · {connected} connected");
        configureSelectedAgentsBtn.IsEnabled = configurableSelected > 0;
    }

    void FilterAgentCards()
    {
        string query = (agentSearchBox.Text ?? "").Trim();
        string token = Agent.Token(query);
        bool anyVisible = false;
        foreach (var entry in agentCards)
        {
            bool match = query.Length == 0 ||
                entry.Agent.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (token.Length > 0 && (entry.Agent.Key.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                                      entry.Agent.Aliases.Contains(token, StringComparison.OrdinalIgnoreCase)));
            entry.Card.IsVisible = match;
            anyVisible |= match;
        }
        agentSearchEmptyLabel.IsVisible = query.Length > 0 && !anyVisible;
    }

    void ConfigureAgents(IReadOnlyList<Agent> targets)
    {
        if (targets.Count == 0) return;
        var setup = AgentSetup.Current();
        int port = pet.ActiveApi?.Address.Port ?? pet.Settings.ApiPort;
        int okCount = 0, failCount = 0;
        var details = new List<string>();

        foreach (var agent in targets)
        {
            try
            {
                var backups = setup.Configure(agent.Key, port);
                okCount++;
                string line = $"{agent.DisplayName}: {setup.Target(agent.Key)}";
                if (backups.Count > 0)
                    line += " (" + L("已备份 ", "Backup: ") + string.Join(", ", backups.Select(Path.GetFileName)) + ")";
                details.Add(line);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or
                UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                failCount++;
                details.Add($"{agent.DisplayName}: {ex.Message}");
            }
        }

        string summary = L($"已配置 {okCount} 项 · 失败 {failCount} 项。配置后请重启对应 Agent。",
            $"{okCount} configured · {failCount} failed. Restart configured Agents to apply.");
        if (details.Count > 0)
            summary += "\n" + string.Join("\n", details);
        agentSetupResultLabel.Foreground = new SolidColorBrush(failCount > 0 ? palette.StatusWarn : palette.StatusOk);
        agentSetupResultLabel.Text = summary;
        agentSetupResultLabel.IsVisible = true;
    }

    // ---------------- TAB 2: General Settings ----------------

    Control BuildGeneralTab(
        out Border prefsFrame, out Border prefsBadge, out TextBlock prefsTitle,
        out Border secFrame, out Border secBadge, out TextBlock secTitle,
        out Border quotesFrame, out Border quotesBadge, out TextBlock quotesTitle)
    {
        var materialRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Padding = new Thickness(14, 6),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                pet.Settings.Material = MaterialKeys[idx];
                pet.Save();
                ApplyPalette();
                pet.ApplyThemeToCompanions();
            };
            materialButtons[i] = btn;
            materialRow.Children.Add(btn);
        }

        var gravityRow = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 12
        };
        Grid.SetColumn(gravityScaleSlider, 0);
        Grid.SetColumn(gravityScaleInput, 1);
        gravityRow.Children.Add(gravityScaleSlider);
        gravityRow.Children.Add(gravityScaleInput);

        var form = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            RowDefinitions = new("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 16,
            RowSpacing = 9
        };
        Grid.SetRow(languageLabel, 0); Grid.SetColumn(languageLabel, 0);
        Grid.SetRow(languageCombo, 0); Grid.SetColumn(languageCombo, 1);
        Grid.SetRow(themeLabel, 1); Grid.SetColumn(themeLabel, 0);
        Grid.SetRow(themeCombo, 1); Grid.SetColumn(themeCombo, 1);
        Grid.SetRow(materialLabel, 2); Grid.SetColumn(materialLabel, 0);
        Grid.SetRow(materialRow, 2); Grid.SetColumn(materialRow, 1);
        Grid.SetRow(freeMovementCheck, 3); Grid.SetColumn(freeMovementCheck, 0); Grid.SetColumnSpan(freeMovementCheck, 2);
        Grid.SetRow(autoDndCheck, 4); Grid.SetColumn(autoDndCheck, 0); Grid.SetColumnSpan(autoDndCheck, 2);
        Grid.SetRow(gravityCheck, 5); Grid.SetColumn(gravityCheck, 0); Grid.SetColumnSpan(gravityCheck, 2);
        Grid.SetRow(gravityScaleLabel, 6); Grid.SetColumn(gravityScaleLabel, 0);
        Grid.SetRow(gravityRow, 6); Grid.SetColumn(gravityRow, 1);
        Grid.SetRow(completionSoundCheck, 7); Grid.SetColumn(completionSoundCheck, 0); Grid.SetColumnSpan(completionSoundCheck, 2);
        Grid.SetRow(apiPortLabel, 8); Grid.SetColumn(apiPortLabel, 0);
        Grid.SetRow(apiPortInput, 8); Grid.SetColumn(apiPortInput, 1);

        form.Children.Add(languageLabel);
        form.Children.Add(languageCombo);
        form.Children.Add(themeLabel);
        form.Children.Add(themeCombo);
        form.Children.Add(materialLabel);
        form.Children.Add(materialRow);
        form.Children.Add(freeMovementCheck);
        form.Children.Add(autoDndCheck);
        form.Children.Add(gravityCheck);
        form.Children.Add(gravityScaleLabel);
        form.Children.Add(gravityRow);
        form.Children.Add(completionSoundCheck);
        form.Children.Add(apiPortLabel);
        form.Children.Add(apiPortInput);

        var prefsCard = UiTheme.CreateGroupCard("", form, out prefsFrame, out prefsBadge, out prefsTitle);

        var securityBody = new StackPanel
        {
            Spacing = 6,
            Children = { apiAuthCheck, apiAuthHintLabel }
        };
        var securityCard = UiTheme.CreateGroupCard("", securityBody, out secFrame, out secBadge, out secTitle);

        var quotesBody = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                globalQuotesDescLabel,
                new StackPanel { Orientation = Orientation.Horizontal, Children = { importGlobalQuotesBtn } },
                globalQuotesStatusLabel
            }
        };
        var quotesCard = UiTheme.CreateGroupCard("", quotesBody, out quotesFrame, out quotesBadge, out quotesTitle);

        var bottomBar = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(applyGeneralBtn, Dock.Right);
        bottomBar.Children.Add(applyGeneralBtn);
        bottomBar.Children.Add(generalStatusLabel);

        var stack = new StackPanel
        {
            Margin = new Thickness(20, 12),
            Spacing = 10,
            Children = { prefsCard, securityCard, quotesCard, bottomBar }
        };

        gravityScaleSlider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            double val = Math.Round(gravityScaleSlider.Value, 2);
            syncing = true;
            gravityScaleInput.Text = $"{val:0.00}";
            syncing = false;
        };
        gravityScaleInput.LostFocus += (_, _) =>
        {
            if (double.TryParse(gravityScaleInput.Text, out double v))
            {
                v = Math.Clamp(Math.Round(v, 2), 0.1, 3.0);
                syncing = true;
                gravityScaleSlider.Value = v;
                gravityScaleInput.Text = $"{v:0.00}";
                syncing = false;
            }
            else
            {
                gravityScaleInput.Text = $"{gravityScaleSlider.Value:0.00}";
            }
        };
        importGlobalQuotesBtn.Click += async (_, _) => await PickAndImportQuotesAsync(null);
        applyGeneralBtn.Click += (_, _) => ApplyGeneralSettings();

        return new ScrollViewer { Content = stack };
    }

    void LoadGeneralControls()
    {
        syncing = true;
        languageCombo.SelectedIndex = pet.Settings.Language == "zh_CN" ? 0 : 1;
        themeCombo.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeKeys, pet.Settings.Theme));
        freeMovementCheck.IsChecked = pet.Settings.FreeMovement;
        autoDndCheck.IsChecked = pet.Settings.AutoDoNotDisturb;
        gravityCheck.IsChecked = pet.Settings.Gravity;
        gravityScaleSlider.Value = pet.Settings.GravityScale;
        gravityScaleInput.Text = $"{pet.Settings.GravityScale:0.00}";
        completionSoundCheck.IsChecked = pet.Settings.CompletionSound;
        apiPortInput.Text = pet.Settings.ApiPort.ToString();
        apiAuthCheck.IsChecked = pet.Settings.AuthenticationRequired;
        syncing = false;
    }

    void ApplyGeneralSettings()
    {
        int oldPort = pet.ActiveApi?.Address.Port ?? pet.Settings.ApiPort;
        bool oldAuth = pet.ActiveApiOptions?.AuthenticationRequired ?? pet.Settings.AuthenticationRequired;

        string newLang = languageCombo.SelectedIndex == 0 ? "zh_CN" : "en";
        bool langChanged = pet.Settings.Language != newLang;
        pet.Settings.Language = newLang;

        if (themeCombo.SelectedIndex >= 0 && themeCombo.SelectedIndex < ThemeKeys.Length)
            pet.Settings.Theme = ThemeKeys[themeCombo.SelectedIndex];

        pet.Settings.FreeMovement = freeMovementCheck.IsChecked == true;
        pet.Settings.AutoDoNotDisturb = autoDndCheck.IsChecked == true;
        pet.Settings.Gravity = gravityCheck.IsChecked == true;
        if (double.TryParse(gravityScaleInput.Text, out double gs))
            pet.Settings.GravityScale = Math.Clamp(Math.Round(gs, 2), 0.1, 3.0);
        else
            pet.Settings.GravityScale = Math.Clamp(Math.Round(gravityScaleSlider.Value, 2), 0.1, 3.0);
        pet.Settings.CompletionSound = completionSoundCheck.IsChecked == true;

        if (int.TryParse(apiPortInput.Text, out int parsedPort) && parsedPort is >= 1024 and <= 65535)
            pet.Settings.ApiPort = parsedPort;
        else
            apiPortInput.Text = pet.Settings.ApiPort.ToString();

        pet.Settings.AuthenticationRequired = apiAuthCheck.IsChecked == true;
        pet.Save();

        if (langChanged)
        {
            pet.NotifyLanguageChanged();
            RetranslateAll();
            RefreshPetsList(selectedPetId);
            RefreshGlobalQuoteStatus();
            RefreshAgentControls();
            RefreshTasksTable();
        }
        ApplyPalette();
        pet.ApplyThemeToCompanions();

        bool apiRestartNeeded = pet.Settings.ApiPort != oldPort || pet.Settings.AuthenticationRequired != oldAuth;
        generalStatusLabel.Foreground = new SolidColorBrush(palette.StatusOk);
        generalStatusLabel.Text = apiRestartNeeded
            ? L("常规设置已应用（本地 API 端口或鉴权更改将在重启 At-Pet 后生效）。",
                "General settings applied (API port/auth changes take effect after restarting At-Pet).")
            : L("常规设置已应用。", "General settings have been applied.");
    }

    void RefreshGlobalQuoteStatus()
    {
        var (exists, count, langs) = pet.Library.InspectQuotePack(pet.Library.GlobalQuotesPath);
        if (!exists)
        {
            globalQuotesStatusLabel.Text = L(
                "尚未导入语录包，当前使用每只桌宠自带的语录。",
                "No quote pack imported yet; each pet's own quotes are used.");
        }
        else if (count == 0)
        {
            globalQuotesStatusLabel.Text = L(
                "已安装的语录包中没有可用的句子。",
                "The installed quote pack has no usable quotes.");
        }
        else
        {
            globalQuotesStatusLabel.Text = L(
                $"已安装：{count} 条语录，共 {langs} 种语言。",
                $"Installed: {count} quotes across {langs} languages.");
        }
    }

    // ---------------- TAB 3: Tasks ----------------

    Control BuildTasksTab()
    {
        var headerGrid = new Grid
        {
            ColumnDefinitions = new("150,150,130,*,130"),
            ColumnSpacing = 10
        };
        for (int i = 0; i < 5; i++)
        {
            var cell = new TextBlock { FontWeight = FontWeight.SemiBold, FontSize = 12.5 };
            Grid.SetColumn(cell, i);
            tasksHeaderCells[i] = cell;
            headerGrid.Children.Add(cell);
        }
        tasksHeaderRow.Child = headerGrid;

        var tableInner = new Grid { RowDefinitions = new("Auto,*") };
        Grid.SetRow(tasksHeaderRow, 0);
        var rowsHost = new StackPanel { Children = { tasksRowsPanel, tasksEmptyLabel } };
        var scroll = new ScrollViewer { Content = rowsHost };
        Grid.SetRow(scroll, 1);
        tableInner.Children.Add(tasksHeaderRow);
        tableInner.Children.Add(scroll);
        tasksTableFrame.Child = tableInner;

        var topInfo = new DockPanel();
        DockPanel.SetDock(tasksSummaryLabel, Dock.Right);
        topInfo.Children.Add(tasksSummaryLabel);
        topInfo.Children.Add(tasksNoteLabel);

        var page = new Grid
        {
            Margin = new Thickness(20, 16),
            RowDefinitions = new("Auto,*"),
            RowSpacing = 12
        };
        Grid.SetRow(topInfo, 0);
        Grid.SetRow(tasksTableFrame, 1);
        page.Children.Add(topInfo);
        page.Children.Add(tasksTableFrame);
        return page;
    }

    internal void RefreshTasksTable()
    {
        tasksRowsPanel.Children.Clear();
        var api = pet.ActiveApi;
        if (api == null)
        {
            tasksSummaryLabel.Text = "";
            tasksEmptyLabel.Text = L("本地 API 未启动，暂无会话记录。", "Local API is not active.");
            tasksEmptyLabel.IsVisible = true;
            return;
        }

        var (sessions, pending, recent) = api.State.ReadDashboard();
        tasksSummaryLabel.Text = L(
            $"活跃 {sessions.Length}  ·  待处理 {pending.Length}  ·  近期结果 {recent.Length}",
            $"Active {sessions.Length}  ·  Pending {pending.Length}  ·  Recent {recent.Length}");

        var rows = new List<(string Agent, string Session, string Status, Color StatusColor, string Message, string Updated)>();
        var waitingKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var p in pending)
        {
            if (!string.IsNullOrEmpty(p.SessionId))
                waitingKeys.Add(Agent.Normalize(p.AgentApp) + "\x1f" + p.SessionId);
            string status = p.Animation == "permission"
                ? L("等待权限审批", "Waiting for permission")
                : L("等待回答", "Waiting for answer");
            string msg = p.Animation == "permission" && !string.IsNullOrEmpty(p.ToolName)
                ? $"{p.ToolName}: {p.Message}"
                : p.Message;
            rows.Add((p.AgentApp, p.SessionId, status, palette.StatusWarn, msg, p.UpdatedAt.LocalDateTime.ToString("MM-dd HH:mm:ss")));
        }

        foreach (var s in sessions)
        {
            if (s.Animation is "done" or "error" or "cancelled") continue;
            string key = Agent.Normalize(s.AgentApp) + "\x1f" + s.SessionId;
            if (waitingKeys.Contains(key)) continue;
            string status = LocalizedTaskStatus(s.Animation);
            if (s.ActiveToolCount > 0) status += $" ({s.ActiveToolCount})";
            rows.Add((s.AgentApp, s.SessionId, status, palette.Accent, s.Message, s.UpdatedAt.LocalDateTime.ToString("MM-dd HH:mm:ss")));
        }

        foreach (var r in recent)
        {
            Color col = r.Animation switch
            {
                "done" => palette.StatusOk,
                "error" => palette.StatusError,
                _ => palette.TextSecondary
            };
            rows.Add((r.AgentApp, r.SessionId, LocalizedTaskStatus(r.Animation), col, r.Message, r.UpdatedAt.LocalDateTime.ToString("MM-dd HH:mm:ss")));
        }

        tasksEmptyLabel.IsVisible = rows.Count == 0;
        if (rows.Count == 0)
        {
            tasksEmptyLabel.Text = L("暂无活跃会话或完成记录。", "No active sessions or results yet.");
            return;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var rowGrid = new Grid
            {
                ColumnDefinitions = new("150,150,130,*,130"),
                ColumnSpacing = 10
            };
            TextBlock Cell(string text, int col, Color color, FontWeight weight = FontWeight.Normal)
            {
                var tb = new TextBlock
                {
                    Text = text,
                    Foreground = new SolidColorBrush(color),
                    FontWeight = weight,
                    FontSize = 12.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (!string.IsNullOrEmpty(text)) ToolTip.SetTip(tb, text);
                Grid.SetColumn(tb, col);
                return tb;
            }

            rowGrid.Children.Add(Cell(r.Agent, 0, palette.Text, FontWeight.Medium));
            rowGrid.Children.Add(Cell(r.Session, 1, palette.TextSecondary));
            rowGrid.Children.Add(Cell(r.Status, 2, r.StatusColor, FontWeight.SemiBold));
            rowGrid.Children.Add(Cell(r.Message, 3, palette.Text));
            rowGrid.Children.Add(Cell(r.Updated, 4, palette.TextFaint));

            tasksRowsPanel.Children.Add(new Border
            {
                Padding = new Thickness(12, 8),
                BorderBrush = new SolidColorBrush(palette.Border),
                BorderThickness = new Thickness(0, 0, 0, i + 1 < rows.Count ? 1 : 0),
                Background = i % 2 == 1 ? new SolidColorBrush(Color.FromArgb(14, palette.Text.R, palette.Text.G, palette.Text.B)) : Brushes.Transparent,
                Child = rowGrid
            });
        }
    }

    string LocalizedTaskStatus(string status) => status switch
    {
        "thinking" => L("思考", "Thinking"),
        "tool" => L("使用工具", "Using tools"),
        "work" => L("工作中", "Working"),
        "review" => L("复核", "Review"),
        "done" => L("已完成", "Completed"),
        "error" => L("错误", "Error"),
        "cancelled" => L("已取消", "Cancelled"),
        "permission" => L("等待权限审批", "Waiting for permission"),
        "question" => L("等待回答", "Waiting for answer"),
        _ => status
    };

    // ---------------- Translation & Styling ----------------

    void RetranslateAll()
    {
        syncing = true;
        Title = L("At-Pet 设置与桌宠库", "At-Pet Settings & Library");
        tabLabels[0].Text = L("桌宠库与预览", "Pet Library & Preview");
        tabLabels[1].Text = L("Agent 事件接入", "Agent Monitoring");
        tabLabels[2].Text = L("常规设置", "General Settings");
        tabLabels[3].Text = L("任务面板", "Tasks");
        tabLabels[4].Text = L("获取更新", "Get updates");
        tabLabels[5].Text = L("桌宠对话", "Pet Chat");
        closeBtn.Content = L("关闭", "Close");

        // Tab 0
        installedPetsLabel.Text = L("已安装的桌宠：", "Installed Pets:");
        importFilesBtn.Content = L("导入配置和精灵图…", "Import Config + Sheet…");
        importFolderBtn.Content = L("导入文件夹…", "Import Folder…");
        editJsonBtn.Content = L("编辑 pet.json…", "Edit pet.json…");
        deletePetBtn.Content = L("删除桌宠", "Delete Pet");
        previewHeaderLabel.Text = L("动作预览", "Animation preview");
        fpsLabel.Text = L("播放帧率", "Frame rate");
        sizeLabel.Text = L("桌宠大小", "Pet size");
        string fpsTip = L("正在播放的对应动画会立即更新；其他动画将在下次播放时使用此帧率。",
            "The matching live animation updates immediately; other animations use this rate when they next play.");
        ToolTip.SetTip(fpsSlider, fpsTip);
        ToolTip.SetTip(fpsInput, fpsTip);
        ToolTip.SetTip(resetFpsBtn, L("恢复当前动作的默认帧率", "Restore the default frame rate for this animation"));
        ToolTip.SetTip(resetSizeBtn, L("恢复原大小", "Reset size"));
        detailsToggleLabel.Text = L("桌宠信息", "Pet details");
        petQuotesTitle.Text = L("独立语录", "Pet Quotes");
        importPetQuotesBtn.Content = L("导入独立语录…", "Import pet quotes…");
        resetPetQuotesBtn.Content = L("使用全局语录", "Use global quotes");
        personalityLabel.Text = L("性格：", "Personality:");
        int savedPersonality = personalityCombo.SelectedIndex;
        personalityCombo.ItemsSource = new[]
        {
            L("均衡", "Balanced"),
            L("活泼", "Lively"),
            L("安静", "Quiet"),
            L("认真", "Focused")
        };
        personalityCombo.SelectedIndex = savedPersonality >= 0 ? savedPersonality : 0;
        applyPetBtn.Content = L("设为当前桌宠", "Set as Current Pet");

        // Tab 1
        agentIntroLabel.Text = L(
            "勾选需要展示事件的 Agent，一键配置 hook 或按组织仓库指引安装插件。收到真实事件后会更新连接状态。",
            "Select the Agents whose events you want to show. Set up their hooks in one click, or follow the organization plugin guide. Connection status updates when real events arrive.");
        agentGatewayCheck.Content = L("启用 Agent 统一授权调度入口", "Enable unified Agent gateway");
        ToolTip.SetTip(agentGatewayCheck, L(
            "接收 Agent 事件、授权请求和提问。开关即时生效，已接收的请求仍可处理。",
            "Receive Agent events, permission requests, and questions. Changes take effect immediately. Requests already received can still be answered."));
        scanAgentsBtn.Content = L("检测本机 Agent", "Detect local Agents");
        tokensUsageBtn.Content = L("Tokens 用量…", "Tokens usage…");
        agentSearchBox.PlaceholderText = L("搜索 Agent…", "Search Agents…");
        configureSelectedAgentsBtn.Content = L("一键配置已选 Agent", "Set up selected Agents");
        agentSearchEmptyLabel.Text = L("没有匹配的 Agent。", "No Agents match your search.");
        subagentPetsCheck.Content = L("为上报事件中的每个子 Agent 会话显示单独的桌宠",
            "Show a separate pet for each subagent session reported by incoming events");
        permissionForwardingCheck.Content = L("允许权限请求转发至 At-Pet",
            "Allow permission requests to be forwarded to At-Pet");
        saveAgentsBtn.Content = L("保存事件筛选设置", "Save Event Filters");

        var setup = AgentSetup.Current();
        foreach (var entry in agentCards)
        {
            entry.DescriptionLabel.Text = entry.Agent.Key == "xiaomimimoagent"
                ? L("提供启动器 · 上报批次启动和结果", "Launcher available · Reports batch start and result")
                : setup.Target(entry.Agent.Key) != null
                    ? L("支持一键配置 · 保留原有设置并自动备份", "One-click setup available · Backups preserve existing configuration")
                    : entry.Agent.Integration == "external_required"
                        ? L("需要外部集成 · 查看兼容性指引", "External integration required · See compatibility guide")
                        : L("插件／手动接入 · 查看组织仓库安装指引", "Plugin / manual setup · See the organization installation guide");
            entry.GuideButton.Content = entry.Agent.Integration == "external_required"
                ? L("兼容性指引", "Compatibility guide")
                : L("安装指引", "Installation guide");
            if (entry.SetupButton != null)
            {
                entry.SetupButton.Content = entry.Agent.Key == "xiaomimimoagent"
                    ? L("安装启动器", "Install launcher")
                    : L("配置 hook", "Set up hooks");
            }
        }

        // Tab 2
        prefsGroupTitle.Text = L("偏好设置", "Preferences");
        languageLabel.Text = L("界面语言：", "Interface Language:");
        int savedLang = languageCombo.SelectedIndex;
        languageCombo.ItemsSource = new[] { L("简体中文", "Simplified Chinese"), L("英语", "English") };
        languageCombo.SelectedIndex = savedLang >= 0 ? savedLang : (pet.Chinese ? 0 : 1);

        themeLabel.Text = L("界面主题：", "Interface Theme:");
        int savedTheme = themeCombo.SelectedIndex;
        themeCombo.ItemsSource = new[]
        {
            L("跟随系统", "Follow System"),
            L("浅色", "Light"),
            L("深色", "Dark")
        };
        themeCombo.SelectedIndex = savedTheme >= 0 ? savedTheme : Math.Max(0, Array.IndexOf(ThemeKeys, pet.Settings.Theme));

        materialLabel.Text = L("窗口材质", "Material");
        string[] matNames =
        [
            L("纯色", "Solid"),
            L("毛玻璃", "Frosted Glass"),
            L("亚克力", "Acrylic"),
            L("云母", "Mica")
        ];
        for (int i = 0; i < 4; i++) materialButtons[i].Content = matNames[i];

        freeMovementCheck.Content = L("允许桌宠在桌面自由走动", "Allow pets to roam freely on the desktop");
        autoDndCheck.Content = L("全屏应用时自动免打扰（缩小并贴到屏幕边缘）",
            "Do not disturb automatically in full-screen apps (shrink to the screen edge)");
        gravityCheck.Content = L("启用重力（拖动桌宠后会下落）", "Enable gravity (pet falls after being dragged)");
        gravityScaleLabel.Text = L("重力系数：", "Gravity strength:");
        completionSoundCheck.Content = L("Agent 任务完成时播放提示音", "Play a sound when an Agent task completes");
        apiPortLabel.Text = L("本地 API 端口：", "Local API Port:");

        securityGroupTitle.Text = L("安全选项", "Security Options");
        apiAuthCheck.Content = L("密钥鉴权", "Require a key for the local API");
        apiAuthHintLabel.Text = L("关闭后，任何本机进程都可以免密使用本地 API。更改将在重启 At-Pet 后生效。",
            "When disabled, any local process can use the API without a key. Changes take effect after restarting At-Pet.");

        globalQuotesGroupTitle.Text = L("语录包", "Quote Pack");
        globalQuotesDescLabel.Text = L("桌宠未配置某一分类的语录时使用全局语录，按界面语言挑选句子。",
            "Global quotes are used when a pet has no quotes for a category. Lines are picked by the interface language.");
        importGlobalQuotesBtn.Content = L("导入 quotes.json…", "Import quotes.json…");
        applyGeneralBtn.Content = L("应用常规设置", "Apply General Settings");

        // Tab 3
        tasksNoteLabel.Text = L("显示当前会话及本次运行最近 50 条结果。等待中的请求需要你处理。",
            "Live sessions and the latest 50 results in this run. Waiting requests need your attention.");
        string[] headers =
        [
            "Agent",
            L("会话", "Session"),
            L("状态", "Status"),
            L("消息", "Message"),
            L("更新时间", "Updated")
        ];
        for (int i = 0; i < 5; i++) tasksHeaderCells[i].Text = headers[i];

        updatesTab.Retranslate();
        chatTab.Retranslate();
        syncing = false;
    }

    void StyleTabButtons()
    {
        bool aero = palette.Material == UiMaterial.Frosted;
        for (int i = 0; i < tabButtons.Length; i++)
        {
            bool active = i == activeTabIndex;
            tabLabels[i].Foreground = new SolidColorBrush(active ? palette.Text : palette.TextSecondary);
            if (aero)
            {
                tabButtons[i].Background = active ? new SolidColorBrush(palette.CardSurface) : Brushes.Transparent;
                tabButtons[i].BorderBrush = active ? new SolidColorBrush(palette.EdgeBorder) : Brushes.Transparent;
                tabButtons[i].BorderThickness = new Thickness(1, 1, 1, 0);
                tabButtons[i].CornerRadius = new CornerRadius(6, 6, 0, 0);
                tabIndicators[i].Background = active ? new SolidColorBrush(palette.Accent) : Brushes.Transparent;
            }
            else
            {
                tabButtons[i].Background = Brushes.Transparent;
                tabButtons[i].BorderThickness = new Thickness(0);
                tabButtons[i].CornerRadius = new CornerRadius(0);
                tabIndicators[i].Background = active ? new SolidColorBrush(palette.Accent) : Brushes.Transparent;
            }
        }
    }

    void ApplyPalette()
    {
        palette = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, palette);

        outerFrame.Background = UiTheme.WindowBackdropBrush(palette);
        outerFrame.BorderBrush = new SolidColorBrush(palette.EdgeBorder);
        outerFrame.CornerRadius = new CornerRadius(WindowState == WindowState.Maximized ? 0 : palette.Material == UiMaterial.Acrylic ? 2 : 8);

        titleBar.ApplyPalette(palette, L);
        StyleTabButtons();

        tabPane.Background = new SolidColorBrush(palette.PaneSurface);
        tabPane.BorderBrush = new SolidColorBrush(palette.EdgeBorder);
        tabPane.CornerRadius = new CornerRadius(palette.CardRadius);

        UiTheme.StyleSecondaryButton(closeBtn, palette);

        // Tab 0
        installedPetsLabel.Foreground = new SolidColorBrush(palette.Text);
        previewHeaderLabel.Foreground = new SolidColorBrush(palette.Text);
        petListFrame.Background = new SolidColorBrush(palette.CardSurface);
        petListFrame.BorderBrush = new SolidColorBrush(palette.Border);
        petListFrame.CornerRadius = new CornerRadius(palette.CardRadius);
        foreach (var row in petRows) row.ApplyPalette(palette);

        UiTheme.StyleSecondaryButton(importFilesBtn, palette);
        UiTheme.StyleSecondaryButton(importFolderBtn, palette);
        UiTheme.StyleSecondaryButton(editJsonBtn, palette);
        UiTheme.StyleDangerButton(deletePetBtn, palette);
        UiTheme.StyleInput(animCombo, palette);

        previewPanelFrame.Background = new SolidColorBrush(palette.PreviewCard);
        previewPanelFrame.BorderBrush = new SolidColorBrush(palette.Border);
        previewPanelFrame.CornerRadius = new CornerRadius(palette.CardRadius);
        previewCanvas.SetCheckerColors(palette.CheckerA, palette.CheckerB);

        fpsLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        sizeLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        UiTheme.StyleInput(fpsInput, palette);
        UiTheme.StyleInput(sizeInput, palette);
        resetFpsBtn.ApplyPalette(palette);
        resetSizeBtn.ApplyPalette(palette);

        detailsArrow.SetInk(palette.TextSecondary);
        detailsToggleLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        petInfoFrame.Background = new SolidColorBrush(palette.CardSurface);
        petInfoFrame.BorderBrush = new SolidColorBrush(palette.Border);
        petInfoFrame.CornerRadius = new CornerRadius(palette.ControlRadius);
        petInfoText.Foreground = new SolidColorBrush(palette.TextSecondary);

        UiTheme.StyleGroupCard(petQuotesFrame, petQuotesBadge, petQuotesTitle, palette);
        petQuotesStatusLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        UiTheme.StyleSecondaryButton(importPetQuotesBtn, palette);
        UiTheme.StyleSecondaryButton(resetPetQuotesBtn, palette);

        personalityLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        UiTheme.StyleInput(personalityCombo, palette);
        UiTheme.StylePrimaryButton(applyPetBtn, palette);

        // Tab 1
        agentIntroLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        agentEndpointBadge.Foreground = new SolidColorBrush(palette.Accent);
        agentDiscoveryLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        agentSummaryLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        agentSearchEmptyLabel.Foreground = new SolidColorBrush(palette.TextFaint);
        UiTheme.StyleSecondaryButton(scanAgentsBtn, palette);
        UiTheme.StyleSecondaryButton(tokensUsageBtn, palette);
        UiTheme.StyleInput(agentSearchBox, palette);
        UiTheme.StyleSecondaryButton(configureSelectedAgentsBtn, palette);
        UiTheme.StylePrimaryButton(saveAgentsBtn, palette);
        foreach (var entry in agentCards)
        {
            entry.Card.Background = new SolidColorBrush(palette.CardSurface);
            entry.Card.BorderBrush = new SolidColorBrush(palette.Border);
            entry.Card.CornerRadius = new CornerRadius(palette.CardRadius);
            entry.DescriptionLabel.Foreground = new SolidColorBrush(palette.TextFaint);
            UiTheme.StyleInput(entry.PetBindingCombo, palette);
            UiTheme.StyleSecondaryButton(entry.GuideButton, palette);
            if (entry.SetupButton != null)
                UiTheme.StyleSecondaryButton(entry.SetupButton, palette);
        }
        UpdateAgentStatuses();

        // Tab 2
        UiTheme.StyleGroupCard(prefsGroupFrame, prefsGroupBadge, prefsGroupTitle, palette);
        UiTheme.StyleGroupCard(securityGroupFrame, securityGroupBadge, securityGroupTitle, palette);
        UiTheme.StyleGroupCard(globalQuotesGroupFrame, globalQuotesGroupBadge, globalQuotesGroupTitle, palette);
        languageLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        themeLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        materialLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        gravityScaleLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        apiPortLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        apiAuthHintLabel.Foreground = new SolidColorBrush(palette.TextFaint);
        globalQuotesDescLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        globalQuotesStatusLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        UiTheme.StyleInput(languageCombo, palette);
        UiTheme.StyleInput(themeCombo, palette);
        UiTheme.StyleInput(gravityScaleInput, palette);
        UiTheme.StyleInput(apiPortInput, palette);
        UiTheme.StyleSecondaryButton(importGlobalQuotesBtn, palette);
        UiTheme.StylePrimaryButton(applyGeneralBtn, palette);

        for (int i = 0; i < 4; i++)
        {
            bool selected = MaterialKeys[i] == UiTheme.MaterialKey(palette.Material);
            if (selected) UiTheme.StylePrimaryButton(materialButtons[i], palette);
            else UiTheme.StyleSecondaryButton(materialButtons[i], palette);
            materialButtons[i].CornerRadius = new CornerRadius(15);
            materialButtons[i].Padding = new Thickness(14, 6);
        }

        // Tab 3
        tasksNoteLabel.Foreground = new SolidColorBrush(palette.TextSecondary);
        tasksSummaryLabel.Foreground = new SolidColorBrush(palette.Accent);
        tasksTableFrame.Background = new SolidColorBrush(palette.CardSurface);
        tasksTableFrame.BorderBrush = new SolidColorBrush(palette.Border);
        tasksTableFrame.CornerRadius = new CornerRadius(palette.CardRadius);
        tasksHeaderRow.Background = new SolidColorBrush(palette.SurfaceAlt);
        tasksHeaderRow.BorderBrush = new SolidColorBrush(palette.Border);
        foreach (var h in tasksHeaderCells) h.Foreground = new SolidColorBrush(palette.TextSecondary);
        tasksEmptyLabel.Foreground = new SolidColorBrush(palette.TextFaint);
        RefreshTasksTable();

        updatesTab.ApplyPalette(palette);
        chatTab.ApplyPalette(palette);
    }
}
