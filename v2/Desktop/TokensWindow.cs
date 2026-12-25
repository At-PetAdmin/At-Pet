using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal sealed class TokensWindow : Window
{
    const string InstallCommand = "npm install -g tokens-cli";
    const string DocsUrl = "https://tokens.ci/docs";

    readonly PetWindow pet;
    readonly TextBlock introLabel = new() { TextWrapping = TextWrapping.Wrap };
    readonly Button loginBtn = new();
    readonly Button previewBtn = new();
    readonly Button uploadBtn = new();
    readonly TextBlock statusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    readonly TextBox outputBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Consolas, Menlo, monospace"),
        MinHeight = 190
    };
    readonly Button copyInstallBtn = new();
    readonly Button detectBtn = new();
    readonly Button docsBtn = new();
    readonly Button stopBtn = new() { IsVisible = false };
    readonly Button closeBtn = new() { IsCancel = true };

    string? programPath;
    Process? runningProcess;
    bool stopRequested;

    public TokensWindow(PetWindow pet)
    {
        this.pet = pet;
        string L(string zh, string en) => pet.L(zh, en);
        Title = L("Tokens 用量", "Tokens usage");
        Width = 680;
        Height = 460;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        introLabel.Text = L(
            "预览受支持的编程客户端用量，并上传到 Tokens。公开账号的用量可能显示在排行榜上。",
            "Preview usage from supported coding clients and upload it to Tokens. Usage from public profiles can appear on the leaderboard.");
        loginBtn.Content = L("使用 GitHub 登录", "Sign in with GitHub");
        previewBtn.Content = L("预览用量", "Preview usage");
        uploadBtn.Content = L("上传用量…", "Upload usage…");
        outputBox.PlaceholderText = L("命令输出会显示在这里。", "Command output will appear here.");
        copyInstallBtn.Content = L("复制安装命令", "Copy install command");
        detectBtn.Content = L("检测 CLI", "Detect CLI");
        docsBtn.Content = L("Tokens 文档", "Tokens documentation");
        stopBtn.Content = L("停止命令", "Stop command");
        closeBtn.Content = L("关闭", "Close");

        introLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        statusLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        foreach (var b in new[] { loginBtn, previewBtn, copyInstallBtn, detectBtn, docsBtn, stopBtn, closeBtn })
            UiTheme.StyleSecondaryButton(b, p);
        UiTheme.StylePrimaryButton(uploadBtn, p);
        UiTheme.StyleInput(outputBox, p);

        var actionsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { loginBtn, previewBtn, uploadBtn }
        };

        var footerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { copyInstallBtn, detectBtn, docsBtn, stopBtn }
        };
        var footer = new DockPanel();
        DockPanel.SetDock(closeBtn, Dock.Right);
        footer.Children.Add(closeBtn);
        footer.Children.Add(footerLeft);

        var layout = new Grid
        {
            RowDefinitions = new("Auto,Auto,Auto,*,Auto"),
            RowSpacing = 12
        };
        Grid.SetRow(introLabel, 0);
        Grid.SetRow(actionsRow, 1);
        Grid.SetRow(statusLabel, 2);
        Grid.SetRow(outputBox, 3);
        Grid.SetRow(footer, 4);
        layout.Children.Add(introLabel);
        layout.Children.Add(actionsRow);
        layout.Children.Add(statusLabel);
        layout.Children.Add(outputBox);
        layout.Children.Add(footer);

        Content = new Border
        {
            Padding = new Thickness(20),
            Background = UiTheme.WindowBackdropBrush(p),
            Child = layout
        };

        copyInstallBtn.Click += async (_, _) =>
        {
            if (Clipboard != null) await Clipboard.SetTextAsync(InstallCommand);
            statusLabel.Text = L("已复制安装命令。在终端运行后，点击「检测 CLI」。",
                "Install command copied. Run it in a terminal, then select Detect CLI.");
        };
        detectBtn.Click += (_, _) => DetectCli();
        docsBtn.Click += (_, _) =>
        {
            if (!UpdatesTab.OpenBrowser(DocsUrl))
                statusLabel.Text = L("无法打开浏览器。", "Could not open the browser.");
        };
        stopBtn.Click += (_, _) =>
        {
            stopRequested = true;
            try { runningProcess?.Kill(entireProcessTree: true); } catch { }
        };
        closeBtn.Click += (_, _) => { if (runningProcess == null) Close(); };
        Closing += (_, e) => { if (runningProcess != null) e.Cancel = true; };

        loginBtn.Click += (_, _) => RunCli(["login"], L("请在浏览器中完成 GitHub 登录。", "Complete the GitHub sign-in in your browser."));
        previewBtn.Click += (_, _) => RunCli(["submit", "--dry-run"], L("正在生成用量预览…", "Preparing usage preview…"));
        uploadBtn.Click += async (_, _) =>
        {
            bool confirmed = await ConfirmWindow.AskAsync(this, pet,
                L("上传 Tokens 用量", "Upload Tokens usage"),
                L("要把受支持客户端的用量汇总上传到已配置的 Tokens 服务吗？",
                  "Upload aggregated usage for supported clients to your configured Tokens service?"),
                L("上传用量", "Upload usage"), isDanger: false);
            if (confirmed)
                RunCli(["submit"], L("正在上传用量…", "Uploading usage…"));
        };

        DetectCli();
    }

    static string? FindTokensExecutable()
    {
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified)
            .ToArray();

        if (OperatingSystem.IsWindows())
        {
            foreach (var dir in pathDirs)
            {
                string exe = Path.Combine(dir, "tokens.exe");
                if (File.Exists(exe)) return exe;
            }
            var prefixes = new List<string>();
            foreach (var dir in pathDirs)
            {
                if (File.Exists(Path.Combine(dir, "tokens.cmd"))) prefixes.Add(dir);
            }
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (Path.IsPathFullyQualified(roaming)) prefixes.Add(Path.Combine(roaming, "npm"));

            string[] archs = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? ["arm64", "x64"] : ["x64"];
            foreach (var prefix in prefixes)
            {
                string modules = Path.Combine(prefix, "node_modules");
                foreach (var arch in archs)
                {
                    string rel = Path.Combine($"tokens-cli-win32-{arch}-msvc", "bin", "tokens.exe");
                    string direct = Path.Combine(modules, rel);
                    if (File.Exists(direct)) return direct;
                    string nested = Path.Combine(modules, "tokens-cli", "node_modules", rel);
                    if (File.Exists(nested)) return nested;
                }
            }
            return null;
        }

        foreach (var dir in pathDirs)
        {
            string bin = Path.Combine(dir, "tokens");
            if (File.Exists(bin)) return bin;
        }
        return null;
    }

    void DetectCli()
    {
        programPath = FindTokensExecutable();
        statusLabel.Text = programPath == null
            ? pet.L("未找到 tokens-cli。请用 npm 安装后重新检测。",
                "tokens-cli was not found. Install it with npm, then detect it again.")
            : pet.L("已找到 tokens-cli。首次上传前请先登录。",
                "tokens-cli is ready. Sign in if this is your first upload.");
        UpdateButtons(running: false);
    }

    void UpdateButtons(bool running)
    {
        bool available = !string.IsNullOrEmpty(programPath);
        loginBtn.IsEnabled = !running && available;
        previewBtn.IsEnabled = !running && available;
        uploadBtn.IsEnabled = !running && available;
        copyInstallBtn.IsVisible = !available;
        detectBtn.IsEnabled = !running;
        stopBtn.IsVisible = running;
        closeBtn.IsEnabled = !running;
    }

    void RunCli(string[] args, string initialStatus)
    {
        if (string.IsNullOrEmpty(programPath) || runningProcess != null) return;
        stopRequested = false;
        outputBox.Text = "";
        statusLabel.Text = initialStatus;
        UpdateButtons(running: true);

        var buffer = new StringBuilder();
        var gate = new Lock();

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = programPath,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["NO_COLOR"] = "1";
            foreach (var a in args) psi.ArgumentList.Add(a);

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            void AppendLine(string? line)
            {
                if (line == null) return;
                string snapshot;
                lock (gate)
                {
                    buffer.AppendLine(line);
                    if (buffer.Length > 65536) buffer.Remove(0, buffer.Length - 65536);
                    snapshot = buffer.ToString();
                }
                Dispatcher.UIThread.Post(() =>
                {
                    outputBox.Text = snapshot;
                    outputBox.CaretIndex = snapshot.Length;
                });
            }
            proc.OutputDataReceived += (_, e) => AppendLine(e.Data);
            proc.ErrorDataReceived += (_, e) => AppendLine(e.Data);
            proc.Exited += (_, _) =>
            {
                int exitCode = 1;
                try { exitCode = proc.ExitCode; } catch { }
                proc.Dispose();
                Dispatcher.UIThread.Post(() =>
                {
                    runningProcess = null;
                    statusLabel.Text = stopRequested
                        ? pet.L("命令已停止。如果刚才在上传，请先查看 Tokens 用量页面，再决定是否重试。",
                            "Command stopped. If you were uploading, check your Tokens profile before retrying.")
                        : exitCode == 0
                            ? pet.L("命令已完成。", "Command completed.")
                            : pet.L("命令运行失败，请查看下方输出。", "Command failed. See the output below.");
                    UpdateButtons(running: false);
                });
            };
            runningProcess = proc;
            proc.Start();
            proc.StandardInput.Close();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            runningProcess = null;
            statusLabel.Text = pet.L($"无法启动 tokens-cli：{ex.Message}", $"Could not start tokens-cli: {ex.Message}");
            UpdateButtons(running: false);
        }
    }
}

