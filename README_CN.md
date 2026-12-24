# At-Pet

[![C++17](https://img.shields.io/badge/C%2B%2B-17-00599C?logo=cplusplus&logoColor=white&style=flat-square)](https://isocpp.org/)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white&style=flat-square)](https://dotnet.microsoft.com/)
[![Avalonia 12](https://img.shields.io/badge/Avalonia-12.2-8B44AC?style=flat-square)](https://avaloniaui.net/)
[![Platform: Windows 10/11](https://img.shields.io/badge/Platform-Windows_10%2F11-0078D6?logo=windows&logoColor=white&style=flat-square)](https://www.microsoft.com/windows)

[English](README.md) | 简体中文 | [贡献指南](CONTRIBUTING_CN.md)

欢迎加入 [At-Pet QQ 交流群](https://qm.qq.com/q/MnHKbgZ9ke)。

一个基于 **C++17 原生核心**（`atpet_core`）、**.NET 11** 与 **Avalonia 12** 的桌面宠物与 AI Agent 伴侣应用（重构议题 [#50](https://github.com/At-PetAdmin/At-Pet/issues/50)）。当前已完成 Windows x64 构建与桌面验收、Windows ARM64 交叉编译与 PE/签名核验（待 ARM64 真机运行）；macOS 构建、签名与公证待 Mac 真机环境验证。

## 功能特性

- **透明无边框置顶桌宠窗口**：支持跨屏拖动（跨 DPI 保持逻辑抓取点并按目标屏工作区限界）、单击戳一戳、托盘与右键菜单控制、隐藏/显示桌宠不退出进程、召唤全部桌宠、自由漫游与重力开关。
- **C++17 原生运动核心（`v2/native/`）**：固定 C ABI（`ap_abi` / `ap_step`），每扇窗口独立持有运动状态，负责帧相位推进、方向、边界与重力。Windows 静态链接 CRT，无需额外安装 VC++ 运行库。
- **内置与自定义桌宠管理**：内置 5 只角色（Octocat、ChatGPT、Claude、DeepSeek、Gemini），并在 **桌宠设置** 中支持导入宠物文件夹或 `pet.json` + 精灵图、内置 `pet.json` 校验编辑与热重载、删除自定义桌宠、按角色保存显示大小（50%–200%）、按动作保存播放帧率（1–30 FPS）、重力倍率（0.1–3.0×）及中英文实时切换。
- **五类语录包**：支持 `poke`、`done`、`error`、`cancel`、`idle` 五类语录（含常见别名与语言回退），按「独立语录 → 全局 `quotes.json` → 角色内置语录 → `pet.json` 的 `quotes`/`pokeQuotes`」解析，支持在设置中一键导入与重置。
- **本地 HTTP API 与 Agent 接入（`v2/Gateway/`）**：默认监听 `127.0.0.1:8765`（可在 **Agent 接入** 或通过 `AT_PET_PORT` 调整），默认启用 Bearer 密钥鉴权（`clients.json` 含仅当前用户/SYSTEM 访问权限）与回环 `Host`/`Origin` 防护；支持 SSE `/events`、事件保序与并发工具计数、20 种已登记 Agent、8 条带自动备份的一键配置路径、Agent 专属/子代理独立窗口（最多 16 扇）、带危险操作提示的本机权限与提问弹窗，以及实时 **任务看板**（活跃会话、待处理请求与最近 50 条结果）。
- **容错配置与崩溃日志**：`v2/desktop.json` 原子写入并支持 `.bak` 恢复与 `.corrupt-*` 归档，设置目录不可写时自动降级为内存运行；未捕获异常写入 `v2/logs/crash-*.log`（最多保留 10 份）。

## 构建与测试（Windows）

需要 **.NET 11 SDK**（含 ASP.NET Core 11 运行时）、**CMake 3.21+**、**Visual Studio C++17 构建工具** 与 **Node.js 20+**（用于接入层测试）。

在加载了 Visual Studio 开发者环境（`VsDevCmd.bat`）的 PowerShell 7 会话中运行：

```powershell
# 1. 编译 C++ 原生核心并运行 CTest 与托管 Core 测试
./v2/test-core.ps1 -Rid win-x64

# 2. 运行网关与桌面测试（DesktopTests 会短暂打开透明窗口后自动退出）
dotnet run --project v2/GatewayTests -c Release
dotnet build v2/DesktopTests -c Release -r win-x64 -p:NativeRid=win-x64
dotnet v2/DesktopTests/bin/Release/net11.0/win-x64/DesktopTests.dll

# 3. 运行现有 Agent Bridge 与 MCP 接入测试
node --test integrations/agent-bridge/test/*.test.mjs
npm ci --prefix integrations/at-pet-mcp
node --test integrations/at-pet-mcp/test/*.test.mjs
```

### 发布自包含便携包

```powershell
# Windows x64
./v2/test-core.ps1 -Rid win-x64
dotnet publish v2/Desktop/AtPet.csproj -c Release -r win-x64 --self-contained true -p:NativeRid=win-x64 -o out/At-Pet-windows-amd64

# Windows ARM64（从 x64 交叉编译）
./v2/test-core.ps1 -Rid win-arm64
dotnet publish v2/Desktop/AtPet.csproj -c Release -r win-arm64 --self-contained true -p:NativeRid=win-arm64 -o out/At-Pet-windows-arm64
```

Release 发布会自动剔除全部 `.pdb` 调试符号。解压后直接运行 `AtPet.exe`。

### CI 产物、构建来源证明与代码签名

**Build Windows amd64 package** 与 **Build Windows ARM64 package** 工作流会自动构建 `v2/`、校验零 `.pdb` 与原生 PE 架构、在配置签名 Secret 时调用 [`v2/sign-package.ps1`](v2/sign-package.ps1) 对包内全部未签名 PE 签名（含时间戳）、执行 `/health` 冒烟测试（amd64）、生成 `.sha256` 校验并附带构建来源证明：

```bash
gh attestation verify At-Pet-windows-amd64.zip --repo At-PetAdmin/At-Pet
```

| Secret | 取值 |
| --- | --- |
| `WINDOWS_CERT_PFX_BASE64` | 代码签名 `.pfx` 文件的 Base64 |
| `WINDOWS_CERT_PASSWORD` | `.pfx` 文件密码 |

`scripts/new-signing-cert.ps1` 可生成自签名 Authenticode 证书（RSA 3072、SHA-256）供内部或预发布签名；公开分发消除 SmartScreen 提示仍需公开受信任的代码签名证书。

## 数据目录、语录包与本地 API

- **数据目录**：
  - Windows：配置、桌宠库与语录位于 `%APPDATA%\Ni-ShuWu\At-Pet\`（`v2\desktop.json`、`pets\`、`quotes.json`、`pet-quotes\`）；API 凭据位于 `%LOCALAPPDATA%\Ni-ShuWu\At-Pet\api-security\clients.json`。
  - macOS：`~/Library/Application Support/Ni-ShuWu/At-Pet/`（与 `integrations/agent-bridge/client-auth.mjs` 对齐）。
  - Linux：`$XDG_DATA_HOME/Ni-ShuWu/At-Pet/` 或 `~/.local/share/Ni-ShuWu/At-Pet/`。
- **本地 API 与安全契约**：鉴权、访问范围、`/agent/*` 别名、Claude Code / OpenCode 原生适配与事件顺序规则详见 [`docs/local-api-security.md`](docs/local-api-security.md)。
- **重构与迁移记录**：详见 [`docs/v2-migration.md`](docs/v2-migration.md)。
- **现有接入兼容**：`integrations/` 下的 `agent-bridge`、`agent-plugins` 与 `at-pet-mcp` 发送端保持协议兼容，无需更换。

## 参与贡献与许可证

请参阅 [CONTRIBUTING_CN.md](CONTRIBUTING_CN.md)（英文版：[CONTRIBUTING.md](CONTRIBUTING.md)）。本项目基于 [MIT License](LICENSE) 发布。
