using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AtPet.Core.Settings;

/// <summary>settings.json, its backup, and the file of the previous version.</summary>
internal sealed class SettingsFile(AppPaths paths)
{
    const int SharingViolation = 32, LockViolation = 33;
    /// <summary>ReplaceFile was disturbed between its steps. Trying again completes them.</summary>
    const int UnableToRemoveReplaced = 1175, UnableToMoveReplacement = 1176, UnableToMoveReplacementAfterBackup = 1177;

    /// <summary>Settings that could not be read must not be lost, so starting may take this much longer.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    string Backup => paths.SettingsFile + ".bak";

    /// <summary>
    /// Files that are damaged or could not be opened, where they are now. One of them may be the user's only good
    /// copy, so saving renames them and never overwrites them.
    /// </summary>
    public ImmutableArray<string> Unread { get; private set; } = [];

    /// <summary>Never changes a file, so that a damaged one can still be rescued by hand.</summary>
    /// <returns>
    /// Also whether to save these settings before the user changes one. Not while a file could not be read, because
    /// the next start may have more luck.
    /// </returns>
    public (AppSettings Settings, bool IsNew) Load()
    {
        var saved = TryRead(paths.SettingsFile, SettingsJson.Default.AppSettings)
            ?? TryRead(Backup, SettingsJson.Default.AppSettings);
        if (saved != null) return (saved.Sanitize(), false);

        var legacy = TryRead(paths.LegacySettingsFile, LegacySettingsJson.Default.LegacySettings)
            ?? TryRead(paths.LegacySettingsFile + ".bak", LegacySettingsJson.Default.LegacySettings);
        return (legacy?.Convert().Sanitize() ?? new(), Unread.IsEmpty);
    }

    public void Save(AppSettings settings)
    {
        string path = paths.SettingsFile;
        Directory.CreateDirectory(paths.DataDirectory);
        byte[] content = JsonSerializer.SerializeToUtf8Bytes(settings.Sanitize(), SettingsJson.Default.AppSettings);
        // Once the user has removed one, the next file with its name is our own.
        Unread = Unread.RemoveAll(file => !File.Exists(file));
        if (Unread.Contains(Backup)) SetAside(Backup, aside => File.Move(Backup, aside));
        // Damaged content must not push the last good file out of the backup.
        bool isUnread = Unread.Contains(path) || (File.Exists(path) && Read(path, SettingsJson.Default.AppSettings) == null);
        if (isUnread) SetAside(path, aside => AtomicFile.Write(path, content, aside));
        else AtomicFile.Write(path, content, Backup);
    }

    /// <param name="move">Gives the file the name that it receives.</param>
    void SetAside(string path, Action<string> move)
    {
        string aside = $"{path}.unread-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}";
        try { move(aside); }
        finally
        {
            // Also when something went wrong afterwards.
            if (File.Exists(aside)) Unread = Unread.Remove(path).Add(aside);
        }
    }

    /// <summary>True when another process has the file open, which normally passes within moments.</summary>
    public static bool IsInUse(Exception error) => error is IOException && (error.HResult & 0xFFFF)
        is SharingViolation or LockViolation
        or UnableToRemoveReplaced or UnableToMoveReplacement or UnableToMoveReplacementAfterBackup;

    /// <summary>Null when there is no such file, or when it is added to <see cref="Unread"/>.</summary>
    T? TryRead<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        for (long start = Stopwatch.GetTimestamp(); ; Thread.Sleep(50))
        {
            try
            {
                if (!File.Exists(path)) return null;
                if (Read(path, type) is { } settings) return settings;
                break;
            }
            catch (IOException ex) when (IsInUse(ex) && Stopwatch.GetElapsedTime(start) < Patience) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { break; }
        }
        Unread = Unread.Add(path);
        return null;
    }

    /// <summary>Null when the content is damaged.</summary>
    static T? Read<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try { return JsonSerializer.Deserialize(stream, type); }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// Reads keys as they are. The serializer would compare them by the rules of the user's culture and fail when two
/// different names are the same by those.
/// </summary>
internal sealed class OrdinalKeys<T> : JsonConverter<ImmutableSortedDictionary<string, T>>
{
    public override ImmutableSortedDictionary<string, T>? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize(ref reader, Entries(options))?.ToImmutableSortedDictionary(StringComparer.Ordinal);

    public override void Write(Utf8JsonWriter writer, ImmutableSortedDictionary<string, T> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, new(value), Entries(options));

    static JsonTypeInfo<OrderedDictionary<string, T>> Entries(JsonSerializerOptions options) =>
        (JsonTypeInfo<OrderedDictionary<string, T>>)options.GetTypeInfo(typeof(OrderedDictionary<string, T>));
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    Converters = [typeof(OrdinalKeys<int>), typeof(OrdinalKeys<string>)])]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(OrderedDictionary<string, int>))]
[JsonSerializable(typeof(OrderedDictionary<string, string>))]
internal sealed partial class SettingsJson : JsonSerializerContext;
