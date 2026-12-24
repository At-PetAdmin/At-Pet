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
        Title = permission ? L("At-Pet · 权限请求", "At-Pet · Permission request")
                           : L("At-Pet · 提问", "At-Pet · Question");
        Topmost = true;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 470;
        MinWidth = 330;
        MaxHeight = 580;
        SizeToContent = SizeToContent.Height;
        var box = new StackPanel { Spacing = 12, Margin = new Thickness(22) };
        TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        var heading = Line(permission ? L($"{request.AgentApp} 请求使用 {request.ToolName}",
            $"{request.AgentApp} requests {request.ToolName}") : request.AgentApp);
        heading.FontSize = 18;
        heading.FontWeight = FontWeight.SemiBold;
        box.Children.Add(heading);
        if (request.Dangerous)
        {
            var risk = Line(L("此操作可能有危险，请仔细核对后再允许。",
                "Potentially dangerous action. Review the details before allowing."));
            risk.FontWeight = FontWeight.Bold;
            risk.Foreground = Brushes.White;
            box.Children.Add(new Border { Background = Brushes.DarkRed, Padding = new Thickness(10),
                CornerRadius = new CornerRadius(6), Child = risk });
        }
        box.Children.Add(Line(L($"客户端  {request.ClientId}    会话  {request.SessionId}",
            $"Client  {request.ClientId}    Session  {request.SessionId}")));
        var title = permission ? request.Title : request.Header;
        if (title != "") box.Children.Add(Line(title));
        if (request.Message != "")
            box.Children.Add(new ScrollViewer { MaxHeight = 170, Content = Line(request.Message) });
        var input = new TextBox { MaxLength = 4000, PlaceholderText = L("输入回答", "Your answer") };
        if (permission)
        {
            var warning = Line(L("请核对操作和参数。允许仅对这一次请求生效。",
                "Review the action and its arguments. Allowing applies to this request only."));
            warning.FontWeight = FontWeight.SemiBold;
            box.Children.Add(warning);
        }
        else
        {
            if (request.Choices.Length != 0)
            {
                var choices = new ComboBox { ItemsSource = request.Choices, HorizontalAlignment = HorizontalAlignment.Stretch,
                    PlaceholderText = L("选择回答", "Choose a response") };
                choices.SelectionChanged += (_, _) => input.Text = choices.SelectedItem as string;
                box.Children.Add(choices);
            }
            box.Children.Add(input);
        }
        var cancel = new Button { Content = permission ? L("拒绝", "Deny") : L("取消", "Cancel"), IsCancel = true };
        var accept = new Button { Content = permission ? L("允许一次", "Allow once") : L("回答", "Answer"),
            IsEnabled = permission, IsDefault = true };
        input.TextChanged += (_, _) => accept.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        cancel.Click += (_, _) => Close();
        accept.Click += (_, _) =>
        {
            decided = true;
            state.Decide(RequestId, true, input.Text ?? "");
            Close();
        };
        Closed += (_, _) => { if (!decided) state.Decide(RequestId, false); };
        box.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10, Children = { cancel, accept } });
        Content = new ScrollViewer { Content = box };
    }
}
