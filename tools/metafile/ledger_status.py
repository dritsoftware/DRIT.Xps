"""Fills the `status`, `diagnostic` and `note` columns of tools/metafile/metafile-record-ledger.tsv from the rules below (only where `status` is empty: a hand edit is kept).

The rules say what the DRIT.Drawing players do with a record (the code is Rendering/EmfPlayer.cs, WmfPlayer.cs and Rendering/Gdi/):
  exact        played as the record says
  approximated played, with a diagnostic code that MetafilePlayer reports (Imaging/MetafilePlayer.cs lists the codes)
  ignored      read, and it changes nothing that is drawn (the note says why)
  unsupported  not played (the diagnostic, when there is one, is reported)

Run ledger.py first (it keeps these columns), then this, then `ledger.py --check`.
"""
import csv, sys

IGNORED = {
    'EMR_HEADER': 'the header gives the frame and the reference device; it is not a drawing record',
    'EMR_EOF': 'end of the metafile',
    'EMR_COMMENT': 'comments (EMF+ is dealt with by its own records); nothing is drawn',
    'EMR_SETMITERLIMIT': 'the miter limit of the pen is not kept (a miter join is drawn with the default limit)',
    'EMR_SETTEXTJUSTIFICATION': 'justification of text by break characters is not applied',
    'EMR_SETMAPPERFLAGS': 'font mapper hint; the font is chosen by name',
    'EMR_SETICMMODE': 'colour management is not applied',
    'EMR_SELECTPALETTE': 'colours are drawn as stored (RGB)',
    'EMR_REALIZEPALETTE': 'colours are drawn as stored (RGB)',
    'EMR_CREATEPALETTE': 'colours are drawn as stored (RGB)',
    'EMR_SETPALETTEENTRIES': 'colours are drawn as stored (RGB)',
    'EMR_RESIZEPALETTE': 'colours are drawn as stored (RGB)',
    'EMR_SETCOLORSPACE': 'colours are drawn as stored (RGB)',
    'EMR_DELETECOLORSPACE': 'colours are drawn as stored (RGB)',
    'EMR_SETMETARGN': 'the meta region is not kept; the clip stays as it is',
    'EMR_FLATTENPATH': 'paths are already made of flat segments and curves that the writers flatten',
    'META_SETTEXTJUSTIFICATION': 'justification of text by break characters is not applied',
    'META_SETMAPPERFLAGS': 'font mapper hint; the font is chosen by name',
    'META_SETRELABS': 'obsolete (the relative/absolute mode is not used by any record)',
    'META_SETLAYOUT': 'right-to-left layout is not applied',
    'META_SELECTPALETTE': 'colours are drawn as stored (RGB)',
    'META_REALIZEPALETTE': 'colours are drawn as stored (RGB)',
    'META_ANIMATEPALETTE': 'colours are drawn as stored (RGB)',
    'META_SETPALENTRIES': 'colours are drawn as stored (RGB)',
    'META_RESIZEPALETTE': 'colours are drawn as stored (RGB)',
    'META_CREATEPALETTE': 'colours are drawn as stored (RGB); the record takes a slot of the object table',
    'META_ESCAPE': 'escapes (printer, PostScript, comments) do not draw',
    'META_EOF': 'end of the metafile',
}

APPROXIMATED = {
    'EMR_SETROP2': ('RasterOperationApproximated', 'copy, no-op, black and white are exact; the others draw as a copy'),
    'META_SETROP2': ('RasterOperationApproximated', 'copy, no-op, black and white are exact; the others draw as a copy'),
    'EMR_BITBLT': ('RasterOperationApproximated', 'PATCOPY, BLACKNESS, WHITENESS and SRCCOPY are exact; AND, OR, XOR with the destination are approximated by transparent masks'),
    'EMR_STRETCHBLT': ('RasterOperationApproximated', 'as EMR_BITBLT'),
    'EMR_STRETCHDIBITS': ('RasterOperationApproximated', 'as EMR_BITBLT'),
    'EMR_SETDIBITSTODEVICE': ('RasterOperationApproximated', 'drawn as a copy'),
    'META_STRETCHDIB': ('RasterOperationApproximated', 'as EMR_BITBLT'),
    'META_DIBBITBLT': ('RasterOperationApproximated', 'as EMR_BITBLT'),
    'META_DIBSTRETCHBLT': ('RasterOperationApproximated', 'as EMR_BITBLT'),
    'META_SETDIBTODEV': ('RasterOperationApproximated', 'drawn as a copy'),
    'META_PATBLT': ('RasterOperationApproximated', 'PATCOPY, BLACKNESS and WHITENESS are exact; the others are not drawn'),
    'EMR_ALPHABLEND': ('ConstantAlphaIgnored', 'per-pixel alpha is exact; a constant alpha below 255 is drawn opaque'),
    'EMR_GRADIENTFILL': ('GradientApproximatedByAverageColor', 'drawn in the average colour of the vertices'),
    'EMR_SETLAYOUT': ('RightToLeftLayoutIgnored', 'mirroring is not applied'),
    'EMR_INVERTRGN': ('RasterOperationApproximated', 'an inversion needs the destination pixels; not drawn'),
    'META_INVERTREGION': ('RasterOperationApproximated', 'an inversion needs the destination pixels; not drawn'),
    'EMR_EXTTEXTOUTW': ('GlyphIndexTextNotPlayed', 'text is drawn with the font of the same name; text given as glyph indices is not drawn'),
    'EMR_EXTTEXTOUTA': ('GlyphIndexTextNotPlayed', 'as EMR_EXTTEXTOUTW'),
    'EMR_POLYTEXTOUTW': ('GlyphIndexTextNotPlayed', 'as EMR_EXTTEXTOUTW'),
    'EMR_POLYTEXTOUTA': ('GlyphIndexTextNotPlayed', 'as EMR_EXTTEXTOUTW'),
    'META_CREATEPATTERNBRUSH': ('PatternBrushApproximated', 'monochrome patterns are exact; the others are drawn in grey'),
}

