using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace AtPet.Desktop;

internal sealed class Preferences : Window
{
    readonly PetWindow pet;
    readonly Sprite preview = new() { Width = 170, Height = 180, VerticalAlignment = VerticalAlignment.Center };
    readonly ListBox pets = new() { Name = "Library", MinHeight = 200 };
    readonly Dictionary<string, (Pet Pet, Bitmap Sheet)> thumbnails = [];
    readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap };
    readonly ComboBox clips = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Slider size = Range(50, 200, 5);
    readonly Slider fps = Range(1, 30, 1);
    readonly Slider gravityScale = new() { Minimum = 0.1, Maximum = 3.0, TickFrequency = 0.1, IsSnapToTickEnabled = true, SmallChange = 0.1 };
    readonly ComboBox language = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "中文", "English" } };
    readonly TextBlock sizeValue = new();
    readonly TextBlock fpsValue = new();
    readonly TextBlock gravityScaleValue = new();
    readonly TextBlock status = new() { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly Button editJson = new();
    readonly Button deletePet = new();
    readonly Avalonia.Threading.DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    bool syncing, dirty;
    List<string> ids = [];

    static Slider Range(int min, int max, int step) => new()
    {
        Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step
    };

    public Preferences(PetWindow window)
    {
        pet = window;
        string L(string zh, string en) => pet.L(zh, en);
        Title = L("At-Pet 设置与桌宠库", "At-Pet settings and library");
        Icon = new WindowIcon(Path.Combine(AppContext.BaseDirectory, "assets", "logo.png"));
        Width = 940;
        Height = 760;
        MinWidth = 720;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        static TextBlock Heading(string text) => new()
        {
            Text = text, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center
        };
        static void Place(Grid grid, Control control, int column, int row)
        {
            Grid.SetColumn(control, column);
            Grid.SetRow(control, row);
            grid.Children.Add(control);
        }
        static Button ActionButton(string label, Action action)
        {
            var button = new Button { Content = label, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Click += (_, _) => action();
            return button;
        }
        static Grid Adjust(string label, Slider slider, TextBlock value, Action restore)
        {
            var row = new Grid { ColumnDefinitions = new("88,*,64,Auto"), ColumnSpacing = 8 };
            value.VerticalAlignment = VerticalAlignment.Center;
            value.HorizontalAlignment = HorizontalAlignment.Center;
            var reset = ActionButton("↺", restore);
            ToolTip.SetTip(reset, label);
            Avalonia.Automation.AutomationProperties.SetName(reset, label);
            Place(row, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, 0, 0);
            Place(row, slider, 1, 0);
            Place(row, value, 2, 0);
            Place(row, reset, 3, 0);
            return row;
        }

        pets.ItemTemplate = new FuncDataTemplate<string>((id, _) => id == null ? null : LibraryRow(id));
        var library = new Grid { RowDefinitions = new("36,*,Auto"), RowSpacing = 10 };
        Place(library, Heading(L("已安装的桌宠", "Installed pets")), 0, 0);
        Place(library, pets, 0, 1);
        var importFolder = new Button { Content = L("导入文件夹…", "Import folder…") };
        var importFiles = new Button { Content = L("导入配置+图…", "Import files…") };
        editJson.Content = L("编辑 pet.json…", "Edit pet.json…");
        deletePet.Content = L("删除桌宠", "Delete pet");
        var actions = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,Auto"), RowSpacing = 8, ColumnSpacing = 8 };
        Button[] buttons = [importFiles, importFolder, editJson, deletePet];
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].HorizontalAlignment = HorizontalAlignment.Stretch;
            buttons[i].HorizontalContentAlignment = HorizontalAlignment.Center;
            Place(actions, buttons[i], i % 2, i / 2);
        }
        deletePet.Foreground = Brushes.IndianRed;
        Place(library, actions, 0, 2);

        fps.Name = "FrameRate";
        size.Name = "PetSize";
        var header = new Grid { ColumnDefinitions = new("*,160") };
        Place(header, Heading(L("动作预览", "Animation preview")), 0, 0);
        Place(header, clips, 1, 0);
        clips.ItemTemplate = new FuncDataTemplate<string>((name, _) => new TextBlock
        {
            Text = pet.Chinese ? name switch
            {
                "idle" => "待机", "sleep" => "睡觉", "rest" => "休息", "interact" => "互动",
                "walk" => "行走", "walkLeft" => "向左走", "walkRight" => "向右走",
                "thinking" => "思考", "work" => "工作", "review" => "检查", "done" => "完成",
                "error" => "出错", "permission" => "等待授权", "tool" => "使用工具",
                "cancelled" => "已取消", "lookA" => "张望 A", "lookB" => "张望 B", _ => name
            } : name switch
            {
                "walkLeft" => "Walk left", "walkRight" => "Walk right",
                "lookA" => "Look A", "lookB" => "Look B", _ => name
            }
        });
        var stage = new Grid { MinHeight = 218, Children = { new Checkerboard(), preview } };
        var controls = new StackPanel { Spacing = 4, Margin = new Thickness(12, 8) };
        controls.Children.Add(Adjust(L("播放帧率", "Frame rate"), fps, fpsValue, () =>
        {
            if (clips.SelectedItem is not string name) return;
            pet.Settings.AnimationFps.Remove(DesktopSettings.Key(pet.Pet.Id, name));
            RefreshValues();
            pet.Save();
        }));
        controls.Children.Add(Adjust(L("桌宠大小", "Pet size"), size, sizeValue, () =>
        {
            pet.Settings.SizePercent.Remove(pet.Pet.Id);
            RefreshValues();
            pet.ResizePet();
            pet.Save();
        }));
        var player = new Grid { RowDefinitions = new("*,Auto") };
        Place(player, stage, 0, 0);
        Place(player, controls, 0, 1);
        var right = new Grid { RowDefinitions = new("36,*,Auto,Auto"), RowSpacing = 10 };
        Place(right, header, 0, 0);
        Place(right, new Border
        {
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.Parse("#40778BA0")),
            CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = player
        }, 0, 1);
        Place(right, new Expander
        {
            Header = L("桌宠信息", "Pet details"), Content = details, HorizontalAlignment = HorizontalAlignment.Stretch
        }, 0, 2);

        var panel = new StackPanel { Spacing = 12, Width = 530, HorizontalAlignment = HorizontalAlignment.Left };
        void Toggle(string name, bool initial, Action<bool> set)
        {
            var toggle = new CheckBox { Content = name, IsChecked = initial };
            toggle.IsCheckedChanged += (_, _) =>
            {
                set(toggle.IsChecked == true);
                pet.Save();
            };
            panel.Children.Add(toggle);
        }
        Toggle(L("自由移动", "Roam freely"), pet.Settings.FreeMovement, on => pet.Settings.FreeMovement = on);
        Toggle(L("开启重力", "Gravity"), pet.Settings.Gravity, on => pet.Settings.Gravity = on);
        panel.Children.Add(Adjust(L("重力倍率", "Gravity"), gravityScale, gravityScaleValue, () => gravityScale.Value = 1));
        panel.Children.Add(Heading(L("界面语言", "Language")));
        panel.Children.Add(language);
        panel.Children.Add(Heading(L("全局语录", "Global quotes")));
        var importPetQuotes = new Button { Content = L("导入独立语录…", "Import pet quotes…") };
        var resetPetQuotes = new Button { Content = L("恢复全局语录", "Use global quotes") };
        var importGlobalQuotes = new Button { Content = L("导入全局语录…", "Import global quotes…") };
        panel.Children.Add(importGlobalQuotes);
        Place(right, new StackPanel
        {
            Spacing = 8, Children =
            {
                Heading(L("独立语录", "Pet quotes")),
                new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Children = { importPetQuotes, resetPetQuotes } }
            }
        }, 0, 3);
        var columns = new Grid { ColumnDefinitions = new("2*,3*"), ColumnSpacing = 20, MinHeight = 530 };
        Place(columns, library, 0, 0);
        Place(columns, right, 1, 0);
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { FontSize = 16, Header = L("桌宠库与预览", "Library and preview"), Content = new ScrollViewer { Content = columns } },
                new TabItem { FontSize = 16, Header = L("常规设置", "General"), Content = new ScrollViewer { Content = panel } }
            }
        };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                ActionButton(L("Agent 事件接入", "Agent connections"), pet.ShowAgents),
                ActionButton(L("任务面板", "Tasks"), pet.ShowTasks)
            }
        };
        var footer = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12 };
        var hint = new TextBlock
        {
            Text = L("选中即切换桌宠，设置自动保存。", "Selecting a pet switches immediately. Changes save automatically."),
            VerticalAlignment = VerticalAlignment.Center, Opacity = .75, TextWrapping = TextWrapping.Wrap
        };
        Place(footer, hint, 0, 0);
        Place(footer, status, 0, 0);
        Place(footer, ActionButton(L("关闭", "Close"), Close), 1, 0);
        var root = new Grid { Margin = new Thickness(18, 12), RowDefinitions = new("*,Auto"), RowSpacing = 12 };
        Place(root, tabs, 0, 0);
        Place(root, tools, 0, 0);
        Place(root, footer, 0, 1);
        Content = root;
        status.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) hint.IsVisible = !status.IsVisible;
        };

        void ShowNotice(string text, bool isError)
        {
            status.Foreground = isError ? Brushes.IndianRed : Brushes.ForestGreen;
            status.Text = text;
            status.IsVisible = true;
        }
        void ScheduleSave()
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }
        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            if (!dirty) return;
            dirty = false;
            pet.Save();
        };

        importFolder.Click += async (_, _) =>
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = L("选择包含 pet.json 的桌宠文件夹", "Select pet folder containing pet.json"),
                AllowMultiple = false
            });
            var dir = picked.FirstOrDefault()?.TryGetLocalPath();
            if (dir == null) return;
            try
            {
                string id = pet.Library.ImportFolder(dir, Sprite.Dimensions);
                pet.SelectPet(id);
                ShowNotice(L($"已导入桌宠：{id}", $"Imported pet: {id}"), false);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ShowNotice(L("导入失败：", "Import failed: ") + ex.Message, true);
            }
        };

        importFiles.Click += async (_, _) =>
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
                Title = L("选择精灵图", "Select sprite sheet"),
                AllowMultiple = false,
                FileTypeFilter = [FilePickerFileTypes.ImageAll]
            });
            var imgPath = imgPicked.FirstOrDefault()?.TryGetLocalPath();
            if (imgPath == null) return;
            try
            {
                string id = pet.Library.ImportFiles(jsonPath, imgPath, Sprite.Dimensions);
                pet.SelectPet(id);
                ShowNotice(L($"已导入桌宠：{id}", $"Imported pet: {id}"), false);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ShowNotice(L("导入失败：", "Import failed: ") + ex.Message, true);
            }
        };

        editJson.Click += (_, _) =>
        {
            if (PetLibrary.IsBundled(pet.Pet.Id)) return;
            var editor = new PetEditorWindow(pet, pet.Pet.Id, () =>
            {
                pet.ReloadCurrentPet();
                ShowNotice(L("已保存并热重载 pet.json。", "Saved and reloaded pet.json."), false);
            });
            editor.Show(this);
        };

        deletePet.Click += (_, _) =>
        {
            string id = pet.Pet.Id;
            if (PetLibrary.IsBundled(id)) return;
            if (pet.Library.DeletePet(id))
            {
                pet.SelectPet("default");
                ShowNotice(L($"已删除桌宠：{id}", $"Deleted pet: {id}"), false);
            }
            else ShowNotice(L("无法删除该桌宠。", "Could not delete pet."), true);
        };

        async Task PickAndImportQuotes(string? targetPetId)
        {
            var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = L("选择语录 JSON 文件", "Select quote pack JSON"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            var file = picked.FirstOrDefault()?.TryGetLocalPath();
            if (file == null) return;
            try
            {
                pet.Library.ImportQuotePack(file, targetPetId);
                pet.ReloadCurrentPet();
                ShowNotice(L("已导入语录包并立即生效。", "Quote pack imported and applied."), false);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ShowNotice(L("语录包无效：", "Invalid quote pack: ") + ex.Message, true);
            }
        }
        importPetQuotes.Click += async (_, _) => await PickAndImportQuotes(pet.Pet.Id);
        importGlobalQuotes.Click += async (_, _) => await PickAndImportQuotes(null);
        resetPetQuotes.Click += (_, _) =>
        {
            if (pet.Library.ResetPetQuotes(pet.Pet.Id))
            {
                pet.ReloadCurrentPet();
                ShowNotice(L("已恢复使用全局/内置语录。", "Restored global/built-in quotes."), false);
            }
            else ShowNotice(L("当前桌宠未配置独立语录。", "No custom quote pack for this pet."), false);
        };

        pets.SelectionChanged += (_, _) =>
        {
            if (syncing || pets.SelectedIndex < 0 || pets.SelectedIndex >= ids.Count) return;
            if (!pet.SelectPet(ids[pets.SelectedIndex]))
            {
                Refresh();
                ShowNotice(L("资源无效，已保留原来的桌宠。", "Invalid resource. Kept the previous pet."), true);
            }
        };
        clips.SelectionChanged += (_, _) =>
        {
            if (syncing || clips.SelectedItem is not string name) return;
            pet.Preview(name);
            RefreshValues();
        };
        size.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            pet.Settings.SizePercent[pet.Pet.Id] = (int)size.Value;
            pet.ResizePet();
            sizeValue.Text = $"{size.Value:0}%";
            ScheduleSave();
        };
        fps.ValueChanged += (_, _) =>
        {
            if (syncing || clips.SelectedItem is not string name) return;
            pet.Settings.AnimationFps[DesktopSettings.Key(pet.Pet.Id, name)] = (int)fps.Value;
            fpsValue.Text = $"{fps.Value:0} FPS";
            ScheduleSave();
        };
        gravityScale.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            pet.Settings.GravityScale = Math.Round(gravityScale.Value, 1);
            gravityScaleValue.Text = $"{pet.Settings.GravityScale:0.0}×";
            ScheduleSave();
        };
        language.SelectionChanged += (_, _) =>
        {
            if (syncing || language.SelectedIndex < 0) return;
            pet.Settings.Language = language.SelectedIndex == 0 ? "zh_CN" : "en";
            pet.Save();
            pet.NotifyLanguageChanged();
        };
        pet.Updated += Refresh;
        Closed += (_, _) =>
        {
            saveTimer.Stop();
            if (dirty) { dirty = false; pet.Save(); }
            pet.Updated -= Refresh;
            foreach (var thumb in thumbnails.Values) thumb.Sheet.Dispose();
        };
        Refresh();
    }

    Control LibraryRow(string id)
    {
        var thumb = new Sprite { Width = 36, Height = 38 };
        if (PetLibrary.IsBundled(id))
        {
            if (!thumbnails.TryGetValue(id, out var item))
            {
                var model = pet.Library.Load(id, pet.Settings.Language, Sprite.Dimensions);
                using var stream = File.OpenRead(model.Sprite);
                var sheet = Bitmap.DecodeToWidth(stream, 40 * Sprite.Dimensions(model.Sprite).Item1 / model.Width);
                item = (model with { Width = 40, Height = (int)Math.Round(40d * model.Height / model.Width) }, sheet);
                thumbnails.Add(id, item);
            }
            var clip = item.Pet.Clips[item.Pet.Default];
            thumb.ShowFrame(item.Sheet, item.Pet, clip.Frames[0], false);
        }
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(thumb, Dock.Left);
        row.Children.Add(thumb);
        row.Children.Add(new TextBlock
        {
            Text = PetWindow.DisplayName(id) + (PetLibrary.IsBundled(id) ? pet.L("（内置）", " (built-in)") : ""),
            Margin = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return row;
    }

    sealed class Checkerboard : Control
    {
        static readonly IBrush Light = new SolidColorBrush(Color.Parse("#0A789ABA"));
        static readonly IBrush Dark = new SolidColorBrush(Color.Parse("#20789ABA"));
        public override void Render(DrawingContext context)
        {
            const int tile = 16;
            for (int y = 0; y < Bounds.Height; y += tile)
                for (int x = 0; x < Bounds.Width; x += tile)
                    context.FillRectangle(((x + y) / tile % 2 == 0) ? Light : Dark,
                        new Rect(x, y, Math.Min(tile, Bounds.Width - x), Math.Min(tile, Bounds.Height - y)));
        }
    }

    internal void UpdatePreview() => pet.DrawPreview(preview);

    void Refresh()
    {
        syncing = true;
        status.IsVisible = false;
        var installed = pet.Ids;
        if (!ids.SequenceEqual(installed))
        {
            ids = installed.ToList();
            pets.ItemsSource = ids;
        }
        details.Text = $"{pet.Pet.Name}  ·  {pet.Pet.Width} × {pet.Pet.Height} px  ·  {pet.Pet.Clips.Count} " +
            pet.L("个动作", "animations");
        pets.SelectedIndex = ids.IndexOf(pet.Pet.Id);
        clips.ItemsSource = pet.Pet.Clips.Keys.ToList();
        clips.SelectedItem = pet.Pet.Default;
        bool custom = !PetLibrary.IsBundled(pet.Pet.Id);
        editJson.IsEnabled = custom;
        deletePet.IsEnabled = custom;
        RefreshValues();
        pet.Preview(pet.Pet.Default);
        UpdatePreview();
    }

    void RefreshValues()
    {
        syncing = true;
        size.Value = pet.Settings.Size(pet.Pet.Id);
        fps.Value = pet.Settings.Fps(pet.Pet.Id, pet.Pet.Clips[(string)clips.SelectedItem!]);
        gravityScale.Value = pet.Settings.GravityScale;
        language.SelectedIndex = pet.Settings.Language == "zh_CN" ? 0 : 1;
        sizeValue.Text = $"{size.Value:0}%";
        fpsValue.Text = $"{fps.Value:0} FPS";
        gravityScaleValue.Text = $"{pet.Settings.GravityScale:0.0}×";
        syncing = false;
    }
}
