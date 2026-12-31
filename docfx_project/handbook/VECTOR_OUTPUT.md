# Vector output: SVG, EMF and WMF

`XpsImageSaveFormat.Svg`, `XpsImageSaveFormat.Emf` and `XpsImageSaveFormat.Wmf` write a page as drawing commands instead of pixels. The drawing pass is the one that draws a bitmap (it draws on a recording
`Graphics` of `DRIT.Drawing`, `SvgImage.CreateGraphics()`, and the recording is written), so a feature is drawn once and every format gets it. What a format cannot express is drawn into a
bitmap of `XpsImageSaveOptions.RasterFallbackDpi` (default 150) pixels per inch and reported to `XpsRenderDiagnostics` as `RasterFallback` with what it was and why; a feature is never
left out silently.

```csharp
package.Save("page.svg", new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 1200, RasterFallbackDpi = 200 });
package.Save("page.emf", new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Diagnostics = diagnostics });
package.Save("page.wmf", new XpsImageSaveOptions(XpsImageSaveFormat.Wmf));
```

- **SVG** has the size that `Width`/`Height`/`Dpi` give (a canvas of that many units, `viewBox` the same).
- **EMF** has whole-number coordinates, so it is written on a canvas of 600 dpi whatever `Width` says (a page whose size would not fit 16-bit coordinates at that resolution is written
  coarser), and its header has the physical size of the page. The records are classic EMF (no EMF+): GDI, GDI+ and everything that plays EMF play them.
- **WMF** is a placeable metafile (the header has the size of the page) with 16-bit whole-number coordinates, so it is written on a canvas of 600 dpi like an EMF, and coarser
  when the page would not fit 30,000 units. It is the smallest common denominator of the three: no curves, no world transform, **no alpha**, no gradients, no groups. Paths, strokes
  and text outlines are opaque polygons; a rectangle clip is one `META_INTERSECTCLIPRECT`; an opaque image that is only scaled or mirrored is one `META_STRETCHDIB` of 24 bit pixels.
  Everything else is a bitmap drawn **over the page as it is so far** (see below), and the diagnostics say how many.

## What each format expresses (the survey)

Every drawing call of the renderer was tried on both writers and the result looked at in a program that is not ours (a browser for SVG, GDI+ for EMF); what was wrong was fixed in
`DRIT.Drawing` where it was a bug of the writer, and what a format cannot do is a fallback. "Native" means it stays vector.

