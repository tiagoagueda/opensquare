"""Builds the pictures of a multiplayer game's picture code (#1165).

Reads the set from its one source, the table in
Assets/OpenSquare/Core/Net/SessionCode.cs (each entry's English name and
emoji code point, in code order), downloads each picture from Noto Emoji
and writes:

  Assets/StreamingAssets/SessionCode/pictures.png   the atlas: 16 a row,
      64 pixels each, in table order from the top left
  Assets/ThirdParty/NotoEmoji/LICENSE.txt           the images' licence

The images come from googlefonts/noto-emoji at a pinned commit, the last
whose LICENSE was the Apache License 2.0 under which the repository's image
resources are given (its README; the root LICENSE became the OFL, for the
fonts, in the next commit). Only the rendered atlas is committed.

Usage (from the repository root):
  uv run -q --no-project --python 3.11 --with pillow python Tools/sessioncode/build_pictures.py [--cache DIR]

Downloads are kept in the cache folder (default: a folder in the system's
temporary folder), so a rebuild reads them again without the network.
"""
import argparse
import os
import re
import sys
import tempfile
import urllib.request

from PIL import Image

NOTO_COMMIT = "41e31b110b4eb929dffb410264694a06205b7ad7"
NOTO_RAW = f"https://raw.githubusercontent.com/googlefonts/noto-emoji/{NOTO_COMMIT}"
TABLE = os.path.join("Assets", "OpenSquare", "Core", "Net", "SessionCode.cs")
ATLAS = os.path.join("Assets", "StreamingAssets", "SessionCode", "pictures.png")
LICENCE = os.path.join("Assets", "ThirdParty", "NotoEmoji", "LICENSE.txt")
CELL = 64
COLUMNS = 16
SET_SIZE = 256

ENTRY = re.compile(r'new Picture\(Translations\.Mark\(NameContext, "([a-z]+)"\), 0x([0-9A-F]+)\)')


def read_table(root):
    with open(os.path.join(root, TABLE), encoding="utf-8") as f:
        entries = [(m.group(1), int(m.group(2), 16)) for m in ENTRY.finditer(f.read())]
    names = [n for n, _ in entries]
    points = [p for _, p in entries]
    if len(entries) != SET_SIZE or len(set(names)) != SET_SIZE or len(set(points)) != SET_SIZE:
        sys.exit(f"{TABLE}: expected {SET_SIZE} distinct names and code points, found {len(entries)}")
    return entries


def fetch(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return
    request = urllib.request.Request(url, headers={"User-Agent": "opensquare-build"})
    with urllib.request.urlopen(request, timeout=60) as r:
        data = r.read()
    with open(path, "wb") as f:
        f.write(data)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--cache", default=os.path.join(tempfile.gettempdir(), "opensquare-noto-emoji", NOTO_COMMIT[:12]))
    parser.add_argument("--root", default=".")
    args = parser.parse_args()
    root = args.root
    os.makedirs(args.cache, exist_ok=True)

    entries = read_table(root)
    rows = (len(entries) + COLUMNS - 1) // COLUMNS
    atlas = Image.new("RGBA", (COLUMNS * CELL, rows * CELL), (0, 0, 0, 0))
    for i, (name, point) in enumerate(entries):
        file = f"emoji_u{point:04x}.png"
        path = os.path.join(args.cache, file)
        fetch(f"{NOTO_RAW}/png/128/{file}", path)
        with Image.open(path) as im:
            picture = im.convert("RGBA").resize((CELL, CELL), Image.LANCZOS)
        atlas.paste(picture, ((i % COLUMNS) * CELL, (i // COLUMNS) * CELL))

    os.makedirs(os.path.dirname(os.path.join(root, ATLAS)), exist_ok=True)
    atlas.save(os.path.join(root, ATLAS), optimize=True)

    licence = os.path.join(args.cache, "LICENSE")
    fetch(f"{NOTO_RAW}/LICENSE", licence)
    with open(licence, encoding="utf-8") as f:
        text = f.read()
    if "Apache License" not in text:
        sys.exit("the pinned commit's LICENSE is not the Apache License")
    os.makedirs(os.path.dirname(os.path.join(root, LICENCE)), exist_ok=True)
    with open(os.path.join(root, LICENCE), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)

    print(f"{len(entries)} pictures -> {ATLAS} ({os.path.getsize(os.path.join(root, ATLAS)) // 1024} KB)")


if __name__ == "__main__":
    main()
