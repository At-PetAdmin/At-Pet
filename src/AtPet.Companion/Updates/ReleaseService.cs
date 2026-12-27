using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace AtPet.Companion.Updates;

internal sealed record Installer(string Tag, string Name, long Size, string Digest)
{
    public string Url => $"https://github.com/At-PetAdmin/At-Pet/releases/download/{Tag}/{Name}";
}

/// <summary>Only the official stable WinUI installer for this machine. Never execute a URL from a response.</summary>
internal sealed class ReleaseService(HttpClient http, Architecture architecture)
{
    internal const string Latest = "https://api.github.com/repos/At-PetAdmin/At-Pet/releases/latest";
    const int MaxBytes = 256 * 1024 * 1024;

    public static ReleaseService Default { get; } = new(new HttpClient
    {
        MaxResponseContentBufferSize = 1024 * 1024,
        DefaultRequestHeaders = { { "User-Agent", "At-Pet-Updater" } }
    }, RuntimeInformation.OSArchitecture);

    public async Task<Installer?> CheckAsync(string current, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var bytes = await http.GetByteArrayAsync(Latest, timeout.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(bytes);
        var release = doc.RootElement;
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            !tag.StartsWith('v') || !Version.TryParse(tag.AsSpan(1), out var latest) ||
            latest.Build < 0 || latest.Revision >= 0 || tag != $"v{latest}")
            throw new InvalidDataException();

        string[] parts = current.Split('-', 2);
        var installed = Version.Parse(parts[0]);
        if (latest < installed || latest == installed && parts.Length == 1) return null;

        string arch = architecture switch
        {
            Architecture.X64 => "amd64",
            Architecture.Arm64 => "arm64",
            _ => throw new InvalidDataException()
        };
        string name = $"At-Pet-windows-{arch}-Setup.exe";
        var file = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        long size = file.GetProperty("size").GetInt64();
        string digest = file.GetProperty("digest").GetString() ?? "";
        if (size is <= 0 or > MaxBytes || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            digest.Length != 71 || !digest.Skip(7).All(Uri.IsHexDigit)) throw new InvalidDataException();
        return new(tag, name, size, digest[7..]);
    }

    /// <summary>The caller supplies a fresh private working directory and keeps the verified file open until launch.</summary>
    public async Task<FileStream> DownloadAsync(Installer installer, string directory, IProgress<int> progress, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var token = timeout.Token;
        using var response = await http.GetAsync(installer.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != installer.Size)
            throw new InvalidDataException();

        string path = Path.Combine(directory, installer.Name);
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
        {
            byte[] buffer = new byte[81920];
            long total = 0;
            int last = -1;
            while (await input.ReadAsync(buffer, token).ConfigureAwait(false) is int count && count > 0)
            {
                total += count;
                if (total > installer.Size) throw new InvalidDataException();
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                int percent = (int)(total * 100 / installer.Size);
                if (percent != last) progress.Report(last = percent);
            }
            if (total != installer.Size) throw new InvalidDataException();
        }

        // Preserve Windows' normal warning for programs obtained from the Internet.
        if (OperatingSystem.IsWindows())
            await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n", token).ConfigureAwait(false);
        var verified = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        try
        {
            byte[] hash = await SHA256.HashDataAsync(verified, token).ConfigureAwait(false);
            if (!Convert.ToHexString(hash).Equals(installer.Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            return verified;
        }
        catch
        {
            verified.Dispose();
            throw;
        }
    }
}
