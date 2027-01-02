# At-Pet

[2.0.0 版本说明与升级指南](docs/releases/v2.0.0.md)

[English](README.md) | 简体中文

一只 Windows 桌宠，让你随时看到 AI 编程 Agent 在做什么。Agent 思考时它也思考，Agent 调用工具时它拿起工具，任务完成时它会庆祝，
需要授权时它会把请求带到你面前。

使用 C# 15、.NET 11 和 WinUI 3 编写。欢迎加入 [QQ 交流群](https://qm.qq.com/q/MnHKbgZ9ke)。

<p>
  <img src="docs/screenshots/pets-zh.png" width="560" alt="桌宠库：左侧是五只桌宠，右侧可以预览动作、调整播放速度和大小">
  <img src="docs/screenshots/permission-zh.png" width="410" alt="权限请求：Claude Code 请求使用 Bash，并提示此操作可能有危险">
</p>

## 功能

- **桌面上的桌宠**可以拖到任何位置、戳一戳，也可以让它自由移动。在**通用**里开启**重力**，甩动松手就能看到桌宠弹跳，
  停一下再松手则会竖直下落。点击桌宠旁边的空白处会直接点到后面的窗口。其他操作都在桌宠或托盘图标的右键菜单里。
- **桌宠库**：内置 5 只桌宠。可以预览每个动作，调整大小和播放速度，也可以用 `pet.json` 和精灵图导入[自己的桌宠](docs/pets.md)（英文说明），
  并为它配上专属语录。
- **已登记 20 种 Agent**，包括 Claude Code、Codex、Copilot、OpenCode 和 Qwen Code，其中 9 种可一键接入。每个 Agent 都能指定自己的桌宠。
  子代理工作时也可以有各自的桌宠：在 **Agent** 页的**本地 API** 中打开**显示子代理桌宠**。
- **权限请求和提问**显示在桌宠旁边，不会抢走键盘焦点。
- **任务**页列出运行中的会话、待处理的请求和最近的结果。
- **本地 API** 只监听本机，需要密钥。
- **Tokens 上传** 使用本机的 `tokens-cli`。如未安装，请运行 `npm install -g tokens-cli`，然后点“重新检测”。登录后可预览用量，只有确认上传才会提交用量汇总。公开账号的用量可能显示在排行榜上。
- **插件** 页可安装或更新 OpenCode 和 MiMo Code 插件。请先确认目标路径，完成后重启对应的 Agent。
- 支持简体中文和英文。在**通用 → 主题**中可以选择**跟随系统**（默认）、**浅色**或**深色**。切换后立即生效，重启后保留选择。

## 安装

