# Built-in default pet

## Included pets

New profiles start with [Clawd](clawd/README.md), a static pet with localized status text.
Both desktop clients ship its image, manifest and quotes for offline use.
The existing `default` ID still selects Octocat.

| First start | Waiting for permission (Chinese) | Previous default |
| --- | --- | --- |
| ![Clawd](../../docs/screenshots/clawd.png) | ![Clawd with a status bubble](../../docs/screenshots/clawd-permission-zh.png) | ![Octocat](../../docs/screenshots/octocat.png) |

The four AI-inspired pets use the user-supplied sprite sheets and animation
configurations in `chatgpt/`, `claude/`, `deepseek/` and `gemini/`. Each uses an
8 x 11 grid of 192 x 208 cells (1536 x 2288 pixels), preserving its original
animation frames, directional walking and frame rates.

Each of those four pets includes 33 English/Chinese lines across `poke`, `done`,
`error`, `cancel` and `idle` in `quotes.json`. Existing `pet.json` poke lines
are preserved and extended. Per-pet imported quotes take priority, followed by
the global quote pack, then these embedded defaults. IDs use `builtin-` to
avoid replacing existing imported pets with the same display name.

All six pets are available without importing files. Built-in resources can be
previewed, selected, assigned to agents and summoned together, but cannot be
deleted or edited in place. Imported pets remain editable, see
[Making your own pets](../../docs/pets.md).

## Octocat

`spritesheet.png` and `pet.json` in this folder define Octocat. The character is a fan-made chibi homage to GitHub's
Octocat mascot: black cat head, cat ears, peach face mask, large eyes, whiskers,
four tentacle legs and one curled sucker-covered tentacle tail.

It is not affiliated with or endorsed by GitHub, Inc. "Octocat" is a trademark
of GitHub, Inc.

## Layout

The sheet is a 12 x 7 grid of 160 x 192 cells (1920 x 1344 pixels):

| Frames | Animation |
| --- | --- |
| 0-7 | idle (8 frames) |
| 12-17 | walk (6 frames) |
| 24-27 | sleep (4 frames) |
| 28-31 | interact (4 frames) |
| 36-41 | tool (6 frames) |
| 48-53 | done (6 frames) |
| 60-63 | work (4 frames) |
| 64-67 | review (4 frames) |
| 72-74 | thinking |
| 75-77 | error |
| 78-80 | cancelled |
| 81-83 | permission |
