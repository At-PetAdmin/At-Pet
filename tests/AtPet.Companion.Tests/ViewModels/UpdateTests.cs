using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.Updates;
using AtPet.Companion.ViewModels;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class UpdateTests
{
    static readonly byte[] Payload = "installer fixture"u8.ToArray();
    static readonly string Digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Payload));
    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    static string Release(string tag = "v2.0.10") => $$"""
        {"tag_name":"{{tag}}","prerelease":false,"draft":false,"assets":[
          {"name":"At-Pet-windows-amd64-Setup.exe","size":{{Payload.Length}},"digest":"{{Digest}}",
           "browser_download_url":"https://example.org/not-the-installer"},
          {"name":"At-Pet-windows-arm64-Setup.exe","size":{{Payload.Length}},"digest":"{{Digest}}"}]}
        """;

    sealed class Server(string release, byte[] payload) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public bool StallDownload { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            string url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            if (StallDownload && url != ReleaseService.Latest) return WaitForCancellation(cancel);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = url == ReleaseService.Latest ? new StringContent(release) : new ByteArrayContent(payload)
            });
        }

        static async Task<HttpResponseMessage> WaitForCancellation(CancellationToken cancel)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancel);
            throw new InvalidOperationException();
        }
    }

    [Theory]
    [InlineData("2.0.9", true)]
    [InlineData("2.0.10-beta1", true)]
    [InlineData("2.0.10", false)]
    [InlineData("2.1.0", false)]
    public async Task Only_newer_stable_releases_are_offered(string version, bool available)
    {
        using var http = new HttpClient(new Server(Release(), Payload));
        var result = await new ReleaseService(http, Architecture.X64).CheckAsync(version, Cancel);
        Assert.Equal(available, result != null);
    }

    [Theory]
    [InlineData("v2.0.10", "v2.0.10-beta1")]
    [InlineData("v2.0.10", "v2.0.10/../bad")]
    [InlineData("false", "true")]
    [InlineData("sha256:", "sha512:")]
    [InlineData("amd64", "other")]
    public async Task Rejects_unusable_release_metadata(string from, string to)
    {
        var server = new Server(Release().Replace(from, to), Payload);
        using var http = new HttpClient(server);
        var service = new ReleaseService(http, Architecture.X64);
        await Assert.ThrowsAnyAsync<Exception>(() => service.CheckAsync("2.0.1", Cancel));
        Assert.Equal([ReleaseService.Latest], server.Requests);
    }

    [Theory]
    [InlineData(Architecture.X64, "amd64")]
    [InlineData(Architecture.Arm64, "arm64")]
    public void Checks_before_downloading_and_confirms_before_launching(Architecture architecture, string arch) => UiLoop.Run(async ui =>
    {
        await using var test = await TestShell.OpenAsync(ui);
        var server = new Server(Release(), Payload);
        using var http = new HttpClient(server);
        var update = new UpdateViewModel(test.Host.Settings, test.Shell.Strings, test.Dialogs, new(http, architecture), "2.0.1");
        string? launched = null;
        update.Install += file => launched = file;
        await update.RunCommand.ExecuteAsync(null);
        Assert.Single(server.Requests);
        Assert.Contains("v2.0.10", update.Status);
        await update.RunCommand.ExecuteAsync(null);
        Assert.Null(launched);
        Assert.Single(test.Dialogs.Questions);
        Assert.Equal($"https://github.com/At-PetAdmin/At-Pet/releases/download/v2.0.10/At-Pet-windows-{arch}-Setup.exe", server.Requests[1]);

        test.Shell.General.HasGravity = true;
        test.Dialogs.Confirms = true;
        await update.RunCommand.ExecuteAsync(null);
        Assert.NotNull(launched);
        try
        {
            Assert.Equal(Payload, File.ReadAllBytes(launched));
            Assert.Contains("\"gravity\": true", File.ReadAllText(test.Profile.Paths.SettingsFile));
        }
        finally
        {
            File.Delete(launched);
            Directory.Delete(Path.GetDirectoryName(launched)!);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_truncated_or_modified_download_never_reaches_the_installer(bool truncate) => UiLoop.Run(async ui =>
    {
        await using var test = await TestShell.OpenAsync(ui);
        using var http = new HttpClient(new Server(Release(), truncate ? Payload[..^1] : new byte[Payload.Length]));
        var update = new UpdateViewModel(test.Host.Settings, test.Shell.Strings, test.Dialogs, new(http, Architecture.X64), "2.0.1");
        test.Dialogs.Confirms = true;
        update.Install += _ => Assert.Fail("Bad download launched");
        await update.RunCommand.ExecuteAsync(null);
        await update.RunCommand.ExecuteAsync(null);
        Assert.Empty(test.Dialogs.Questions);
        Assert.Contains("verify", update.Status);
        Assert.Equal("Check for updates", update.Button);
    });

    [Fact]
    public void Cancelling_an_active_download_allows_retry() => UiLoop.Run(async ui =>
    {
        await using var test = await TestShell.OpenAsync(ui);
        using var http = new HttpClient(new Server(Release(), Payload) { StallDownload = true });
        var update = new UpdateViewModel(test.Host.Settings, test.Shell.Strings, test.Dialogs, new(http, Architecture.X64), "2.0.1");
        await update.RunCommand.ExecuteAsync(null);
        var downloading = update.RunCommand.ExecuteAsync(null);
        Assert.True(update.IsBusy);
        update.RunCancelCommand.Execute(null);
        await downloading;
        Assert.True(update.IsReady);
        Assert.Equal("Download", update.Button);
        Assert.Empty(test.Dialogs.Questions);
    });

    [Fact]
    public void A_failed_save_prevents_exit_even_after_confirmation() => UiLoop.Run(async ui =>
    {
        await using var test = await TestShell.OpenAsync(ui);
        using var http = new HttpClient(new Server(Release(), Payload));
        var update = new UpdateViewModel(test.Host.Settings, test.Shell.Strings, test.Dialogs, new(http, Architecture.X64), "2.0.1");
        test.Dialogs.Confirms = true;
        update.Install += _ => Assert.Fail("Settings were not saved");
        await test.Host.Settings.FlushAsync();
        string file = test.Profile.Paths.SettingsFile;
        File.Delete(file);
        Directory.CreateDirectory(file);
        test.Shell.General.HasGravity = true;
        await update.RunCommand.ExecuteAsync(null);
        await update.RunCommand.ExecuteAsync(null);
        Assert.Single(test.Dialogs.Questions);
        Assert.Contains("could not be saved", update.Status);
        Directory.Delete(file);
        await test.Host.Settings.FlushAsync();
    });
}
