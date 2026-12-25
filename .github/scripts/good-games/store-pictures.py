"""Check the simulator pictures and place them in the owner-approved Good Games store layout.
store-pictures.py folder iphone|ipad-13 device-name runtime   (needs Pillow and Chrome)"""
import base64
import hashlib
import html
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
from PIL import Image

folder, device, model, runtime = Path(sys.argv[1]), *sys.argv[2:5]
SIZE = {"iphone": (1320, 2868), "ipad-13": (2064, 2752)}[device]
TITLES = {
    "1-big-map": "Explore a map full of toys",
    "2-towers": "Swallow towers or topple them",
    "3-toy-tray": "Start small, grow bigger",
    "4-menu": "Three trays to clear",
    "5-frames": "Earn frames for your avatar",
    "6-players": "Everyone has their own game",
    "7-settings": "Make it comfortable for you",
}
chrome = os.environ.get("CHROME") or shutil.which("google-chrome") or "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"


def page(title, picture):
    # assets/templates/store-screenshot-candidate.svg of Good.Games, scaled to this device.
    w, h = SIZE
    s = w / 1320
    top, bottom, side = 360 * s, 220 * s, 70 * s
    iw, ih = picture.size
    scale = min((w - 2 * side) / iw, (h - top - bottom) / ih)
    data = base64.b64encode(Path(picture.filename).read_bytes()).decode()
    return f"""<!DOCTYPE html><meta charset="utf-8"><style>
html,body{{position:relative;margin:0;width:{w}px;height:{h}px;overflow:hidden;color:#fff;font-family:system-ui,sans-serif;
background:radial-gradient(circle at 100% 100%,rgba(154,24,224,.85),rgba(154,24,224,0) 60%),radial-gradient(circle at 42% 45%,#141A6E,#070A3C 60%,#05062A)}}
div,img{{position:absolute}} .n{{left:{side}px;top:{100 * s}px;color:#B5DAFF;font:600 {44 * s}px system-ui,sans-serif}}
.t{{left:{side}px;top:{180 * s}px;font:700 {74 * s}px system-ui,sans-serif;white-space:nowrap}}
.s{{left:0;width:100%;text-align:center;bottom:{90 * s}px;font-size:{44 * s}px}}
img{{width:{iw * scale}px;height:{ih * scale}px;left:{(w - iw * scale) / 2}px;top:{top}px;border-radius:{48 * s}px}}</style>
<div class="n">Good Gulp</div><div class="t">{html.escape(title)}</div>
<img src="data:image/png;base64,{data}"><div class="s">Good games. No ads. No strings attached.</div>"""


def painted(picture):
    """Dark at every edge (Chrome sometimes leaves a white strip), with white text for the title and the slogan."""
    w, h = picture.size
    edges = [(0, 0, w, 1), (0, h - 1, w, h), (0, 0, 1, h), (w - 1, 0, w, h)]
    s = w / 1320
    text = [(0, int(180 * s), w, int(270 * s)), (0, int(h - 150 * s), w, int(h - 80 * s))]
    return (all(max(min(p) for _, p in picture.crop(e).getcolors(w + h)) < 100 for e in edges)
            and all(picture.crop(t).convert("L").getextrema()[1] > 240 for t in text))


def render(source):
    for _ in range(4):
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp:
            (Path(temp) / "page.html").write_text(source, encoding="utf-8")
            # The window is taller than the page and cropped, because the last rows are the ones that go missing.
            subprocess.run([chrome, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1", "--no-first-run",
                            f"--user-data-dir={temp}/profile", f"--window-size={SIZE[0]},{SIZE[1] + 400}", f"--screenshot={temp}/out.png",
                            (Path(temp) / "page.html").as_uri()], check=True, capture_output=True, timeout=120)
            with Image.open(f"{temp}/out.png") as image:
                export = image.convert("RGB").crop((0, 0, *SIZE))  # the store refuses transparency
        if painted(export):
            return export
        print("Chrome left out part of the page; trying again.")
    raise SystemExit("Chrome did not paint the whole page.")


shots = []
for name, title in TITLES.items():
    raw = folder / "raw" / f"{name}.png"
    picture = Image.open(raw)
    if picture.size != SIZE:
        raise SystemExit(f"{name}: {picture.size}, expected {SIZE}")
    if len(picture.convert("RGB").resize((200, 400)).getcolors(80000)) < 50:
        raise SystemExit(f"{name}: the screen looks empty")
    export = render(page(title, picture))
    store = folder / "store" / f"{name}.png"
    export.save(store, optimize=True)
    shots.append({"id": name, "title": title, **{
        kind: {"file": f"{kind}/{name}.png", "width": SIZE[0], "height": SIZE[1], "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
        for kind, path in (("raw", raw), ("store", store))}})
version = re.search(r'^config/version="([^"]*)"', Path("project.godot").read_text(encoding="utf-8"), re.M)[1]
(folder / "capture.json").write_text(json.dumps({
    "sourceSha": subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip(), "version": version,
    "build": "debug export of the same source, which adds only the tour", "device": model, "runtime": runtime,
    "orientation": "portrait", "locale": "en-US", "screens": shots}, indent=2) + "\n", encoding="utf-8")
print(f"{len(shots)} pictures, {SIZE[0]}x{SIZE[1]}")
