"""Pack transparent 2x2 action sheets into an At-Pet folder. Requires Pillow."""
import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from PIL import Image, ImageOps

FPS = dict(idle=4, walk=8, sleep=2, interact=6, thinking=4, work=6,
           review=4, tool=6, done=6, error=6, cancelled=4, permission=4)
W, H = 160, 192


def split(path, pixel):
    with Image.open(path) as source:
        size = source.width // 2
        if source.format != "PNG" or size * 2 != source.width or source.width != source.height:
            raise ValueError(f"{path}: expected an even square PNG with a 2x2 grid")
        if getattr(source, "is_animated", False):
            raise ValueError(f"{path}: use a static contact sheet")
        sheet = source.convert("RGBA")
    frames = []
    for i in range(4):
        x, y = i % 2 * size, i // 2 * size
        frame = sheet.crop((x, y, x + size, y + size))
        alpha = frame.getchannel("A")
        box = alpha.getbbox()
        if not box or alpha.getextrema()[1] < 64:
            raise ValueError(f"{path} frame {i+1}: empty or nearly invisible")
        if min(box[0], box[1], size - box[2], size - box[3]) == 0:
            raise ValueError(f"{path} frame {i+1}: opaque background or artwork touches edge")
        method = Image.Resampling.NEAREST if pixel else Image.Resampling.LANCZOS
        scaled = frame.resize((W, W), method)
        if not scaled.getchannel("A").getbbox():
            raise ValueError(f"{path} frame {i+1}: disappeared after resizing")
        frames.append(scaled)
    if len({frame.tobytes() for frame in frames}) == 1:
        raise ValueError(f"{path}: all four frames are identical")
    return frames


def build(src, out, name, pixel, partial):
    if not name.strip():
        raise ValueError("empty pet name")
    if out.exists():
        raise ValueError(f"{out} already exists, choose a fresh output directory")
    files = {p.stem: p for p in src.glob("*.png")}
    unknown = files.keys() - FPS.keys()
    if unknown:
        raise ValueError(f"unexpected PNGs in action directory: {sorted(unknown)}")
    missing = FPS.keys() - files.keys()
    if "idle" in missing or (missing and not partial):
        raise ValueError(f"missing actions: {sorted(missing)}")
    rows = {}
    for key, fps in FPS.items():
        if key not in files:
            continue
        frames = split(files[key], pixel)
        if key == "walk":
            # Mirror individual cells so both directions keep the same footfall timing.
            rows["walkRight"] = (frames, fps)
            rows["walkLeft"] = ([ImageOps.mirror(frame) for frame in frames], fps)
        else:
            rows[key] = (frames, fps)

    sheet = Image.new("RGBA", (4 * W, len(rows) * H))
    animations = {}
    previews = []
    for row, (key, (frames, fps)) in enumerate(rows.items()):
        for col, image in enumerate(frames):
            sheet.paste(image, (col * W, row * H + H - W))
        animations[key] = dict(row=row, frames=4, fps=fps)
        previews.append(f'<div>{key}<i style="background-position-y:-{row*H}px;'
                        f'animation-duration:{4/fps}s"></i></div>')
    config = dict(name=name.strip(), sprite="spritesheet.png", cell=[W, H],
                  scale=1.25, fps=6, defaultAnimation="idle", animations=animations)
    if "sleep" in animations:
        config["animationGroups"] = {"rest": ["idle", "sleep"]}
    pet = out / "pet"
    pet.mkdir(parents=True)
    sheet.save(pet / config["sprite"])
    (pet / "pet.json").write_text(json.dumps(config, ensure_ascii=False, indent=2) + "\n",
                                  encoding="utf-8")
    html = f"""<!doctype html><meta charset="utf-8"><title>At-Pet preview</title>
<style>
body{{display:flex;flex-wrap:wrap;gap:16px;font:16px system-ui;text-align:center}}
i{{display:block;width:{W}px;height:{H}px;background:#eee url(pet/spritesheet.png);
animation:play 1s steps(4) infinite}}
i:hover{{background-color:#222}}
@keyframes play{{from{{background-position-x:0}}to{{background-position-x:-{4*W}px}}}}
</style>"""
    (out / "preview.html").write_text(html + "".join(previews), encoding="utf-8")
    with ZipFile(out / "pet.zip", "x") as archive:
        for file in ("pet.json", config["sprite"]):
            archive.write(pet / file, "pet/" + file)
    print(f"{pet}: {len(animations)} actions, {sheet.width}x{sheet.height}")
    if missing:
        print("Omitted:", ", ".join(sorted(missing)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("actions", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--name", required=True)
    parser.add_argument("--pixel", action="store_true", help="nearest-neighbor scaling")
    parser.add_argument("--partial", action="store_true", help="allow a subset including idle")
    args = parser.parse_args()
    try:
        build(args.actions, args.output, args.name, args.pixel, args.partial)
    except (OSError, ValueError) as error:
        parser.error(str(error))
