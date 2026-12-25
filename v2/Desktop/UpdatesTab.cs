using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AtPet.Desktop;

internal sealed class UpdatesTab : Border
{
    const string RepositoryUrl = "https://github.com/At-PetAdmin/At-Pet";
    static readonly string CurrentVersion =
        (typeof(UpdatesTab).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion?.Split('+')[0]) ?? "2.0.0";

    static readonly Regex VersionPattern = new(
        @"^v?(\d+)\.(\d+)\.(\d+)(?:-?(alpha|beta-rc|beta|rc)(?:[.-]?(\d+))?)?(?:\+[^ ]+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    readonly PetWindow pet;
    readonly TextBlock currentLabel = new() { FontWeight = FontWeight.SemiBold, FontSize = 14 };
    readonly TextBlock descLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    readonly ComboBox channelCombo = new() { MinWidth = 160 };
    readonly ComboBox archCombo = new() { MinWidth = 160 };
    readonly Button checkBtn = new();
    readonly TextBlock statusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    readonly TextBox notesBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 220
    };
    readonly Button releasePageBtn = new();
    readonly Button downloadBtn = new() { IsEnabled = false };

    readonly record struct ParsedVersion(int Major, int Minor, int Patch, int Stage, int Iteration, bool Valid);
    readonly record struct ReleaseEntry(string Tag, string HtmlUrl, string Body, bool Prerelease, Dictionary<string, string> Assets);

    List<ReleaseEntry> releases = [];
    bool checking, checkedOnce, syncing;

