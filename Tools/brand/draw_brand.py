#!/usr/bin/env python3
"""Draw the OpenSquare wordmark, lockups and banners as SVG, and render PNGs.

All text is outlined into SVG paths, so no font is needed to show the files.
The letters come from Lexend (SIL Open Font License 1.1), fetched once from a
pinned commit of github.com/google/fonts, checked against its SHA-256 and
cached in the system temp folder. The font file is never committed.
Colours are the UI palette from
Assets/OpenSquare/UI/Resources/OpenSquareUI/Common.uss (see Branding/README.md).

Run from anywhere (Python 3.11, needs network the first time):

    uv run --no-project --python 3.11 --with fonttools --with uharfbuzz \
        --with resvg-py python Tools/brand/draw_brand.py

Writes Branding/Wordmark/*.svg, Branding/Wordmark/png/*.png,
       Branding/Banners/*.svg and Branding/Banners/png/*.png.
Pass --svg-only to skip the PNGs (then resvg-py is not needed).
"""
import hashlib, io, math, os, random, sys, tempfile, urllib.request

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.dont_write_bytecode = True     # keep Tools/icon free of __pycache__
sys.path.insert(0, os.path.join(ROOT, "Tools", "icon"))
import draw_icon  # noqa: E402  (the app icon, drawn the same way)

FONT_URL = ("https://raw.githubusercontent.com/google/fonts/"
            "beda156f5a2abc96ec52442f60bb1ab4d122e38d/ofl/lexend/Lexend%5Bwght%5D.ttf")
FONT_SHA256 = "3add53e641fbc81da64da4bb254285e2831b52b029527bc0714e2b9610832ee6"
WORD_WEIGHT, TAG_WEIGHT = 700, 400
NAME, SPLIT = "OpenSquare", 4                 # "Open" | "Square"
TAGLINE = "An open-source city builder"

# Brand colours (Common.uss tokens)
BG, SUNKEN, PANEL = "#101A23", "#0E171F", "#1B2A37"     # --os-bg, --os-sunken, --os-panel-2
LINE, TEXT, DIM = "#2F4658", "#E9EFF3", "#93A8B8"       # --os-line, --os-text, --os-dim
ACCENT, ON, INFO = "#F2B544", "#4FC3A1", "#5AA9E6"      # --os-accent, --os-on, --os-info
DANGER, SLATE = "#E5604F", "#46637A"                    # --os-danger, --os-hover-line
ACCENT_DEEP = "#8A6418"   # accent darkened for light backgrounds (5:1 on white)
LIGHT_BG = "#FFFFFF"

# ---------------------------------------------------------------- font

def font_path():
    p = os.path.join(tempfile.gettempdir(), "opensquare-brand", "Lexend-wght.ttf")
    if not os.path.exists(p):
        os.makedirs(os.path.dirname(p), exist_ok=True)
        data = urllib.request.urlopen(FONT_URL, timeout=60).read()
        if hashlib.sha256(data).hexdigest() != FONT_SHA256:
            sys.exit("Lexend download does not match the pinned SHA-256")
        with open(p, "wb") as f:
            f.write(data)
    return p

class Text:
    """Shapes a string with HarfBuzz (kerning included) and outlines it."""
    _fonts = {}

    def __init__(self, s, weight):
        import uharfbuzz as hb
        from fontTools.ttLib import TTFont
        from fontTools.varLib.instancer import instantiateVariableFont
        from fontTools.pens.svgPathPen import SVGPathPen
        from fontTools.pens.boundsPen import BoundsPen
        path = font_path()
        if weight not in Text._fonts:
            Text._fonts[weight] = instantiateVariableFont(TTFont(path), {"wght": weight})
        tt = Text._fonts[weight]
        blob = hb.Blob.from_file_path(path)
        font = hb.Font(hb.Face(blob))
        font.set_variations({"wght": weight})
        buf = hb.Buffer()
        buf.add_str(s)
        buf.guess_segment_properties()
        hb.shape(font, buf, {"kern": True, "liga": True})
        gs, order = tt.getGlyphSet(), tt.getGlyphOrder()
        self.upm = tt["head"].unitsPerEm
        self.cap = tt["OS/2"].sCapHeight
        self.glyphs = []     # (cluster, x, svg path in font units, y up)
        x, box = 0, [math.inf, math.inf, -math.inf, -math.inf]
        for info, pos in zip(buf.glyph_infos, buf.glyph_positions):
            name = order[info.codepoint]
            pen, bp = SVGPathPen(gs), BoundsPen(gs)
            gs[name].draw(pen)
            gs[name].draw(bp)
            gx = x + pos.x_offset
            if bp.bounds:
                b = bp.bounds
                box = [min(box[0], gx + b[0]), min(box[1], b[1]), max(box[2], gx + b[2]), max(box[3], b[3])]
                self.glyphs.append((info.cluster, gx, pen.getCommands()))
            x += pos.x_advance
        self.x0, self.y0, self.x1, self.y1 = box     # ink box, font units, y up

    def width(self, h):
        """Ink width when the cap height is drawn h pixels tall."""
        return (self.x1 - self.x0) * h / self.cap

    def draw(self, x, base, h, colour):
        """Draw with the ink starting at x and the baseline at base; caps h tall.
        colour is one colour or a function of the character index."""
        k = h / self.cap
        out = []
        for cl, gx, d in self.glyphs:
            c = colour(cl) if callable(colour) else colour
            out.append(f'<path transform="translate({x + (gx - self.x0) * k:.2f} {base:.2f}) '
                       f'scale({k:.5f} {-k:.5f})" fill="{c}" d="{d}"/>')
        return "\n".join(out) + "\n"

