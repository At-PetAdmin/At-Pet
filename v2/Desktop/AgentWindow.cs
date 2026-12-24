using System.Text.Json;
using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal sealed class AgentWindow : Window
{
    public AgentWindow(PetWindow pet, LocalApi api, ApiOptions options)
    {
        string L(string zh, string en) => pet.L(zh, en);
        Title = L("At-Pet · Agent 接入", "At-Pet · Agent connections");
        Width = 505;
        Height = 625;
        MinWidth = 360;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var setup = AgentSetup.Current();
        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(24, 20) };
        TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        string auth = options.AuthenticationRequired ? L("需要密钥", "Key required") : L("未启用密钥", "No key required");
        var heading = Text($"127.0.0.1:{api.Address.Port}     {auth}");
        heading.FontWeight = FontWeight.SemiBold;
        heading.FontSize = 17;
        panel.Children.Add(heading);
        var enabled = new CheckBox { Content = L("接收 Agent 事件和请求", "Receive Agent events and requests"),
            IsChecked = options.Enabled };
        var permissions = new CheckBox { Content = L("将权限请求转到桌宠", "Forward permission requests to At-Pet"),
            IsChecked = options.AllowPermissions, IsEnabled = options.Enabled };
        var subagents = new CheckBox { Content = L("显示子代理独立桌宠（重启生效）", "Show subagent pets (restart to apply)"),
            IsChecked = pet.Settings.ShowSubagents };
        var requireAuth = new CheckBox { Content = L("本地 API 需要密钥（重启生效）", "Require API key (restart to apply)"),
            IsChecked = pet.Settings.AuthenticationRequired };
        var portBox = new TextBox { Text = pet.Settings.ApiPort.ToString(), MaxLength = 5,
            PlaceholderText = "8765", Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
        void Apply()
        {
            bool on = enabled.IsChecked == true, forward = permissions.IsChecked == true;
            permissions.IsEnabled = on;
            api.State.SetForwarding(on, forward);
            pet.Settings.AgentGateway = on;
            pet.Settings.PermissionForwarding = forward;
            pet.Save();
        }
        enabled.IsCheckedChanged += (_, _) => Apply();
        permissions.IsCheckedChanged += (_, _) => Apply();
        subagents.IsCheckedChanged += (_, _) =>
        {
            pet.Settings.ShowSubagents = subagents.IsChecked == true;
            pet.Save();
        };
        requireAuth.IsCheckedChanged += (_, _) =>
        {
            pet.Settings.AuthenticationRequired = requireAuth.IsChecked == true;
            pet.Save();
        };
        portBox.LostFocus += (_, _) =>
        {
            if (int.TryParse(portBox.Text, out int p) && p is >= 1024 and <= 65535)
            {
                pet.Settings.ApiPort = p;
                pet.Save();
            }
            else portBox.Text = pet.Settings.ApiPort.ToString();
        };
        panel.Children.Add(enabled);
        panel.Children.Add(permissions);
        panel.Children.Add(subagents);
        panel.Children.Add(requireAuth);
        panel.Children.Add(Text(L("API 端口（1024-65535，重启生效）", "API port (1024-65535, restart to apply)")));
        panel.Children.Add(portBox);
        panel.Children.Add(new Separator());
        panel.Children.Add(Text(L("选择 Agent", "Choose an Agent")));
        var list = new ComboBox { ItemsSource = Agent.All.Select(a => a.DisplayName).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.Add(list);
        var status = Text("");
        var path = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var setupButton = new Button();
        var result = Text("");
        panel.Children.Add(status);
        var monitor = new CheckBox { Content = L("展示此 Agent 的动作", "Show activity for this Agent") };
        var ids = pet.Ids.Prepend("").ToList();
        var binding = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        void ReloadIds()
        {
            ids = pet.Ids.Prepend("").ToList();
            binding.ItemsSource = ids.Select(id => id == "" ? L("随主桌宠显示", "Use main pet")
                : PetWindow.DisplayName(id)).ToList();
        }
        ReloadIds();
        panel.Children.Add(monitor);
        panel.Children.Add(Text(L("绑定独立桌宠", "Dedicated pet")));
        panel.Children.Add(binding);
        panel.Children.Add(new Separator());
        panel.Children.Add(path);
        panel.Children.Add(Text(L("已有插件或钩子可继续使用。仅在需要时配置，避免重复上报。修改前会备份原文件，配置后请重启对应 Agent。",
            "Existing senders still work. Use only one sender. Setup backs up changed files. Restart the Agent afterwards.")));
        var openTasks = new Button { Content = L("打开任务看板", "Open tasks dashboard") };
        openTasks.Click += (_, _) => pet.ShowTasks();
        panel.Children.Add(setupButton);
        panel.Children.Add(openTasks);
        panel.Children.Add(result);
        Content = new ScrollViewer { Content = panel };

        Agent Selected() => Agent.All[list.SelectedIndex];
        bool refreshing = false;
        monitor.IsCheckedChanged += (_, _) =>
        {
            if (refreshing || list.SelectedIndex < 0) return;
            string key = Selected().Key;
            bool on = monitor.IsChecked == true;
            api.State.SetMonitor(key, on);
            pet.Settings.MonitorAgents[key] = on;
            pet.Save();
        };
        binding.SelectionChanged += (_, _) =>
        {
            if (refreshing || list.SelectedIndex < 0 || binding.SelectedIndex < 0) return;
            string id = ids[binding.SelectedIndex], key = Selected().Key;
            if (id == "") options.Bindings.Remove(key);
            else options.Bindings[key] = id;
            pet.Settings.AgentPets[key] = id;
            pet.Save();
        };
        HashSet<string> installed = [];
        bool detected = false;
        void UpdateStatus()
        {
            if (list.SelectedIndex < 0) return;
            var key = Selected().Key;
            string connection = api.State.Connected(key) ? L("已连接", "Connected") : L("暂无连接", "No active connection");
            status.Text = connection + "   ·   " + (installed.Contains(key) ? L("已检测到桌面应用", "Desktop app detected")
                : detected ? L("已检测到命令", "Command found on PATH") : L("未检测到本机应用或命令", "Local installation not detected"));
        }
        void Refresh()
        {
            if (list.SelectedIndex < 0) return;
            result.Text = "";
            var key = Selected().Key;
            refreshing = true;
            monitor.IsChecked = !options.Muted.Contains(key);
            binding.SelectedIndex = Math.Max(0, ids.IndexOf(options.Bindings.GetValueOrDefault(key, "")));
            refreshing = false;
            var file = setup.Target(key);
            setupButton.IsVisible = file != null;
            setupButton.Content = key == "xiaomimimoagent" ? L("安装启动器", "Install launcher") :
                L("备份并配置此 Agent", "Back up and configure Agent");
            path.Text = file ?? L("此 Agent 需手动接入，请参阅仓库内的接入指南。", "Manual setup required. See the integration guide.");
            detected = AgentSetup.OnPath(key);
            UpdateStatus();
        }
        list.SelectionChanged += (_, _) => Refresh();
        setupButton.Click += (_, _) =>
        {
            try
            {
                var backups = setup.Configure(Selected().Key, api.Address.Port);
                result.Text = L("配置完成", "Configured") + (backups.Count == 0 ? "" :
                    L("，备份文件", " · Backups") + "\n" + string.Join("\n", backups));
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or
                UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                result.Text = L("配置失败，请检查路径、权限和原文件格式。", "Setup failed. Check the path, permissions and configuration format.");
            }
        };
        void OnPetsUpdated()
        {
            refreshing = true;
            ReloadIds();
            if (list.SelectedIndex >= 0)
                binding.SelectedIndex = Math.Max(0, ids.IndexOf(options.Bindings.GetValueOrDefault(Selected().Key, "")));
            refreshing = false;
        }
        pet.Updated += OnPetsUpdated;
        Refresh();
        Opened += async (_, _) =>
        {
            installed = await Task.Run(DesktopAgents.Installed);
            if (IsVisible) UpdateStatus();
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => UpdateStatus();
        timer.Start();
        Closed += (_, _) =>
        {
            timer.Stop();
            pet.Updated -= OnPetsUpdated;
        };
    }
}
