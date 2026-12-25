using System.Net.Sockets;
using System.Text.Json;
using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AtPet.Desktop;

internal sealed class BridgeHost : IDisposable
{
    readonly PetWindow pet;
    readonly TrayIcon tray;
    readonly string? directory;
    DesktopBridge? bridge;
    ApiRecovery? dialog;
    string error = "";
    internal bool Connected => bridge != null;

    public BridgeHost(PetWindow pet, TrayIcon tray, string? directory = null)
    {
        this.pet = pet;
        this.tray = tray;
        this.directory = directory;
        pet.OpenAgents = pet.OpenTasks = ShowRecovery;
        Start(null);
    }

    void ShowRecovery()
    {
        if (dialog == null)
        {
            dialog = new ApiRecovery(pet, error, port => Start(port));
            dialog.Closed += (_, _) => dialog = null;
            dialog.Show();
        }
        dialog.Activate();
    }

    string Start(int? port)
    {
        var options = ApiOptions.FromDesktop(pet.Settings);
        if (port.HasValue && ApiOptions.EnvironmentPort == null) options = options with { Port = port.Value };
        try
        {
            var api = Task.Run(() => LocalApi.Start(options, directory)).GetAwaiter().GetResult();
            bridge = new DesktopBridge(pet, api, options);
            tray.ToolTipText = "At-Pet";
            return "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidDataException or InvalidOperationException or FormatException or ArgumentException or
            System.Security.SecurityException or SocketException)
        {
            error = ex.GetBaseException() is SocketException
                ? pet.L($"无法监听端口 {options.Port}。请关闭占用端口的程序或更换端口。",
                    $"Cannot listen on port {options.Port}. Free the port or choose another.")
                : pet.L("本地 API 启动失败。请检查凭据文件格式和目录权限。",
                    "API startup failed. Check the credential file and directory permissions.");
            tray.ToolTipText = "At-Pet · " + error;
            pet.Say(pet.L("本地 API 未启动，请打开 Agent 接入重试", "API offline. Retry in Agent connections."));
            return error;
        }
    }

    public void Dispose()
    {
        dialog?.Close();
        bridge?.Dispose();
        pet.OpenAgents = pet.OpenTasks = null;
    }
}

internal sealed class ApiRecovery : Window
{
    readonly PetWindow pet;
    readonly Func<int, string> start;
    readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    internal TextBox Port { get; } = new() { MaxLength = 5 };


    internal ApiRecovery(PetWindow pet, string error, Func<int, string> start)
    {
        this.pet = pet;
        this.start = start;
        Title = pet.L("At-Pet · 恢复本地 API", "At-Pet · Restore local API");
        Icon = pet.Icon;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        message.Text = error;
        Port.Text = (ApiOptions.EnvironmentPort ?? pet.Settings.ApiPort).ToString();
        Port.IsEnabled = ApiOptions.EnvironmentPort == null;
        var retry = new Button { Content = pet.L("重试连接", "Retry") };
        retry.Click += (_, _) => Retry();
        Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 12,
            Children =
            {
                message, new TextBlock { Text = Port.IsEnabled ? pet.L("API 端口", "API port") : "AT_PET_PORT" },
                Port, retry
            }
        };
    }

    internal void Retry()
    {
        if (!int.TryParse(Port.Text, out var port) || (Port.IsEnabled && port is < 1024 or > 65535))
        {
            message.Text = pet.L("请输入 1024 到 65535 之间的端口。", "Enter a port from 1024 to 65535.");
            return;
        }
        message.Text = start(port);
        if (message.Text != "") return;
        if (Port.IsEnabled && port != pet.Settings.ApiPort)
        {
            pet.Settings.ApiPort = port;
            pet.Save();
        }
        Close();
    }
}