| Feature | SVG | EMF | WMF |
|---|---|---|---|
| Paths: fill rules, curves, arcs | native `<path>` | native path records | polygons (curves flattened to 0.2 unit), alternate or winding fill |
| Strokes: width, joins, miter limit, flat caps, dashes | native (`stroke-*`) | native: a geometric pen with the ends and joins that were asked for (a plain `CreatePen` makes round ones) | the outline of the stroke as a polygon, filled with the winding rule (a WMF pen has no ends or joins of its own) |
| Strokes: round, square and triangle caps | native | the outline of the stroke as a filled polygon (winding rule) | the same |
| Clips: any shape | native `<clipPath>` of the path | native `EMR_SELECTCLIPPATH` | a rectangle: `META_INTERSECTCLIPRECT`. Any other shape: the shapes under it are intersected with it (exact pixel spans of each row) and written as the polygons of the result; a bitmap under it is drawn with the clip |
| Clips inside clips | a chain of `<clipPath>`s, each naming the next (SVG defines that as their intersection) | `RGN_COPY`, then `RGN_AND` for each | the intersection, as above |
| Text | outlines as paths (hinting is not drawn); with `TextAsText` a `<text>` for every run that can be one (the spacing of the page as `<tspan x>` positions) | outlines as polygons; with `TextAsText` a text record with the font name for every run whose font is installed on the writing machine under its own name with the same glyph widths (upright, left-to-right text; a run that the page spaces apart becomes one string per word), outlines for the rest | outlines as polygons; with `TextAsText` a `META_EXTTEXTOUT` with the character advances, for the runs of single-byte characters that are not rotated (the rest stays outlines) |
| Image brush, placed once or at most 256 times (tiles, mirrored tiles) | native `<image>` with clip and transform per tile | native: one `EMR_STRETCHDIBITS` (`EMR_ALPHABLEND` for an image with alpha) per tile | one `META_STRETCHDIB` per tile; an image with alpha or under a rotation is a **bitmap** over the page |
| Image brush, tiled: a pattern of whole pixels of the image | native `<pattern>` (the image once, however often it repeats; mirrored tiles are one mirrored tile) | per tile, as above, up to 256 tiles, then **bitmap** | per tile, as above |
| Linear gradient: spread methods, alpha stops, any number of stops | native `<linearGradient>`; blended in scRGB: 15 stops inside each segment | **solid bands**: strips across the axis (up to 256 to a period), each filled under the clip of the shape; a **bitmap** for transparent stops or more than 32 repeats (the gradient records of GDI and GDI+ differ from each other and from the standard) | the same bands, **when the shape is a rectangle** (the clip is a rectangle); a **bitmap** otherwise |
| Radial gradient, origin inside the ellipse | native `<radialGradient>` with `fx`, `fy`, ellipse by `gradientTransform` | **solid discs**, the outer one first, when the origin is the centre; a **bitmap** when it is not | **bitmap** (discs under a rectangle clip would be a rectangle for each row) |
| Radial gradient, origin on or outside the ellipse (a cone) | **bitmap** (SVG moves the origin into the circle) | **bitmap** | **bitmap** |
| Group opacity (a canvas, a path with fill and stroke) | native `<g opacity>` | one image of the group (`EMR_ALPHABLEND`), at `RasterFallbackDpi`; a group that changes nothing stays vector | one opaque image of the group over the page; a group that changes nothing stays vector |
| Opacity mask: gradient, or a tiled image whose brush has no opacity | native `<mask>` of the brush's alpha | one image | one opaque image |
| Opacity mask: a visual, an image that is not tiled, a brush with its own opacity | the mask is a **bitmap** inside the `<mask>` | one image | one opaque image |
| Visual brush, at most 256 tiles | native: the visual drawn again for each tile inside a clip | the same | the same |
| Visual brush, more tiles | **bitmap** of the tile, tiled as an image | **bitmap** | **bitmap** |
| Translucent colour (fill, stroke or text, alpha below 255) | native (`fill-opacity`) | an **image with alpha** of the shape (`EMR_ALPHABLEND`), drawn with the clip of the element: a classic EMF has no alpha in its brushes and pens, and the colour mixed with white would be wrong wherever something is under it | a **bitmap** of the shape over the page |
| Aliased edges (`RenderOptions.EdgeMode`) | native: `shape-rendering="crispEdges"` on the element | not expressed: the player decides (`EdgeModeIgnored`) | not expressed: the player decides (`EdgeModeIgnored`) |

A **bitmap** is an `<image>` (SVG), an `EMR_STRETCHDIBITS`/`EMR_ALPHABLEND` (EMF) or a `META_STRETCHDIB` (WMF) at `RasterFallbackDpi`, the size of the part and not of the page, drawn with the clip of the element.

**What a bitmap in a WMF is.** A WMF cannot blend, so a bitmap in it is not the part alone but the part **drawn over what is already on the page** (the earlier commands of the drawing
are replayed into the bitmap first, on white paper), written as an opaque image: a translucent shape over a red one has the colour of both where they overlap, a group with 50% opacity over a
background is that background with the group on it. The cost is that such a bitmap hides the vector under it in an editor, and a page with many translucent parts replays its commands for
each of them (the replay stops after 4 million commands in all and the paper is the backdrop from then on). An image that has alpha or is not only scaled or mirrored keeps the
resolution of its pixels when it is drawn like this (the bitmap is as fine as the image, not as fine as `RasterFallbackDpi`).

## How close the output is to the direct rendering

At 400 pixels wide, the share of pixels that differ from the PNG by more than 48 levels after a one pixel tolerance (the measure of `tools/rendering/compare.py`):

