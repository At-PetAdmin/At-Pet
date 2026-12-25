# 为 At-Pet 贡献代码

[English](CONTRIBUTING.md) | 简体中文

感谢您对 At-Pet 的关注！本指南介绍如何构建项目、遵循哪些约定，以及如何让您的改动顺利合并。

## 贡献方式

- 通过 [GitHub Issues](https://github.com/Ni-ShuWu/At-Pet/issues) 报告问题或提出功能建议。
- 改进宠物格式、动画和内置资源。
- 通过本地事件 API 新增或完善 AgentApp 集成。
- 翻译界面和文档（目前维护简体中文和英文）。
- 审阅 Pull Request，帮助其他用户。

## 开始之前

- 在提交新 issue 或 PR 之前，请先搜索已有的 issue 和 Pull Request。
- 对于较大的功能、API 变更或新增依赖，请先开 issue 讨论方案。
- 每个 Pull Request 只做一件事。无关的重构请拆分为单独的 PR。

## 环境要求

- Windows。应用可在 Windows 11 以及 Windows 10 1809 或更高版本上运行。
- .NET 11 SDK，具体版本见 `global.json`。
- PowerShell 7，仅 `eng` 中的脚本需要。
- Node.js 22.18 或更高版本，仅 OpenCode 和 MiMo Code 插件的测试需要；没有安装时会跳过这些测试。

## 构建、测试与运行

```powershell
dotnet build AtPet.slnx
dotnet test --solution AtPet.slnx
```

如果想试用自己的构建，又不影响你的设置和正在使用的 At-Pet，请为它指定单独的配置目录和端口：

```powershell
$env:AT_PET_HOME = "$env:TEMP\at-pet-dev"; $env:AT_PET_PORT = 8799
dotnet run --project src/AtPet.WinUI
```

`pwsh eng/package.ps1` 会用临时配置启动应用，发送一个事件并生成当前用户安装程序。首次运行时会下载指定版本的 Inno Setup 到 `artifacts/tools` 并校验。`eng/test-installer.ps1` 会创建真实快捷方式和卸载记录，请仅在独立测试账户下运行。

每个 PR 的 **Build** 都会在全新的 x64 和 ARM64 Windows 环境中验证安装、升级、修复和卸载。打开该次运行的 **Summary**，按架构直接下载 `At-Pet-windows-amd64-Setup.exe` 或 `At-Pet-windows-arm64-Setup.exe`。摘要列出 SHA256，安装程序保留 14 天。PR 构建未经签名，仅供测试。

## 手动验证清单

除自动化测试外，请执行与您的改动相关的检查：

- 项目可以构建且没有警告；警告会被视为错误。
- 应用可以启动，托盘图标正常显示，桌宠渲染正确，在其他显示缩放比例下也是如此。
- 两种导入方式（文件夹，或 `pet.json` 加单独的图片）均正常，重名条目会追加数字后缀。
- 预览、选择、召唤和删除桌宠的功能行为正确。
- 可以在应用运行时切换语言，重启后仍然保留。
- 浅色、深色和高对比度主题下都清晰可读，所有功能都可以用键盘操作。
- 本地 API 的行为与 [docs/local-api.md](docs/local-api.md) 的说明一致。

## 项目结构

各项目见 [README_CN.md](README_CN.md)。此外：

| 路径 | 用途 |
| --- | --- |
| `tests/` | 除 WinUI 项目外，每个项目都有对应的测试项目；WinUI 项目不包含需要单独测试的逻辑。 |
| `assets/default/` | 内置桌宠。 |
| `design/` | 用于制作默认桌宠的脚本。 |
| `docs/` | 面向用户和事件发送端的说明文档。 |
| `eng/` | 打包、签名和许可证声明。 |
| `dist/` | 维护者发布的发行包。请勿在此放置本地构建产物。 |

## 代码约定

- 使用 .NET 11 上的 C# 15，窗口使用 WinUI 3。其他语言的代码只有供加载 JavaScript 的宿主使用的插件。除非先在 issue 中讨论并达成一致，否则不要新增第三方依赖。
- 与周围代码风格保持一致，基本规则见 `.editorconfig`。
- 不要把逻辑写进 `AtPet.WinUI`：应用的行为属于 `AtPet.Companion`，在那里无需窗口即可测试。
- 测试中切勿触碰用户真实的设置、密钥或 Agent 配置。
- 本地 API 只能绑定回环地址，默认启用密钥鉴权。切勿绑定到公网接口或转发该端口。
- 不要提交构建产物、IDE 元数据或生成文件，参见 `.gitignore`。
- 在缺陷修复 PR 中，优先选择小而清晰的改动，避免大范围重构。

## 本地化

- 面向用户的字符串位于 `src/AtPet.Companion/Localization`。请同时添加到 `Shell.resx` 和 `Shell.zh-Hans.resx`；托盘和桌宠的文本则添加到 `Stage` 文件。
- 文案应简洁，并与现有界面保持一致。
- 当行为或配置发生变化时，请同步更新 `README.md` 和 `README_CN.md`；如涉及贡献流程，也请同步更新 `CONTRIBUTING.md` 和 `CONTRIBUTING_CN.md`。

## 修改宠物格式或本地 API

- 尽可能保持向后兼容。解析器已支持多种旧格式（`spriteSheet`、`frameWidth`/`frameHeight`、`start`/`end` 范围、显式帧数组和 `row_counts`），请确保它们继续可用。
- 在 `docs/pets.md` 中记录新增字段，在 `docs/local-api.md` 中记录新增接口。
- 将 `/event` 的映射关系视为外部集成依赖的公开契约。

## 提交信息与 Pull Request

请使用所遵循指南对应的语言提交贡献内容：阅读本指南时使用简体中文，阅读英文版指南时使用英文。Pull Request 描述例外：GitHub 会自动填入 `.github/pull_request_template.md` 中的中英双语模板，请中英文两部分都填写。

默认向 `main` 提交 PR。只有明确针对 `beta-V2` 的改动才以该分支为目标。

1. Fork 仓库，并从 `main` 创建主题分支。
2. 完成改动，并按上面的清单进行验证。
3. 使用祈使句编写提交摘要，例如 `Fix row-count animation mapping`。
4. 向 `main` 提交 Pull Request，说明**改了什么**、**为什么改**以及**如何测试**；如有相关 issue，请一并关联。
5. UI 和动画改动请附上截图或简短录屏。
6. 保持分支基于最新的 `main`，并及时回应审阅意见。

维护者在合并时可能会压缩或变基提交。欢迎使用 Draft Pull Request 获取早期反馈。

## AI 辅助开发与合并政策

允许使用 AI 辅助开发，但贡献者必须对最终代码承担责任。若 PR 实质性使用了 AI/Agent，请在描述中披露所使用的工具，并说明已完成的人工审查和验证。AI 自动生成的解释或未经核实的测试声明不能视为测试通过的证据。

鉴于此前发生过代码质量及发布审核事故，维护团队目前**不接收由不受信任的安卓端套壳 Agent 工具自动生成或直接提交的 Pull Request**。当有可靠依据确认 PR 属于这一限制范围时，维护者可以不进行完整代码审查而直接关闭。无法核实来源时，不得仅凭开发设备、文风或提交元数据推定其使用了受限工具；应要求说明或按照常规流程审查。本限制针对工具及提交流程，不针对使用安卓设备正常开发的贡献者。

其他 AI 辅助开发的 PR 仍须满足代码质量、安全性、兼容性和测试要求。贡献者提交前必须能够解释改动、人工检查完整差异，并验证相关功能。

**任何贡献者或协作者均不得绕过既定审查流程，将未经审查的改动直接合并至受保护的项目分支。** 涉及核心功能、安全边界、集成接口或发布审核资格的改动，合并前必须获得具有相应权限的可信维护者明确批准。AI Agent 的自动审查意见仅供参考，不构成合并授权。维护者可以拒绝或关闭违反规定的贡献，并可在发生未经授权的合并后调整仓库权限。应尽可能通过 GitHub 分支保护及 Rulesets 落实上述要求。

### PR 开发环境信息披露（必填）

**每个 Pull Request 都必须填写所使用的开发系统**，即使完全没有使用 AI。若使用了 AI 或 Agent 辅助，还必须披露模型及 Agent 工具。请在 PR 描述中填写：

- **系统（所有 PR 必填）：** 操作系统及版本、设备或平台（如 Windows 电脑、Linux 服务器、Android 手机）以及开发环境。
- **AI 模型（使用 AI 时必填）：** 模型提供方、模型名称，以及已知的版本或变体；如涉及多个模型，请分别列出。
- **Agent／工具（使用 AI 时必填）：** Agent 或应用名称、已知版本，以及是否为套壳客户端或第三方工具。
- **人工验证：** 本人审查了哪些改动、执行了哪些测试及其结果；未执行的检查必须如实注明。

未使用 AI 时，请填写 `AI 模型：无`、`Agent／工具：无`。不得编造模型名称或版本；若工具未公开相关信息，请填写“未知”并解释原因。缺少必填信息的 PR 可能被要求补充，或在未合并的情况下关闭。

## 报告问题

请提供以下信息：

- Windows 版本、显示缩放比例，以及电脑是 amd64 还是 arm64。
- At-Pet 的版本；如涉及 Agent，也请注明其版本。
- 复现步骤、期望行为和实际行为。
- 相关的 `pet.json`（请隐去隐私信息），以及尽可能提供精灵表。
- 错误信息；如有崩溃日志，请附上 `%APPDATA%\Ni-ShuWu\At-Pet\logs` 中的文件。

## 安全

请私下联系维护者或通过 [GitHub 私有安全公告](https://github.com/Ni-ShuWu/At-Pet/security/advisories/new) 报告安全漏洞。

## 许可证

At-Pet 基于 [MIT License](LICENSE) 发布。提交贡献即表示您同意您的贡献以相同条款授权。
