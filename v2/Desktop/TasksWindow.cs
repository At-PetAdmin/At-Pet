using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal sealed class TasksWindow : Window
{
    readonly PetWindow pet;
    readonly LocalApi api;
    readonly TextBlock summary = new() { FontWeight = FontWeight.SemiBold, FontSize = 15 };
    readonly StackPanel sessionsPanel = new() { Spacing = 6 };
    readonly StackPanel pendingPanel = new() { Spacing = 6 };
    readonly StackPanel recentPanel = new() { Spacing = 6 };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public TasksWindow(PetWindow pet, LocalApi api)
    {
        this.pet = pet;
        this.api = api;
        string L(string zh, string en) => pet.L(zh, en);
        Title = L("At-Pet · 任务看板", "At-Pet · Tasks");
        Width = 560;
        Height = 620;
        MinWidth = 400;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        TextBlock Heading(string text) => new()
        {
            Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 2)
        };

        var root = new StackPanel { Margin = new Thickness(22, 18), Spacing = 6 };
        root.Children.Add(summary);
        root.Children.Add(Heading(L("活跃会话", "Active sessions")));
        root.Children.Add(sessionsPanel);
        root.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        root.Children.Add(Heading(L("待处理权限 / 提问", "Pending permissions & questions")));
        root.Children.Add(pendingPanel);
        root.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        root.Children.Add(Heading(L("最近完成记录（本次运行最多 50 条）", "Recent results (latest 50 this run)")));
        root.Children.Add(recentPanel);
        Content = new ScrollViewer { Content = root };

        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => timer.Stop();
        Refresh();
        timer.Start();
    }

    static Control Card(string primary, string secondary) => new Border
    {
        BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6),
        Child = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = primary, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = secondary, FontSize = 12, Opacity = .78, TextWrapping = TextWrapping.Wrap }
            }
        }
    };

    internal void Refresh()
    {
        string L(string zh, string en) => pet.L(zh, en);
        var (sessions, pending, recent) = api.State.ReadDashboard();
        summary.Text = L(
            $"活跃 {sessions.Length}  ·  待处理 {pending.Length}  ·  近期结果 {recent.Length}",
            $"Active {sessions.Length}  ·  Pending {pending.Length}  ·  Recent {recent.Length}");

        sessionsPanel.Children.Clear();
        if (sessions.Length == 0)
            sessionsPanel.Children.Add(new TextBlock { Text = L("暂无活跃会话", "No active sessions"), Opacity = .65 });
        else foreach (var s in sessions)
        {
            string tools = s.ActiveToolCount > 0 ? $" · tools:{s.ActiveToolCount}" : "";
            string msg = string.IsNullOrWhiteSpace(s.Message) ? s.SessionId : $"{s.SessionId} — {s.Message}";
            sessionsPanel.Children.Add(Card(
                $"{s.AgentApp}  [{s.Animation}{tools}]",
                $"{msg}  ({s.UpdatedAt.LocalDateTime:HH:mm:ss})"));
        }

        pendingPanel.Children.Clear();
        if (pending.Length == 0)
            pendingPanel.Children.Add(new TextBlock { Text = L("暂无待处理请求", "No pending requests"), Opacity = .65 });
        else foreach (var p in pending)
        {
            string kind = p.Animation == "permission" ? L("权限", "Permission") : L("提问", "Question");
            string detail = p.Animation == "permission" ? $"{p.ToolName}: {p.Message}" : p.Message;
            pendingPanel.Children.Add(Card(
                $"{kind} · {p.AgentApp}",
                $"{detail}  ({p.UpdatedAt.LocalDateTime:HH:mm:ss})"));
        }

        recentPanel.Children.Clear();
        if (recent.Length == 0)
            recentPanel.Children.Add(new TextBlock { Text = L("暂无完成记录", "No results yet"), Opacity = .65 });
        else foreach (var r in recent)
        {
            string msg = string.IsNullOrWhiteSpace(r.Message) ? r.SessionId : $"{r.SessionId} — {r.Message}";
            recentPanel.Children.Add(Card(
                $"{r.AgentApp}  [{r.Animation}]",
                $"{msg}  ({r.UpdatedAt.LocalDateTime:HH:mm:ss})"));
        }
    }
}
