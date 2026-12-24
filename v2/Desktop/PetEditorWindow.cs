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
        Title = L($"编辑 pet.json · {petId}", $"Edit pet.json · {petId}");
        Width = 560;
        Height = 520;
        MinWidth = 380;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var editor = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Menlo, monospace"),
            Text = configPath != null && File.Exists(configPath) ? File.ReadAllText(configPath) : ""
        };
        var status = new TextBlock { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var cancel = new Button { Content = L("取消", "Cancel"), IsCancel = true };
        var save = new Button { Content = L("校验并保存", "Validate and save"), IsDefault = true };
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
            Margin = new Thickness(18),
            RowDefinitions = new("*,Auto,Auto")
        };
        Grid.SetRow(editor, 0);
        Grid.SetRow(status, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(editor);
        layout.Children.Add(status);
        layout.Children.Add(footer);
        Content = layout;
    }
}
