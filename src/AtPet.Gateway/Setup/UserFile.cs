using System.Globalization;
using System.Security.Cryptography;

namespace AtPet.Gateway.Setup;

/// <summary>Writes files that belong to the user: complete or not at all, and never without a backup.</summary>
internal static class UserFile
{
    /// <returns>The backup, or null when there was nothing to replace.</returns>
    /// <exception cref="InvalidDataException">The file is a link; replacing it would detach what it points to.</exception>
    public static string? Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        if (file.LinkTarget is not null) throw new InvalidDataException($"{path} is a link and was left unchanged.");
        if (file.Exists && File.ReadAllText(path) == content) return null;

        string time = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string unique = $"{path}.at-pet-{time}-{RandomNumberGenerator.GetHexString(8, lowercase: true)}";
        string temporary = unique + ".tmp", backup = unique + ".bak";
        try
        {
            File.WriteAllText(temporary, content);
            if (!file.Exists)
            {
                File.Move(temporary, path);
                return null;
            }
            File.Replace(temporary, path, backup);
            return backup;
        }
        finally { File.Delete(temporary); }
    }
}
