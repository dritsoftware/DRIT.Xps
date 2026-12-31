"""Makes the test fonts of the rendering tests. The glyphs are boxes of known size, so a test can say where the ink of a run must be.

Run: python make_fonts.py   (needs fontTools; writes next to this script; the outputs are committed, the script is how they were made)

Units per em 1000, ascender 800, descender -200. Characters and glyph ids (the same in every font):

    gid 0  .notdef   empty, advance 500
    gid 1  A         box x 100..900, y 0..700, advance 1000
    gid 2  B         box x 100..400, y 0..700, advance 500
    gid 3  C         box x 0..800, y 0..800 with a hole x 200..600, y 200..600, advance 1000 (the hole turns the other way)
    gid 4  D         box x 0..500, y -200..0 (below the baseline), advance 600
    gid 5  E         triangle (0,0) (800,0) (0,800), advance 900
    gid 6  F         box x 0..300, y 0..300 drawn twice in the same direction (overlapping contours: non-zero fill), advance 400

XpsBox.ttf        TrueType outlines
XpsBox.otf        the same glyphs as CFF outlines
XpsBoxTwo.ttf     like XpsBox, but A is the narrow box x 100..300 (the second face of the collection)
XpsBoxes.ttc      XpsBox and XpsBoxTwo in one collection
"""
import os
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.pens.t2CharStringPen import T2CharStringPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.ttCollection import TTCollection

HERE = os.path.dirname(os.path.abspath(__file__))
NAMES = [".notdef", "A", "B", "C", "D", "E", "F"]
CMAP = {ord("A"): "A", ord("B"): "B", ord("C"): "C", ord("D"): "D", ord("E"): "E", ord("F"): "F"}


def box(pen, x0, y0, x1, y1, clockwise=True):
    # TrueType outer contours run clockwise; CFF outer contours run counter-clockwise. The callers pass the direction they want in font space.
    if clockwise:
        pen.moveTo((x0, y0)); pen.lineTo((x0, y1)); pen.lineTo((x1, y1)); pen.lineTo((x1, y0))
    else:
        pen.moveTo((x0, y0)); pen.lineTo((x1, y0)); pen.lineTo((x1, y1)); pen.lineTo((x0, y1))
    pen.closePath()


def draw(pen, name, outer_clockwise, wide_a=True):
    if name == "A":
        box(pen, 100, 0, 900 if wide_a else 300, 700, outer_clockwise)
    elif name == "B":
        box(pen, 100, 0, 400, 700, outer_clockwise)
    elif name == "C":
        box(pen, 0, 0, 800, 800, outer_clockwise)
        box(pen, 200, 200, 600, 600, not outer_clockwise)
    elif name == "D":
        box(pen, 0, -200, 500, 0, outer_clockwise)
    elif name == "E":
        pts = [(0, 0), (0, 800), (800, 0)] if outer_clockwise else [(0, 0), (800, 0), (0, 800)]
        pen.moveTo(pts[0]); pen.lineTo(pts[1]); pen.lineTo(pts[2]); pen.closePath()
    elif name == "F":
        box(pen, 0, 0, 200, 300, outer_clockwise)
        box(pen, 100, 0, 300, 300, outer_clockwise)


ADVANCE = {".notdef": 500, "A": 1000, "B": 500, "C": 1000, "D": 600, "E": 900, "F": 400}


def build(family, cff, wide_a=True):
    fb = FontBuilder(1000, isTTF=not cff)
    fb.setupGlyphOrder(NAMES)
    fb.setupCharacterMap(CMAP)
    if cff:
        strings = {}
        for n in NAMES:
            pen = T2CharStringPen(ADVANCE[n], None)
            draw(pen, n, outer_clockwise=False, wide_a=wide_a)
            strings[n] = pen.getCharString()
        fb.setupCFF(family, {"FullName": family}, strings, {})
        metrics = {n: (ADVANCE[n], 0) for n in NAMES}
    else:
        glyphs = {}
        for n in NAMES:
            pen = TTGlyphPen(None)
            draw(pen, n, outer_clockwise=True, wide_a=wide_a)
            glyphs[n] = pen.glyph()
        fb.setupGlyf(glyphs)
        metrics = {n: (ADVANCE[n], 0) for n in NAMES}
    fb.setupHorizontalMetrics(metrics)
    fb.setupHorizontalHeader(ascent=800, descent=-200)
    fb.setupNameTable({"familyName": family, "styleName": "Regular"})
    fb.setupOS2(sTypoAscender=800, sTypoDescender=-200, usWinAscent=800, usWinDescent=200)
    fb.setupPost()
    return fb.font


def main():
    one = build("XpsBox", False)
    one.save(os.path.join(HERE, "XpsBox.ttf"))
    build("XpsBox", True).save(os.path.join(HERE, "XpsBox.otf"))
    two = build("XpsBoxTwo", False, wide_a=False)
    two.save(os.path.join(HERE, "XpsBoxTwo.ttf"))
    collection = TTCollection()
    collection.fonts = [TTFont(os.path.join(HERE, "XpsBox.ttf")), TTFont(os.path.join(HERE, "XpsBoxTwo.ttf"))]
    collection.save(os.path.join(HERE, "XpsBoxes.ttc"))
    for f in sorted(os.listdir(HERE)):
        if f.endswith((".ttf", ".otf", ".ttc")):
            print(f, os.path.getsize(os.path.join(HERE, f)))


if __name__ == "__main__":
    main()
