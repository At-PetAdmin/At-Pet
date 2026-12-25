# At-Pet plugin for Claude Code

English | [简体中文](README_CN.md)

You normally don't need this plugin: open **Agents** in At-Pet, expand Claude Code and click **Connect**.

With this plugin, Claude Code reports to At-Pet through HTTP hooks, without `atpet-bridge.exe`. Use it if you would rather
keep the hooks in a plugin than in your user settings. Choose one of the two, or every event is reported twice.

It needs Claude Code 2.1.335 or later. Older versions do not know the `Interrupt` hook.

1. Start At-Pet once, so that it creates its keys.
2. Open `%LOCALAPPDATA%\Ni-ShuWu\At-Pet\api-security\clients.json` and put the `token` of `claudecode` into the environment
   variable `AT_PET_API_TOKEN_CLAUDECODE` of the shell that starts Claude Code.
3. Load this folder as a plugin, or add the `hooks` from `hooks/hooks.json` to the `settings.json` of Claude Code. Then
   restart Claude Code.

If At-Pet uses another port, change the addresses in `hooks/hooks.json` as well. A permission request waits for up to 10
minutes.