internal sealed class AgentGuideWindow : Window
{
    public AgentGuideWindow(PetWindow pet, Agent agent, string? targetPath, int port)
    {
        string L(string zh, string en) => pet.L(zh, en);
        Title = L($"{agent.DisplayName} 安装指引", $"{agent.DisplayName} installation guide");
        Width = 620;
        Height = 420;
        MinWidth = 420;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        string guideUrl = "https://github.com/At-PetAdmin/At-Pet/tree/main/integrations";
        string body = BuildGuideText(pet, agent, targetPath, port, guideUrl);

        var textBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = body
        };
        var openBtn = new Button { Content = L("打开组织仓库", "Open organization repository") };
        var closeBtn = new Button { Content = L("关闭", "Close"), IsCancel = true, IsDefault = true };

        UiTheme.StyleInput(textBox, p);
        UiTheme.StyleSecondaryButton(openBtn, p);
        UiTheme.StylePrimaryButton(closeBtn, p);

        openBtn.Click += (_, _) => UpdatesTab.OpenBrowser(guideUrl);
        closeBtn.Click += (_, _) => Close();

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { openBtn, closeBtn }
        };

        var root = new Grid
        {
            RowDefinitions = new("*,Auto"),
            RowSpacing = 12
        };
        Grid.SetRow(textBox, 0);
        Grid.SetRow(footer, 1);
        root.Children.Add(textBox);
        root.Children.Add(footer);

        Content = new Border
        {
            Padding = new Thickness(18),
            Background = UiTheme.WindowBackdropBrush(p),
            Child = root
        };
    }

    static string BuildGuideText(PetWindow pet, Agent agent, string? targetPath, int port, string guideUrl)
    {
        bool zh = pet.Chinese;
        var sb = new StringBuilder();
        sb.AppendLine(zh ? $"Agent：{agent.DisplayName} ({agent.Key})" : $"Agent: {agent.DisplayName} ({agent.Key})");
        sb.AppendLine(zh ? $"本地网关：http://127.0.0.1:{port}" : $"Local gateway: http://127.0.0.1:{port}");
        sb.AppendLine();

        if (targetPath != null)
        {
            sb.AppendLine(zh
                ? "此客户端支持在 At-Pet 设置面板中一键配置（自动写入发送端并备份原配置）："
                : "This client supports one-click setup from At-Pet (automatically backs up existing configuration):");
            sb.AppendLine($"  {targetPath}");
            sb.AppendLine();
            sb.AppendLine(zh
                ? "提示：配置完成后请重启对应 Agent。同一客户端请仅启用一种发送端（hook 或插件），避免重复上报事件。"
                : "Tip: Restart the Agent after configuring. Enable only one sender (hooks or plugin) per Agent to avoid duplicate events.");
        }
        else if (agent.Integration == "external_required")
        {
            sb.AppendLine(zh
                ? "此客户端需通过通用 Agent Bridge、MCP 服务或外部扩展向本地 HTTP API 发送事件。"
                : "This client connects via the generic Agent Bridge, MCP server, or an external sender targeting the local HTTP API.");
            sb.AppendLine(zh
                ? "可使用仓库内的 integrations/at-pet-mcp 或 integrations/agent-bridge 接入。"
                : "Use integrations/at-pet-mcp or integrations/agent-bridge from the repository.");
        }
        else
        {
            sb.AppendLine(zh
                ? "请参阅组织仓库中的插件与钩子安装说明完成手动配置："
                : "Follow the plugin and hook installation guide in the organization repository:");
        }
        sb.AppendLine();
        sb.AppendLine(guideUrl);
        return sb.ToString();
    }
}

