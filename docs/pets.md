# Making your own pets

A pet is a folder with a picture and a `pet.json` that describes it. It can bring its own lines, too. Import it on the
**Pets** page with **Import** > **Folder with pet.json and its picture**. If the two files are in different places, take
**pet.json and a separate picture**. At-Pet copies the files, so you can change or delete yours afterwards.

An Agent that can generate pictures can also draw and pack a pet for you, with
[this skill](../integrations/skills/at-pet-creator/SKILL.md). It is written in Chinese.

## The picture

One picture holds every frame of every animation, like a sheet of stamps: in cells of the same size, without gaps. At-Pet
counts the cells from 0, from left to right and then row by row. Take a PNG file with a transparent background if you
can; WebP, GIF, JPEG and BMP work too. The limits are 64 MB and 32 million pixels.

## pet.json

This describes a picture of 640 × 576 pixels with 4 cells in each of its 3 rows:

```json
{
  "name": "Chestnut",
  "sprite": "spritesheet.png",
  "cell": [160, 192],
  "scale": 1.25,
  "fps": 8,
  "defaultAnimation": "idle",
  "animations": {
    "idle": { "row": 0, "frames": 4, "fps": 4 },
    "walk": { "row": 1, "frames": 4 },
    "tool": { "frames": [8, 9, 10, 9] },
    "done": { "start": 10, "end": 11 }
  },
  "quotes": ["Hey, that tickles!"]
}
```

| Field | Meaning | If it is missing |
| --- | --- | --- |
| `name` | What At-Pet calls the pet, up to 100 characters | The name of the folder or picture |
| `sprite` | File name of the picture, which has to be in the same folder | Needed, except when you choose the picture yourself |
| `cell` | Width and height of one cell in pixels | 128 × 128 |
| `scale` | How much larger than its cell the pet is, from 0.25 to 8. Each side is kept between 80 and 480 pixels | 1, or 4 without `cell` |
| `fps` | Frames per second for animations without their own, from 1 to 30 | 8 |
| `defaultAnimation` | What the pet does when nothing happens | `idle`, or else the first animation |
| `animations` | The animations by name, see below | One, `idle`, with the first cell |
| `quotes` | What it says when you poke it, if there is no [file with lines](#lines) | Nothing of its own |

Each animation says which cells it plays, in one of three ways, and can have its own `fps`:

- `row` and `frames`: this many cells from the start of a row. The first row is 0.
- `frames` with a list: exactly these cells, in this order.
- `start` and `end`: all cells from one to the other.

An animation has at most 256 frames, and At-Pet skips cells that are not in the picture.

At-Pet plays the animations with these names. All of them are optional, and `defaultAnimation` stands in for those that
are missing.

| Name | When |
| --- | --- |
| `idle` | Nothing happens |
| `walk` | The pet roams; without it, it stays where it is. Draw it facing right, At-Pet mirrors it for the other direction |
| `walkLeft`, `walkRight` | Instead of `walk`, for pets that look different from each side. They are never mirrored |
| `interact` | You poke it |
| `sleep` | You sent it to sleep |
| `thinking` | An Agent is thinking |
| `tool` | An Agent uses a tool |
| `work`, `review` | An Agent reports this through [MCP](integrations.md#mcp) or the [local API](local-api.md) |
| `permission` | An Agent waits for your permission |
| `done` | A task is completed |
| `cancelled` | A task was cancelled, or you denied a request |
| `error` | A task or a tool has failed |

Older files keep working: `spriteSheet` means `sprite`, `frameWidth` and `frameHeight` mean `cell`, and `pokeQuotes`
means `quotes`. Instead of `animations`, `row_counts` can list how many frames each row has, in the order `idle`, `walk`,
`sleep`, `thinking`, `work`, `review`, `error`, `done`, `cancelled`, `tool`, `interact`, `permission`. At-Pet does not use
`animationGroups` any more.

## Lines

A file with lines contains languages, and each language contains lists of lines for different occasions:

```json
{
  "en": {
    "poke": ["Hey, that tickles!", "Poke me again and see what happens."],
    "done": ["All done! Want to review?"],
    "error": ["Do not panic, it is just an error."],
    "cancel": ["Fine, we skip it this time."],
    "idle": ["Take a short break?"]
  },
  "zh_CN": {
    "poke": ["别戳我啦～"]
  }
}
```

| Field | Meaning |
| --- | --- |
| `en`, `zh_CN` | The language of the lines. At-Pet takes the one it is shown in |
| `poke` | You poke the pet |
| `done` | A task is completed |
| `cancel` | A task was cancelled, or you denied a request |
| `error` | A task or a tool has failed |
| `idle` | Now and then, every two to five minutes while nothing happens |

Every field is optional. An occasion that is missing in one language uses the lines of another. A line is cut off after
180 characters, and a file can have up to 2 MB. The app folder has a longer example, `Assets\pets\quotes.example.json`.

There are two ways to use such a file:

- Name it `quotes.json` and put it next to `pet.json` before you import the pet.
- Import it on the **Pets** page under **Lines**, for one pet or for all pets.

For each occasion, a pet says the lines imported for it. If there are none, it says those imported for all pets, then
those from its own `quotes.json`, and for `poke` at last those from `pet.json`.
