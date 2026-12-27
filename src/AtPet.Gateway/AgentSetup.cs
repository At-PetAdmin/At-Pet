using System.Collections.Immutable;
using System.Security.Principal;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway;

[Flags]
public enum AgentPresence { None = 0, Command = 1, DesktopApp = 2 }

public enum SetupKind
{
    /// <summary>At-Pet can add its hooks to the Agent's configuration, or install its plugin.</summary>
    Automatic,
    /// <summary>The user adds the hooks from <see cref="AgentSetup.Snippet"/> to the Agent's configuration.</summary>
    Manual,
    /// <summary>The user starts the Agent through the bridge, with the command from <see cref="AgentSetup.Snippet"/>.</summary>
    Launcher,
    /// <summary>No bundled sender; the Agent has to call the HTTP API itself.</summary>
    External
}

/// <summary>
/// Connects an Agent to the gateway. Runs only when the user asks, never executes a hook, never writes a
/// token, and backs up every user file it changes.
/// </summary>
/// <param name="bridgeSource">atpet-bridge.exe as shipped with the app.</param>
/// <param name="bridgeDirectory">Stable per-user folder it is copied to, so hooks survive moving the app.</param>
public sealed class AgentSetup(string userProfile, string bridgeSource, string bridgeDirectory,
    string? codexHome = null, string? xdgConfigHome = null, string? copilotHome = null,
    string? workBuddyConfigDir = null)
{
    const string DefaultUrl = "http://127.0.0.1:8765";

    readonly BridgeInstaller bridge = new(bridgeSource, bridgeDirectory);

    /// <param name="credentialsDirectory">The bridge is installed next to it, see <see cref="BridgeDirectory"/>.</param>
    public static AgentSetup ForCurrentUser(string credentialsDirectory, string bridgeSource) => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), bridgeSource,
        BridgeDirectory(Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(credentialsDirectory))!, "bridge")),
        Environment.GetEnvironmentVariable("CODEX_HOME"), Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
        Environment.GetEnvironmentVariable("COPILOT_HOME"), Environment.GetEnvironmentVariable("WORKBUDDY_CONFIG_DIR"));

    /// <summary>
    /// A user name with a space puts one into every path of the profile, and then hooks would fail in some shells.
    /// Such users get a private folder in ProgramData. It is directly in there, because the owner of a folder in
    /// between could replace it.
    /// </summary>
    internal static string BridgeDirectory(string preferred)
    {
        if (ShellCommand.IsPlain(preferred) || !OperatingSystem.IsWindows()) return preferred;
        using var user = WindowsIdentity.GetCurrent();
        string elsewhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), $"At-Pet-{user.User}");
        return ShellCommand.IsPlain(elsewhere) ? elsewhere : preferred;
    }

    /// <summary>Unknown Agents are <see cref="SetupKind.External"/>.</summary>
    public SetupKind KindOf(string agentKey) => AgentCatalog.Find(agentKey)?.Setup ?? SetupKind.External;

    public static bool UsesPlugin(string key) =>
        AgentCatalog.Find(key) is { Setup: SetupKind.Automatic, BridgeProfile: "" };

    /// <summary>The file automatic setup writes, otherwise null.</summary>
    public string? TargetFile(string agentKey) => agentKey switch
    {
        "claudecode" => InProfile(".claude/settings.json"),
        "openaicodex" => Path.Combine(Chosen(codexHome) ?? InProfile(".codex"), "hooks.json"),
        "githubcopilot" => Path.Combine(Chosen(copilotHome) ?? InProfile(".copilot"), "hooks", "atpet.json"),
        "workbuddy" => Path.Combine(Chosen(workBuddyConfigDir) ?? InProfile(".workbuddy"), "settings.json"),
        "commandcode" => InProfile(".commandcode/settings.json"),
        "qwencode" => InProfile(".qwen/settings.json"),
        "qoder" => InProfile(".qoder/settings.json"),
        "opencode" => Path.Combine(ConfigHome, "opencode", "plugins", "at-pet.ts"),
        "mimocode" => Path.Combine(ConfigHome, "mimocode", "plugins", "at-pet.js"),
        _ => null
    };

    /// <summary><see cref="TargetFile"/> belongs to At-Pet alone, so there are no entries of the user in it.</summary>
    public bool OwnsTargetFile(string agentKey) =>
        AgentCatalog.Find(agentKey) is { Setup: SetupKind.Automatic } profile && (profile.BridgeProfile == "" || profile.Format == HookFormat.Copilot);

    /// <summary>
    /// Text for manual setup, otherwise null. It runs the installed bridge, see <see cref="InstallBridge"/>.
    /// docs/integrations.md has a section for each Agent that says what to do with it.
    /// </summary>
    /// <exception cref="SetupException">The bridge folder contains characters a shell would interpret.</exception>
    public string? Snippet(string agentKey, int port) => AgentCatalog.Find(agentKey) switch
    {
        { Setup: SetupKind.Manual, Format: HookFormat.Script } profile => HookSnippet.Script(bridge.Executable, profile.BridgeProfile, UrlOf(port)),
        { Setup: SetupKind.Manual } profile => HookSnippet.Create(profile.Format, HookCommandFor(profile, port), profile.HookEvents),
        { Setup: SetupKind.Launcher } => $"{ShellCommand.Program(bridge.Executable)} run-mimoagent --url {UrlOf(port)}",
        _ => null
    };

    /// <summary>Installs or updates the bridge without touching any Agent's configuration.</summary>
    /// <exception cref="SetupException">The bridge could not be copied.</exception>
    public void InstallBridge() => Access(bridge.Executable, () =>
    {
        bridge.Install();
        return true;
    });

    /// <summary>
    /// After an update of the app, hooks would keep running the bridge of the earlier version. Does nothing for users
    /// who never connected an Agent.
    /// </summary>
    /// <exception cref="InvalidDataException">Its folder is a link.</exception>
    /// <exception cref="IOException">The bridge could not be copied.</exception>
    /// <exception cref="UnauthorizedAccessException">The bridge could not be copied.</exception>
    public void UpdateBridge()
    {
        if (File.Exists(bridge.Executable)) bridge.Install();
    }

    /// <returns>Backups made of files that existed before.</returns>
    /// <exception cref="ArgumentException">The Agent has no automatic setup.</exception>
    /// <exception cref="SetupException">The configuration cannot be changed, or the bridge could not be copied.</exception>
    public ImmutableArray<string> Configure(string agentKey, int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        if (AgentCatalog.Find(agentKey) is not { Setup: SetupKind.Automatic } profile || TargetFile(agentKey) is not { } target)
            throw new ArgumentException("This Agent has no automatic setup.", nameof(agentKey));
        return profile switch
        {
            { BridgeProfile: "" } => InstallPlugin(agentKey, target, port),
            { Format: HookFormat.Copilot } => InstallCopilotHooks(profile, target, port),
            _ => ConfigureHooks(profile, target, port)
        };
    }

    /// <summary>Slow (PATH and shortcuts); call off the UI thread. Only contains detected Agents.</summary>
    public static ImmutableDictionary<string, AgentPresence> Detect() => new AgentDetector(
        Environment.GetEnvironmentVariable("PATH") ?? "",
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        ]).Detect();

    ImmutableArray<string> ConfigureHooks(AgentProfile profile, string target, int port)
    {
        // Everything that can be wrong with the user's file is found before anything is installed.
        string? content = Access(target, () => File.Exists(target) ? File.ReadAllText(target) : null);
        string? merged = HookConfiguration.Merge(content, HookCommandFor(profile, port), profile.HookEvents, profile.Key);
        InstallBridge();
        return merged is not null && Write(target, merged) is { } backup ? [backup] : [];
    }

    ImmutableArray<string> InstallCopilotHooks(AgentProfile profile, string target, int port)
    {
        string hooks = CopilotHooks.Create(HookCommandFor(profile, port), profile.HookEvents);
        InstallBridge();
        return Write(target, hooks) is { } backup ? [backup] : [];
    }

    /// <summary>These hosts load JavaScript into their own process, so the sender cannot be the bridge.</summary>
    static ImmutableArray<string> InstallPlugin(string agentKey, string target, int port)
    {
        string helper = agentKey == "mimocode" ? "at-pet-client-auth.mjs" : "client-auth.mjs";
        string?[] backups =
        [
            Write(Path.Combine(Path.GetDirectoryName(target)!, helper), Resource("client-auth.mjs")),
            Write(target, Resource(Path.GetFileName(target)).Replace(DefaultUrl, UrlOf(port)))
        ];
        return [.. backups.OfType<string>()];
    }

    static string? Write(string path, string content) => Access(path, () => UserFile.Write(path, content));

    /// <summary>What went wrong says too little without the file, and .NET only says it in English.</summary>
    static T Access<T>(string path, Func<T> work)
    {
        try { return work(); }
        catch (InvalidDataException error) { throw new SetupException(SetupProblem.Link, path, error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new SetupException(SetupProblem.Inaccessible, path, error);
        }
    }

    string HookCommandFor(AgentProfile profile, int port) => $"{ShellCommand.Program(bridge.Executable)} hook --profile {profile.BridgeProfile} --url {UrlOf(port)}";

    string ConfigHome => Chosen(xdgConfigHome) ?? InProfile(".config");
    /// <summary>A folder from an environment variable. Agents would resolve a relative one from their own folder.</summary>
    static string? Chosen(string? folder) => Path.IsPathFullyQualified(folder ?? "") ? folder : null;
    string InProfile(string relative) => Path.GetFullPath(relative, userProfile);
    static string UrlOf(int port) => $"http://127.0.0.1:{port}";

    static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(AgentSetup).Assembly.GetManifestResourceStream("senders/" + name)!);
        return reader.ReadToEnd();
    }
}