# ---------------------------------------------------------------- pieces

def word_colours(light):
    a, b = (BG, ACCENT_DEEP) if light else (TEXT, ACCENT)
    return lambda i: a if i < SPLIT else b

def icon_body():
    """The master icon drawing, without its <svg> wrapper (1024 x 1024 units)."""
    lines = draw_icon.master().splitlines()
    return "\n".join(l for l in lines[1:-1] if "<title>" not in l and "<!--" not in l) + "\n"

def icon(x, y, size):
    return f'<g transform="translate({x:.2f} {y:.2f}) scale({size / 1024:.5f})">\n{icon_body()}</g>\n'

def lockup(word, x, y, h, light=False):
    """Icon tile then wordmark. h is the tile size; returns (svg, width)."""
    cap = h * 0.30
    gap = h * 0.22
    wx = x + h + gap
    base = y + h / 2 + cap / 2
    return icon(x, y, h) + word.draw(wx, base, cap, word_colours(light)), h + gap + word.width(cap)

def doc(w, h, body, title, bg=None):
    fill = f'<rect width="{w}" height="{h}" fill="{bg}"/>\n' if bg else ""
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:g} {h:g}" width="{w:g}" height="{h:g}">\n'
            f'<title>{title}</title>\n'
            '<!-- OpenSquare brand kit. MIT licence, see Branding/README.md. '
            'Generated by Tools/brand/draw_brand.py -->\n'
            f'{fill}{body}</svg>\n')

def city_strip(w, top, h, seed=7):
    """A city seen in section along the bottom of a banner: buildings on the
    ground, and under it soil layers, pipes and a metro tunnel, as in the icon."""
    rnd = random.Random(seed)
    ground = top + h * 0.46
    o = []
    # buildings: muted palette blocks of varied height
    cols = [INFO, ON, ACCENT, DANGER, SLATE, INFO, ON, SLATE]
    x = -rnd.uniform(0, h * 0.2)
    while x < w:
        bw = rnd.uniform(0.10, 0.26) * h
        bh = rnd.uniform(0.06, 0.30) * h * (1.4 if rnd.random() < 0.15 else 1)
        c = rnd.choice(cols)
        o.append(f'<rect x="{x:.1f}" y="{ground - bh:.1f}" width="{bw:.1f}" height="{bh:.1f}" '
                 f'fill="{c}" opacity="0.45"/>')
        x += bw + rnd.uniform(0.02, 0.08) * h
    # soil layers, then the road on top
    bands = [(0.00, 0.10, draw_icon.STRATA[0]), (0.10, 0.30, draw_icon.STRATA[1]),
             (0.30, 0.52, draw_icon.STRATA[2]), (0.52, 1.00, draw_icon.STRATA[3])]
    depth = top + h - ground
    for a, b, c in bands:
        o.append(f'<rect x="0" y="{ground + a * depth:.1f}" width="{w}" height="{(b - a) * depth + 0.5:.1f}" '
                 f'fill="{c}" opacity="0.8"/>')
    o.append(f'<rect x="0" y="{ground - h * 0.025:.1f}" width="{w}" height="{h * 0.03:.1f}" fill="{draw_icon.ROAD}"/>')
    # services under the street, repeating along the strip
    step = max(h * 2.2, 160)
    r = depth * 0.10
    n = int(w / step) + 2
    for i in range(n):
        cx = (i + 0.3) * step
        o.append(f'<circle cx="{cx:.1f}" cy="{ground + depth * 0.22:.1f}" r="{r * 0.6:.1f}" fill="{INFO}"/>')
        o.append(f'<circle cx="{cx + step * 0.28:.1f}" cy="{ground + depth * 0.20:.1f}" r="{r * 0.45:.1f}" fill="{ON}"/>')
        o.append(f'<circle cx="{cx + step * 0.55:.1f}" cy="{ground + depth * 0.62:.1f}" r="{r * 1.3:.1f}" '
                 f'fill="{SUNKEN}" stroke="{ACCENT}" stroke-width="{r * 0.4:.1f}"/>')
        o.append(f'<circle cx="{cx + step * 0.80:.1f}" cy="{ground + depth * 0.78:.1f}" r="{r * 0.5:.1f}" fill="{SLATE}"/>')
    return "\n".join(o) + "\n"