internal sealed class ConfirmWindow : Window
{
    ConfirmWindow(PetWindow pet, string title, string message, string confirmLabel, bool isDanger, Action<bool> resolve)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        bool decided = false;
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(p.Text),
            FontSize = 13.5
        };
        var cancelBtn = new Button { Content = pet.L("取消", "Cancel"), IsCancel = true };
        var okBtn = new Button { Content = confirmLabel, IsDefault = true };
        UiTheme.StyleSecondaryButton(cancelBtn, p);
        if (isDanger) UiTheme.StyleDangerButton(okBtn, p);
        else UiTheme.StylePrimaryButton(okBtn, p);

        cancelBtn.Click += (_, _) => { decided = true; resolve(false); Close(); };
        okBtn.Click += (_, _) => { decided = true; resolve(true); Close(); };
        Closed += (_, _) => { if (!decided) resolve(false); };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { cancelBtn, okBtn }
        };
        Content = new Border
        {
            Padding = new Thickness(20),
            Background = UiTheme.WindowBackdropBrush(p),
            Child = new StackPanel { Spacing = 16, Children = { text, buttons } }
        };
    }

    public static Task<bool> AskAsync(Window owner, PetWindow pet, string title, string message, string confirmLabel, bool isDanger)
    {
        var tcs = new TaskCompletionSource<bool>();
        var dlg = new ConfirmWindow(pet, title, message, confirmLabel, isDanger, ok => tcs.TrySetResult(ok));
        _ = dlg.ShowDialog(owner);
        return tcs.Task;
    }
}