从 [Releases](https://github.com/At-PetAdmin/At-Pet/releases) 下载一个安装程序。Intel 和 AMD 电脑选 `At-Pet-windows-amd64-Setup.exe`，Windows on Arm 选 `At-Pet-windows-arm64-Setup.exe`。
双击安装到当前账户，可选自己有写入权限的目录。默认位置是 `%LOCALAPPDATA%\Programs\At-Pet`。从开始菜单打开 At-Pet，在 **Agent** 页[接入 Agent](docs/integrations.md)（英文）。

在**通用 → 更新**中点**检查更新**，即可查询 GitHub 上的最新正式版。点**下载更新**获取适合本机的安装包。
大小和 SHA-256 校验通过后，点**退出并安装**打开安装向导。也可以点**发布说明**查看详情或手动下载。

手动升级时从托盘退出 At-Pet，双击新版安装程序。安装程序会沿用原目录，保留设置和桌宠。再次运行同一版本可修复缺失的程序文件。
安装版不接管旧的解压目录。仅提供 ZIP 的历史版本请按对应版本说明使用。

Windows 可能不信任项目的自签名证书。请核对发布说明中的 SHA256，确认下载的文件完整。
如果之前已接入 Codex，请重新连接一次，重启 Codex 后在 `/hooks` 中确认新增的 `Interrupt`。
拒绝单次工具请求不会触发任务取消语录。支持该钩子的 Codex 会在你手动停止整轮任务时通知桌宠。

这些文件没有 Windows 信任的发布者签名，因此下载或启动时 Windows 可能会发出警告。每个压缩包旁都有一个 `.sha256` 文件，
可用来核对下载的文件是否完整、未被改动。

At-Pet 支持 Windows 11，以及 Windows 10 1809 及以上版本。微软只在部分 Windows 10 版本上支持 .NET 11，At-Pet 也尚未在 Windows 10 电脑上测试过。

全新安装默认使用 [Clawd](assets/default/clawd/README.md)。安装包已包含静态形象和语录，无需额外下载。
首次启动时会沿用测试版（V2）的设置和桌宠，旧文件保持不变。

| 内容 | 位置 |
| --- | --- |
| 设置、导入的桌宠、语录、崩溃日志 | `%APPDATA%\Ni-ShuWu\At-Pet` |
| 密钥，以及供 Agent 调用的桥接程序 | `%LOCALAPPDATA%\Ni-ShuWu\At-Pet` |
| 用户文件夹名称含空格时的桥接程序 | `C:\ProgramData\At-Pet-<你的用户 SID>` |

卸载时从 Windows **设置 → 应用 → 已安装的应用** 中找到 **At-Pet**。默认保留设置、导入的桌宠和语录。
取消勾选并确认后会删除这些数据，包括其他客户端共用的桌宠。卸载不改动 Agent 配置、插件、桥接副本、API 密钥和诊断日志。
如不再使用，请按[接入指南](docs/integrations.md)断开 Agent。

[安装完成界面](docs/screenshots/setup-zh.png) · [卸载时选择保留数据](docs/screenshots/uninstall-zh.png)

## 构建

需要 Windows 和 [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)，最后一条命令还需要 [PowerShell 7](https://aka.ms/powershell)。

```powershell
dotnet build AtPet.slnx
dotnet test --solution AtPet.slnx
pwsh eng/package.ps1
```

最后一条命令首次运行会下载并校验便携版 Inno Setup，在 `artifacts/package` 中生成安装程序。加上 `-Arch x64` 或 `-Arch arm64` 可指定架构。

如需试运行而不影响自己的设置和平时使用的 At-Pet，请用单独的配置文件夹和端口启动：

```powershell
$env:AT_PET_HOME = "$env:TEMP\at-pet-dev"; $env:AT_PET_PORT = 8799
dotnet run --project src/AtPet.WinUI
```

这两个变量只在当前 PowerShell 窗口以及从中启动的程序里有效。

| 项目 | 内容 |
| --- | --- |
| `src/AtPet.Core` | 桌宠及其动作和行为、设置 |
| `src/AtPet.Gateway` | 本地 API、会话、请求、密钥、Agent 接入 |
| `src/AtPet.Companion` | 应用的全部逻辑，不含界面类型 |
| `src/AtPet.WinUI` | 窗口、托盘图标和绘制 |
| `src/AtPet.Bridge` | 供 Agent 调用的 `atpet-bridge.exe` |
| `integrations` | 两个必须用 JavaScript 编写的插件、[Claude Code 插件](integrations/claude-code/README_CN.md)和[制作桌宠的技能](integrations/skills/at-pet-creator/SKILL.md) |

文档（英文）：[接入 Agent](docs/integrations.md)、[本地 API](docs/local-api.md)、[制作自己的桌宠](docs/pets.md)、
[内置桌宠](assets/default/README.md)。参与开发请看[贡献指南](CONTRIBUTING_CN.md)。

At-Pet 使用 [MIT 许可证](LICENSE)。它所用软件的许可证见安装目录中的 `THIRD-PARTY-NOTICES.txt`。Octocat 是 GitHub, Inc. 的商标；
内置的 Octocat 桌宠是同人作品，与 GitHub 无关。

## Avalonia 兼容客户端

默认构建和发布的是上面的 WinUI 3 客户端。需要六标签设置、按桌宠聊天或手动检查更新时，可在 Windows x64 上单独运行 Avalonia 版本。两个客户端共用默认 API 端口，请一次只启动一个。聊天会将输入和对话上下文发送给你配置的模型服务。

更换模型提供商会清空所有桌宠当前打开的对话，清除提供商会关闭这些对话窗口。会话运行期间也可以随时开启或关闭子代理独立桌宠。

安装 .NET 11 SDK、PowerShell 7、Visual Studio C++ 桌面开发工具和 CMake，在仓库根目录执行以下命令。

```powershell
pwsh ./v2/test-core.ps1 -Rid win-x64
dotnet run --project v2/Desktop -c Release -r win-x64 -p:NativeRid=win-x64
```
