"""Build the compact offline stash icon catalog used by StashScanner.cs.

Item art: https://assets.tarkov.dev/ (same official community API as app/data.json).
The matching feature (colour thumbnails, brightness-derived opacity and matching
the item footprint against the inventory grid) is inspired by tarkov-wayfinder
(https://github.com/13thrule/tarkov-wayfinder, PolyForm Noncommercial 1.0.0).
The code here is an independent compact C#-oriented reimplementation.
"""
from __future__ import annotations
import concurrent.futures
import io
import json
import pathlib
import struct
import subprocess
import sys
import time
import urllib.request
from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
CACHE = pathlib.Path.home() / "AppData/Local/TarkovQuestOps/price-cache-pve.json"
TEST = ROOT / "test/stash_feature"
ICONS = TEST / "icons_base_cache"
OUT = ROOT / "helper/stash_items.bin"
S = 16
ICONS.mkdir(parents=True, exist_ok=True)

names = {}
for line in (ROOT / "helper/price_item_names.tsv").read_text(encoding="utf-8").splitlines():
    if "\t" in line:
        key, value = line.split("\t", 1)
        names[key] = value

raw = json.loads(json.loads(CACHE.read_text(encoding="utf-8"))["ItemsJson"])["data"]["items"]
entries = []
for item_id, item in raw.items():
    w, h = int(item.get("width") or 0), int(item.get("height") or 0)
    # base-image is the item artwork shown inside the game grid. The much
    # smaller iconLink is a dark opaque card and causes many false matches.
    url = item.get("baseImageLink") or (item.get("iconLink") or "").replace("-icon.webp", "-base-image.webp")
    if not (1 <= w <= 8 and 1 <= h <= 8 and url and item_id in names):
        continue
    entries.append((item_id, w, h, url))
print("catalog candidates", len(entries), flush=True)

# Python's TLS stack is unreliable for this CDN on the build host. curl.exe
# supports --parallel and HTTP/1.1 and fetches the full set in a few minutes.
curl = r"C:\Windows\System32\curl.exe"
conf = TEST / "icons_curl.conf"
def valid_image(path):
    try:
        with Image.open(path) as image:
            image.load()
            return min(image.size) >= 16
    except (OSError, ValueError):
        return False

lines = []
for item_id, w, h, url in entries:
    dst = ICONS / (item_id + ".webp")
    if valid_image(dst):
        continue
    lines += ['url = "' + url + '"', 'output = "' + dst.as_posix() + '"']
if lines:
    conf.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("download pending", len(lines) // 2, flush=True)
    result = subprocess.run([curl, "--http1.1", "--parallel", "--parallel-max", "24",
                             "--retry", "3", "--retry-all-errors", "--retry-delay", "1",
                             "--connect-timeout", "12", "--max-time", "60", "--silent",
                             "--show-error", "--create-dirs", "-K", str(conf)])
    print("curl exit", result.returncode, "cached", len(list(ICONS.glob("*.webp"))), flush=True)


def fetch(entry):
    item_id, w, h, url = entry
    dst = ICONS / (item_id + ".webp")
    if not valid_image(dst):
        last = None
        for attempt in range(3):
            try:
                source = (raw[item_id].get("gridImageLink") if attempt == 2 else None) or url
                req = urllib.request.Request(source, headers={"User-Agent": "TarkovTool-StashCatalog/1.0"})
                with urllib.request.urlopen(req, timeout=25) as resp:
                    dst.write_bytes(resp.read())
                if not valid_image(dst): raise ValueError("invalid image")
                break
            except Exception as exc:
                last = exc
                time.sleep(0.3 + attempt * 0.5)
        else:
            return item_id, None, str(last)
    try:
        im = Image.open(dst)
        im.load()
        im = im.convert("RGBA")
        black = Image.new("RGBA", im.size, (0, 0, 0, 255))
        black.alpha_composite(im)
        rgb = black.convert("RGB").resize((w * S, h * S), Image.Resampling.LANCZOS)
        # Preserve opacity for matching dark items against the observed grid.
        alpha = im.getchannel("A").resize(rgb.size, Image.Resampling.LANCZOS)
        return item_id, rgb.tobytes() + alpha.tobytes(), None
    except Exception as exc:
        return item_id, None, str(exc)


features = {}
failures = []
start = time.time()
with concurrent.futures.ThreadPoolExecutor(max_workers=16) as pool:
    for i, (item_id, data, err) in enumerate(pool.map(fetch, entries), 1):
        if data is None:
            failures.append((item_id, err))
        else:
            features[item_id] = data
        if i % 500 == 0:
            print("icons", i, "/", len(entries), "ok", len(features), "fail", len(failures), "sec", round(time.time() - start, 1), flush=True)

out = bytearray(b"TQSI3")
out += struct.pack("<I", len(features))
for item_id, w, h, url in entries:
    data = features.get(item_id)
    if data is None:
        continue
    ident = item_id.encode("ascii")
    out += struct.pack("<H", len(ident)) + ident + struct.pack("<BBB", w, h, int(bool({"gun", "preset"}.intersection(raw[item_id].get("types") or [])))) + data
OUT.write_bytes(out)
(TEST / "stash_catalog_summary.json").write_text(json.dumps({
    "candidates": len(entries), "built": len(features), "failures": failures[:30],
    "failureCount": len(failures), "bytes": len(out), "thumbnail": S,
}, ensure_ascii=False, indent=2), encoding="utf-8")
print("built", len(features), "failures", len(failures), "bytes", len(out), "->", OUT, flush=True)
