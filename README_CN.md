# At-Pet

[![C++17](https://img.shields.io/badge/C%2B%2B-17-00599C?logo=cplusplus&logoColor=white&style=flat-square)](https://isocpp.org/)
[![Qt 6.4+](https://img.shields.io/badge/Qt-6.4%2B-41CD52?logo=qt&logoColor=white&style=flat-square)](https://www.qt.io/)
[![Platform: Windows 10/11](https://img.shields.io/badge/Platform-Windows_10%2F11-0078D6?logo=windows&logoColor=white&style=flat-square)](https://www.microsoft.com/windows)
[![CMake 3.21+](https://img.shields.io/badge/CMake-3.21%2B-064F8C?logo=cmake&logoColor=white&style=flat-square)](https://cmake.org/)

[English](README.md) | 简体中文 | [贡献指南](CONTRIBUTING_CN.md)

一个基于 C++17 和 Qt 6 的 Windows 10/11 桌面宠物应用，支持 amd64（x86-64）和 ARM64。Windows 是本项目唯一支持的平台；Linux 和 macOS 不在项目范围内。

## 功能特性

- 透明、无边框、始终置顶的宠物窗口。拖动可移动；单击触发问候；双击和桌宠聊天；右键打开控制菜单。桌宠默认会在屏幕范围内上下左右自由走动，可从右键菜单关闭或重新开启，选择会被记住。可选重力功能会使桌宠在拖动后下落，并在甩出时保留拖动的惯性；开启重力后桌宠只沿地面左右走动，被抬离地面时会自动落回。甩出的桌宠碰到屏幕边缘会反弹，而不会直接停住；落到底部时还会像篮球一样弹起，撞击瞬间挤压变形，每次弹起的高度逐渐降低直到静止；常规设置中的“重力系数”可调节下落速度（默认 1.00）。拖动、甩出和重力都不会让桌宠移出屏幕。
- 内置 Octocat 风格精灵桌宠作为默认宠物，并支持自定义精灵表动画，覆盖 idle、walk、sleep、thinking、work、review、工具执行、权限请求、完成、取消和错误等状态。
- 导入、预览、切换、删除和召唤宠物库中的每一只有效宠物；也可选择为检测到的每个子代理会话显示独立桌宠。
- 监视已导入的 `pet.json` 及其所在文件夹，修改后无需重启即可重新加载配置和精灵图。
- 本地 HTTP API 与 Server-Sent Events（SSE），用于状态更新和 Agent 事件。Claude Code HTTP hooks 与 OpenCode V2 插件提供原生适配器；兼容 MCP 的客户端可选择使用 stdio 桥接主动上报事件，其他来源也可使用通用 HTTP API。
- Agent Monitoring 设置会显示每个来源的接入策略，并可过滤用于控制动画的事件。At-Pet 不会扫描 Agent 进程或读取与机器相关的日志路径；原生集成需在对应 Agent 应用中安装。
- 设置中的 Agent 事件接入会动态显示各来源的连通状态和最近事件时间。首次收到某个 Agent 的事件或断开后重新接入时，桌宠会通过气泡播报“xxx连接成功”；连续事件不会重复播报。任务完成或 `idle` 不会断开连接；同一 Agent 的所有会话结束后显示“已断开”，30 分钟没有事件则显示“近期无事件”。连通状态根据事件判断，与动画过滤开关独立。
- 可选的任务完成提示音（在常规设置中取消勾选“Agent 任务完成时播放声音”即可静音）。权限弹窗会通过启发式规则对潜在危险操作进行视觉高亮；此警告不会改变“仅本次允许/拒绝”选项。Agent 也可以通过本地 HTTP API 向用户提问。
- 统一 Agent 事件调度：并发会话轮流展示，合并高频工具事件，权限与错误优先显示，减少动画和消息抖动。
- 投篮小游戏：右键开启“投篮小游戏”，拖着桌宠向篮筐甩出，从上向下穿过篮圈即可得分；再次取消菜单选项即可退出。详见[玩法与调度说明](docs/agent-scheduling-and-basketball.md)。
- 挂件模式：把桌宠拖到其他窗口（VS Code、Copilot 应用、资源管理器等带边框窗口）的标题栏上，它会走到窗口边缘并“坐”在那里。被挂载的桌宠会随宿主窗口移动或缩放一起移动，可以自行或通过右键菜单“沿窗口边框下滑”顺着边框往下滑，被拖走时则会离开窗口。
- 免打扰：当前台运行全屏游戏或编辑器，且开启常规设置中的“全屏应用时自动免打扰（缩小并贴到屏幕边缘）”时，所有桌宠都会缩小成贴在屏幕边缘的小气泡。从托盘图标再次召唤（或取消勾选“免打扰”）后，它会回到原来的位置；托盘菜单也可手动切换该模式。
- 戳一戳（单击）会显示随机语录，内容读取自 `pet.json` 的 `quotes`/`pokeQuotes`；未配置时显示内置问候语。
- 动画组：`animationGroups.rest`（例如 `["idle", "sleep"]`）会让休息中的桌宠在这些动画之间定时切换，而不是一直播放 `idle`。
- 桌宠库标签页中的“编辑 pet.json…”可在文本编辑器中打开所选桌宠的配置，保存前会校验 JSON，保存后立即热加载。
- 托盘菜单支持显示/隐藏宠物、导入宠物、召唤宠物库中的全部宠物，以及在简体中文和英语之间切换。默认跟随系统语言，并记住您的选择。

内置桌宠库包含 Octocat、ChatGPT、Claude、DeepSeek 和 Gemini，无需手动导入，可在设置和桌宠右键菜单中预览，通过设置、托盘和桌宠右键菜单切换，也支持全员上班和 Agent 专属桌宠绑定。新增四只桌宠各有 33 条中英文语录，覆盖戳一戳、任务完成、出错、取消和待机。独立语录和全局语录可覆盖内置语录；内置资源不能直接删除或编辑。

新增的 [Agent 接入与获取更新](docs/agent-setup-and-updates.md)：在设置中搜索 Agent、批量配置已选来源的 hook，
或打开组织插件安装指引；“获取更新”可分别检查正式版与测试版并下载 Windows AMD64 / ARM64 便携包。

## 桌宠对话与大小

1. 双击桌宠，或打开 **设置与桌宠库 → 桌宠对话**。填写兼容 OpenAI Chat Completions 的模型 ID、Base URL 和 API Key。所有桌宠共用这个提供商。
2. 在下拉框中选择桌宠，分别填写系统提示词。留空时使用带桌宠名字的默认设定。点击 **保存对话设置** 后双击桌宠，按回车发送，Shift+回车换行。右键 **说点什么…** 仍可让桌宠直接显示一段文字。
3. 在 **桌宠库与预览** 选择桌宠，拖动 **桌宠大小** 滑块或输入 50% 到 200% 的比例。预览和桌面上的同款桌宠会立即更新。每只桌宠单独记住大小，**恢复原大小** 可回到 100%，不修改宠物包。

Base URL 可填 `https://api.openai.com/v1` 这样的服务地址，程序会追加 `/chat/completions`。只填域名和协议时使用 `/v1/chat/completions`，也可以直接填完整接口地址。远程服务须使用 HTTPS。本机回环地址（如 `http://127.0.0.1:1234/v1`）可用 HTTP，也可以留空密钥。提供商配置由 Windows 当前用户的 DPAPI 加密保存，清空三项并保存即可移除。

请只配置你信任的提供商。发送时会附上当前桌宠的提示词和该窗口最近 12 轮成功对话。聊天记录只保存在内存中，清空对话、关闭聊天窗口、更改提供商或该桌宠的提示词都会重置上下文。聊天内容不会写入本地 API 的桌宠气泡状态。

## QQ 交流群

欢迎加入 [At-Pet QQ 交流群](https://qm.qq.com/q/MnHKbgZ9ke)。

## 崩溃日志

At-Pet 会自动将诊断日志写入 `%LOCALAPPDATA%\Ni-ShuWu\At-Pet\logs`。捕获到崩溃后，下次启动会提示“导出错误日志”，可将日志保存为 `.log` 文件，默认保存到桌面。取消导出或导出失败时会保留报告，下次启动继续提示。日志包含程序和 Qt 版本、Windows 版本、CPU 架构、Qt 消息，以及 Windows 异常代码、异常地址等崩溃信息；不会自动上传。

每次运行的普通消息最多记录 1 MiB，致命错误详情另行保存并在导出时合并。保留最近十份已结束的运行日志，尚未导出的崩溃报告不会自动清理。支持尽力捕获 Windows 未处理异常、Qt 致命错误、`abort` 和 `std::terminate`。强制结束进程、断电，以及绕过崩溃处理器或导致处理器无法执行的故障，可能仅留下运行日志，不会触发导出提示。

## 构建（Windows / Qt MinGW）

需要 Qt 6.4+（Widgets、Network 和 LinguistTools）、CMake 3.21+、Ninja，以及与所安装 Qt 套件兼容的 MinGW 编译器。以 `E:\Qt\6.11.2` 下的 Qt 安装为例：

```powershell
cmake -S . -B build -G Ninja `
  -DCMAKE_PREFIX_PATH="E:/Qt/6.11.2/mingw_64" `
  -DCMAKE_MAKE_PROGRAM="E:/Qt/Tools/Ninja/ninja.exe" `
  -DCMAKE_C_COMPILER="E:/Qt/Tools/mingw1310_64/bin/gcc.exe" `
  -DCMAKE_CXX_COMPILER="E:/Qt/Tools/mingw1310_64/bin/g++.exe"
cmake --build build
```

运行 `build\at-pet.exe` 时，需要把 Qt 套件的 `bin` 目录加入 `PATH`，或使用 `windeployqt` 部署 Qt 运行时文件。

### 从 CI 获取构建产物

**Build Windows amd64 package** workflow 会在每个 Pull Request 和每次推送到 `main` 时构建免安装 Qt 的 Windows x86-64 压缩包，因此没有本地 Qt 环境的贡献者也能测试自己的改动。在运行记录的 **Artifacts** 区域下载 `At-Pet-windows-amd64`，解压后直接运行 `at-pet.exe`。推送 `v*` 标签时，压缩包和 `.sha256` 校验文件会一并附加到对应 GitHub Release。Windows ARM64 workflow 可手动运行用于测试，使用 `v*` 标签触发时会发布对应架构的包。请在[最新正式版](https://github.com/At-PetAdmin/At-Pet/releases/latest)下载两个架构的 Windows 便携包和 SHA-256 校验文件。`dist/` 中的 Windows 便携包为历史版本。

### 校验构建来源

Windows workflow 构建的安装包都会附带[构建来源证明](https://docs.github.com/actions/security-guides/using-artifact-attestations-to-establish-provenance-for-builds)，记录文件由哪个仓库、哪个提交、哪个 workflow 产生。下载 `At-Pet-windows-amd64.zip` 或解压出的 `at-pet.exe` 后，可以用 GitHub CLI 校验：

```bash
gh attestation verify At-Pet-windows-amd64.zip --repo At-PetAdmin/At-Pet
```

推送到 `main` 和使用 `v*` 标签时会生成证明；Pull Request 构建会跳过，因为来自 fork 的 PR 无法申请 OIDC 令牌。来源证明回答的是"这个文件是否由本仓库的 workflow 构建"，这正是自签名证书无法证明的部分。

### Windows 版本信息与代码签名

`assets/branding/app-icon.rc.in` 同时嵌入窗口图标和版本资源，因此 `at-pet.exe` 的 **属性 > 详细信息** 以及版本 API 会显示 `At-Pet`、`At-PetAdmin` 和 CMake 工程版本（`PROJECT_VERSION`）。Windows 对未签名的下载仍会提示 **未知发布者**，只有 Authenticode 签名才能消除该提示。两个 Windows workflow 在配置了以下仓库 Secret 时会对 `at-pet.exe` 签名，未配置时自动跳过：

| Secret | 取值 |
| --- | --- |
| `WINDOWS_CERT_PFX_BASE64` | 代码签名 `.pfx` 文件的 Base64，例如 `[Convert]::ToBase64String([IO.File]::ReadAllBytes('at-pet.pfx'))` |
| `WINDOWS_CERT_PASSWORD` | `.pfx` 文件的密码 |

没有配置这些 Secret 的本地构建和来自 fork 的 Pull Request 仍保持未签名，不影响贡献者构建。

真正消除警告需要受公开信任的证书，但自签名证书同样可以给二进制文件签名，并让签名流程保持可用。`scripts/new-signing-cert.ps1` 会生成自签名证书（默认 RSA 3072、SHA-256、有效期 3 年），并输出两个 Secret 的取值以及对应的 `gh secret set` 命令：

```powershell
pwsh -File scripts/new-signing-cert.ps1
```

在未把随附的 `.cer` 安装到 **受信任的根证书颁发机构** 的机器上，自签名签名仍会显示 **未知发布者**，因此它适合内部或预发布构建，不能替代公开发售的证书。CI runner 同样不信任该证书，所以当 `signtool verify /pa` 报告根证书不受信任时，workflow 会改为固定签名者指纹并拒绝损坏的签名。

## 宠物库与格式

通过宠物右键菜单或托盘菜单中的 **导入配置与精灵表…**，可以分别选择 `pet.json` 和图片。应用会把两者复制为新的宠物库条目，重写精灵图文件名，并在名称重复时追加数字后缀。对于包含 `pet.json` 及其引用资源的完整文件夹，仍可使用 **导入宠物文件夹…**。导入的宠物可以预览 12 秒，或切换为主位置。桌宠右键菜单第一层的 **全员上班** 会同时打开库中所有已导入的有效桌宠，并在屏幕上排列；重复点击会重新召集，不会累积重复实例。托盘菜单中也可使用“召唤全部桌宠”。“编辑 pet.json…”会在文本编辑器中打开所选库条目的配置，保存时校验 JSON 并立即热加载，无需重启。
参考项目格式的 `pet.json` 示例：

```json
{
  "name": "Sample Cat",
  "sprite": "spritesheet.png",
  "cell": [128, 128],
  "scale": 1.5,
  "fps": 8,
  "defaultAnimation": "idle",
  "animations": {
    "idle": { "row": 0, "frames": 4 },
    "walk": { "row": 1, "frames": 4 },
    "thinking": { "row": 2, "frames": 4 },
    "tool": { "row": 3, "frames": 4 },
    "sleep": { "row": 4, "frames": 4 },
    "work": { "row": 5, "frames": 4 },
    "review": { "row": 6, "frames": 4 },
    "done": { "row": 7, "frames": 4 },
    "cancelled": { "row": 8, "frames": 4 },
    "error": { "row": 9, "frames": 4 }
  },
  "animationGroups": {
    "rest": ["idle", "sleep"]
  },
  "quotes": [
    "需要我帮你重构一下吗？",
    "记得起身活动一下！"
  ]
}
```

支持 `sprite`（也接受 `spriteSheet`）、`frameWidth`/`frameHeight` 或 `cell`、`scale`、全局默认 `fps` 和 `defaultAnimation`。如需左右方向分别显示走路动画，可按需定义 `walkLeft` 和/或 `walkRight`（也接受 `walk_left`/`walk_right` 或 `walk-left`/`walk-right`）；移动时会选择对应方向的动画，未定义时回退到 `walk`。方向专用的走路动画按原图绘制，不会再被额外镜像；只有共用的 `walk` 在向左移动时才会水平镜像，因此 `walk` 应画成朝右。播放移动动画时，行走方向优先于鼠标注视带来的翻转。每个 `animations` 条目也可单独设置 `fps`（1–30），未设置时继承全局 `fps`。设置窗口的桌宠预览中可为每个宠物的每个动画分别调速；该偏好保存在应用设置中，不会修改导入的 `pet.json`。如果对应动画正在播放，修改后会立即应用到现有桌宠；否则会在该动画下次播放时生效。内置默认形象是受 GitHub Octocat 启发的同人 Q 版形象，与 GitHub 无隶属关系。
`cell` 可以是 `[width, height]` 数组，也可以是包含 `width` 和 `height` 的对象。对于参考风格的动画，`row` 从 0 开始，`frames` 表示该行上连续帧的数量。旧式包含首尾的 `start`/`end` 范围和显式帧索引数组也受支持；索引按行优先顺序从 0 开始。使用 `row_counts` 而不是 `animations` 的配置同样受支持：各行按顺序映射到 idle、walk、sleep、thinking、work、review、error、done、cancelled、tool 和 interact。`animationGroups` 用于给一组动画命名；其中 `rest` 组（逗号分隔的字符串、数组或 `[{"name": ...}]`）会让空闲的桌宠每隔 8–20 秒切换到组内的某个动画并保持 3.5–9 秒，因此“休息”中的桌宠会在 `idle` 与 `sleep` 等动画之间轮换，而不是一直定格在同一个姿势。`animations` 中不存在的条目会被忽略。`quotes`（也可写作 `pokeQuotes`）用于配置随机语录，可以是字符串、字符串数组或带 `text` 字段的对象数组，戳一戳时随机显示。JSON 文件、精灵表和宠物文件夹都会被监视是否有改动。内置默认宠物通过 `assets/default` 嵌入程序，无需导入；如果该配置或精灵表不可用，则使用内置矢量宠物作为后备。在 Windows 上，宠物库位于 `%APPDATA%\Ni-ShuWu\At-Pet\pets`。

### 语录包

每只桌宠都可以配置独立语录，未配置或缺少某一分类时回退到全局语录。独立语录和全局语录采用下方相同的 JSON 格式。

在 **设置 → 桌宠库与预览** 中选中桌宠（包括内置默认桌宠），点击 **导入独立语录…**；点击 **使用全局语录** 可移除该桌宠的独立配置。配置按桌宠库 ID 保存到 `%APPDATA%\Ni-ShuWu\At-Pet\pet-quotes\<ID>.json`（ID 经 URL 编码），对该桌宠的所有运行实例立即生效，不影响其他桌宠。

全局语录包是独立的 JSON 文件，路径为 `%APPDATA%\Ni-ShuWu\At-Pet\quotes.json`（即 `QStandardPaths::AppDataLocation/quotes.json`）。它不会被写进 `pet.json`，因此切换、更新或重新导入桌宠都不会影响它。

完整 schema（五个类别、两种受支持的语言）：

```json
{
  "zh_CN": {
    "poke": ["别戳我啦～", "痒痒的！"],
    "done": ["完工啦，检查一下？", "这单收工！"],
    "error": ["出错了，我来看看日志。", "别慌，报错而已。"],
    "cancel": ["已取消，随时再叫我。", "好，这次先不做。"],
    "idle": ["要不要休息一下？", "我在这儿陪你。"]
  },
  "en": {
    "poke": ["Hey, that tickles!"],
    "done": ["All done! Want to review?"],
    "error": ["Something broke — check the logs?"],
    "cancel": ["Cancelled. Ping me anytime."],
    "idle": ["Take a short break?", "Right here with you."]
  }
}
```

* **类别**：`poke`、`done`、`error`、`cancel`、`idle`。支持的别名：`poked`/`interact`/`click` → poke，`completed`/`completion`/`finished` → done，`failed`/`failure` → error，`cancelled`/`canceled`/`aborted` → cancel，`waiting`/`random` → idle。
* **句子格式**：每个类别可以是单个字符串、字符串数组，或带 `text` 字段的对象数组。空行和非字符串项会被忽略；如果整个文件没有任何可用句子，则视为校验失败。
* **语言**：语言键会做大小写和 `-`/`_` 归一化（`zh-CN` 与 `zh_CN` 等价）。匹配顺序为：界面语言精确匹配 → 基础语言（`zh_CN` → `zh`，`en_US` → `en`）→ `en` → 文件中第一个包含该类别的语言。
* **导入**：**设置 → 常规设置 → 语录包 → 导入 quotes.json…**。候选文件会先校验；无效的语录包会给出具体错误，并且绝不会覆盖已安装的文件。校验通过的语录包会以原子方式复制到上述路径，所有正在运行的桌宠立即生效。
* **触发时机**：戳一戳桌宠、Agent 终态事件（`done`、`error`、`cancelled`），以及没有活跃 Agent 会话、桌宠可见且当前没有说话时，每 2–5 分钟随机显示一句待机语录。语录包有多句时不会连续重复同一句，切换语言后下一句即使用新语言。
* **缺少动画时**：如果桌宠的 `animations` 表里没有对应条目（例如没有 `done` 行），该动画会被跳过，但语录仍然显示，屏幕上保留上一帧而不会变成空白。

双语示例见 `assets/default/quotes.example.json`，它不会被自动加载。各分类按“独立语录 → 全局语录 → ChatGPT、Claude、DeepSeek 或 Gemini 的内置语录”顺序读取，并保留各自的语言回退规则。所有语录包都没有可用的戳一戳语录时，继续使用 `pet.json` 的 `quotes`/`pokeQuotes`，最后显示内置问候语；其他事件在没有可用语录时保留原有消息。

## 本地 API

服务默认只绑定到 `127.0.0.1:8765`。可通过 `AT_PET_PORT` 选择其他端口。默认除 `/health` 外，所有端点均需要 Bearer 凭证。Agent 凭证绑定对应 Agent 和所属权限、问答请求。全局状态、SSE 和桌宠控制需要管理员凭证。

若要让 Hook、桥接插件和其他本机程序免密接入，可在 **常规设置 → 安全选项** 取消勾选 **密钥鉴权**，应用后重启 At-Pet。详见[认证、接入迁移与事件顺序说明](docs/local-api-security.md)。请勿将端口暴露或转发到网络。

请求必须携带回环 `Host`（`127.0.0.1:<端口>`、`localhost:<端口>` 或 `[::1]:<端口>`），且不得携带 `Origin` 请求头；因此网页、DNS rebinding 主机名以及 `<iframe sandbox>` 的 null origin 都会被 `403` 拒绝。`POST` 请求若带有 `Content-Type`，则必须是 `application/json`。响应不包含 `Access-Control-Allow-Origin`，浏览器源无法读取。

- `GET /health` — 健康检查。
- `GET /state` — 当前宠物和已知 Agent 会话；`agentSources` 列出各 Agent 的 key、监控类型以及可用时的原生端点。
- `GET /events` — SSE 流；连接时发送一次 JSON 状态快照，状态变化时再次发送。
- `POST /animation` — `{"name":"sleep"}`。
- `POST /say` — `{"text":"Hello!"}`。
- `POST /summon` — `{"all":true}` 或 `{"petId":"sample-cat"}`。`petId` 必须是宠物库中的纯目录名；包含 `/`、`\`、`:` 或控制字符，以及等于 `.` 或 `..` 的值会返回 `400`。
- `POST /event` — `{"sessionId":"session-1","agentApp":"github-copilot","event":"thinking","model":"...","message":"...","isSubagent":false,"parentSessionId":"parent-1"}`。可识别的 `agentApp` 标签：`github-copilot`、`zcode`、`deepseek-harness`、`opencode`、`antigravity`、`command-code`、`claude-code`、`openai-codex`、`gemini-cli`、`cursor`、`windsurf`、`workbuddy` 和 `penguin-harness`；通用事件源也可以使用其他标签。Agent 事件不会自动采集，需由集成程序 POST 到本地 API。
- `POST /permission` — 例如 `{"sessionId":"session-1","agentApp":"claude-code","toolName":"Bash","description":"Run tests"}`，用于显示权限请求弹窗。响应中包含 `requestId`。
- `GET /permission/{requestId}` — 轮询 `pending`、`allowed_once` 或 `denied`。决策后的首次轮询会消费该结果，后续请求返回 404。
- `DELETE /permission/{requestId}` — 取消通用待处理权限请求并关闭对应弹窗；Claude HTTP hook 请求不能通过此端点取消。
- `POST /question` — 打开 Agent 提问弹窗：`{"agentApp":"my-agent","sessionId":"session-1","question":"应该选择哪个选项？","choices":["A","B"]}`。必填 `agentApp` 和 `question`；`header` 和 `choices` 可选，用户也可以输入自定义回答。
- `GET /question/{requestId}` — 轮询 `pending`、`answered`（包含 `answer`）或 `cancelled`；作出决定后的首次轮询会消费结果。
- `DELETE /question/{requestId}` — 取消请求并关闭提问弹窗。
- `POST /agent-event/claudecode` — 接收 Claude Code HTTP hook 原生 payload，包括 `PermissionRequest`；权限 hook 会保持连接，直到用户选择仅本次允许或拒绝。
- `POST /agent-event/opencode` — 接收随附 OpenCode V2 插件归一化后的事件。

Agent `event` 值映射如下：`thinking`/`model_thinking` → thinking，`tool_start`/`tool_running` → tool，`tool_end` → thinking，权限/审批请求 → permission，`work` → work，`review`/`reflection` → review，`completed`/`done` → done，`cancelled`/`aborted` → cancelled，`error`/`failed` → error。多个 `sessionId` 会被独立跟踪；最近更新的非子代理会话驱动主桌宠。设置 `isSubagent` 或 `parentSessionId` 标识子会话；在 Agent Monitoring 设置中启用后，每个子会话会拥有独立桌宠。终止状态动画会短暂显示，然后由下一个活动会话或空闲状态接管。发送 `idle` 或 `session_end` 可移除会话。

权限弹窗仅提供 **Allow once（仅本次允许）** 和 **Deny（拒绝）**；关闭弹窗也会按拒绝处理。潜在危险操作会根据启发式规则显示警告；警告仅供参考，不会改变决策选项。请求不会自动超时或自动拒绝。通用集成需轮询结果并将决定落实到对应工具请求；Claude 原生 HTTP hook 会在用户决定后收到原生 allow/deny 响应，OpenCode 插件则等待同一决定并映射为其权限 effect。At-Pet 不会执行工具，Agent Monitoring 中的动画过滤开关也不会影响权限请求。

### 原生集成

**Claude Code：** 请使用支持 HTTP hooks 的 Claude Code 版本。将以下配置项加入 Claude Code 设置并重启 Claude Code。各 hook 都使用同一端点接收原生 payload：

```json
{
  "hooks": {
    "SessionStart": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "UserPromptSubmit": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "PreToolUse": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "PostToolUse": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "PostToolUseFailure": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "PermissionRequest": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "Stop": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "SessionEnd": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "SubagentStart": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }],
    "SubagentStop": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:8765/agent-event/claudecode", "timeout": 600 }] }]
  }
}
```

**OpenCode V2：** 将 [`integrations/opencode-v2/at-pet.ts`](integrations/opencode-v2/at-pet.ts) 和同目录的 `client-auth.mjs` 一起 复制到项目的 `.opencode/plugins/` 文件夹，或全局目录 `%USERPROFILE%\.config\opencode\plugins\`，然后重启 OpenCode。仅当 At-Pet 使用非默认本地端口时才需设置 `AT_PET_URL`。插件会上报会话/工具事件，并将 `ask` 权限决定交给 At-Pet；若 At-Pet 不可用，则保留 OpenCode 原有的 `ask` 决定。插件卸载时，如果仍有权限弹窗，插件会取消待处理请求并关闭弹窗，不会更改 OpenCode 原有的 `ask` 决定。

**可选 MCP Server：** 兼容 MCP 的客户端可按 [`integrations/at-pet-mcp/README_CN.md`](integrations/at-pet-mcp/README_CN.md) 配置本地 stdio 桥接。工具仅在被明确调用时上报事件；与 hooks 和插件不同，MCP 不会自动监听生命周期。

更多 Agent 接入说明请参阅 [At-Pet Agent 对接插件仓库](https://github.com/Ni-ShuWu/At-Pet_Agent-plugin)。

PowerShell 请求示例：

```powershell
Invoke-RestMethod http://127.0.0.1:8765/event -Method Post `
  -ContentType 'application/json' `
  -Body '{"sessionId":"session-1","event":"tool_start","message":"Running tests"}'
```

At-Pet 提供的是本地事件桥接，不会直接读取 Agent 会话内部状态。兼容的扩展、hook 或其他可信本地集成可以向 API POST 生命周期事件和权限请求。

## 参与贡献

欢迎参与贡献。构建方式、代码约定和提交流程请参阅 [CONTRIBUTING_CN.md](CONTRIBUTING_CN.md)（英文版：[CONTRIBUTING.md](CONTRIBUTING.md)）。

## 许可证

At-Pet 基于 [MIT License](LICENSE) 发布。

### 工作搭子设置

- 从桌宠右键菜单、托盘菜单或设置中的“任务面板”查看当前会话、待处理权限/提问和本次运行最近 50 条完成、错误及取消结果；关闭程序后清空历史。
- 在 Agent Monitoring 中为每个 Agent 选择专属桌宠并保存。接收到主会话事件时显示该 Agent 的独立桌宠，没有绑定或绑定资源被删除时使用当前桌宠。
- 在桌宠库选择“均衡、活泼、安静、认真”性格，即时调整该宠物所有实例的待机动作、走动间隔和主动语录频率；独立及全局语录仍优先。
- 1.2 秒内完成的任务合并提示，权限、提问和错误优先于普通消息，免打扰期间不播放完成提示。
- “允许权限请求转发至 At-Pet”默认开启，保存后立即生效。关闭时，Claude 权限 hook 返回空响应交回原生审批；通用 `POST /permission` 返回 HTTP 409 和 `permission_forwarding_disabled`，集成应保留原生审批。随附 OpenCode V2 插件会自动回退。已接收的请求仍需用户决定，关闭开关不会自动允许或拒绝；动画过滤和提问不受此开关影响。
- `GET /state` / SSE 新增 `recentResults`、`pendingRequests` 和 `permissionForwardingEnabled`，会话增加 `message` 字段。
