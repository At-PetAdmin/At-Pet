using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace AtPet;

public sealed class DesktopSettings
{
    public string Selected { get; set; } = PetLibrary.DefaultId;
    public bool FreeMovement { get; set; } = true;
    public bool Gravity { get; set; }
    public double GravityScale { get; set; } = 1;
    public int ApiPort { get; set; } = 8765;
    public bool AuthenticationRequired { get; set; } = true;
    public bool ShowSubagents { get; set; }
    public bool? AgentGateway { get; set; }
    public bool? PermissionForwarding { get; set; }
    public Dictionary<string, bool> MonitorAgents { get; set; } = [];
    public Dictionary<string, string> AgentPets { get; set; } = [];
    public string Language { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh_CN" : "en";
    public string Theme { get; set; } = "system";
    public string Material { get; set; } = "mica";
    public bool AutoDoNotDisturb { get; set; } = true;
    public bool CompletionSound { get; set; } = true;
    public Dictionary<string, string> Personalities { get; set; } = [];
    public Dictionary<string, string> ChatPrompts { get; set; } = [];
    public Dictionary<string, int> SizePercent { get; set; } = [];
    public Dictionary<string, int> AnimationFps { get; set; } = [];

    public int Size(string id) => Math.Clamp(SizePercent.GetValueOrDefault(id, 100), 50, 200);
    public int Fps(string id, Clip clip) => Math.Clamp(AnimationFps.GetValueOrDefault(Key(id, clip.Name), clip.Fps), 1, 30);
    public string Personality(string id) =>
        Personalities.GetValueOrDefault(id) is ("lively" or "quiet" or "focused") and var p ? p : "balanced";
    public static string Key(string id, string animation) => Uri.EscapeDataString(id) + "/" + Uri.EscapeDataString(animation);
}

public sealed class SettingsStore(string data)
{
    private readonly string path = Path.Combine(data, "v2", "desktop.json");
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public string? LastSaveError { get; private set; }

    // Align with integrations/agent-bridge/client-auth.mjs on macOS and Linux.
    public static string ResolveDataDirectory(bool isWindows, bool isMacOS, string appData, string userProfile, string? xdgDataHome)
    {
        string root = isWindows
            ? appData
            : isMacOS
                ? Path.Combine(userProfile, "Library", "Application Support")
                : !string.IsNullOrWhiteSpace(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome)
                    ? xdgDataHome
                    : Path.Combine(userProfile, ".local", "share");
        return Path.Combine(root, "Ni-ShuWu", "At-Pet");
    }

    public static string DefaultDirectory => ResolveDataDirectory(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsMacOS(),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetEnvironmentVariable("XDG_DATA_HOME"));

    public DesktopSettings Load(Func<DesktopSettings>? defaults = null)
    {
        if (File.Exists(path) || File.Exists(path + ".bak"))
            return Read(path) ?? Read(path + ".bak") ?? new DesktopSettings();

        var initial = defaults != null ? defaults() : new DesktopSettings();
        try
        {
            Save(initial);
            LastSaveError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            LastSaveError = ex.Message;
        }
        return initial;
    }

    static DesktopSettings? Read(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            using var stream = File.OpenRead(file);
            var saved = JsonSerializer.Deserialize<DesktopSettings>(stream);
            if (saved is not { SizePercent: not null, AnimationFps: not null } ||
                !double.IsFinite(saved.GravityScale)) return null;
            if (!PetLibrary.SafeName(saved.Selected)) saved.Selected = PetLibrary.DefaultId;
            if (saved.Language is not ("en" or "zh_CN")) saved.Language = "en";
            if (saved.Theme is not ("system" or "light" or "dark")) saved.Theme = "system";
            if (saved.Material is not ("solid" or "frosted" or "acrylic" or "mica")) saved.Material = "mica";
            saved.MonitorAgents ??= [];
            saved.AgentPets ??= [];
            saved.Personalities ??= [];
            saved.ChatPrompts ??= [];
            saved.GravityScale = Math.Clamp(saved.GravityScale, .1, 3);
            if (saved.ApiPort is < 1024 or > 65535) saved.ApiPort = 8765;
            return saved;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    public void Save(DesktopSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Format));
            if (!File.Exists(path))
                File.Move(temp, path);
            else
            {
                // Never rotate corrupt bytes into the last good backup.
                string backup = Read(path) == null ? path + ".corrupt-" + Guid.NewGuid().ToString("N") : path + ".bak";
                File.Replace(temp, path, backup);
            }
            LastSaveError = null;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

public sealed record ChatProvider(string Model, string BaseUrl, string Key)
{
    public static readonly ChatProvider Empty = new("", "", "");

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Model) && string.IsNullOrWhiteSpace(BaseUrl) && string.IsNullOrWhiteSpace(Key);