internal sealed class SayInputWindow : Window
{
    public SayInputWindow(PetWindow pet)
    {
        string L(string zh, string en) => pet.L(zh, en);
        Title = L("让桌宠说句话", "Talk to your pet");
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);

        var prompt = new TextBlock
        {
            Text = L("输入要显示在桌宠气泡中的内容：", "Say something:"),
            Foreground = new SolidColorBrush(p.Text),
            FontWeight = FontWeight.SemiBold
        };
        var input = new TextBox { MaxLength = 180, PlaceholderText = L("例如：休息一下喝口水！", "e.g. Time for a coffee break!") };
        var cancel = new Button { Content = L("取消", "Cancel"), IsCancel = true };
        var ok = new Button { Content = L("发送", "Say"), IsDefault = true };

        UiTheme.StyleInput(input, p);
        UiTheme.StyleSecondaryButton(cancel, p);
        UiTheme.StylePrimaryButton(ok, p);

        cancel.Click += (_, _) => Close();
        ok.Click += (_, _) =>
        {
            string text = (input.Text ?? "").Trim();
            if (text.Length > 0)
            {
                pet.Say(text);
                Close();
            }
        };

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { cancel, ok }
        };
        Content = new Border
        {
            Padding = new Thickness(18),
            Background = UiTheme.WindowBackdropBrush(p),
            Child = new StackPanel { Spacing = 12, Children = { prompt, input, footer } }
        };
        Opened += (_, _) => input.Focus();
    }
}
