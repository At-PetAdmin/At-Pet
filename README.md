# At-Pet

[2.0.0 release notes and upgrade guide](docs/releases/v2.0.0.md)

English | [简体中文](README_CN.md)

A desktop pet for Windows that shows what your AI coding Agents are doing. It thinks when they think, picks up a
tool when they do, celebrates when a task is done, and brings permission requests to you.

Written in C# 15 on .NET 11, with WinUI 3. Community: [QQ group](https://qm.qq.com/q/MnHKbgZ9ke).

<p>
  <img src="docs/screenshots/pets.png" width="560" alt="The pet library: five pets on the left, a preview with animation, speed and size on the right">
  <img src="docs/screenshots/permission.png" width="410" alt="A permission request: Claude Code wants to use Bash, with a warning that this could do damage">
</p>

## Features

- **Pets on your desktop.** Drag them anywhere, poke them, let them roam or fall to the taskbar. Clicks beside the
  pet go to the window behind it. Right-click a pet or the tray icon for everything else.
- **Pet library.** Five pets are included. Preview every animation, set size and speed, and import
  [your own](docs/pets.md) from a `pet.json` with a sprite sheet. Pets can have their own lines.
- **20 known Agents**, among them Claude Code, Codex, Copilot, OpenCode and Qwen Code. Nine connect with one click.
  An Agent can have a pet of its own. Subagents can have theirs while they work: switch on **Pets for subagents** under
  **Agents** > **Local API**.
- **Permissions and questions** appear next to the pet without taking the keyboard away from you.
- **Tasks** lists running sessions, open requests and the latest results.
- **Local API** listens only on this PC and requires a key.
- **Tokens upload** uses the local `tokens-cli`. If missing, run `npm install -g tokens-cli` and choose **Check again**. Sign in to preview usage. Submitting usage requires confirmation. Public profiles may appear on the leaderboard.
- **Plugins** installs or updates the OpenCode and MiMo Code plugins. Review the target path first and restart the corresponding Agent afterwards.
- English and Simplified Chinese, light and dark.

## Install

Download the zip for your PC (`amd64` for Intel and AMD, `arm64` for Snapdragon), unpack it to a folder of your
choice and start `AtPet.exe`. Nothing else has to be installed. Then connect your Agents under **Agents**, see
[Connecting Agents](docs/integrations.md).

If you already connected Codex, connect it again, restart Codex and trust the new `Interrupt` hook in `/hooks`.
Declining a tool no longer triggers a cancellation quote. Codex versions with this hook report when you stop the turn.

The files have no signature from a publisher that Windows trusts, so Windows may warn you when you download or start them.
With the `.sha256` file next to each zip you can check that your download is complete and unchanged.

At-Pet runs on Windows 11 and on Windows 10 from version 1809. Microsoft supports .NET 11 only on some editions of
Windows 10, and At-Pet has not been tested on a Windows 10 PC yet.

Settings and pets from the beta (V2) are taken over on first start. The old file stays as it is.

| What | Where |
| --- | --- |
| Settings, imported pets, lines, crash logs | `%APPDATA%\Ni-ShuWu\At-Pet` |
| Keys and the bridge that Agents call | `%LOCALAPPDATA%\Ni-ShuWu\At-Pet` |
| The bridge, if your user folder has a space in its name | `C:\ProgramData\At-Pet-<your user SID>` |

To remove At-Pet, disconnect your Agents, then delete the app folder and these folders.

## Build

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), and
[PowerShell 7](https://aka.ms/powershell) for the last command.

```powershell
dotnet build AtPet.slnx
dotnet test --solution AtPet.slnx
pwsh eng/package.ps1
```

The last one builds, checks and zips the app for this PC; add `-Arch x64` or `-Arch arm64` for the other kind.

To try a build without touching your own settings and the At-Pet you use, start it with a profile and a port of its own:

```powershell
$env:AT_PET_HOME = "$env:TEMP\at-pet-dev"; $env:AT_PET_PORT = 8799
dotnet run --project src/AtPet.WinUI
```

The two variables count only in this PowerShell window and for what you start from it.

| Project | Contents |
| --- | --- |
| `src/AtPet.Core` | Pets, how they move and behave, settings |
| `src/AtPet.Gateway` | The local API, sessions, prompts, keys, setting up Agents |
| `src/AtPet.Companion` | Everything the app does, without any UI types |
| `src/AtPet.WinUI` | Windows, tray icon and drawing |
| `src/AtPet.Bridge` | `atpet-bridge.exe`, which Agents call |
| `integrations` | The two plugins that have to be JavaScript, a [Claude Code plugin](integrations/claude-code/README.md) and a [skill for making pets](integrations/skills/at-pet-creator/SKILL.md) (in Chinese) |

Documentation: [Connecting Agents](docs/integrations.md), [Local API](docs/local-api.md),
[making your own pets](docs/pets.md), [included pets](assets/default/README.md). To change something, see
[Contributing](CONTRIBUTING.md).

At-Pet is under the [MIT License](LICENSE). The licences of the software it is built with are in
`THIRD-PARTY-NOTICES.txt` in every download. Octocat is a trademark of GitHub, Inc.; the pet is fan art and not endorsed
by GitHub.

## Avalonia compatibility client

WinUI 3 is the default build and distribution. For six-tab preferences, per-pet chat or manual update checks, run the separate Avalonia client on Windows x64. Run one client at a time because both use the same default API port. Chat sends your messages and conversation context to the model service you configure.

Install the .NET 11 SDK, PowerShell 7, Visual Studio Desktop development with C++ and CMake. From the repository root run

```powershell
pwsh ./v2/test-core.ps1 -Rid win-x64
dotnet run --project v2/Desktop -c Release -r win-x64 -p:NativeRid=win-x64
```
