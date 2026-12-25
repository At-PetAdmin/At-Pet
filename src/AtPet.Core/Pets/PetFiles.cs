namespace AtPet.Core.Pets;

/// <summary>File access for pet content: size limits, no links, and folders that appear or vanish as a whole.</summary>
internal static class PetFiles
{
    public static bool IsLinked(string path) =>
        Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    public static void RefuseLink(string path)
    {
        if (IsLinked(path)) throw new PetException(PetProblem.LinkedPath, $"Links are not followed: {path}");
    }

    /// <param name="missing">What it means when the file is not there.</param>
    public static FileStream Open(string path, long limit, PetProblem missing)
    {
        if (!File.Exists(path)) throw new PetException(missing, $"File not found: {path}");
        RefuseLink(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length <= limit) return stream;
        stream.Dispose();
        throw new PetException(PetProblem.TooLarge, $"Larger than {limit >> 20} MB: {path}");
    }

    public static string ReadText(string path, long limit, PetProblem missing)
    {
        using var reader = new StreamReader(Open(path, limit, missing));
        return reader.ReadToEnd();
    }

    /// <summary>Copies content only: a read-only attribute would make the pet impossible to edit or delete.</summary>
    public static void Copy(string source, string target, long limit, PetProblem missing)
    {
        using var input = Open(source, limit, missing);
        using var output = File.Create(target);
        input.CopyTo(output);
    }

    /// <summary>Renames a folder, waiting out scanners that briefly open files right after they were written.</summary>
    /// <returns>False when something else already has the target name.</returns>
    public static bool TryMoveFolder(string source, string target)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(source, target);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (Path.Exists(target)) return false;
                if (attempt == 5 || !Directory.Exists(source)) throw;
                Thread.Sleep(20 * attempt);
            }
        }
    }

    /// <summary>Best effort: whatever is still in use stays behind.</summary>
    public static void DeleteFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            EnumerationOptions everything = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", everything))
                if (file.IsReadOnly) file.IsReadOnly = false;
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
