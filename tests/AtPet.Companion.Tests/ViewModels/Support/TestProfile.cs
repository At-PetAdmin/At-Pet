using System.Buffers.Binary;
using AtPet.Companion.Localization;
using AtPet.Companion.ViewModels;
using AtPet.Core;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels.Support;

/// <summary>A temp folder that looks like a user's data and the installed app, with small invented pets.</summary>
internal sealed class TestProfile : IDisposable
{
    const string BundledManifest = """
        { "name": "Bundled", "sprite": "spritesheet.png", "cell": [10, 10], "scale": 10, "fps": 8,
          "animations": { "idle": { "frames": [0, 1, 2] }, "sleep": { "frames": [3], "fps": 4 }, "tool": { "frames": [4, 5] },
                          "thinking": { "frames": [6] }, "permission": { "frames": [7] }, "done": { "frames": [8] }, "wiggle": { "frames": [9] } } }
        """;

    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("atpet-tests-");

    public TestProfile()
    {
        Paths = new()
        {
            DataDirectory = Path.Combine(root.FullName, "data"),
            CredentialsDirectory = Path.Combine(root.FullName, "local", "api-security"),
            BundledPetsDirectory = Path.Combine(root.FullName, "app")
        };
        foreach (string folder in (string[])["clawd", "", "chatgpt", "claude", "deepseek", "gemini"])
            WritePet(Path.Combine(Paths.BundledPetsDirectory, folder), BundledManifest);
        Directory.CreateDirectory(UserProfile);
        File.WriteAllText(BridgeSource, "the bridge");
    }

    public AppPaths Paths { get; }
    public string UserProfile => Path.Combine(root.FullName, "user");
    string BridgeSource => Path.Combine(root.FullName, "atpet-bridge.exe");
    public string InstalledBridge => Path.Combine(root.FullName, "local", "bridge", "atpet-bridge.exe");
    public AgentSetup Setup => new(UserProfile, BridgeSource, Path.GetDirectoryName(InstalledBridge)!);

    /// <summary>A folder outside the library that could be imported.</summary>
    public string NewPet(string name, string? manifest = null)
    {
        string folder = Path.Combine(root.FullName, "downloads", name);
        WritePet(folder, manifest ?? $$"""{ "name": "{{name}}", "sprite": "spritesheet.png", "cell": [10, 10] }""");
        return folder;
    }

    public string NewFile(string name, string content)
    {
        string file = Path.Combine(root.FullName, name);
        File.WriteAllText(file, content);
        return file;
    }

    /// <summary>Leaves a settings.json that cannot be read.</summary>
    public void DamageSettings()
    {
        Directory.CreateDirectory(Paths.DataDirectory);
        File.WriteAllText(Paths.SettingsFile, "damaged");
    }

    /// <summary>Texts and settings without a host.</summary>
    public (SettingsService Settings, UiStrings Strings) OpenSettings(AppLanguage language = AppLanguage.English)
    {
        var settings = new SettingsService(Paths);
        settings.Update(s => s with { Language = language });
        return (settings, new(new Texts(settings), settings));
    }

    public void Dispose()
    {
        // A settings file may still be on its way to the disk.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                root.Delete(recursive: true);
                return;
            }
            catch (IOException) when (attempt < 20) { Thread.Sleep(20); }
        }
    }

    static void WritePet(string folder, string manifest)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pet.json"), manifest);
        File.WriteAllBytes(Path.Combine(folder, "spritesheet.png"), Png(100, 10));
    }

    /// <summary>Just the header and the end, because the library never decodes pixels.</summary>
    static byte[] Png(int width, int height)
    {
        byte[] image = [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. new byte[17],
            0, 0, 0, 0, .. "IEND"u8, 0xAE, 0x42, 0x60, 0x82];
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(20), height);
        return image;
    }
}
