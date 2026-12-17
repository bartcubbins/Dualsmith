# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

"""Makes the fonts of the app from free ones, into Assets/Fonts of src/Dualsmith.Core and src/Dualsmith.Windows.

    python3 tools/FontBuilder/build.py

Needs fontTools (Ubuntu: python3-fonttools). The originals are downloaded once and their hashes are checked. Then:

- two weights are taken out of the variable font, and only Latin, Cyrillic and punctuation stay
- our own arrows and buttons of the controller are put in, from the icon font
- digits are of one width, so numbers do not jump when they change
- both get the line height of Segoe UI

WinUI takes one file for a font with all its weights, so Windows gets the same two in a collection.
"""

import hashlib
import io
import os
import sys
import urllib.request

from fontTools import subset
from fontTools.misc.transform import Transform
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTCollection, TTFont
from fontTools.varLib import instancer

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CACHE = os.path.join(ROOT, "out", "obj", "fonts")
TARGET = os.path.join(ROOT, "src", "Dualsmith.Core", "Assets", "Fonts")
COLLECTIONS = os.path.join(ROOT, "src", "Dualsmith.Windows", "Assets", "Fonts")
ICONS = os.path.join(ROOT, "src", "Dualsmith.Windows", "Assets", "Icons.ttf")

SOURCE = "https://raw.githubusercontent.com/google/fonts/main/ofl/"
# The file there and its SHA-256.
FONTS = {
    "Geist": (
        "geist/Geist%5Bwght%5D.ttf",
        "73894e0448cae90a92b6c2f8732b7bb9acb7b94c418bff559dad4a18e1de9659",
    ),
    "GeistMono": (
        "geistmono/GeistMono%5Bwght%5D.ttf",
        "d00e590b8eb3a59acc329b2d044fd143ae935090b7da33199ebee27cc7de8196",
    ),
}
WEIGHTS = {"Regular": 400, "SemiBold": 600}

# How the apps call them. The files have the names above.
FAMILIES = {"GeistMono": "Geist Mono"}

# Latin with all accents, Cyrillic, punctuation, currencies, letter-like signs, a little mathematics.
LETTERS = [
    *range(0x20, 0x250), *range(0x2B0, 0x370), *range(0x400, 0x530), *range(0x1E00, 0x1F00), *range(0x2000, 0x2070),
    *range(0x20A0, 0x20C1), *range(0x2100, 0x2150), 0x2212, 0x2248, 0x2260, 0x2264, 0x2265,
]
# Arrows, the signs on the buttons, circles, the warning.
SIGNS = [0x2190, 0x2191, 0x2192, 0x2193, 0x25A2, 0x25B3, 0x25CB, 0x25CF, 0x25EF, 0x26A0, 0x2715]

# Of Segoe UI, as parts of the size.
ASCENT, DESCENT = 2210 / 2048, 514 / 2048

# Our signs are wider than a letter of a font with one width. Smaller they fit, around the middle of the capitals.
MONO_SCALE, MIDDLE = 0.68, 0.355


def original(name):
    """The path of a font as its author made it, downloaded when it is not there yet."""
    path, wanted = FONTS[name]
    file = os.path.join(CACHE, name + ".ttf")
    if not os.path.exists(file):
        os.makedirs(CACHE, exist_ok=True)
        with urllib.request.urlopen(SOURCE + path) as answer, open(file, "wb") as out:
            out.write(answer.read())

    with open(file, "rb") as data:
        found = hashlib.sha256(data.read()).hexdigest()
    if found != wanted:
        sys.exit(f"{name}: the font is another one now, its hash is {found}")
    return file


def one_weight(name, weight):
    font = TTFont(original(name))
    place = {axis.axisTag: axis.defaultValue for axis in font["fvar"].axes}
    font = instancer.instantiateVariableFont(font, {**place, "wght": weight}, inplace=True)

    # Without what depends on the language of the text: nobody tells the font which one it is.
    options = subset.Options(name_IDs=["*"], notdef_outline=True, hinting=False)
    options.drop_tables += ["meta"]
    options.layout_features = ["kern", "mark", "mkmk", "ccmp", "tnum"]
    cut = subset.Subsetter(options)
    cut.populate(unicodes=LETTERS)
    cut.subset(font)
    return font


def table_digits(font):
    """The digits of one width, which a font keeps for tables: the name of the usual one and of its replacement."""
    if "GSUB" not in font:
        return {}

    table = font["GSUB"].table
    features = [record.Feature for record in table.FeatureList.FeatureRecord if record.FeatureTag == "tnum"]
    lookups = [table.LookupList.Lookup[index] for feature in features for index in feature.LookupListIndex]

    swaps = {}
    for part in (part for lookup in lookups for part in lookup.SubTable):
        # A part may only point to the real one.
        part = getattr(part, "ExtSubTable", part)
        swaps.update(getattr(part, "mapping", {}))
    return swaps


