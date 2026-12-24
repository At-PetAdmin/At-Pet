# At-Pet v2 重构与发布说明

跟踪 [#50](https://github.com/At-PetAdmin/At-Pet/issues/50)。仓库已移除旧版 Qt 源码（`app/`、`translations/`、根 `CMakeLists.txt`、Qt 测试与 `.qrc`）、Windows 注册表兼容读取及 Qt CI 工作流，全面切换至 `v2/`（C++17 原生核心 + .NET 11 + Avalonia 12），同时保留 `integrations/` 全部发送端与 `docs/local-api-security.md` 契约。

## 1 · 原生模块和边界

- `v2/native/` 用 C++17 实现帧时钟、方向、边界与重力。C ABI（`ap_abi` / `ap_step`）只交换固定宽度数值与调用方持有的状态，Windows 静态链接 CRT（仅依赖 `KERNEL32.dll`）。
- 每扇窗口独立持有 `Motion` 状态；启动校验 ABI 版本，切动画重置帧相位，窗口关闭停止计时。

## 2 · 桌面端与数据

- 使用 .NET 11 和 Avalonia 12.2.2：透明置顶、托盘与动态中英文右键菜单、显示/隐藏不退出、拖动与跨 DPI 限界、自由漫游、重力与倍率、5 类语录包（`poke`/`done`/`error`/`cancel`/`idle`）、桌宠库导入/编辑 `pet.json`/删除、实时任务看板与崩溃日志（`v2/logs/crash-*.log`，保留 10 份）。
- 数据目录已与 `integrations/agent-bridge/client-auth.mjs` 跨平台对齐（Windows `%APPDATA%` / `%LOCALAPPDATA%`、macOS `~/Library/Application Support`、Linux `$XDG_DATA_HOME` 或 `~/.local/share`）。
- 设置统一保存在 `v2/desktop.json`（含 `ApiPort`、`AuthenticationRequired`、`ShowSubagents`、`GravityScale`、`Language` 等），原子替换并保留 `.bak` / `.corrupt-*`；目录不可写时降级为内存运行并提示，不再闪退。

## 3 · 本地服务与接入

- 保留 `integrations/` 原始发送端、插件与 MCP stdio 服务；`clients.json` 权限保护、一次性补齐及 `clients.lock` 30 秒过期锁恢复保持完整。
- 仅监听 IPv4 回环，端口优先读取 `AT_PET_PORT`，其次 `v2/desktop.json` 的 `ApiPort`（默认 8765）。
- 覆盖 20 种已登记 Agent 与 8 条一键配置路径；修改用户配置文件前自动备份，内部运行文件不产生冗余 `.bak`。

## 4 · 打包、签名与验收

- `v2/Desktop/AtPet.csproj` 在 Release 发布时自动剔除全部 `.pdb`（原 SkiaSharp/HarfBuzzSharp 调试符号合计 100 MiB）。
- `v2/sign-package.ps1` 自动扫描并签名包内全部未签名 PE（5 个自研 + 24 个 Avalonia/MicroCom/Tmds.DBus），校验时间戳与零未签名；已接入 `.github/workflows/build-windows-amd64.yml` 与 `build-windows-arm64.yml`。
- `.github/workflows/security.yml` 已切换为 `v2/native`（CodeQL `c-cpp`）+ `v2/GatewayTests` + `agent-bridge` + `at-pet-mcp` + 密钥与恶意软件扫描。

### 复现命令（Windows x64）

```powershell
./v2/test-core.ps1 -Rid win-x64
dotnet run --project v2/GatewayTests -c Release
dotnet build v2/DesktopTests -c Release -r win-x64 -p:NativeRid=win-x64
dotnet v2/DesktopTests/bin/Release/net11.0/win-x64/DesktopTests.dll
node --test integrations/agent-bridge/test/*.test.mjs
node --test integrations/at-pet-mcp/test/*.test.mjs
```

### 尚待多平台真机验证

- Windows ARM64（已完成交叉编译、PE 架构与全量签名核验，待真机运行）
- Windows 11 x64 / ARM64 与混合 DPI 双屏往返拖动真机复测
- macOS arm64 / x64（`libatpet_core.dylib` 构建、`.app`/`Info.plist` 打包、Developer ID 签名与公证）
