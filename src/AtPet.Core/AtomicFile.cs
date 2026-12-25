namespace AtPet.Core;

internal static class AtomicFile
{
    /// <summary>Readers see either the old or the new content, also after a crash or power loss.</summary>
    /// <param name="backup">Receives the file that was replaced, when there was one.</param>
    public static void Write(string path, ReadOnlySpan<byte> content, string? backup = null)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
            if (backup != null && File.Exists(path)) File.Replace(temp, path, backup, ignoreMetadataErrors: true);
            else File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
