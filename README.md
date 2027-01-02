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

- **Pets on your desktop.** Drag them anywhere, poke them or let them roam. Turn on **Gravity** in **General** to toss
  a pet and watch it bounce. Hold it still before releasing to drop it straight down. Clicks beside the pet go to
  the window behind it. Right-click a pet or the tray icon for everything else.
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
- English and Simplified Chinese. In **General → Theme**, follow Windows (the default) or pick **Light** or **Dark**.
  The change takes effect immediately and is saved for next time.

## Install

Download one installer from [Releases](https://github.com/At-PetAdmin/At-Pet/releases).
Choose `At-Pet-windows-amd64-Setup.exe` for Intel or AMD, or `At-Pet-windows-arm64-Setup.exe` for Windows on Arm.
Double-click it to install for your account. Choose a writable folder or keep `%LOCALAPPDATA%\Programs\At-Pet`.
Open At-Pet from Start and [connect your Agents](docs/integrations.md).

In **General → Updates**, choose **Check for updates** to look for a stable release on GitHub. Select **Download**
to get the installer for this PC. After At-Pet checks the size and SHA-256, choose **Exit and install** to open
the setup wizard. Use **Release notes** for details or a manual download.

To update manually, quit At-Pet from the tray and run the newer installer. It reuses your installation folder and keeps your
settings and pets. Run the same installer again to repair missing files. Setup leaves old portable folders alone.
For older releases that only offer ZIPs, follow the instructions in their release notes.

Windows may warn you about the project's self-signed certificate. Check the SHA256 digest in the release notes.
If you already connected Codex, connect it again, restart Codex and trust the new `Interrupt` hook in `/hooks`.
Declining a tool no longer triggers a cancellation quote. Codex versions with this hook report when you stop the turn.

The files have no signature from a publisher that Windows trusts, so Windows may warn you when you download or start them.
With the `.sha256` file next to each zip you can check that your download is complete and unchanged.

At-Pet runs on Windows 11 and on Windows 10 from version 1809. Microsoft supports .NET 11 only on some editions of
Windows 10, and At-Pet has not been tested on a Windows 10 PC yet.

New profiles start with [Clawd](assets/default/clawd/README.md). The installer includes the still image and quotes, so no extra download is needed.
Settings and pets from the beta (V2) are taken over on first start. The old file stays as it is.

| What | Where |
| --- | --- |
| Settings, imported pets, lines, crash logs | `%APPDATA%\Ni-ShuWu\At-Pet` |
| Keys and the bridge that Agents call | `%LOCALAPPDATA%\Ni-ShuWu\At-Pet` |
| The bridge, if your user folder has a space in its name | `C:\ProgramData\At-Pet-<your user SID>` |

Find **At-Pet** in **Settings → Apps → Installed apps** to uninstall. Setup keeps settings, imported pets and
quotes by default. Clearing the checkbox and confirming deletes them, including pets shared with other clients.
Agent hooks, plugins, the separate bridge copy, API keys and logs stay in place. If you no longer use At-Pet,
[disconnect your Agents](docs/integrations.md).

## Build

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), and
[PowerShell 7](https://aka.ms/powershell) for the last command.

```powershell
dotnet build AtPet.slnx
dotnet test --solution AtPet.slnx
pwsh eng/package.ps1
```

The last command downloads and verifies a portable copy of Inno Setup on first use and builds the installer
in `artifacts/package`. Add `-Arch x64` or `-Arch arm64` to pick the target.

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
`THIRD-PARTY-NOTICES.txt` in the installation folder. Octocat is a trademark of GitHub, Inc. The pet is fan art and not endorsed
by GitHub.

## Avalonia compatibility client

WinUI 3 is the default build and distribution. For six-tab preferences, per-pet chat or manual update checks, run the separate Avalonia client on Windows x64. Run one client at a time because both use the same default API port. Chat sends your messages and conversation context to the model service you configure.

Changing the model provider resets open conversations for all pets. Clearing the provider closes their chat windows. You can turn separate subagent pets on or off while a session is running.

Install the .NET 11 SDK, PowerShell 7, Visual Studio Desktop development with C++ and CMake. From the repository root run

```powershell
pwsh ./v2/test-core.ps1 -Rid win-x64
dotnet run --project v2/Desktop -c Release -r win-x64 -p:NativeRid=win-x64
```