# EMF+ records (played by Rendering/EmfPlus/EmfPlusPlayer.cs): the others are exact
IGNORED_PLUS = {
    'EmfPlusSetRenderingOrigin': 'only the origin of dithered brushes',
    'EmfPlusSetTextContrast': 'gamma of anti-aliased text: not modelled',
    'EmfPlusComment': 'private data',
    'EmfPlusEndOfFile': 'the end',
    'EmfPlusGetDC': 'the EMF records that follow are played (by the EMF player) up to the next EMF+ record',
}

APPROXIMATED_PLUS = {
    'EmfPlusSetCompositingMode': ('CompositingModeApproximated', 'source copy is drawn as source over'),
    'EmfPlusDrawDriverstring': ('GlyphIndexTextNotPlayed', 'characters are drawn one by one with the font of the same name; glyph indices and vertical text are not'),
    'EmfPlusDrawImagePoints': ('NestedMetafileApproximated', 'a nested metafile is drawn into the box of the three points (a sheared or rotated parallelogram is not followed)'),
}

UNSUPPORTED_PLUS = {
    'EmfPlusMultiFormatStart': ('EmfPlusRecordNotPlayed', 'a file with several formats of the same picture is drawn from its EMF records'),
    'EmfPlusMultiFormatSection': ('EmfPlusRecordNotPlayed', 'as EmfPlusMultiFormatStart'),
    'EmfPlusMultiFormatEnd': ('EmfPlusRecordNotPlayed', 'as EmfPlusMultiFormatStart'),
    'EmfPlusSerializableObject': ('EmfPlusRecordNotPlayed', 'image effects'),
    'EmfPlusSetTSGraphics': ('EmfPlusRecordNotPlayed', 'terminal services'),
    'EmfPlusSetTSClip': ('EmfPlusRecordNotPlayed', 'terminal services'),
    'EmfPlusStrokeFillPath': ('EmfPlusRecordNotPlayed', 'reserved in the specification'),
}

UNSUPPORTED = {
    'EMR_EXTFLOODFILL': ('FloodFillNotPlayed', 'needs the pixels of the surface'),
    'META_FLOODFILL': ('FloodFillNotPlayed', 'needs the pixels of the surface'),
    'META_EXTFLOODFILL': ('FloodFillNotPlayed', 'needs the pixels of the surface'),
    'EMR_WIDENPATH': ('WidenPathNotPlayed', 'the outline of a path is not made into a path'),
    'EMR_MASKBLT': ('MaskedBitmapNotPlayed', 'a bitmap through a mask'),
    'EMR_PLGBLT': ('MaskedBitmapNotPlayed', 'a bitmap into a parallelogram'),
    'META_BITBLT': ('DeviceBitmapNotPlayed', 'the source is a device bitmap, not a DIB'),
    'META_STRETCHBLT': ('DeviceBitmapNotPlayed', 'the source is a device bitmap, not a DIB'),
}


def main(path):
    rows = list(csv.DictReader(open(path, encoding='utf-8'), delimiter='\t'))
    cols = list(rows[0].keys())
    for r in rows:
        if r['kind'] == 'emf+' and r['diagnostic'] == 'EmfPlusNotPlayed':
            r['status'] = r['diagnostic'] = r['note'] = ''   # written when the EMF+ records were not played at all
        if r['status']:
            continue
        name = r['name']
        if r['kind'] == 'emf+':
            if name in UNSUPPORTED_PLUS:
                r['status'], (r['diagnostic'], r['note']) = 'unsupported', UNSUPPORTED_PLUS[name]
            elif name in APPROXIMATED_PLUS:
                r['status'], (r['diagnostic'], r['note']) = 'approximated', APPROXIMATED_PLUS[name]
            elif name in IGNORED_PLUS:
                r['status'], r['note'] = 'ignored', IGNORED_PLUS[name]
            elif r['drawing_player'] == 'yes':
                r['status'] = 'exact'
            else:
                r['status'], r['diagnostic'], r['note'] = 'unsupported', 'EmfPlusRecordNotPlayed', 'read, not played'
            continue
        if name in UNSUPPORTED:
            r['status'], (r['diagnostic'], r['note']) = 'unsupported', UNSUPPORTED[name]
        elif name in APPROXIMATED:
            r['status'], (r['diagnostic'], r['note']) = 'approximated', APPROXIMATED[name]
        elif name in IGNORED:
            r['status'], r['note'] = 'ignored', IGNORED[name]
        elif r['drawing_player'] == 'yes':
            r['status'] = 'exact'
        else:
            r['status'], r['note'] = 'unsupported', 'read, not played'
    with open(path, 'w', encoding='utf-8', newline='') as f:
        w = csv.DictWriter(f, fieldnames=cols, delimiter='\t', lineterminator='\n')
        w.writeheader()
        w.writerows(rows)
    counts = {}
    for r in rows:
        counts[r['status']] = counts.get(r['status'], 0) + 1
    print(counts)


if __name__ == '__main__':
    main(sys.argv[1])