# ---------------------------------------------------------------- outputs

def wordmarks(word):
    pad_x, cap = 0, 100
    w = word.width(cap)
    top = (word.y1 - word.cap) * cap / word.cap     # ink above the caps (none in this name)
    desc = -word.y0 * cap / word.cap                 # descenders of p and q
    h = cap + top + desc
    out = {}
    for light in (False, True):
        tag = "light" if light else "dark"
        out[f"wordmark-{tag}.svg"] = doc(w + 2 * pad_x, h, word.draw(pad_x, cap + top, cap, word_colours(light)),
                                          "OpenSquare")
        tile = 200
        body, lw = lockup(word, 0, 0, tile, light)
        out[f"lockup-{tag}.svg"] = doc(lw, tile, body, "OpenSquare")
    return out

BANNERS = [
    # name, w, h, tagline, strip height (fraction of h)
    ("github-social-1280x640", 1280, 640, True, 0.30),
    ("social-header-1500x500", 1500, 500, False, 0.30),
    ("itch-cover-630x500", 630, 500, True, 0.30),
    ("itch-banner-960x200", 960, 200, False, 0.0),
    ("presskit-header-1920x600", 1920, 600, True, 0.30),
]

def banner(word, tag, w, h, with_tag, strip):
    body = ""
    sky = h * (1 - strip)
    if strip:
        body += city_strip(w, sky, h * strip)
    if w / h < 1.5:     # nearly square (itch cover): icon above, wordmark below
        tile = h * 0.30
        cap = min(h * 0.08, w * 0.78 / word.width(1))
        tc = cap * 0.40
        gap1, gap2 = cap * 0.7, cap * 0.75
        block = tile + gap1 + cap + (gap2 + tc if with_tag else 0)
        y = (sky - block) / 2
        body += icon((w - tile) / 2, y, tile)
        base = y + tile + gap1 + cap
        body += word.draw((w - word.width(cap)) / 2, base, cap, word_colours(False))
        if with_tag:
            body += tag.draw((w - tag.width(tc)) / 2, base + gap2 + tc, tc, DIM)
    else:
        tile = min(sky * (0.56 if with_tag else 0.62), h * (0.42 if strip else 0.6))
        _, lw = lockup(word, 0, 0, tile)
        tc = tile * 0.11
        gap = tile * 0.18
        block_h = tile + (gap + tc if with_tag else 0)
        x = (w - lw) / 2
        y = (sky - block_h) / 2
        s, _ = lockup(word, x, y, tile)
        body += s
        if with_tag:
            body += tag.draw((w - tag.width(tc)) / 2, y + tile + gap + tc, tc, DIM)
    return doc(w, h, body, "OpenSquare", BG)

def avatar(size=400):
    # The tile fills the square; a circle crop keeps the drawing whole.
    inner = size * 0.98
    body = icon((size - inner) / 2, (size - inner) / 2 + size * 0.01, inner)
    return doc(size, size, body, "OpenSquare", SUNKEN)

def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)

def png(svg_text, path, width=None):
    import resvg_py
    os.makedirs(os.path.dirname(path), exist_ok=True)
    kw = {"svg_string": svg_text}
    if width:
        kw["width"] = width
    data = bytes(resvg_py.svg_to_bytes(**kw))
    try:     # shrink with Pillow if it is there (palette PNGs are a fraction of the size)
        from PIL import Image
        im = Image.open(io.BytesIO(data)).convert("RGBA")
        im.quantize(256, method=Image.Quantize.FASTOCTREE).save(path, optimize=True)
    except ImportError:
        with open(path, "wb") as f:
            f.write(data)

def main():
    word = Text(NAME, WORD_WEIGHT)
    tag = Text(TAGLINE, TAG_WEIGHT)
    pngs = "--svg-only" not in sys.argv
    wd = os.path.join(ROOT, "Branding", "Wordmark")
    for name, text in wordmarks(word).items():
        write(os.path.join(wd, name), text)
        if pngs:
            png(text, os.path.join(wd, "png", name.replace(".svg", ".png")), 1200 if "lockup" in name else 1000)
    bd = os.path.join(ROOT, "Branding", "Banners")
    items = [(n, banner(word, tag, w, h, t, s)) for n, w, h, t, s in BANNERS]
    items.append(("avatar-400x400", avatar()))
    for name, text in items:
        write(os.path.join(bd, name + ".svg"), text)
        if pngs:
            png(text, os.path.join(bd, "png", name + ".png"))
    print("Brand files written to", os.path.join(ROOT, "Branding"))

if __name__ == "__main__":
    main()