| Page | SVG in a browser (Edge) | SVG drawn again by `DRIT.Drawing` | EMF in GDI+ | EMF drawn again by `DRIT.Drawing` | WMF in GDI+ | bitmaps SVG / EMF |
|---|---|---|---|---|---|---|
| paths-fills | 0.03% | 0.89% | 3.2% | 3.8% | 0.88% | 0 / 0 |
| paths-strokes | 0.51% | 2.8% | 2.5% | 6.9% | 1.96% | 0 / 0 |
| paths-clips-transforms | 0.11% | 0.63% | 0.65% | 0.75% | 0.63% | 0 / 0 |
| text-latin | 0.42% | 3.4% | 3.5% | 3.8% | 3.09% | 0 / 0 |
| text-direction-style | 0.47% | 2.6% | 2.6% | 2.6% | 2.55% | 0 / 0 |
| images-basic | 0.15% | 3.8% | 1.4% | (11%) | 1.01% | 0 / 0 |
| images-tiles | 2.9% | 12.9% | 3.7% | (12%) | 2.56% | 0 / 2 |
| gradients | 1.4% | 2.5% | 2.3% | 2.3% | 1.78% | 2 / 8 |
| compositing | 0.64% | 5.1% | 5.4% | (32%) | 1.01% | 2 / 4 |

The browser and GDI+ are the measure; a few percent against GDI+ is the difference between two anti-aliasing rasterizers (text and curves). The numbers of `DRIT.Drawing` drawing its own output
again are a check that nothing is lost: its reader draws a pattern with the nearest pixel, its player has no `EMR_ALPHABLEND` for some of the nested cases (the numbers in brackets).
A WMF is closer to the direct rendering than an EMF here because what an EMF leaves to the player (alpha, groups) is already in the pixels of a WMF; the price is that those parts are bitmaps.
The tests (`VectorOutputTests`, `WmfOutputTests`) hold the SVG pages to a browser and the EMF and WMF pages to GDI+ when they are installed (a browser: `DRIT_SVG_BROWSER` names one; GDI+: build `tools/rendering/ProbeGdi`),
and to the drawing library's own player everywhere.

## Size

A page of 3,000 shapes with a fill and a stroke (6,000 elements): SVG 606 KB, EMF 942 KB, WMF about 1 MB. A bitmap fallback costs its pixels (an EMF stores a bitmap as an uncompressed DIB; an SVG as PNG):
the gradient page (28 gradients) is 34 KB as SVG, 1.5 MB as EMF and 1.0 MB as WMF; when every gradient was a bitmap it was 4 MB as EMF at 150 dpi and 3 MB as WMF. What is left is the bitmaps of the gradients that cannot be bands.

## The WMF writer, and what GDI does with a WMF

`DRIT.Drawing` had no writer from a recorded scene to a WMF (`SvgImage.Save(..., ImageFormat.Wmf)` refused it, and the `WmfDrawingContext` in the library was a stub that nothing used).
It has one now: `WmfBuilder` (records as bytes, the object table), `WmfDrawingContext` (what to write for what is drawn) and `WmfRegionScanner` (exact spans of a clip). What was found with
GDI and GDI+ as the players (`tools/rendering/ProbeGdi`: `--recordwmf` has GDI itself write a WMF, `--gdiplay` plays one with `PlayMetaFile`):

- **A region object of a WMF is read in device pixels** by both GDI (`PlayMetaFile`) and GDI+, whatever the window and viewport say: a clip written as `META_CREATEREGION` clips at the wrong
  place whenever the file is not played at its own size, which is nearly always. So the writer has none: a rectangle clip is `META_INTERSECTCLIPRECT` (which is scaled correctly), and the
  shapes under any other clip are intersected with it by the writer.
- GDI writes a clip region as `META_SELECTOBJECT` of the region object (not `META_SELECTCLIPREGION`), with a size field two bytes larger than the object.
- `META_STRETCHDIB` has a 16-bit `ColorUsage` after the raster operation; the `META_STRETCHDIB` record class of the library (which is only used to read) does not have it.
- A `RestoreDC` also drops the selected pen and brush and the fill mode: the writer saves the state once with nothing selected and goes back to it to change a clip.
- The commands of a scene kept the token of their last replay (`SaveStateCommand.LastToken`), so a scene could not be replayed inside its own replay and the first replay restored nothing. The tokens belong to the replay now (`ReplayState`).

## Gradients as bands

