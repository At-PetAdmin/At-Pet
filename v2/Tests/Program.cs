using AtPet;
using System.Runtime.InteropServices;

static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}

Check(Motion.Abi() == 1, "Native library ABI mismatch");
Check(Marshal.SizeOf<Motion>() == 40 &&
      Marshal.OffsetOf<Motion>(nameof(Motion.Frame)).ToInt32() == 36, "Unexpected motion layout");

var first = new Motion { X = 99, Direction = 1 };
var second = new Motion { X = 3, Direction = -1 };
first.Advance(.125, 100, 20, 20, 256, 4, 8);
Check(first is { X: 100, Y: 2, Frame: 1, Direction: -1, VelocityY: 32 }, "Native state update");
second.Advance(.0625, 100, 20, 0, 0, 4, 8);
Check(second is { X: 3, Phase: .5, Frame: 0 }, "Fractional frame");
second.Advance(.0625, 100, 20, 0, 0, 4, 8);
Check(second is { Frame: 1, Phase: 0 } && first.X == 100, "Independent clocks");
first.Advance(60, 100, 20, 20, 256, 4, 8);
Check(first is { Frame: 3, X: 95, Y: 18 }, "Resume after suspend");
try
{
    first.Advance(.1, 100, 20, 0, 0, 0, 8);
    throw new InvalidOperationException("Invalid frame count was accepted");
}
catch (ArgumentOutOfRangeException)
{
    Check(first.Frame == 3, "Invalid call changed state");
}
Console.WriteLine($"Interop passed on {RuntimeInformation.RuntimeIdentifier}");

