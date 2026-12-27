# Connecting Agents

Open **Agents** in At-Pet, expand your Agent and follow what it offers. Restart the Agent afterwards.

| Agent | How it connects |
| --- | --- |
| Claude Code, OpenAI Codex, Qwen Code, Qoder, WorkBuddy, Command Code | **Connect** adds At-Pet's hooks to the Agent's settings |
| GitHub Copilot | **Connect** puts a hook file of its own into `.copilot\hooks` in your user folder |
| OpenCode, Xiaomi MiMo Code | **Connect** installs a small plugin |
| ZCode, Kimi Code, DeepSeek Harness, PenguinHarness, Trae, Qoder CN | **Copy** gives you the hooks, and you [add them yourself](#adding-the-hooks-yourself) |
| Xiaomi MiMoAgent | It has no hooks. [Start it with a command](#xiaomi-mimoagent); At-Pet sees when it starts and ends |
| Antigravity, Gemini CLI, Grok Build, Windsurf | No ready-made connection. Use [MCP](#mcp) or the [local API](local-api.md) |

**Connect** keeps everything else in your settings, saves a copy of each file it changes next to the original
(`*.at-pet-…`), and never writes a key into them. Repeating it is safe. After changing the port, connect again.

WorkBuddy Desktop uses `~/.workbuddy/settings.json` by default. If At-Pet receives an absolute
`WORKBUDDY_CONFIG_DIR`, it writes `settings.json` there instead. If you connected with an older version of At-Pet,
click **Connect** again and restart WorkBuddy. At-Pet leaves the CodeBuddy CLI file `~/.codebuddy/settings.json` intact.

Claude Code has to be version 2.1.335 or later; `claude --version` shows yours, `claude update` updates it. Older versions
do not know the `Interrupt` hook and warn about it at every start. Those before 2.1.101 ignore the whole settings file.

If you connected Codex before At-Pet added `Interrupt`, connect it again and restart Codex. Open `/hooks` and trust
At-Pet's hooks. With a Codex `turn_id`, the first `Stop` (completed) or `Interrupt` (cancelled) that At-Pet accepts
decides the outcome. A tool refusal or interruption leaves the turn open. `SessionEnd` only disconnects the session.

To disconnect an Agent, remove the hooks that contain `atpet-bridge`, or delete what At-Pet has added: `atpet.json` for
GitHub Copilot, `at-pet.ts` and `client-auth.mjs` for OpenCode, `at-pet.js` and `at-pet-client-auth.mjs` for MiMo Code.

## Adding the hooks yourself

**Copy** puts the hooks on the clipboard, with your own path and port, and installs [the bridge](#the-bridge) they
call. The examples show the same text for a user folder named `you` and port 8765. If the file has hooks already, keep
them and add the new ones beside them. After changing the port, copy the hooks again and replace the old ones.

These steps follow the documentation of each Agent; At-Pet has not been tried with the Agents themselves. If the pet
does not react, look [here](#when-nothing-arrives).

### ZCode

Add the hooks to `C:\Users\you\.zcode\cli\config.json` and keep everything else in it. Then start a new session. You can
also enter them one by one under **Settings > Hooks > New**, with the runner **Shell command**.

```json
{
  "hooks": {
    "enabled": true,
    "events": {
      "UserPromptSubmit": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 10 }] }],
      "PreToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 10 }] }],
      "PostToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 10 }] }],
      "Stop": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 10 }] }],
      "PostToolUseFailure": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 10 }] }],
      "PermissionRequest": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile zcode --url http://127.0.0.1:8765", "timeout": 600 }] }]
    }
  }
}
```

ZCode's own guide: [Hooks](https://zcode.z.ai/en/docs/hooks). If you installed the ZCode plugin of an earlier At-Pet,
remove it.

### Kimi Code

Add the hooks to the end of `C:\Users\you\.kimi-code\config.toml` (older versions: `.kimi\config.toml`). Then start a new
session.

```toml
[[hooks]]
event = "UserPromptSubmit"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "PreToolUse"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "PostToolUse"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "Stop"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "PostToolUseFailure"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "StopFailure"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "Interrupt"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 10

[[hooks]]
event = "SessionEnd"
command = 'C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile kimi-code --url http://127.0.0.1:8765'
timeout = 3
```

Kimi Code keeps asking for permissions itself. Its own guide:
[Hooks](https://www.kimi.com/code/docs/en/kimi-code-cli/customization/hooks.html).

### DeepSeek Harness

DeepSeek Harness reads hooks written for Codex, through a package that has to be added first. Replace `web` below with the
name of your profile if you use another one.

1. Save the hooks as `C:\Users\you\.dsh\at-pet-hooks.json`:

```json
{
  "hooks": {
    "UserPromptSubmit": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile deepseek-harness --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PreToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile deepseek-harness --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PostToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile deepseek-harness --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "Stop": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile deepseek-harness --url http://127.0.0.1:8765", "timeout": 10 }] }]
  }
}
```

2. Run `dsh plugin --profile web add @deepseek-ai/dsh-hooks-codex`.
3. Add this to `C:\Users\you\.dsh\profiles\web\cordis.patch.yml`:

```yaml
- insert:
    - id: at-pet-hooks
      name: '@deepseek-ai/dsh-hooks-codex'
      config:
        configPath: C:/Users/you/.dsh/at-pet-hooks.json
```

4. Restart `dsh`.

It keeps asking for permissions itself. About the package:
[dsh-hooks-codex](https://github.com/deepseek-ai/deepseek-harness/tree/master/packages/experimental/hooks-codex).

### PenguinHarness

PenguinHarness only runs scripts from a hook package, so the text you copy is such a script.

1. Save it as `at-pet.mjs`:

```js
import { spawnSync } from "node:child_process"

spawnSync("C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe", ["hook", "--profile", "penguin-harness", "--url", "http://127.0.0.1:8765"], { stdio: "inherit", windowsHide: true })
```

2. Save this next to it as `hooks.json`:

```json
{
  "name": "at-pet",
  "description": "Shows on At-Pet what this agent is doing",
  "version": "2026.12.25.1",
  "user_prompt": [{ "command": "at-pet.mjs", "timeout": 10 }],
  "stop": [{ "command": "at-pet.mjs", "timeout": 10 }]
}
```

3. Put both files into a zip.
4. In PenguinHarness open **Agents**, your agent, **Plugins > Hooks > Import hook**, and choose the zip.

At-Pet sees when a task starts and ends, but not the tools in between. PenguinHarness's own guide:
[Hook packages](https://github.com/Prism-Shadow/penguin-harness/blob/main/packages/docs/content/skills.en.md#hook-packages).

### Trae

1. In Trae open **Settings > Hooks**, choose **Global** and create the hook file. Trae asks you to enable it and opens
   `hooks.json`.
2. Replace its content with the hooks, or add them to those you have, and save:

```json
{
  "hooks": {
    "UserPromptSubmit": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile trae --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PreToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile trae --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PostToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile trae --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "Stop": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile trae --url http://127.0.0.1:8765", "timeout": 10 }] }]
  }
}
```

The file is `C:\Users\you\.trae\hooks.json`, or `.trae-cn\hooks.json` in the Chinese version. If Trae runs hooks in its
sandbox, they may not reach At-Pet; the same page lets you run them outside it. Leave the import of Claude Code's hooks
off, otherwise Trae also appears as Claude Code. Trae keeps asking for permissions itself. Its own guide:
[Hook configuration](https://docs.trae.ai/ide/hook-configuration-reference)
([Chinese](https://docs.trae.cn/ide_hook-configuration-reference.md)).

### Qoder CN

Add the hooks to `.qoder\settings.json` in the folder of your project. The command line version also reads
`C:\Users\you\.qoder-cn\settings.json`, which applies to all projects. Then restart Qoder CN.

```json
{
  "hooks": {
    "UserPromptSubmit": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PreToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PostToolUse": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "Stop": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PostToolUseFailure": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 10 }] }],
    "PermissionRequest": [{ "hooks": [{ "type": "command", "command": "C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile qoder-cn --url http://127.0.0.1:8765", "timeout": 600 }] }]
  }
}
```

Its own guide: [Hooks](https://help.aliyun.com/zh/lingma/qodercli-cn/user-guide/hook) (Chinese).

### Xiaomi MiMoAgent

Use this command where you typed `mimoagent` until now, followed by the same arguments. **Copy** also installs the bridge.

```text
C:/Users/you/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe run-mimoagent --url http://127.0.0.1:8765
```

## MCP

For Agents without hooks, `atpet-bridge mcp` is an MCP server on standard input and output. It offers
`check_at_pet_connection` and `report_agent_event`, so the model reports its own progress when you ask it to, for example
in the Agent's instructions: "Report to At-Pet when you start, use a tool, finish or fail."

Many Agents take the server in this form; where the file is, their own documentation says:

```json
{
  "mcpServers": {
    "at-pet": {
      "command": "C:/path/to/At-Pet/bridge/atpet-bridge.exe",
      "args": ["mcp"],
      "env": { "AT_PET_AGENT_APP": "gemini-cli" }
    }
  }
}
```

`command` is the file in the `bridge` folder beside `AtPet.exe`. Close the Agent while you update At-Pet. `AT_PET_AGENT_APP` says which Agent it is, for example
`antigravity`, `gemini-cli`, `grok-build` or `windsurf`. Without it, everything is reported as "external", and the pet and
the switches you chose for the Agent have no effect. If At-Pet does not use port 8765, also set `AT_PET_URL`, for example to
`http://127.0.0.1:9000`.

A program or script of your own can call the [local API](local-api.md) directly.

## The bridge

Agents call `atpet-bridge.exe`, which reads the hook, finds the key and tells At-Pet. It needs no other software.
At-Pet installs it when you first connect an Agent, so that hooks keep working when you move the app:

    %LOCALAPPDATA%\Ni-ShuWu\At-Pet\bridge\atpet-bridge.exe

If your user folder has a space or another special character in its name, the bridge goes to
`C:\ProgramData\At-Pet-<your user SID>` instead, because hooks cannot start a path with a space in every shell.
Only you can open either folder. After an update of the app, At-Pet replaces the installed bridge when it starts. It
does not touch the hooks and plugins of your Agents; connect OpenCode and MiMo Code again to get their new plugins.

```text
atpet-bridge hook --profile <id> [--hook <HookName>] [--url <base>] [--print] [--strict] [--capture <file>]
atpet-bridge mcp
atpet-bridge run-mimoagent [--url http://127.0.0.1:8765] [mimoagent arguments...]
atpet-bridge pack-pet <actionsDir> <outputDir> --name <name> [--pixel] [--partial]
```

`--hook` names the hook for Agents that do not write its name into the payload, such as GitHub Copilot. The profiles in
[src/AtPet.Bridge/Profiles](../src/AtPet.Bridge/Profiles) describe how each Agent's hooks map to events.

### When nothing arrives

Check that At-Pet is running, that **Agents** shows no problem with the local API, and that you restarted the Agent.
Below its name you see whether it is connected, or when its last message came if it has been closed since.

A hook must never disturb the Agent, so problems are silent and the exit code is 0. To see them, run the hook by hand.
`--strict` reports problems, `--print` shows what would be sent without sending it. If At-Pet uses another port, put it
into the address; **Agents > Local API** shows it.

```powershell
'{"session_id":"test","hook_event_name":"PreToolUse","tool_name":"Read"}' | & "$env:LOCALAPPDATA\Ni-ShuWu\At-Pet\bridge\atpet-bridge.exe" hook --profile claude-code --url http://127.0.0.1:8765 --strict
```

To see what your Agent really sends, add `--capture C:/Users/you/hooks.jsonl` to its hooks for a while. The file then
contains your prompts and what the tools did, so delete it afterwards.

## Permission requests

Agents that let a hook or plugin decide ask through At-Pet: Claude Code, Codex, Qwen Code, Qoder, Qoder CN, ZCode and
OpenCode. The answer is **Allow once** or **Deny**; closing the window denies. If At-Pet is closed or **Show permission
requests** is off, the Agent asks you itself.

A denial refuses that one tool. The Agent learns of it and goes on, and so does the pet. If you close an Agent while it
is asking, its request disappears after about ten seconds.

## Coming from an earlier version

Senders that are already installed keep working. Only OpenCode has to be connected again, because its earlier plugin does
not notice the end of a turn. **Connect** replaces the old Node.js hooks with the bridge, so Node.js is no longer needed.
The separate folders for each Agent, the MCP package and the PowerShell sender are gone; the bridge does their work.

**Connect** cannot see plugins that were installed inside the Agent. If you did that in Claude Code, Codex, WorkBuddy or
GitHub Copilot (`copilot plugin uninstall at-pet-copilot`), remove the plugin, otherwise everything is reported twice.
