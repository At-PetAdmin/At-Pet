# AGENTS.md

## 分支与发布

- 从最新的 `main` 创建主题分支，默认向 `main` 提交 PR。旧的 `beta` 分支已停用，请勿重建。
- 仅在任务明确指定时使用 `beta-V2`，注意大小写。
- Windows 主应用位于 `src/AtPet.WinUI`。运行 `dotnet test --solution AtPet.slnx -c Release` 和 `pwsh eng/package.ps1` 验证测试、打包和启动。涉及 `v2/` 或集成的改动还要检查 Avalonia 兼容性。
- 仅在用户明确要求发版时从 `main` 创建版本标签。推送 `v*` 标签会触发发布草稿。

## Branching and releases

- Branch from the latest `main` and target it in pull requests. Keep the retired `beta` branch deleted.
- Use `beta-V2` only when explicitly requested. Preserve the remote spelling.
- The Windows app lives in `src/AtPet.WinUI`. Run `dotnet test --solution AtPet.slnx -c Release` and verify packaging and startup with `pwsh eng/package.ps1`. Check Avalonia compatibility for changes to `v2/` or integrations.
- Tag releases from `main` only on explicit request. Pushing a `v*` tag triggers a draft release.
