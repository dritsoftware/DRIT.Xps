"""Makes XpsTestSans.ttf: Lato Regular reduced to ASCII and renamed, for the text pages of the committed rendering corpus (test/corpus/rendering).

Run: python make_text_font.py <path to the unmodified Lato-Regular.ttf>     (needs fontTools)

Lato is licensed under the SIL Open Font License 1.1 (Lato-OFL.txt, next to this file). The licence lets a modified version be redistributed under another name,
so the subset is renamed (the Reserved Font Name "Lato" is not used for it); the copyright and licence entries of the name table are kept.
"""
import os
import sys
from fontTools import subset
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))


def main(source):
    options = subset.Options()
    options.layout_features = []      # no shaping tables: the pages carry glyph indices
    options.hinting = False
    options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14]
    options.notdef_outline = True
    font = subset.load_font(source, options)
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=list(range(0x20, 0x7F)) + [0xA0])
    subsetter.subset(font)

    names = {1: "XpsTestSans", 2: "Regular", 3: "XpsTestSans-Regular", 4: "XpsTestSans Regular", 6: "XpsTestSans-Regular"}
    table = font["name"]
    for record in list(table.names):
        if record.nameID in (16, 17, 21, 22):
            table.removeNames(nameID=record.nameID)
    for name_id, value in names.items():
        table.removeNames(nameID=name_id)
        table.setName(value, name_id, 3, 1, 0x409)
        table.setName(value, name_id, 1, 0, 0)
    subset.save_font(font, os.path.join(HERE, "XpsTestSans.ttf"), options)
    print("XpsTestSans.ttf", os.path.getsize(os.path.join(HERE, "XpsTestSans.ttf")), "bytes,", len(TTFont(os.path.join(HERE, "XpsTestSans.ttf")).getGlyphOrder()), "glyphs")


if __name__ == "__main__":
    main(sys.argv[1])