    public static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    public Uri? Endpoint()
    {
        string raw = BaseUrl.Trim();
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return null;
        if (string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || uri.Port <= 0)
            return null;
        bool https = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
        bool localHttp = uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && IsLoopbackHost(uri.Host);
        if (!https && !localHttp) return null;

        string path = uri.AbsolutePath.TrimEnd('/');
        if (path.Length == 0) path = "/v1";
        if (!path.EndsWith("/chat/completions", StringComparison.Ordinal))
            path += "/chat/completions";
        var builder = new UriBuilder(uri) { Path = path };
        return builder.Uri;
    }

    public bool IsValid
    {
        get
        {
            var url = Endpoint();
            if (url == null || string.IsNullOrWhiteSpace(Model)) return false;
            string trimmedKey = Key.Trim();
            if (trimmedKey.Length == 0 && !IsLoopbackHost(url.Host)) return false;
            return trimmedKey.All(c => c is >= (char)33 and <= (char)126);
        }
    }
}

public sealed class ChatProviderStore(string data)
{
    private readonly string path = Path.Combine(data, "v2", "chat-provider.dat");

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [SupportedOSPlatform("windows")]
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref DataBlob pDataIn, IntPtr szDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, uint dwFlags, out DataBlob pDataOut);

    [SupportedOSPlatform("windows")]
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, uint dwFlags, out DataBlob pDataOut);

    [SupportedOSPlatform("windows")]
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [SupportedOSPlatform("windows")]
    private static byte[]? TransformDpapi(byte[] input, bool encrypt)
    {
        if (input.Length == 0) return [];
        IntPtr inPtr = Marshal.AllocHGlobal(input.Length);
        try
        {
            Marshal.Copy(input, 0, inPtr, input.Length);
            var inBlob = new DataBlob { cbData = input.Length, pbData = inPtr };
            const uint CryptProtectUiForbidden = 0x1;
            bool ok = encrypt
                ? CryptProtectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out var outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob);
            if (!ok || outBlob.pbData == IntPtr.Zero || outBlob.cbData < 0) return null;
            try
            {
                byte[] output = new byte[outBlob.cbData];
                if (outBlob.cbData > 0) Marshal.Copy(outBlob.pbData, output, 0, outBlob.cbData);
                return output;
            }
            finally
            {
                LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(inPtr);
        }
    }

    public ChatProvider Load()
    {
        if (!File.Exists(path)) return ChatProvider.Empty;
        try
        {
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length is 0 or > 65536) return ChatProvider.Empty;
            byte[]? plain = OperatingSystem.IsWindows() ? TransformDpapi(raw, encrypt: false) : raw;
            if (plain == null || plain.Length == 0) return ChatProvider.Empty;
            var loaded = JsonSerializer.Deserialize<ChatProvider>(plain);
            return loaded is { Model: not null, BaseUrl: not null, Key: not null } ? loaded : ChatProvider.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return ChatProvider.Empty;
        }
    }

    public bool Save(ChatProvider provider)
    {
        var normalized = new ChatProvider(provider.Model.Trim(), provider.BaseUrl.Trim(), provider.Key.Trim());
        try
        {
            if (normalized.IsEmpty)
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            if (!normalized.IsValid) return false;

            byte[] plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized));
            byte[]? payload = OperatingSystem.IsWindows() ? TransformDpapi(plain, encrypt: true) : plain;
            if (payload == null || payload.Length == 0) return false;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var fs = new FileStream(temp, options))
                {
                    fs.Write(payload);
                }
                File.Move(temp, path, overwrite: true);
                return true;
            }
            finally
            {
                try { File.Delete(temp); } catch { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
