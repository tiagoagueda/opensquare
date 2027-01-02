#!/usr/bin/env python3
"""Builds the small font that draws each language's own name in the settings' list (#1997).

Takes only the letters of NAMES out of the Noto fonts under
Assets/ThirdParty/NotoFonts, joins them into one TrueType font, checks with
HarfBuzz that every name is shaped as in the font it came from, and writes

  Assets/ThirdParty/NotoFonts/Resources/OpenSquareFonts/LanguageNames.ttf

The names are those of Assets/OpenSquare/Core/Localization/KnownLanguages.cs:
run this again after changing one there (LanguageFontsTests reads the font and
fails when a letter is missing). The result is a changed version of the Noto
fonts under the same licence, the SIL Open Font License 1.1, so it has a name
of its own.

Usage (from the repository root):
  uv run -q --no-project --python 3.11 --with fonttools==4.69.1 --with uharfbuzz==0.57.0 python Tools/fonts/build_language_names.py
"""
import io
import os

import uharfbuzz as hb
from fontTools import subset
from fontTools.fontBuilder import FontBuilder
from fontTools.merge import Merger
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont

FOLDER = os.path.join("Assets", "ThirdParty", "NotoFonts", "Resources", "OpenSquareFonts")
OUT = os.path.join(FOLDER, "LanguageNames.ttf")
FAMILY = "OpenSquare Language Names"
NAMES = [
    ("NotoSansArabic-Regular.ttf", ["العربية", "فارسی"]),
    ("NotoSansHebrew-Regular.ttf", ["עברית"]),
    ("NotoSansDevanagari-Regular.ttf", ["हिन्दी"]),
    ("NotoSansBengali-Regular.ttf", ["বাংলা"]),
    ("NotoSansThai-Regular.ttf", ["ไทย"]),
    ("NotoSansJP-Regular.otf", ["日本語"]),
    ("NotoSansKR-Regular.otf", ["한국어"]),
    ("NotoSansSC-Regular.otf", ["简体中文"]),
    ("NotoSansTC-Regular.otf", ["繁體"]),  # with the simplified name's 中文, drawn alike
]


def bytes_of(font):
    out = io.BytesIO()
    font.save(out)
    return out.getvalue()


def letters_only(path, names):
    """The font cut down to the letters of the names, with the joining and mark rules they need."""
    options = subset.Options(layout_features=["*"], name_IDs=[], notdef_outline=True, hinting=False, glyph_names=True)
    font = subset.load_font(path, options)
    cutter = subset.Subsetter(options)
    cutter.populate(text="".join(names))
    cutter.subset(font)
    return as_truetype(font) if "CFF " in font else font


def as_truetype(font):
    """A plain TrueType font with the same outlines: Chinese, Japanese and Korean names need no layout rules."""
    glyphs, order = font.getGlyphSet(), font.getGlyphOrder()
    outlines = {}
    for name in order:
        pen = TTGlyphPen(None)
        glyphs[name].draw(Cu2QuPen(pen, max_err=0.5, reverse_direction=True))
        outlines[name] = pen.glyph()
    builder = FontBuilder(font["head"].unitsPerEm, isTTF=True)
    builder.setupGlyphOrder(order)
    builder.setupCharacterMap(font.getBestCmap())
    builder.setupGlyf(outlines)
    builder.setupHorizontalMetrics({n: (glyphs[n].width, outlines[n].xMin if outlines[n].numberOfContours else 0) for n in order})
    builder.setupHorizontalHeader(ascent=880, descent=-120)
    builder.setupOS2(sTypoAscender=880, sTypoDescender=-120, usWinAscent=880, usWinDescent=120)
    builder.setupNameTable({})
    builder.setupPost()
    return builder.font


def shape(data, text):
    """What HarfBuzz draws for the text: each glyph's outline, place and advance."""
    font = hb.Font(hb.Face(data))
    buffer = hb.Buffer()
    buffer.add_str(text)
    buffer.guess_segment_properties()
    hb.shape(font, buffer)
    drawn = TTFont(io.BytesIO(data))
    glyphs, order = drawn.getGlyphSet(), drawn.getGlyphOrder()
    result = []
    for info, at in zip(buffer.glyph_infos, buffer.glyph_positions):
        assert info.codepoint != 0, f"a letter of a name is missing: U+{ord(text[info.cluster]):04X}"
        box = _bounds(glyphs, order[info.codepoint])
        result.append((box, at.x_offset, at.y_offset, at.x_advance))
    return result


def _bounds(glyphs, name):
    from fontTools.pens.boundsPen import BoundsPen

    pen = BoundsPen(glyphs)
    glyphs[name].draw(pen)
    return pen.bounds


def same(a, b):
    def numbers(shaped):
        return [n for box, *rest in shaped for n in (*(box or ()), *rest)]

    x, y = numbers(a), numbers(b)
    return len(a) == len(b) and len(x) == len(y) and all(abs(p - q) <= 1.5 for p, q in zip(x, y))


def main():
    parts = []
    for i, (file, names) in enumerate(NAMES):
        part = letters_only(os.path.join(FOLDER, file), names)
        path = os.path.join(FOLDER, f"~part{i}.ttf")
        part.save(path)
        parts.append(path)
    try:
        font = Merger().merge(parts)
    finally:
        for path in parts:
            os.remove(path)

    font["head"].fontRevision = 1.0
    font["head"].created = font["head"].modified = 3881433600  # 1 January 2027: the same bytes each time
    font.recalcTimestamp = False
    table = font["name"]
    table.names = []
    for number, text in {
        0: "Copyright 2022-2025 The Noto Project Authors (https://github.com/notofonts); "
           "Copyright 2014-2021 Adobe (http://www.adobe.com/)",
        1: FAMILY,
        2: "Regular",
        3: FAMILY + " 1.0",
        4: FAMILY,
        5: "Version 1.0",
        6: "OpenSquareLanguageNames-Regular",
        10: "A few letters of the Noto Sans fonts, joined by Tools/fonts/build_language_names.py",
        13: "This Font Software is licensed under the SIL Open Font License, Version 1.1.",
        14: "https://openfontlicense.org",
    }.items():
        table.setName(text, number, 3, 1, 0x409)

    data = bytes_of(font)
    for file, names in NAMES:
        with open(os.path.join(FOLDER, file), "rb") as f:
            whole = f.read()
        for name in names:
            assert same(shape(data, name), shape(whole, name)), f"{file}: a name is not drawn as in the whole font"
    with open(OUT, "wb") as f:
        f.write(data)
    print(f"{OUT}: {len(data)} bytes, {len(font.getBestCmap())} letters")


if __name__ == "__main__":
    main()
