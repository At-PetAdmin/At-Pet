using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AtPet.Desktop;

internal sealed class Preferences : Window
{
    readonly PetWindow pet;
    readonly Sprite preview = new() { Width = 80, Height = 84, Margin = new Thickness(0, 0, 16, 0) };
    readonly ComboBox pets = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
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
        Title = L("At-Pet · 桌宠设置", "At-Pet · Preferences");
        Width = 436;
        Height = 680;
        MinWidth = 360;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24, 16, 24, 20), Spacing = 8 };
        void Label(string text, Control? value = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (value != null)
            {
                DockPanel.SetDock(value, Dock.Right);
                row.Children.Add(value);
            }
            row.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(row);
        }
        var header = new DockPanel();
        DockPanel.SetDock(preview, Dock.Left);
        header.Children.Add(preview);
        header.Children.Add(new StackPanel
        {
            Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = L("当前桌宠", "Active pet"), FontWeight = FontWeight.SemiBold },
                pets
            }
        });
        panel.Children.Add(header);

        var importFolder = new Button { Content = L("导入文件夹…", "Import folder…") };
        var importFiles = new Button { Content = L("导入配置+图…", "Import files…") };
        editJson.Content = L("编辑 pet.json…", "Edit pet.json…");
        deletePet.Content = L("删除桌宠", "Delete pet");
        panel.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6,
            Children = { importFolder, importFiles, editJson, deletePet }
        });
        panel.Children.Add(status);
        Label(L("显示大小", "Size"), sizeValue);
        panel.Children.Add(size);
        Label(L("动作预览", "Preview animation"));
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
        panel.Children.Add(clips);
        Label(L("播放速度", "Frame rate"), fpsValue);
        panel.Children.Add(fps);
        var reset = new Button { Content = L("重置大小和当前动作帧率", "Reset size and current frame rate") };
        panel.Children.Add(reset);
        panel.Children.Add(new Separator { Margin = new Thickness(0, 6) });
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
        Label(L("重力倍率", "Gravity scale"), gravityScaleValue);
        panel.Children.Add(gravityScale);
        Label(L("界面语言", "Language"));
        panel.Children.Add(language);
        panel.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        Label(L("语录包（5 类：poke/done/error/cancel/idle）", "Quote packs (poke/done/error/cancel/idle)"));
        var importPetQuotes = new Button { Content = L("导入独立语录…", "Import pet quotes…") };
        var resetPetQuotes = new Button { Content = L("恢复全局语录", "Use global quotes") };
        var importGlobalQuotes = new Button { Content = L("导入全局语录…", "Import global quotes…") };
        panel.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6,
            Children = { importPetQuotes, resetPetQuotes, importGlobalQuotes }
        });
        panel.Children.Add(new TextBlock
        {
            Text = L("设置自动保存。关闭窗口后结束预览，恢复日常动作。",
                "Changes save automatically. Close this window to resume normal activity."),
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = .72
        });
        Content = new ScrollViewer { Content = panel };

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
        reset.Click += (_, _) =>
        {
            pet.Settings.SizePercent.Remove(pet.Pet.Id);
            pet.Settings.AnimationFps.Remove(DesktopSettings.Key(pet.Pet.Id, (string)clips.SelectedItem!));
            RefreshValues();
            pet.ResizePet();
            pet.Save();
        };
        pet.Updated += Refresh;
        Closed += (_, _) =>
        {
            saveTimer.Stop();
            if (dirty) { dirty = false; pet.Save(); }
            pet.Updated -= Refresh;
        };
        Refresh();
    }

    internal void UpdatePreview() => pet.DrawPreview(preview);

    void Refresh()
    {
        syncing = true;
        status.IsVisible = false;
        ids = pet.Ids.ToList();
        pets.ItemsSource = ids.Select(PetWindow.DisplayName).ToList();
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
