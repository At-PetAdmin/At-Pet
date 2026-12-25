using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AtPet.Desktop;

internal sealed class RequestWindow : Window
{
    public string RequestId { get; }
    bool decided;
    internal void SuppressDenyOnClose() => decided = true;
    public RequestWindow(PetWindow pet, Prompt request, AgentState state)
    {
        RequestId = request.RequestId;
        bool permission = request.Animation == "permission";
        string L(string zh, string en) => pet.L(zh, en);
        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        Title = permission ? L("权限请求", "Permission request")
                           : L("Agent 提问", "Agent question");
        Topmost = true;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 470;
        MinWidth = 340;
        MaxHeight = 580;
        SizeToContent = SizeToContent.Height;
        var box = new StackPanel { Spacing = 10, Margin = new Thickness(20, 18) };
        TextBlock Line(string text, Color? color = null) => new()
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(color ?? p.Text)
        };
        var heading = Line(permission
            ? L($"{request.AgentApp} 请求使用 {request.ToolName}", $"{request.AgentApp} requests permission to use {request.ToolName}")
            : L($"{request.AgentApp} 向你提问", $"{request.AgentApp} has a question for you"));
        heading.FontSize = 16;
        heading.FontWeight = FontWeight.SemiBold;
        box.Children.Add(heading);
        if (request.Dangerous)
        {
            var risk = Line(L("此操作可能有危险，请仔细核对后再允许。",
                "Potentially dangerous action — review the details before allowing."), p.DangerText);
            risk.FontWeight = FontWeight.SemiBold;
            box.Children.Add(new Border
            {
                Background = new SolidColorBrush(p.DangerBg),
                BorderBrush = new SolidColorBrush(p.DangerBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8),
                CornerRadius = new CornerRadius(6),
                Child = risk
            });
        }
        box.Children.Add(Line(L($"客户端  {request.ClientId}    会话  {request.SessionId}",
            $"Client  {request.ClientId}    Session  {request.SessionId}"), p.TextFaint));
        var title = permission ? request.Title : request.Header;
        if (title != "")
        {
            var contextLine = Line(title, p.TextSecondary);
            contextLine.FontWeight = FontWeight.SemiBold;
            box.Children.Add(contextLine);
        }
        if (request.Message != "")
            box.Children.Add(new ScrollViewer { MaxHeight = 170, Content = Line(request.Message, p.TextSecondary) });
        var input = new TextBox { MaxLength = 4000, PlaceholderText = L("输入回答…", "Type your answer…") };
        UiTheme.StyleInput(input, p);
        if (permission)
        {
            var warning = Line(L("请核对操作和参数。“允许一次”仅对这一次请求生效。",
                "Allow once applies only to this request."), p.TextFaint);
            warning.FontSize = 12;
            box.Children.Add(warning);
        }
        else
        {
            if (request.Choices.Length != 0)
            {
                var choices = new ComboBox
                {
                    ItemsSource = request.Choices,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    PlaceholderText = L("选择预设回答或下方自行输入", "Select a choice or type your own answer")
                };
                UiTheme.StyleInput(choices, p);
                choices.SelectionChanged += (_, _) => input.Text = choices.SelectedItem as string;
                box.Children.Add(choices);
            }
            box.Children.Add(input);
        }
        var cancel = new Button { Content = permission ? L("拒绝", "Deny") : L("取消", "Cancel"), IsCancel = true, MinWidth = 96 };
        var accept = new Button
        {
            Content = permission ? L("允许一次", "Allow once") : L("发送回答", "Send answer"),
            IsEnabled = permission,
            IsDefault = true,
            MinWidth = 104
        };
        UiTheme.StyleSecondaryButton(cancel, p);
        UiTheme.StyleAllowButton(accept, p);
        input.TextChanged += (_, _) => accept.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        cancel.Click += (_, _) => Close();
        accept.Click += (_, _) =>
        {
            decided = true;
            state.Decide(RequestId, true, input.Text ?? "");
            Close();
        };
        Closed += (_, _) => { if (!decided) state.Decide(RequestId, false); };
        box.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Margin = new Thickness(0, 4, 0, 0),
            Children = { cancel, accept }
        });
        Content = new Border
        {
            Background = UiTheme.WindowBackdropBrush(p),
            Child = new ScrollViewer { Content = box }
        };
    }
}
