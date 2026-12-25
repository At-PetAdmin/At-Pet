using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AtPet.Gateway;

internal sealed class Client(string id, string agentKey, bool admin, string token)
{
    public string Id { get; } = id;
    public string AgentKey { get; } = agentKey;
    public bool Admin { get; } = admin;
    readonly byte[] secret = Encoding.UTF8.GetBytes(token);
    public bool Matches(byte[] candidate) => CryptographicOperations.FixedTimeEquals(candidate, secret);
}

internal static class Credentials
{
    // Align with integrations/agent-bridge/client-auth.mjs on every platform.
    public static string ResolveDirectory(bool isWindows, bool isMacOS, string localAppData, string userProfile, string? xdgDataHome)
    {
        string root = isWindows
            ? localAppData
            : isMacOS
                ? Path.Combine(userProfile, "Library", "Application Support")
                : !string.IsNullOrWhiteSpace(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome)
                    ? xdgDataHome
                    : Path.Combine(userProfile, ".local", "share");
        return Path.Combine(root, "Ni-ShuWu", "At-Pet", "api-security");
    }

    public static string DirectoryPath => ResolveDirectory(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsMacOS(),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetEnvironmentVariable("XDG_DATA_HOME"));

    static FileStream AcquireLock(string lockPath)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(lockPath, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException) when (attempt < 3 && File.Exists(lockPath))
            {
                var info = new FileInfo(lockPath);
                if (DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromSeconds(30))
                {
                    try { File.Delete(lockPath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                Thread.Sleep(100);
            }
        }
    }

    static void RejectLink(FileSystemInfo entry)
    {
        if (entry.LinkTarget != null || entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Unexpected credential link");
    }

    [SupportedOSPlatform("windows")]
    static void Protect(DirectoryInfo dir)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
        dir.SetAccessControl(acl);
    }

    static JsonObject Issue(string id) => new()
    {
        ["id"] = id, ["agentKey"] = id == "admin" ? null : id, ["administrator"] = id == "admin",
        ["token"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))
    };

    public static Client[] Open(string directory)
    {
        var dir = new DirectoryInfo(directory);
        RejectLink(dir);
        dir.Create();
        if (OperatingSystem.IsWindows()) Protect(dir);
        else File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string path = Path.Combine(directory, "clients.json");
        using var guard = AcquireLock(Path.Combine(directory, "clients.lock"));
        var file = new FileInfo(path);
        RejectLink(file);
        bool write = !file.Exists;
        JsonObject root;
        if (write)
        {
            var entries = new JsonArray(Issue("admin"), Issue("external"));
            foreach (var a in Agent.All) entries.Add(Issue(a.Key));
            root = new() { ["version"] = 1, ["bundledAgentsRevision"] = 1, ["clients"] = entries };
        }
        else
        {
            if (file.Length > 1024 * 1024) throw new InvalidDataException("Oversized credential store");
            root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException();
        }
        if (root["version"]?.GetValue<int>() != 1 || root["clients"] is not JsonArray { Count: > 0 and <= 256 } rows)
            throw new InvalidDataException("Invalid credential store");

        HashSet<string> ids = [], tokens = [];
        List<Client> clients = [];
        void Parse(JsonNode? row)
        {
            string id = row?["id"]?.GetValue<string>().Trim() ?? "";
            string agent = row?["agentKey"]?.GetValue<string>().Trim() ?? "";
            string token = row?["token"]?.GetValue<string>() ?? "";
            bool admin = row?["administrator"]?.GetValue<bool>() ?? false;
            if (!Regex.IsMatch(id, @"\A[A-Za-z0-9._-]{1,128}\z") || !ids.Add(id) ||
                !Regex.IsMatch(token, @"\A[A-Za-z0-9_-]{32,256}\z") || !tokens.Add(token) ||
                !admin && (agent.Length == 0 || agent != Agent.Normalize(agent)))
                throw new InvalidDataException("Invalid credential entry");
            clients.Add(new(id, agent, admin, token));
        }
        foreach (var row in rows) Parse(row);
        if ((root["bundledAgentsRevision"]?.GetValue<int>() ?? 0) < 1)
        {
            foreach (string key in new[] { "grokbuild", "mimocode", "xiaomimimoagent" })
            {
                if (ids.Contains(key) || rows.Count == 256) continue;
                var row = Issue(key);
                Parse(row);
                rows.Add(row);
            }
            root["bundledAgentsRevision"] = 1;
            write = true;
        }
        if (write)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var output = new FileStream(temp, options)) JsonSerializer.Serialize(output, root);
                File.Move(temp, path, file.Exists);
            }
            finally { File.Delete(temp); }
        }
        return clients.ToArray();
    }
}
