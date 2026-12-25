# At-Pet 的 Claude Code 插件

[English](README.md) | 简体中文

通常不需要这个插件：在 At-Pet 的 **Agent** 页展开 Claude Code，点击**接入**即可。

这个插件让 Claude Code 用 HTTP 钩子直接向 At-Pet 上报，不经过 `atpet-bridge.exe`。如果你想通过插件而不是用户设置来管理钩子，可以使用它。
两种方式只选一种，否则每个事件都会上报两次。

需要 Claude Code 2.1.335 或更高版本，旧版本不认识 `Interrupt` 钩子。

1. 启动 At-Pet 一次，让它生成密钥。
2. 打开 `%LOCALAPPDATA%\Ni-ShuWu\At-Pet\api-security\clients.json`，把 `claudecode` 的 `token` 设为启动 Claude Code 的环境变量
   `AT_PET_API_TOKEN_CLAUDECODE`。
3. 将本文件夹作为插件加载，或把 `hooks/hooks.json` 中的 `hooks` 合并到 Claude Code 的 `settings.json`，然后重启 Claude Code。

如果 At-Pet 使用其他端口，请同步修改 `hooks/hooks.json` 中的地址。权限请求最多等待 10 分钟。
