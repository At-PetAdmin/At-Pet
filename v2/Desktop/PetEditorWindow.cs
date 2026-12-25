using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AtPet.Desktop;

internal sealed class PetEditorWindow : Window
{
    public PetEditorWindow(PetWindow pet, string petId, Action onSaved)
    {
        string L(string zh, string en) => pet.L(zh, en);
        string? configPath = pet.Library.CustomConfigPath(petId);
        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        Title = L($"编辑 pet.json · {petId}", $"Edit pet.json · {petId}");
        Width = 720;
        Height = 560;
        MinWidth = 420;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var hint = new TextBlock
        {
            Text = L("动画、精灵图布局与随机语录（\"quotes\"）都从此文件读取，保存后立即热加载。",
                "Animations, sprite layout and random quotes (\"quotes\") are read from this file. Saving reloads the pet instantly."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(p.TextSecondary),
            FontSize = 12.5,
            Margin = new Thickness(0, 0, 0, 8)
        };
        var editor = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Menlo, monospace"),
            Text = configPath != null && File.Exists(configPath) ? File.ReadAllText(configPath) : ""
        };
        UiTheme.StyleInput(editor, p);
        var status = new TextBlock
        {
            Foreground = new SolidColorBrush(p.StatusError),
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Margin = new Thickness(0, 6, 0, 0)
        };
        var cancel = new Button { Content = L("取消", "Cancel"), IsCancel = true };
        var save = new Button { Content = L("保存", "Save"), IsDefault = true };
        UiTheme.StyleSecondaryButton(cancel, p);
        UiTheme.StylePrimaryButton(save, p);
        cancel.Click += (_, _) => Close();
        save.Click += (_, _) =>
        {
            try
            {
                pet.Library.SavePetConfig(petId, editor.Text ?? "", Sprite.Dimensions);
                onSaved();
                Close();
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                status.Text = L("保存失败：", "Save failed: ") + ex.Message;
                status.IsVisible = true;
            }
        };

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10, Margin = new Thickness(0, 10, 0, 0), Children = { cancel, save }
        };
        var layout = new Grid
        {
            RowDefinitions = new("Auto,*,Auto,Auto")
        };
        Grid.SetRow(hint, 0);
        Grid.SetRow(editor, 1);
        Grid.SetRow(status, 2);
        Grid.SetRow(footer, 3);
        layout.Children.Add(hint);
        layout.Children.Add(editor);
        layout.Children.Add(status);
        layout.Children.Add(footer);
        Content = new Border
        {
            Padding = new Thickness(18),
            Background = UiTheme.WindowBackdropBrush(p),
            Child = layout
        };
    }
}
