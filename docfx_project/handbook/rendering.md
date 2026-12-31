# Rendering pages

`XpsRenderer` and the `Save` and `RenderToImage` extensions of `XpsPackage` draw pages with [DRIT.Drawing](https://www.nuget.org/packages/DRIT.Drawing). The output formats are PNG, JPEG, TIFF, BMP and GIF, and, as drawing commands, SVG, EMF and WMF (see [Vector output](VECTOR_OUTPUT.md)).

## Options

`XpsImageSaveOptions` follows the names and rules of `ImageSaveOptions` of `DRIT.Pdf`:

| Option | Meaning |
|---|---|
| `Width`, `Height` | `Width` alone: the height follows the aspect ratio. Both: the page fits the box. |
| `Dpi` | One XPS unit is 1/96 inch. |
| `TransparentBackground` | Start transparent instead of white (PNG and TIFF). |
| `JpegQuality` | Quality of JPEG output. |
| `PageIndex`, `PageCount` | Several pages go to numbered files (`name_p1.png`). |
| `PageBox` | Render the content or the bleed box. |
| `MaxPixels` | Refuse an image that is too large before any memory is allocated. |
| `RenderText`, `RenderImages` | `false` leaves text or images out. |
| `RasterFallbackDpi` | Resolution of the bitmaps that a vector format needs for what it cannot express. |
| `EmfPlus` | EMF only, **experimental and not recommended**: also write EMF+ records. The defects that GDI+ showed (the clip path was not applied, shapes were drawn twice under a world transform) are fixed, but on the corpus the result is still further from the page than a classic EMF (90th percentile 14.8 % against 10.6 %), so leave it off unless you need EMF+ records. |
| `TextAsText` | EMF, WMF and SVG: write the glyph runs that can be as text records with the font name (`ExtTextOutW`, `META_EXTTEXTOUT`, SVG `<text>`; selectable, editable text) instead of outlines. A run that the page spaces letter by letter keeps that spacing as a list of advances (`dx`, `<tspan x>`), so the text still lands on the same places. The font must be installed on the machine that writes the file, under its own name and with the same glyph widths; other runs stay outlines. |
| `Diagnostics` | An `XpsRenderDiagnostics` that collects what was not drawn. |

`XpsRenderer.Render` draws a page into a `Graphics` that you own.

## What is drawn

- **Paths:** fills and strokes with solid sRGB and scRGB colours and alpha, fill rules, caps, joins and miter limits, dashes, hairlines; arcs and Bézier curves; clips of any shape; transforms and nested canvases.
- **Text:** glyph runs are drawn as outlines from the fonts embedded in the package (obfuscated `.odttf` parts; TrueType, and OpenType with TrueType or CFF outlines; font collections with `FontUri="...#n"`), placed by the rules of the standard: `Indices` with advances, offsets and clusters, right-to-left runs, sideways runs, bold and italic simulation.
- **Images:** image brushes fill and stroke any shape and text, with the viewbox and viewport, the tile modes, the brush transform and the opacity. DRIT.Drawing decodes PNG, JPEG, TIFF, GIF, BMP and JPEG XR.
- **Gradients:** linear and radial gradient brushes with every spread method, the radial origin anywhere, the gradient transform, stops in any order, alpha in the stops, blending in sRGB or in linear scRGB.
- **Compositing:** the opacity of a canvas, of a path with a fill and a stroke, or of any element applies to the element as one object. Opacity masks with a solid, gradient, image or visual brush. Visual brushes. `RenderOptions.EdgeMode="Aliased"`.
- **Colours:** sRGB, scRGB (with the sRGB curve) and colours that name a profile. The profile is not applied: the colour space in its header decides how the channels are read (gray; RGB as sRGB; CMYK as a typical SWOP profile shows it).

## What is reported

Nothing is dropped silently. `XpsRenderDiagnostics.Items` lists what was not drawn or was approximated, with the page and the number of occurrences. The codes are the constants of `XpsRenderDiagnosticCodes`:

| Code | Meaning |
|---|---|
| `PageIssue` | The page markup has a problem that the reader reported; the page is drawn as far as it could be read. |
| `FontUnavailable` | The font of a glyph run is not in the package or cannot be read. There is no fallback to installed fonts. |
| `GlyphMissing` | A glyph run names a glyph the font does not have, or a character its character map does not cover. |
| `TextApproximated` | Bold simulation with a translucent fill, indices with errors, or a run too long to draw completely. |
| `ImageUnavailable` | An image is not in the package or cannot be decoded; the brush was not drawn. |
| `ImageApproximated` | The colour profile that came with an image was not applied. |
| `ColorApproximated` | A context colour was drawn without applying its profile. |
| `ColorNotDrawn` | A context colour could not be converted. |
| `BrushNotDrawn` | A visual brush leads back to itself or is nested too deeply, or the brush kind is not known. |
| `BrushApproximated` | The tile of a visual brush is too large and was drawn at a lower resolution. |
| `OpacityMaskNotDrawn` | An opacity mask was ignored because its brush cannot be drawn or is too large. |
| `OpacityApproximated` | The page has more layers than can be drawn; group opacity was applied to each element separately. |
| `StrokeApproximated` | A stroke feature was approximated (a square dash cap is drawn flat). |
| `EdgeModeIgnored` | A vector format that cannot express aliased edges. |
| `RasterFallback` | A vector format drew something as a bitmap. |
| `BoxNotDefined` | The page has no content or bleed box, so the whole page was rendered. |
| `ElementSkipped` | An element cannot be drawn (a transform that cannot be inverted, a number that is not finite). |
| `GlyphsNotDrawn` | Text rendering is switched off (`RenderText = false`). |
| `TextWrittenAsOutlines` | With `TextAsText`: a glyph run could not be written as text (the message says why) and was written as outlines. |

## How close it is

Measured against MuPDF on the committed test pages, fewer than 1% of the pixels of paths and text differ, and the ink of text lines lies within a pixel of MuPDF's. Text is filled as outlines without hinting, so its edges differ slightly from a renderer that hints.

See the [rendering examples](../examples/Rendering.md).