    public UpdatesTab(PetWindow pet)
    {
        this.pet = pet;
        Padding = new Thickness(20);

        archCombo.ItemsSource = new[] { "Windows AMD64", "Windows ARM64" };
        archCombo.SelectedIndex = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 1 : 0;

        var toolbar = new Grid
        {
            ColumnDefinitions = new("Auto,Auto,*,Auto"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(channelCombo, 0);
        Grid.SetColumn(archCombo, 1);
        Grid.SetColumn(checkBtn, 3);
        toolbar.Children.Add(channelCombo);
        toolbar.Children.Add(archCombo);
        toolbar.Children.Add(checkBtn);

        var footer = new DockPanel();
        DockPanel.SetDock(releasePageBtn, Dock.Left);
        DockPanel.SetDock(downloadBtn, Dock.Right);
        footer.Children.Add(releasePageBtn);
        footer.Children.Add(downloadBtn);
        footer.Children.Add(new Border());

        var layout = new Grid
        {
            RowDefinitions = new("Auto,Auto,Auto,Auto,*,Auto"),
            RowSpacing = 12
        };
        Grid.SetRow(currentLabel, 0);
        Grid.SetRow(descLabel, 1);
        Grid.SetRow(toolbar, 2);
        Grid.SetRow(statusLabel, 3);
        Grid.SetRow(notesBox, 4);
        Grid.SetRow(footer, 5);
        layout.Children.Add(currentLabel);
        layout.Children.Add(descLabel);
        layout.Children.Add(toolbar);
        layout.Children.Add(statusLabel);
        layout.Children.Add(notesBox);
        layout.Children.Add(footer);
        Child = layout;

        checkBtn.Click += async (_, _) => await CheckUpdatesAsync();
        channelCombo.SelectionChanged += (_, _) => { if (!syncing) RenderState(); };
        archCombo.SelectionChanged += (_, _) => { if (!syncing) RenderState(); };
        releasePageBtn.Click += (_, _) =>
        {
            var latest = LatestForSelectedChannel();
            string target = latest != null ? latest.Value.HtmlUrl : RepositoryUrl + "/releases";
            if (!OpenBrowser(target))
                statusLabel.Text = L("无法打开浏览器。", "Could not open the browser.");
        };
        downloadBtn.Click += (_, _) =>
        {
            var url = SelectedAssetUrl();
            if (!string.IsNullOrEmpty(url) && !OpenBrowser(url))
                statusLabel.Text = L("无法打开浏览器。", "Could not open the browser.");
        };

        Retranslate();
    }

    string L(string zh, string en) => pet.L(zh, en);

    static ParsedVersion ParseVersion(string raw)
    {
        var m = VersionPattern.Match(raw.Trim());
        if (!m.Success) return default;
        int major = int.Parse(m.Groups[1].Value);
        int minor = int.Parse(m.Groups[2].Value);
        int patch = int.Parse(m.Groups[3].Value);
        string suffix = m.Groups[4].Value.ToLowerInvariant();
        int stage = suffix switch
        {
            "alpha" => 1,
            "beta" => 2,
            "beta-rc" => 3,
            "rc" => 4,
            _ => 5
        };
        int iter = int.TryParse(m.Groups[5].Value, out int n) ? n : 0;
        return new ParsedVersion(major, minor, patch, stage, iter, true);
    }

    internal static int CompareVersions(string a, string b)
    {
        var left = ParseVersion(a);
        var right = ParseVersion(b);
        if (!left.Valid || !right.Valid) return 0;
        int c = left.Major.CompareTo(right.Major);
        if (c != 0) return c;
        c = left.Minor.CompareTo(right.Minor);
        if (c != 0) return c;
        c = left.Patch.CompareTo(right.Patch);
        if (c != 0) return c;
        c = left.Stage.CompareTo(right.Stage);
        return c != 0 ? c : left.Iteration.CompareTo(right.Iteration);
    }

    internal static bool OpenBrowser(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    async Task CheckUpdatesAsync()
    {
        if (checking) return;
        checking = true;
        checkedOnce = false;
        releases.Clear();
        checkBtn.IsEnabled = false;
        RenderState();

        try
        {
            var collected = new List<ReleaseEntry>();
            for (int page = 1; page <= 5; page++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get,
                    $"https://api.github.com/repos/At-PetAdmin/At-Pet/releases?per_page=100&page={page}");
                req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                req.Headers.TryAddWithoutValidation("User-Agent", "At-Pet/" + CurrentVersion);

                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                if (!resp.IsSuccessStatusCode)
                {
                    Fail(L("检查更新失败，请检查网络或 GitHub 请求额度后重试。仍可打开发布页面手动下载。",
                        "Could not check updates. Check your connection or GitHub rate limit, then retry. You can still open the releases page."));
                    return;
                }
                await using var stream = await resp.Content.ReadAsStreamAsync();
                using var ms = new MemoryStream();
                byte[] buffer = new byte[16384];
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    ms.Write(buffer, 0, read);
                    if (ms.Length > 4 * 1024 * 1024)
                    {
                        Fail(L("发布信息格式无效，请稍后重试。", "Invalid release response. Please retry later."));
                        return;
                    }
                }
                using var doc = JsonDocument.Parse(ms.ToArray());
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Fail(L("发布信息格式无效，请稍后重试。", "Invalid release response. Please retry later."));
                    return;
                }
                int count = 0;
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    count++;
                    if (item.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) continue;
                    string tag = item.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
                    string html = item.TryGetProperty("html_url", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() ?? "" : "";
                    var parsed = ParseVersion(tag);
                    if (!parsed.Valid || !html.StartsWith(RepositoryUrl + "/releases/tag/", StringComparison.Ordinal))
                        continue;
                    bool pre = (item.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True) || parsed.Stage < 5;
                    string body = item.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
                    var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (item.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var a in arr.EnumerateArray())
                        {
                            string name = a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
                            string dl = a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
                            if (name.Length > 0 && dl.StartsWith(RepositoryUrl + "/releases/download/", StringComparison.Ordinal))
                                assets[name] = dl;
                        }
                    }
                    collected.Add(new ReleaseEntry(tag, html, body, pre, assets));
                }
                if (count < 100) break;
            }

            releases = collected;
            checking = false;
            checkedOnce = true;
            checkBtn.IsEnabled = true;
            RenderState();
        }
        catch
        {
            Fail(L("检查更新失败，请检查网络或 GitHub 请求额度后重试。仍可打开发布页面手动下载。",
                "Could not check updates. Check your connection or GitHub rate limit, then retry. You can still open the releases page."));
        }

