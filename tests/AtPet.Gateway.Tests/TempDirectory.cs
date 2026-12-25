namespace AtPet.Gateway.Tests;

internal sealed class TempDirectory : IDisposable
{
    // At-Pet moves the bridge out of a folder with a space in its name, and the temp folder contains the user's name.
    static readonly string Parent = Path.GetTempPath() is var temp && !temp.Contains(' ') ? temp
        : Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    readonly DirectoryInfo directory = Directory.CreateDirectory(Path.Combine(Parent, $"atpet-gateway-{Guid.NewGuid():N}"));

    public string Root => directory.FullName;
    public string this[string relative] => Path.GetFullPath(relative, Root);

    public string Write(string relative, string content)
    {
        string path = this[relative];
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() => directory.Delete(recursive: true);
}
