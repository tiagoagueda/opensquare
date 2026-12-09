# Brand kit

Everything a page, post or video needs to look like OpenSquare: the icon, the
wordmark, the colours, the typeface and ready-made banners. All of it is drawn
by script from the same palette as the game's interface.

| Folder | What |
| --- | --- |
| [`Icon/`](Icon/) | The app icon (see its [README](Icon/README.md)) |
| `Wordmark/` | The name, drawn as shapes, and the icon-plus-name lockup |
| `Banners/` | Headers, covers and the avatar for the places the project shows up |

## Wordmark

"OpenSquare" in Lexend Bold, outlined into SVG paths, so it shows the same
everywhere and needs no font installed. "Open" and "Square" take two colours.

| File | Use on |
| --- | --- |
| `Wordmark/wordmark-dark.svg` | Dark backgrounds (light "Open", amber "Square") |
| `Wordmark/wordmark-light.svg` | Light backgrounds (near-black "Open", deep amber "Square") |
| `Wordmark/lockup-dark.svg` | Icon and name side by side, dark backgrounds |
| `Wordmark/lockup-light.svg` | Icon and name side by side, light backgrounds |
| `Wordmark/png/` | The same four as PNG (wordmarks 1000 px wide, lockups 1200 px) |

Prefer the lockup where there is room, the icon alone where space is square
or tiny, and the wordmark alone where the icon is already on show.

## Banners

| File | Size (px) | Where |
| --- | --- | --- |
| `github-social-1280x640` | 1280 × 640 | GitHub social preview (repository settings) |
| `social-header-1500x500` | 1500 × 500 | Mastodon header and Bluesky banner (both 3:1) |
| `avatar-400x400` | 400 × 400 | Mastodon and Bluesky avatar, and any other square profile picture |
| `itch-cover-630x500` | 630 × 500 | itch.io cover image |
| `itch-banner-960x200` | 960 × 200 | itch.io page banner (set in the page theme; the page column is 960 px wide) |
| `presskit-header-1920x600` | 1920 × 600 | Press kit and website header |

Each comes as `Banners/<name>.svg` and `Banners/png/<name>.png`. The PNGs are
256-colour and a few kilobytes each, well under every service's upload limit.
On Mastodon and Bluesky the avatar covers the lower left of the header, so the
header keeps the name in the middle. The avatar's drawing stays whole when a
service crops it to a circle.

The strip along the bottom of the banners is the icon's idea seen side on: a
row of buildings, and under the street the soil, a water main, a fibre duct,
a metro tunnel and a sewer.

## Colours

From the interface's palette, `Assets/OpenSquare/UI/Resources/OpenSquareUI/Common.uss`
(the `--os-` tokens). If the palette changes there, change it in
`Tools/brand/draw_brand.py` and `Tools/icon/draw_icon.py` too.

| Name | Hex | Token | Use |
| --- | --- | --- | --- |
| Night | `#101A23` | `--os-bg` | Main background; "Open" on light backgrounds |
| Deep night | `#0E171F` | `--os-sunken` | Icon tile, avatar |
| Panel | `#1B2A37` | `--os-panel-2` | Cards and panels on Night |
| Line | `#2F4658` | `--os-line` | Borders, rules |
| Chalk | `#E9EFF3` | `--os-text` | Text on dark; "Open" on dark backgrounds |
| Mist | `#93A8B8` | `--os-dim` | Secondary text on dark (tagline) |
| Amber | `#F2B544` | `--os-accent` | The accent; "Square" on dark backgrounds |
| Deep amber | `#8A6418` | (brand only) | "Square" on light backgrounds |
| Teal | `#4FC3A1` | `--os-on` | Second accent; "on", success |
| Sky | `#5AA9E6` | `--os-info` | Third accent; information, water |
| Brick | `#E5604F` | `--os-danger` | Warnings and errors only, never decoration on its own |
| Slate | `#46637A` | `--os-hover-line` | Quiet shapes |

Contrast (WCAG): Chalk on Night 15.2:1, Amber on Night 9.6:1, Mist on Night
7.2:1, Night on white 17.6:1, Deep amber on white 5.4:1. Amber on white is
only 1.8:1, which is why the light wordmark uses Deep amber.

## Typeface

**[Lexend](https://github.com/googlefonts/lexend)**, under the
[SIL Open Font License 1.1](https://openfontlicense.org). It was made to be easy
to read, stays clear at small sizes and has a wide range of weights and
scripts. Use Bold (700) for the wordmark and headings, Regular (400) for text.
Where a font cannot be loaded (the website loads none, by design), fall back
to the system's sans-serif.

No font file is committed. `Tools/brand/draw_brand.py` fetches Lexend from a
pinned commit of the Google Fonts repository, checks its SHA-256 and outlines
the letters into the SVGs, which the licence allows: the outlines are artwork,
not font software.

## Using the marks

- **Clear space.** Leave empty space around the wordmark at least the height
  of its capital O on every side, and around the icon at least one eighth of
  its width. Keep text, edges and other logos out of it.
- **Minimum size.** Wordmark at least 80 px wide on screen (20 mm in print);
  lockup at least 160 px wide; icon at least 16 px (at 32 px and below use
  `Icon/icon-small.svg` or the small PNGs, which are drawn simpler).
- **Don't change them.** Don't recolour, stretch, slant, outline, add shadows,
  rotate, rearrange the icon and the name, or set the name in another typeface
  as if it were the logo. Use the light versions on light backgrounds and the
  dark versions on dark ones; on a busy picture, put the mark on a Night
  panel.
- **Writing the name.** One word, capital O and capital S: OpenSquare. In
  addresses and file names, `opensquare`.

## Licence

The wordmark, lockups and banners are original work under the project's
[MIT licence](../LICENSE), like the icon. The licence covers the drawings,
not the name: see "The wordmark and the brand kit" in
[TRADEMARKS.md](../TRADEMARKS.md) for what is asked of anyone using the name
or the marks. The Lexend letterforms come under the SIL Open Font License 1.1
(copyright The Lexend Project Authors).

## Changing the kit

Edit `Tools/brand/draw_brand.py` (layout, colours, sizes, tagline) and run,
with Python 3.11 and [uv](https://docs.astral.sh/uv/):

```sh
uv run --no-project --python 3.11 --with fonttools --with uharfbuzz \
    --with resvg-py --with pillow python Tools/brand/draw_brand.py
```

It needs the network the first time (to fetch Lexend, cached in the system
temporary folder afterwards). It writes every SVG and PNG in `Wordmark/` and
`Banners/`; the output is the same on every run. `--svg-only` skips the PNGs.
The script draws the icon by importing `Tools/icon/draw_icon.py`, so a change
to the icon reaches the banners on the next run.
