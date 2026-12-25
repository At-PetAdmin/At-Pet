using System.Diagnostics;
using System.Reflection;
using AtPet.Core.Pets;

namespace AtPet.Core.Tests.Support;

/// <summary>A disposable user profile below the temp folder.</summary>
internal sealed class TestProfile : IDisposable
{
    public TestProfile()
    {
        Root = Directory.CreateTempSubdirectory("atpet-core-").FullName;
        Paths = new()
        {
            DataDirectory = Path.Combine(Root, "data"),
            CredentialsDirectory = Path.Combine(Root, "credentials"),
            BundledPetsDirectory = BundledPets
        };
        Library = new(Paths);
    }

    public static string BundledPets { get; } = PathFromBuild("BundledPets");
    /// <summary>docs/pets.md.</summary>
    public static string PetGuide { get; } = PathFromBuild("PetGuide");

    static string PathFromBuild(string key) => typeof(TestProfile).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(data => data.Key == key).Value!;

    public string Root { get; }
    public AppPaths Paths { get; }
    public PetLibrary Library { get; }

    public string PathOf(params ReadOnlySpan<string> parts) => Path.Combine([Root, .. parts]);

    /// <summary>Writes a pet folder outside the library, ready to import.</summary>
    public string WriteSource(string folder, string manifest, string sprite = "cat.png", byte[]? image = null)
    {
        string path = Directory.CreateDirectory(PathOf("sources", folder)).FullName;
        File.WriteAllText(Path.Combine(path, "pet.json"), manifest);
        File.WriteAllBytes(Path.Combine(path, sprite), image ?? Images.Png(64, 32));
        return path;
    }

    /// <summary>Puts a pet straight into the library, as an older version would have left it.</summary>
    public string WritePet(string id, string manifest, string sprite = "cat.png", byte[]? image = null)
    {
        string path = Directory.CreateDirectory(Path.Combine(Paths.PetsDirectory, id)).FullName;
        File.WriteAllText(Path.Combine(path, "pet.json"), manifest);
        File.WriteAllBytes(Path.Combine(path, sprite), image ?? Images.Png(64, 32));
        return path;
    }

    public string WriteText(string name, string text)
    {
        string path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A junction needs no privileges, unlike a symbolic link.</summary>
    public static void Link(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
            { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint));
    }

    public void Dispose()
    {
        foreach (var file in new DirectoryInfo(Root).EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
        Directory.Delete(Root, recursive: true);
    }
}
