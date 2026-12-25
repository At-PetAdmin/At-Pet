using System.Buffers;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AtPet.Gateway.Security;

/// <summary>
/// The private file every sender finds its token in. Senders read it directly, so its place, name and format
/// are a contract. A store that cannot be used is reported and never replaced: that would revoke all tokens.
/// </summary>
internal sealed class CredentialStore(string directory)
{
    public const string FileName = "clients.json";
    const int MaxBytes = 1024 * 1024, MaxClients = 256;
    /// <summary>Stores older than this revision predate the Agents in <see cref="AddedByRevision"/>.</summary>
    const int BundledAgentsRevision = 1;
    static readonly ImmutableArray<string> AddedByRevision = ["grokbuild", "mimocode", "xiaomimimoagent"];
    static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);

    static readonly SearchValues<char> TokenCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-");
    static readonly SearchValues<char> IdCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    readonly string path = Path.Combine(directory, FileName);

    /// <summary>Creates the store on first use and adds missing bundled Agents once.</summary>
    /// <exception cref="InvalidDataException">The store exists but is damaged.</exception>
    public async Task<ImmutableArray<Credential>> OpenAsync(CancellationToken cancel = default)
    {
        PrivateDirectory.Prepare(directory);
        await using var exclusive = await LockAsync(cancel).ConfigureAwait(false);
        var file = new FileInfo(path);
        PrivateDirectory.RejectLink(file);
        if (!file.Exists)
        {
            var created = Create();
            var issued = Read(created);
            Save(created);
            return issued;
        }
        if (file.Length > MaxBytes) throw new InvalidDataException("The credential store is too large.");
        try
        {
            var store = JsonNode.Parse(await File.ReadAllTextAsync(path, cancel).ConfigureAwait(false)) as JsonObject
                ?? throw Damaged();
            var credentials = Read(store);
            if (!AddMissingAgents(store, credentials)) return credentials;
            credentials = Read(store);
            Save(store);
            return credentials;
        }
        // JsonNode reports an unexpected type as InvalidOperationException, a duplicate key as ArgumentException.
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new InvalidDataException("The credential store is damaged.", error);
        }
    }

    static JsonObject Create() => new()
    {
        ["version"] = 1,
        ["bundledAgentsRevision"] = BundledAgentsRevision,
        ["clients"] = new JsonArray([Issue("admin"), Issue("external"), .. AgentCatalog.All.Select(agent => Issue(agent.Key))])
    };

    static JsonNode Issue(string id) => new JsonObject
    {
        ["id"] = id,
        ["agentKey"] = id == "admin" ? null : id,
        ["administrator"] = id == "admin",
        ["token"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))
    };

    static ImmutableArray<Credential> Read(JsonObject store)
    {
        if (store["version"]?.GetValue<int>() != 1 || store["clients"] is not JsonArray { Count: > 0 and <= MaxClients } rows)
            throw Damaged();
        ImmutableArray<Credential> credentials = [.. rows.Select(ReadClient)];
        if (credentials.DistinctBy(entry => entry.Client.Id).Count() != credentials.Length
            || credentials.DistinctBy(entry => entry.Token).Count() != credentials.Length) throw Damaged();
        return credentials;
    }

    static Credential ReadClient(JsonNode? row)
    {
        // Trimmed because the first versions of At-Pet accepted hand-written entries with spaces.
        string id = row?["id"]?.GetValue<string>().Trim() ?? "";
        string agent = row?["agentKey"]?.GetValue<string>().Trim() ?? "";
        string token = row?["token"]?.GetValue<string>() ?? "";
        bool administrator = row?["administrator"]?.GetValue<bool>() ?? false;
        bool valid = id.Length is > 0 and <= 128 && !id.ContainsAnyExcept(IdCharacters)
            && token.Length is >= 32 and <= 256 && !token.ContainsAnyExcept(TokenCharacters)
            && (administrator || agent != "" && agent == AgentCatalog.Normalize(agent));
        return valid ? new(new(id, agent, administrator), token) : throw Damaged();
    }

    /// <summary>Happens once per store, so that a client the user removes later stays removed.</summary>
    static bool AddMissingAgents(JsonObject store, ImmutableArray<Credential> known)
    {
        if ((store["bundledAgentsRevision"]?.GetValue<int>() ?? 0) >= BundledAgentsRevision) return false;
        var rows = store["clients"]!.AsArray();
        foreach (string key in AddedByRevision)
            if (rows.Count < MaxClients && known.All(entry => entry.Client.Id != key)) rows.Add(Issue(key));
        store["bundledAgentsRevision"] = BundledAgentsRevision;
        return true;
    }

    void Save(JsonObject store)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}";
        try
        {
            File.WriteAllText(temporary, store.ToJsonString());
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    /// <summary>
    /// Two starting instances must not both create a store. The lock is the open handle; a file left over from
    /// a power loss is simply opened again.
    /// </summary>
    async Task<FileStream> LockAsync(CancellationToken cancel)
    {
        string lockPath = Path.Combine(directory, "clients.lock");
        long started = Environment.TickCount64;
        while (true)
        {
            try
            {
                return new(lockPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            // Access is denied for a moment while the previous owner's file is being deleted.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                && Environment.TickCount64 - started < LockTimeout.TotalMilliseconds)
            {
                await Task.Delay(50, cancel).ConfigureAwait(false);
            }
        }
    }

    static InvalidDataException Damaged() => new("The credential store is damaged.");
}