def even_digits(font):
    """The digits of one width become the usual ones."""
    swaps = table_digits(font)
    for codes in font["cmap"].tables:
        for digit in map(ord, "0123456789"):
            if digit in codes.cmap:
                codes.cmap[digit] = swaps.get(codes.cmap[digit], codes.cmap[digit])


def fit_into_letter(scaled, width, letter, size):
    """Makes a sign smaller and puts it into the middle of a letter of a font with one width."""
    middle = MIDDLE * size
    return (
        Transform()
        .translate(letter / 2, middle)
        .scale(min(MONO_SCALE, letter / width))
        .translate(-width / 2, -middle)
        .transform(scaled)
    )


def draw(shapes, name, move):
    """A glyph of the icon font as a new one, moved and scaled."""
    shape = DecomposingRecordingPen(shapes)
    shapes[name].draw(shape)
    pen = TTGlyphPen(None)
    shape.replay(TransformPen(pen, move))
    return pen.glyph()


def put_glyph(font, code, glyph, width):
    name = f"sign{code:04X}"
    if name not in font.getGlyphOrder():
        font.setGlyphOrder(font.getGlyphOrder() + [name])
    font["glyf"][name] = glyph
    glyph.recalcBounds(font["glyf"])
    font["hmtx"][name] = (round(width), glyph.xMin)
    for codes in font["cmap"].tables:
        if codes.isUnicode():
            codes.cmap[code] = name


def add_signs(font, icons, is_mono):
    size = font["head"].unitsPerEm
    scale = size / icons["head"].unitsPerEm
    shapes, names = icons.getGlyphSet(), icons.getBestCmap()
    letter = font["hmtx"][font.getBestCmap()[ord("0")]][0]

    for code in SIGNS:
        width = icons["hmtx"][names[code]][0] * scale
        move = Transform(scale, 0, 0, scale, 0, 0)
        if is_mono:
            move = fit_into_letter(move, width, letter, size)
            width = letter
        put_glyph(font, code, draw(shapes, names[code], move), width)


def set_metrics(font, weight):
    """The line height of Segoe UI and the weight. Three systems read the height from three places."""
    size = font["head"].unitsPerEm
    ascent, descent = round(ASCENT * size), round(DESCENT * size)
    lines, windows = font["hhea"], font["OS/2"]
    lines.ascent, lines.descent, lines.lineGap = ascent, -descent, 0
    windows.sTypoAscender, windows.sTypoDescender, windows.sTypoLineGap = ascent, -descent, 0
    windows.usWinAscent, windows.usWinDescent = ascent, descent

    # Bit 6 is "regular", bit 7 "use the typographic line height". Never "bold": it is a weight of its own.
    windows.usWeightClass = weight
    windows.fsSelection = 0x80 | (0 if weight > 400 else 0x40)
    font["head"].macStyle = 0


def set_names(font, name, style, weight):
    """A name of its own: the font is changed and must not be mistaken for an installed one."""
    family = f"Dualsmith {FAMILIES.get(name, name)}"
    names = font["name"]
    # Copyright and licence.
    kept = {n.nameID: n.toUnicode() for n in names.names if n.nameID in (0, 13, 14)}
    texts = {
        **kept,
        1: family if weight <= 400 else f"{family} {style}",
        2: "Regular",
        3: f"{family} {style} 1.0",
        4: f"{family} {style}",
        5: "Version 1.0",
        6: f"{family}-{style}".replace(" ", ""),
        16: family,
        17: style,
    }
    names.names = []
    for number, text in sorted(texts.items()):
        # For Windows, in Unicode, English.
        names.setName(text, number, 3, 1, 0x409)


def drop_leftovers(font):
    """What was for the variable font, and a signature that does not fit any more."""
    for tag in ("STAT", "MVAR", "HVAR", "avar", "DSIG", "meta"):
        if tag in font:
            del font[tag]


def make(name, style, weight, icons):
    font = one_weight(name, weight)
    even_digits(font)
    add_signs(font, icons, name.endswith("Mono"))
    set_metrics(font, weight)
    set_names(font, name, style, weight)
    drop_leftovers(font)

    # The same originals give the same files.
    font.recalcTimestamp = False
    data = io.BytesIO()
    font.save(data)
    print(f"{name}-{style}: {len(font.getGlyphOrder())} glyphs, {len(data.getvalue()) // 1024} KB")
    return data.getvalue()


def main():
    os.makedirs(TARGET, exist_ok=True)
    os.makedirs(COLLECTIONS, exist_ok=True)
    icons = TTFont(ICONS)
    for name in FONTS:
        collection = TTCollection()
        for style, weight in WEIGHTS.items():
            # Android allows no other names.
            file = os.path.join(TARGET, f"{name}_{style}.ttf".lower())
            with open(file, "wb") as out:
                out.write(make(name, style, weight, icons))
            collection.fonts.append(TTFont(file, recalcTimestamp=False))
        collection.save(os.path.join(COLLECTIONS, f"{name}.ttc"), shareTables=True)


if __name__ == "__main__":
    main()
