# Metafiles: EMF, EMF+ and WMF

`DRIT.Xps` converts in both directions between XPS and the Windows metafile formats. Both directions use the metafile player of `DRIT.Drawing`, which turns the records of a file into paths, clips, strings and images; it never calls GDI, so the result is the same on every platform.

| Direction | Entry point | Output |
|---|---|---|
| Metafile to XPS | `XpsMetafileImporter.Import`, `ImportFile` | a package with one document and one page |
| XPS to metafile | `package.Save("x.emf" / "x.wmf", XpsImageSaveOptions)`, `RenderToImage` | the bytes of an EMF or WMF; see [Rendering pages](rendering.md) and [Vector output](VECTOR_OUTPUT.md) |

The examples are in [Metafiles](../examples/Metafiles.md).

## Metafile to XPS

The page has the size of the picture (the frame of an EMF, the placeable header of a WMF) unless `PageWidth` or `PageHeight` is set; when only one is set the aspect ratio is kept. Everything the player knows is converted:

- **Shapes**: fills and strokes with their widths, joins, caps and dashes, curves, clips of any shape (rectangles, paths, regions with intersection and exclusion), world and page transformations.
- **Brushes**: solid colours, gradients (linear and radial; the gradients of EMF+ and of `GradientFill` records), hatch and pattern brushes and textures (as image brushes).
- **Images**: every kind of device-independent bitmap, bitmaps with alpha, EMF+ images, metafiles inside metafiles.
- **Text**: as glyph runs of a font that is embedded in the package as a subset (`XpsMetafileTextMode.Glyphs`, the default), or as outlines (`Outlines`). Text that cannot be embedded (the font forbids embedding, is not a TrueType font, or needs complex layout) is written as outlines and reported as `TextWrittenAsOutlines`.
- **EMF+**: a file of EMF+ records only, and the EMF+ side of a dual file, are played; the classic records of a dual file are used when an EMF+ record or object is not understood (`EmfPlusFallbackToEmf`).

What XPS cannot express is reported in `XpsMetafileImportResult.Diagnostics` (each kind once, with its count): the codes of `XpsConversionDiagnosticCodes` for what the XPS writer approximated, and the codes of the player for what it could not play exactly:

| Code of the player | Meaning |
|---|---|
| `RasterOperationApproximated` | an AND, OR or XOR with the destination was drawn as a copy (`XpsMetafileRasterMode.Flatten` makes the page one exact picture instead) |
| `GradientApproximatedByAverageColor`, `PatternBrushApproximated` | a gradient or pattern the player cannot draw was one colour |
| `CustomLineCapNotPlayed`, `WidenPathNotPlayed` | a pen feature that is not drawn |
| `NestedMetafileApproximated` | a metafile in a parallelogram was drawn in its box |
| `BitmapNotDecoded`, `DeviceBitmapNotPlayed`, `MaskedBitmapNotPlayed` | a bitmap was left out |
| `FloodFillNotPlayed`, `GlyphIndexTextNotPlayed`, `VerticalTextApproximated`, `RightToLeftLayoutIgnored` | text and fill features that are not played |
| `EmfPlus...NotPlayed`, `EmfPlusObjectDamaged`, `EmfPlusRecordInvalid` | EMF+ records or objects that were damaged or of a kind that is not played |
| `RecordLimitReached`, `SaveDepthLimitReached`, `EmfPlusNestingLimitReached` | a limit that protects against hostile files was reached |

A metafile is untrusted input. The player limits the input (256 MiB), the records played (5 million), the nesting of saved states and nested metafiles, the size of every image and the number of points of a path; an input that exceeds a limit is cut off and reported, and a file that is not a metafile throws `InvalidDataException`. A clip that a file builds from more than 256 nested operations that cannot be merged (rectangles are merged) stops growing: the clip stays as it was.

### Profiles

`XpsMetafileProfile.Gdi` (the default) follows what the Windows player and the Microsoft XPS Document Writer draw. `Office` follows Microsoft Office, which draws a pen of no width as 0.14 pt and ignores a placeholder header; use it for pictures that came from Office documents.

## XPS to metafile

Saving a page as EMF or WMF writes vector records. A colour with alpha, a gradient or a brush that the format cannot hold is written as the nearest records or as a picture, and `XpsRenderDiagnostics` says which. The options that matter for metafiles:

| Option | Effect |
|---|---|
| `TextAsText` | EMF, WMF and SVG: a glyph run that can be written as text (a font that is installed on the machine that writes the file, under its own name and with the same glyph widths; upright left-to-right text) becomes a text record or `<text>` element with the advances of the page, so that the text can be selected and edited; every other run stays outlines (`TextWrittenAsOutlines`). |
| `EmfPlus` | EMF only, off by default and **not recommended**: also write EMF+ records. The files differ more from the page than classic EMF (see [Vector output](VECTOR_OUTPUT.md)). |

A round trip (metafile to XPS to EMF or WMF) changes a corpus file by 1.95 % of its pixels on the median (EMF; WMF 1.78 %) and by 10.6 % at the 90th percentile; the largest differences are files that draw with device pixels (patterns, 1 x 1 inch placeholder headers).

## Status

The importer, the player and the text-as-text options are **experimental**: the types are marked in the documentation and the output may change before they are declared stable.