An EMF and a WMF have no gradient that can be relied on, so a gradient used to be a bitmap. It is **solid bands** now where they can express it (`Gradients/GradientBands.cs`): the colours are those of the
brush that the SVG output uses (all stops of the pre-processing, scRGB blending, spread methods), sampled at the middle of each band; the bands are as many as the colours change by (two levels of a channel each
at most, 256 to a period), each a little longer than its share so that no seam shows between anti-aliased edges. The renderer saves the state, sets the shape of the element as the clip, fills the bands, and
restores: an EMF keeps the clip as `EMR_SELECTCLIPPATH` and the bands as polygons, a WMF clips to the rectangle (which is why a WMF only has them under a rectangle: the shape of any other clip is applied
by intersecting each band with it, which for a gradient would be a rectangle for each row). What stays a bitmap, and says so (`RasterFallback`): stops with alpha, a radial gradient whose focus is away from the
centre, a cone, a gradient that repeats more than 32 times over the shape, and in a WMF everything that is not a linear gradient in a rectangle.

## What was fixed in `DRIT.Drawing` on the way

The survey found these in the writers and the reader of the library, all by looking at output in a real renderer; each has tests in `DRIT.Drawing.Tests`.

- **SVG clips** were written as the scan lines of the region (a stack of one-pixel rectangles: jagged, large, and slow to make); they are the geometry now. The SVG reader read a `<clipPath>` as degenerate lines (nothing was
  ever clipped); it reads the shapes, `clip-rule`, `transform` and a `clip-path` on the clip path itself. A group's `clip-path` was inherited by its children, which under their own transform applied it a second time, moved.
- **SVG gradients and patterns**: the spread `reflect` was written as `repeat`; a radial gradient lost all but two stops, its spread and its focus (and the focus was not in units of the radius); two textures of one image with different transforms shared one
  pattern; the reader read no `<pattern>`.
- **`DrawImage` ignored the world transform** of a bitmap `Graphics` (an image in a transformed group of an SVG came out untransformed).
- **EMF+ records had a `DataSize` that was not padded**, which makes GDI+ stop reading the metafile at that record (every image object whose PNG is not a multiple of four bytes); a **path region** had no length of its path; a region's node count was wrong for trees.
- **EMF clips** were their bounding rectangle (a path clip is `EMR_SELECTCLIPPATH` now, written with the identity world transform); an infinite clip was never reset in a classic EMF.
- **EMF images with alpha** were copied (`StretchDIBits`), which paints the colour of transparent pixels; they are an alpha blend (with the identity as the source transform, without which GDI draws nothing).
- **EMF pens**: `CreatePen` always made round ends and joins; flat ends and the dash cap are right now; the outline of a stroke with round or square caps was filled with the alternate rule (white holes where the cap overlaps the body).
- **EMF device context**: after `RestoreDC` the writer believed the pen and brush it had selected were still selected, so the next shape of the same colour was drawn with the default (white) brush. Every element of a page restores the context.
- The player of the library plays `EMR_EXTCREATEPEN`, `EMR_SELECTCLIPPATH` and `EMR_EXTSELECTCLIPRGN` (it skipped them).

## Not done

- A WMF has no pen, dash or hatch of its own here (all are polygons), no text (outlines), and its images are uncompressed (24 bit): a photograph is 3 bytes a pixel.
- Image and gradient brushes inside a visual brush's tile on a vector target are drawn by the same rules, one level down (a tile that is a bitmap holds its gradients as pixels).
- An EMF with EMF+ records (`XpsImageSaveOptions.EmfPlus`, `EmfOutputMode.EmfPlusDual` of the library) is **off by default and not recommended**. Checked with GDI+ as the oracle (2026-12-23) the writer had three defects: a clip path was not applied, a picture drawn under a world transform had its shapes drawn
  twice (the EMF+ record and the classic record after a `GetDC` record), and a translucent stroke lost its alpha. The first two are fixed in the plain dual mode of `EmfRecordMapper` (no `GetDC` records, clips under the
  identity world, the way GDI+ writes brushes and gradients); on the corpus round trip the result is still behind the classic EMF (median 1.76 % against 1.95 %, 90th percentile 14.8 % against 10.6 %, 299 files worse) and
  `DRIT.Drawing` does not finish 19 of the files in 120 s. A colour with alpha stays an image in the default mode (see the table).