        void Fail(string message)
        {
            releases.Clear();
            checking = false;
            checkedOnce = false;
            checkBtn.IsEnabled = true;
            RenderState();
            statusLabel.Text = message;
        }
    }

    ReleaseEntry? LatestForSelectedChannel()
    {
        bool wantPrerelease = channelCombo.SelectedIndex == 1;
        ReleaseEntry? best = null;
        foreach (var r in releases)
        {
            if (r.Prerelease != wantPrerelease) continue;
            if (best == null || CompareVersions(r.Tag, best.Value.Tag) > 0)
                best = r;
        }
        return best;
    }

    internal static string? FindInstaller(Dictionary<string, string> assets, string arch) =>
        assets.GetValueOrDefault($"At-Pet-windows-{arch}-Setup.exe");

    string? SelectedAssetUrl()
    {
        var latest = LatestForSelectedChannel();
        if (latest == null) return null;
        string arch = archCombo.SelectedIndex == 1 ? "arm64" : "amd64";
        return FindInstaller(latest.Value.Assets, arch);
    }

    void RenderState()
    {
        downloadBtn.IsEnabled = false;
        notesBox.Text = "";
        if (checking)
        {
            statusLabel.Text = L("正在查询 GitHub 发布信息…", "Checking GitHub releases…");
            return;
        }
        if (!checkedOnce)
        {
            statusLabel.Text = L("选择正式版或测试版，然后检查更新。", "Choose a channel, then check for updates.");
            return;
        }
        var latest = LatestForSelectedChannel();
        if (latest == null)
        {
            statusLabel.Text = L("此通道暂无已发布版本。", "No published release in this channel.");
            return;
        }
        int cmp = CompareVersions(latest.Value.Tag, CurrentVersion);
        string msg = cmp > 0
            ? L($"可获取 {latest.Value.Tag}。", $"{latest.Value.Tag} is available.")
            : cmp == 0
                ? L($"当前正在使用 {latest.Value.Tag}。", $"You are using {latest.Value.Tag}.")
                : L($"此通道最新版本为 {latest.Value.Tag}，早于当前使用的版本。",
                    $"Latest in this channel: {latest.Value.Tag}. This is older than your current version.");
        string? asset = SelectedAssetUrl();
        if (string.IsNullOrEmpty(asset))
            msg += "\n" + L("此架构的安装包尚未上传。", "The package for this architecture is not available yet.");
        statusLabel.Text = msg;
        notesBox.Text = latest.Value.Body;
        downloadBtn.IsEnabled = !string.IsNullOrEmpty(asset);
    }

    public void Retranslate()
    {
        syncing = true;
        int prevChannel = channelCombo.SelectedIndex;
        if (prevChannel < 0)
            prevChannel = ParseVersion(CurrentVersion) is { Valid: true, Stage: < 5 } ? 1 : 0;
        channelCombo.ItemsSource = new[]
        {
            L("正式版", "Stable releases"),
            L("测试版／预发布", "Beta / prereleases")
        };
        channelCombo.SelectedIndex = prevChannel;
        currentLabel.Text = L($"当前版本：{CurrentVersion}", $"Current version: {CurrentVersion}");
        descLabel.Text = L(
            "下载 Windows 主客户端（WinUI）。退出 At-Pet 后双击安装，升级时保留设置和桌宠。此安装包不会更新 Avalonia 版。",
            "Download the Windows (WinUI) installer. Quit At-Pet and run it to install or upgrade in place, keeping your settings and pets. This does not update the Avalonia client.");
        checkBtn.Content = L("检查更新", "Check for updates");
        releasePageBtn.Content = L("查看发布说明", "Release notes on GitHub");
        downloadBtn.Content = L("下载此版本", "Download this version");
        notesBox.PlaceholderText = L("检查更新后在这里显示发布说明。", "Release notes appear here after checking.");
        syncing = false;
        RenderState();
    }

    public void ApplyPalette(UiPalette p)
    {
        currentLabel.Foreground = new SolidColorBrush(p.Text);
        descLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        statusLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        UiTheme.StyleInput(channelCombo, p);
        UiTheme.StyleInput(archCombo, p);
        UiTheme.StyleInput(notesBox, p);
        UiTheme.StyleSecondaryButton(checkBtn, p);
        UiTheme.StyleSecondaryButton(releasePageBtn, p);
        UiTheme.StylePrimaryButton(downloadBtn, p);
    }
}