var temp = Directory.CreateTempSubdirectory("atpet-data-");
try
{
    var folder = temp.CreateSubdirectory("pets").CreateSubdirectory("My Pet").FullName;
    var library = new PetLibrary("unused", temp.FullName);
    var config = Path.Combine(folder, "pet.json");
    File.WriteAllText(Path.Combine(folder, "legacy.png"), "image header supplied by test");
    File.WriteAllText(config, """
        {"spriteSheet":"legacy.png","cell":{"width":32,"height":48},"row_counts":[3,4,1],"fps":6}
        """, System.Text.Encoding.UTF8);
    File.WriteAllText(Path.Combine(temp.FullName, "quotes.json"),
        """{"zh-CN":{"completed":["全球完成"],"aborted":["全球取消"]},"en":{"poke":["global"],"waiting":["take a break"]}}""");
    File.WriteAllText(Path.Combine(temp.CreateSubdirectory("pet-quotes").FullName, "My%20Pet.json"),
        """{"en":{"poke":[{"text":"override"}]}}""");
    Pet Load() => library.Load("My Pet", "en", _ => (128, 144));
    var pet = Load();
    Check(library.Ids().Last() == "My Pet" && pet is { Width: 32, Height: 48, Scale: 1 }, "Legacy cell");
    Check(pet.Walk(true).Frames.SequenceEqual([4, 5, 6, 7]) && pet.Clips["sleep"].Fps == 6, "Row counts");
    Check(pet.Quotes.SequenceEqual(["override"]), "Quote precedence");
    Check(pet.QuotesFor("idle").SequenceEqual(["take a break"]), "Global idle alias quote");
    var zhPet = library.Load("My Pet", "zh_CN", _ => (128, 144));
    Check(zhPet.QuotesFor("done").SequenceEqual(["全球完成"]) && zhPet.QuotesFor("cancelled").SequenceEqual(["全球取消"]),
        "Normalized language and category aliases");

    // Pet library import (folder + files), edit pet.json, quote pack import/reset, and delete.
    var importSrc = temp.CreateSubdirectory("import-src");
    File.WriteAllText(Path.Combine(importSrc.FullName, "pet.json"),
        """{"name":"Imported Cat","sprite":"cat.png","cell":[32,32],"animations":{"idle":{"row":0,"frames":2}}}""");
    File.WriteAllText(Path.Combine(importSrc.FullName, "cat.png"), "stub");
    string importedId = library.ImportFolder(importSrc.FullName, _ => (64, 32));
    Check(importedId == "Imported Cat" && library.Ids().Contains(importedId), "Import pet folder");
    string duplicateId = library.ImportFolder(importSrc.FullName, _ => (64, 32));
    Check(duplicateId == "Imported Cat-2", "Duplicate import gets numeric suffix");
    string filesId = library.ImportFiles(Path.Combine(importSrc.FullName, "pet.json"),
        Path.Combine(importSrc.FullName, "cat.png"), _ => (64, 32));
    Check(filesId == "Imported Cat-3" && library.Load(filesId, "en", _ => (64, 32)).Name == "Imported Cat", "Import files");
    library.SavePetConfig(importedId,
        """{"name":"Edited Cat","sprite":"cat.png","cell":[32,32],"animations":{"idle":{"row":0,"frames":2}}}""",
        _ => (64, 32));
    Check(library.Load(importedId, "en", _ => (64, 32)).Name == "Edited Cat", "Save edited pet.json");
    try
    {
        library.SavePetConfig(importedId, "{invalid json", _ => (64, 32));
        throw new Exception("Invalid pet.json edit accepted");
    }
    catch (System.Text.Json.JsonException) { Check(library.Load(importedId, "en", _ => (64, 32)).Name == "Edited Cat", "Invalid edit preserves old file"); }
    string quoteSrc = Path.Combine(temp.FullName, "custom-quotes.json");
    File.WriteAllText(quoteSrc, """{"en":{"error":["custom err"]}}""");
    library.ImportQuotePack(quoteSrc, importedId);
    Check(library.Load(importedId, "en", _ => (64, 32)).QuotesFor("error").SequenceEqual(["custom err"]), "Import per-pet quotes");
    Check(library.ResetPetQuotes(importedId), "Reset per-pet quotes");
    Check(!library.DeletePet("default"), "Refuse deleting bundled pet");
    Check(library.DeletePet(importedId) && library.DeletePet(duplicateId) && library.DeletePet(filesId) &&
        !library.Ids().Contains(importedId), "Delete custom pets");
    File.WriteAllText(config, """
        {"sprite":"legacy.png","cell":[64,64],"frameWidth":32,"frameHeight":48,"defaultAnimation":"missing",
         "animations":{"idle":{"start":1,"end":3,"fps":35},"other":{"frames":[-1,2,5,12]}}}
        """);
    pet = Load();
    Check(pet.Default == "idle" && pet.Clips["idle"].Frames.SequenceEqual([1,2,3]) &&
        pet.Clips["idle"].Fps == 30 && pet.Clips["other"].Frames.SequenceEqual([2,5]), "Range and bounds");
    foreach (var invalid in new[] { ".", "..", "A/B", @"A\B", "A:B", "A.", "A ", "" })
        Check(!PetLibrary.SafeName(invalid), "Unsafe filename " + invalid);
    File.WriteAllText(config, """{"sprite":"../outside.png"}""");
    try { Load(); throw new Exception("Escaped sprite path accepted"); }
    catch (InvalidDataException) { }

    var store = new SettingsStore(temp.FullName);
    var settings = store.Load(() => new DesktopSettings
    {
        Selected = "My Pet", Gravity = true, FreeMovement = false,
        GravityScale = 1.75, Language = "zh_CN", ApiPort = 18765,
        AuthenticationRequired = false, ShowSubagents = true
    });
    Check(settings is { Selected: "My Pet", Gravity: true, FreeMovement: false, GravityScale: 1.75,
        Language: "zh_CN", ApiPort: 18765, AuthenticationRequired: false, ShowSubagents: true }, "Initial settings");
    settings.Selected = "default";
    settings.AnimationFps[DesktopSettings.Key("My Pet", "idle")] = 2;
    store.Save(settings);
    var saved = store.Load(() => throw new Exception("Defaults invoked twice"));
    Check(saved.Selected == "default" && saved.AnimationFps["My%20Pet/idle"] == 2 &&
          saved.ApiPort == 18765 && !saved.AuthenticationRequired && saved.ShowSubagents, "Isolated preferences");
    var directory = Path.Combine(temp.FullName, "v2");
    var path = Path.Combine(directory, "desktop.json");
    var truncated = "{\"Selected\":\"partial"u8.ToArray();
    DesktopSettings Reopen() => new SettingsStore(temp.FullName)
        .Load(() => throw new Exception("Recovery must not invoke defaults"));
    File.WriteAllBytes(path, truncated);
    var recovered = Reopen();
    Check(recovered is { Selected: "My Pet", Gravity: true, FreeMovement: false, GravityScale: 1.75,
        Language: "zh_CN" } && recovered.AnimationFps.Count == 0, "Recover last valid backup");
    Check(File.ReadAllBytes(path).SequenceEqual(truncated), "Recovery must not modify corrupt file");
    recovered.Selected = "builtin-gemini";
    recovered.Language = "en";
    recovered.Gravity = false;
    recovered.FreeMovement = true;
    recovered.GravityScale = .65;
    recovered.SizePercent[recovered.Selected] = 155;
    recovered.AnimationFps[DesktopSettings.Key(recovered.Selected, "idle")] = 9;
    store.Save(recovered);
    var reopened = Reopen();
    Check(reopened is { Selected: "builtin-gemini", Language: "en", Gravity: false, FreeMovement: true,
        GravityScale: .65 } && reopened.Size("builtin-gemini") == 155 &&
        reopened.AnimationFps["builtin-gemini/idle"] == 9, "Save and reopen all settings");
    var corrupt = Directory.GetFiles(directory, "desktop.json.corrupt-*").Single();
    Check(File.ReadAllBytes(corrupt).SequenceEqual(truncated), "Keep broken bytes on first explicit save");
    File.WriteAllText(path, "null");
    Check(Reopen().Selected == "My Pet", "Valid backup survived recovery");
    File.WriteAllText(path + ".bak", """{"AnimationFps":null}""");
    Check(Reopen() is { Selected: "builtin-clawd", Gravity: false, FreeMovement: true }, "Fallback to defaults");
    File.Delete(path + ".bak");
    File.WriteAllBytes(path, truncated);
    Check(Reopen().Selected == "builtin-clawd" && File.ReadAllBytes(path).SequenceEqual(truncated),
        "Truncated JSON without a backup");
    var blockerFile = Path.Combine(temp.FullName, "readonly-blocker");
    File.WriteAllText(blockerFile, "not a directory");
    var unwritable = new SettingsStore(blockerFile);
    var fallback = unwritable.Load(() => new DesktopSettings { Selected = "builtin-claude" });
    Check(fallback.Selected == "builtin-claude" && unwritable.LastSaveError != null,
        "Unwritable data dir degrades in memory without crashing");
    Check(SettingsStore.ResolveDataDirectory(false, true, "/cfg", "/Users/a", null)
        == Path.Combine("/Users/a", "Library", "Application Support", "Ni-ShuWu", "At-Pet"),
        "macOS data dir matches client-auth.mjs");
    Check(SettingsStore.ResolveDataDirectory(false, false, "/cfg", "/home/a", null)
        == Path.Combine("/home/a", ".local", "share", "Ni-ShuWu", "At-Pet"),
        "Linux data dir matches client-auth.mjs");

    // Quote pack stats, personality/theme/material persistence, and encrypted ChatProviderStore.
    var (qExists, qCount, qLangs) = library.InspectQuotePack(library.GlobalQuotesPath);
    Check(qExists && qCount == 4 && qLangs == 2, "Inspect global quote pack counts");
    var themeStore = new SettingsStore(temp.FullName);
    var themed = themeStore.Load();
    themed.Theme = "dark";
    themed.Material = "acrylic";
    themed.AutoDoNotDisturb = false;
    themed.CompletionSound = false;
    themed.Personalities["default"] = "focused";
    themed.ChatPrompts["default"] = "Be concise.";
    themeStore.Save(themed);
    var reloadedTheme = themeStore.Load();
    Check(reloadedTheme is { Theme: "dark", Material: "acrylic", AutoDoNotDisturb: false, CompletionSound: false } &&
          reloadedTheme.Personality("default") == "focused" &&
          reloadedTheme.Personality("builtin-chatgpt") == "balanced" &&
          reloadedTheme.ChatPrompts["default"] == "Be concise.",
          "Persist theme, material, DND, sound, personality, and chat prompts");

    var chatStore = new ChatProviderStore(temp.FullName);
    Check(!new ChatProvider("model-a", "http://example.com/v1", "unit-test-credential").IsValid, "Reject non-loopback HTTP chat URL");
    Check(new ChatProvider("local-llm", "http://127.0.0.1:11434/v1", "").IsValid, "Allow loopback HTTP without key");
    var validProvider = new ChatProvider("model-mini", "https://api.example.com/v1", "unit-test-credential");
    Check(validProvider.IsValid &&
          validProvider.Endpoint()?.ToString() == "https://api.example.com/v1/chat/completions",
          "Normalize OpenAI-compatible chat completions endpoint");
    Check(chatStore.Save(validProvider) && chatStore.Load() == validProvider, "Save and load protected chat provider");
    Check(chatStore.Save(ChatProvider.Empty) && chatStore.Load().IsEmpty, "Clear chat provider");

    Console.WriteLine("Pet data and settings tests passed");
}
finally { temp.Delete(true); }
