# Contributing to At-Pet

English | [简体中文](CONTRIBUTING_CN.md)

Thanks for your interest in At-Pet! This guide covers how to build the project, the conventions we follow, and how to get a change merged.

## Ways to contribute

- Report bugs and propose features through [GitHub Issues](https://github.com/Ni-ShuWu/At-Pet/issues).
- Improve the pet format, animations, and built-in assets.
- Add or refine AgentApp integrations through the local event API.
- Translate the UI and documentation (Simplified Chinese and English are currently maintained).
- Review pull requests and help other users.

## Before you start

- Search existing issues and pull requests before opening a new one.
- For large features, API changes, or new dependencies, open an issue first so the approach can be discussed.
- Keep each pull request focused on one change. Split unrelated refactors into separate PRs.

## Prerequisites

- Windows. The app runs on Windows 11 and on Windows 10 from version 1809.
- The .NET 11 SDK. `global.json` says which version.
- PowerShell 7, only for the scripts in `eng`.
- Node.js 22.18 or newer, only for the tests of the OpenCode and MiMo Code plugins. They are skipped without it.

## Build, test and run

```powershell
dotnet build AtPet.slnx
dotnet test --solution AtPet.slnx
```

To try your build without touching your own settings and the At-Pet you use, give it a profile and a port of its own:

```powershell
$env:AT_PET_HOME = "$env:TEMP\at-pet-dev"; $env:AT_PET_PORT = 8799
dotnet run --project src/AtPet.WinUI
```

`pwsh eng/package.ps1` starts the published app with a disposable profile, sends an event and builds a per-user installer. On first use it downloads a pinned Inno Setup compiler to `artifacts/tools` and verifies the download. Only run `eng/test-installer.ps1` in a disposable Windows account as it creates real shortcuts and an uninstall entry.

Each PR's **Build** workflow tests installation, upgrade, repair and removal on clean x64 and ARM64 Windows runners. Open the run's **Summary** to download `At-Pet-windows-amd64-Setup.exe` or `At-Pet-windows-arm64-Setup.exe` directly and check its SHA256. These unsigned test installers are available for 14 days.

## Manual verification checklist

Besides the automated tests, run the checks that apply to your change:

- The project builds without warnings; they count as errors.
- The app starts, the tray icon appears, and the pet renders correctly, also at another display scaling.
- Both imports work (a folder, or `pet.json` and a separate picture), and duplicate names get a numeric suffix.
- Preview, choosing a pet, summoning and deleting pets behave correctly.
- The language can be switched while the app runs and stays after a restart.
- Light, dark and high contrast themes are readable, and everything can be reached with the keyboard.
- The local API behaves as described in [docs/local-api.md](docs/local-api.md).

## Project layout

The [README](README.md#build) lists the projects. In addition:

| Path | Purpose |
| --- | --- |
| `tests/` | One test project for each project except the WinUI one, which contains no logic worth testing alone. |
| `assets/default/` | The bundled pets. |
| `design/` | Scripts that made the default pet. |
| `docs/` | Guides for users and for senders of events. |
| `eng/` | Packaging, signing and licence notices. |
| `dist/` | Maintainer-published release archives. Do not add local build output here. |

## Coding guidelines

- Use C# 15 on .NET 11, and WinUI 3 for windows. The only other code is the plugins for hosts that load JavaScript. Avoid adding third-party dependencies unless they are discussed and agreed in an issue first.
- Match the surrounding style. `.editorconfig` has the basics.
- Keep logic out of `AtPet.WinUI`: what the app does belongs in `AtPet.Companion`, where it can be tested without windows.
- Never touch the user's real settings, keys or Agent configurations in tests.
- Keep the local API bound to loopback only, with key authentication enabled by default. Never bind it to a public interface or forward the port.
- Do not commit build output, IDE metadata, or generated files. See `.gitignore`.
- Prefer small, readable changes over broad refactors in a bug-fix PR.

## Localization

- User-facing strings are in `src/AtPet.Companion/Localization`. Add each one to `Shell.resx` and `Shell.zh-Hans.resx`, or to the `Stage` files for the tray and the pets.
- Keep wording concise and consistent with the existing UI.
- When behavior or configuration changes, update both `README.md` and `README_CN.md`, and both `CONTRIBUTING.md` and `CONTRIBUTING_CN.md` where relevant.

## Changing the pet format or local API

- Preserve backward compatibility when possible. The parser already accepts several legacy forms (`spriteSheet`, `frameWidth`/`frameHeight`, `start`/`end` ranges, explicit frame arrays, and `row_counts`); keep those working.
- Document new fields in `docs/pets.md` and new endpoints in `docs/local-api.md`.
- Treat `/event` mappings as a public contract used by external integrations.

## Commit messages and pull requests

Please submit contribution text in the language of the guide you are following: English for this guide and Simplified Chinese for the Chinese guide. Pull request descriptions are the exception: GitHub pre-fills the bilingual template in `.github/pull_request_template.md`, so fill in both the English and the Simplified Chinese part.

Target `main` by default. Use `beta-V2` only for changes explicitly scoped to that branch.

1. Fork the repository and create a topic branch from `main`.
2. Make your change and verify it using the checklist above.
3. Write an imperative commit summary, for example `Fix row-count animation mapping`.
4. Open a pull request against `main` that explains **what** changed, **why**, and **how you tested it**. Link the related issue when one exists.
5. Include a screenshot or short recording for UI and animation changes.
6. Keep the branch rebased on `main` and respond to review feedback.

Maintainers may squash or rebase commits when merging. Draft pull requests are welcome for early feedback.

## AI-assisted contributions and merge policy

AI-assisted development is permitted only when the contributor takes responsibility for the resulting changes. Disclose substantial AI/Agent involvement in the pull request, identify the tools used, and describe the manual review and verification performed. AI-generated explanations or unverified test claims are not evidence of successful testing.

Due to previous quality and release-review incidents, maintainers currently **do not accept pull requests automatically generated or submitted through untrusted Android-based wrapper Agent tools**. When the source is reliably established as falling within this restricted category, maintainers may close the pull request without a full code review. If the source cannot be verified, do not assume it from the device used, writing style, or commit metadata alone; request clarification or apply the ordinary review process. This restriction concerns the tool and submission workflow, not contributors who happen to develop on Android.

All other AI-assisted pull requests remain subject to normal quality, security, compatibility, and testing requirements. Contributors must be able to explain their changes, review the complete diff, and verify relevant behavior before submission.

**No contributor or collaborator may bypass the established review process or directly merge their own unreviewed changes into protected project branches.** Changes affecting core functionality, security boundaries, integrations, or release/review eligibility require explicit approval from an authorized, trusted maintainer before merging. Automated Agent review is advisory and never constitutes merge approval. Maintainers may reject or close noncompliant contributions and may adjust repository permissions following unauthorized merges. Repository branch protection and rulesets should enforce these requirements where available.

### Required PR development-environment disclosure

Every pull request **must** state the development system used, even when no AI was involved. If AI or an Agent assisted with the change, also identify the model and Agent application. Include the following in the PR description:

- **System (required for all PRs):** operating system and version, device/platform (for example Windows desktop, Linux server, or Android phone), and development environment.
- **AI model (required when AI was used):** provider, model name, and version/variant if known; list each model materially involved.
- **Agent/tool (required when AI was used):** application or Agent name and version if known, including whether it is a wrapper or third-party client.
- **Verification:** what was personally reviewed and tested, with results. State explicitly when a check was not performed.

For contributions without AI assistance, write `AI model: None` and `Agent/tool: None`. Do not fabricate model identifiers or versions; use `Unknown` and explain why if a tool does not disclose them. Missing required information may result in a request for clarification or closure without merge.

## Reporting bugs

Please include:

- Windows version, display scaling, and whether the PC is amd64 or arm64.
- Version of At-Pet, and of the Agent if one is involved.
- Steps to reproduce, expected behavior, and actual behavior.
- The relevant `pet.json` (redact anything private) and, if possible, the sprite sheet.
- Any error messages, and the crash log from `%APPDATA%\Ni-ShuWu\At-Pet\logs` if there is one.

## Security

Report security vulnerabilities privately to the maintainers or via [GitHub private security advisories](https://github.com/Ni-ShuWu/At-Pet/security/advisories/new).

## License

At-Pet is released under the [MIT License](LICENSE). By submitting a contribution, you agree that it is licensed under the same terms.
