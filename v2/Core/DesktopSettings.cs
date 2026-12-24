using System.Globalization;
using System.Text.Json;

namespace AtPet;

public sealed class DesktopSettings
{
    public string Selected { get; set; } = "default";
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
    public Dictionary<string, int> SizePercent { get; set; } = [];
    public Dictionary<string, int> AnimationFps { get; set; } = [];

    public int Size(string id) => Math.Clamp(SizePercent.GetValueOrDefault(id, 100), 50, 200);
    public int Fps(string id, Clip clip) => Math.Clamp(AnimationFps.GetValueOrDefault(Key(id, clip.Name), clip.Fps), 1, 30);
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
            if (!PetLibrary.SafeName(saved.Selected)) saved.Selected = "default";
            if (saved.Language is not ("en" or "zh_CN")) saved.Language = "en";
            saved.MonitorAgents ??= [];
            saved.AgentPets ??= [];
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
