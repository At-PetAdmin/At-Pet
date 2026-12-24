# At-Pet

[![C++17](https://img.shields.io/badge/C%2B%2B-17-00599C?logo=cplusplus&logoColor=white&style=flat-square)](https://isocpp.org/)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white&style=flat-square)](https://dotnet.microsoft.com/)
[![Avalonia 12](https://img.shields.io/badge/Avalonia-12.2-8B44AC?style=flat-square)](https://avaloniaui.net/)
[![Platform: Windows 10/11](https://img.shields.io/badge/Platform-Windows_10%2F11-0078D6?logo=windows&logoColor=white&style=flat-square)](https://www.microsoft.com/windows)

English | [简体中文](README_CN.md)

Community: [Join the QQ group](https://qm.qq.com/q/MnHKbgZ9ke).

A desktop companion built with a **C++17** native motion core (`atpet_core`), **.NET 11**, and **Avalonia 12**, tracking [#50](https://github.com/At-PetAdmin/At-Pet/issues/50). Windows x64 is built and verified; Windows ARM64 is cross-compiled and verified for PE architecture and signatures (pending ARM64 hardware testing); macOS build/signing/notarization is planned and not yet verified on Mac hardware.

## Features

- **Transparent, frameless, always-on-top pet window**: drag to move across displays (preserving logical grab offset across DPI scales), click to poke, right-click or use the system tray for controls, show/hide pets without exiting, summon all pets at once, or toggle roaming and gravity.
- **Native C++17 motion core (`v2/native/`)**: per-window state over a fixed C ABI (`ap_abi` / `ap_step`) handling frame timing, horizontal roaming, screen-work-area bounds, and gravity. Statically linked CRT on Windows (no VC++ Redistributable required).
- **Built-in & custom pets**: ships with 5 built-in pets (Octocat, ChatGPT, Claude, DeepSeek, Gemini) plus full custom pet management in **Preferences** — import a pet folder or `pet.json` + sprite sheet, edit `pet.json` in-app with JSON validation and hot reload, delete custom pets, tune per-pet size (50%–200%), per-animation FPS (1–30), gravity scale (0.1–3.0×), and live language switching (`zh_CN` / `en`).
- **5-category quote packs**: supports `poke`, `done`, `error`, `cancel`, and `idle` quotes (with category aliases and language fallback), resolved in order: per-pet quote pack → global `quotes.json` → bundled pet quotes → `pet.json` `quotes`/`pokeQuotes`. Import/reset directly from **Preferences**.
- **Local HTTP API & Agent gateway (`v2/Gateway/`)**: binds to `127.0.0.1:8765` (configurable in **Agent connections** or via `AT_PET_PORT`), bearer authentication enabled by default (`clients.json` with owner-only ACLs), loopback `Host` & `Origin` protection, SSE `/events`, ordered event ingestion, 20 registered Agents, one-click setup with backups for 8 Agents, dedicated per-Agent & subagent companion windows (up to 16), local permission/question dialogs with dangerous-action warnings, and a live **Tasks** dashboard (active sessions, pending prompts, latest 50 results).
- **Resilient settings & crash logs**: atomic `v2/desktop.json` saves with `.bak` recovery and `.corrupt-*` preservation, read-only memory fallback when the settings directory is not writable, and crash logs under `v2/logs/crash-*.log` (latest 10 retained).

## Build & Test (Windows)

Requires **.NET 11 SDK** (with ASP.NET Core 11 runtime), **CMake 3.21+**, **Visual Studio C++17 build tools**, and **Node.js 20+** (for integration tests).

From a PowerShell 7 session with Visual Studio Developer Environment (`VsDevCmd.bat`) loaded:

```powershell
# 1. Build native C++ core and run CTest + managed Core tests
./v2/test-core.ps1 -Rid win-x64

# 2. Run Gateway & Desktop tests (DesktopTests opens temporary transparent windows)
dotnet run --project v2/GatewayTests -c Release
dotnet build v2/DesktopTests -c Release -r win-x64 -p:NativeRid=win-x64
dotnet v2/DesktopTests/bin/Release/net11.0/win-x64/DesktopTests.dll

# 3. Run existing Agent Bridge & MCP integration tests
node --test integrations/agent-bridge/test/*.test.mjs
npm ci --prefix integrations/at-pet-mcp
node --test integrations/at-pet-mcp/test/*.test.mjs
```

### Publish a self-contained Windows package

```powershell
# Windows x64
./v2/test-core.ps1 -Rid win-x64
dotnet publish v2/Desktop/AtPet.csproj -c Release -r win-x64 --self-contained true -p:NativeRid=win-x64 -o out/At-Pet-windows-amd64

# Windows ARM64 (cross-compiled from x64)
./v2/test-core.ps1 -Rid win-arm64
dotnet publish v2/Desktop/AtPet.csproj -c Release -r win-arm64 --self-contained true -p:NativeRid=win-arm64 -o out/At-Pet-windows-arm64
```

Release publishes automatically strip `.pdb` debug symbols. Start `AtPet.exe` from the published folder.

### CI artifacts, provenance & code signing

The **Build Windows amd64 package** and **Build Windows ARM64 package** workflows build `v2/`, verify zero `.pdb` files and PE target architectures, sign every unsigned PE binary in the package via [`v2/sign-package.ps1`](v2/sign-package.ps1) when signing secrets are configured, verify `GET /health` (amd64), generate `.sha256` checksums, and attach GitHub build provenance attestations:

```bash
gh attestation verify At-Pet-windows-amd64.zip --repo At-PetAdmin/At-Pet
```

| Secret | Value |
| --- | --- |
| `WINDOWS_CERT_PFX_BASE64` | Base64 of the code-signing `.pfx` file |
| `WINDOWS_CERT_PASSWORD` | Password for the `.pfx` file |

`scripts/new-signing-cert.ps1` generates a self-signed Authenticode certificate (RSA 3072, SHA-256) for internal or pre-release signing; end-user public distribution without SmartScreen warnings requires a publicly trusted certificate.

## Pet library, quote packs & Local API

- **Data locations**:
  - Windows: settings & pets in `%APPDATA%\Ni-ShuWu\At-Pet\` (`v2\desktop.json`, `pets\`, `quotes.json`, `pet-quotes\`); credentials in `%LOCALAPPDATA%\Ni-ShuWu\At-Pet\api-security\clients.json`.
  - macOS: `~/Library/Application Support/Ni-ShuWu/At-Pet/` (aligned with `integrations/agent-bridge/client-auth.mjs`).
  - Linux: `$XDG_DATA_HOME/Ni-ShuWu/At-Pet/` or `~/.local/share/Ni-ShuWu/At-Pet/`.
- **Local API & security contract**: see [`docs/local-api-security.md`](docs/local-api-security.md) for authentication, authorization scopes, `/agent/*` aliases, native Claude Code & OpenCode adapters, and event ordering rules.
- **Migration notes**: see [`docs/v2-migration.md`](docs/v2-migration.md).
- **Integrations**: all senders in `integrations/` (`agent-bridge`, `agent-plugins`, `at-pet-mcp`) continue to work against the v2 local API without protocol changes.

## Contributing & License

See [CONTRIBUTING.md](CONTRIBUTING.md) ([简体中文](CONTRIBUTING_CN.md)). Released under the [MIT License](LICENSE).
