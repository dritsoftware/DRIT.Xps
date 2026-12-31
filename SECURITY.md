# Security Policy

## Reporting a Vulnerability

If you discover a security vulnerability in DRIT.Xps, please report it responsibly:

1. **Do not** open a public issue.
2. Email **security@dritsoftware.com** with a description of the vulnerability and, if possible, a file or a few lines of code that show it.
3. You will receive an acknowledgment within 48 hours.

We ask that you give us a reasonable window to investigate and publish a fix before disclosing the issue publicly.

## Scope

DRIT.Xps reads files that it does not control. The following are in scope:

- A package or a part that makes the reader hang, crash the process (for example by stack overflow), or use memory or time out of proportion to the size of the file: decompression bombs, deeply nested markup, malformed path data, a very large number of parts.
- XML external entity (XXE) or other injection through a DTD or an entity in any XML part of a package.
- A part name or relationship target that makes the reader or the writer touch anything outside the package (path traversal in a part name, a relationship target that climbs out of the package).
- A reader or writer that gives a different answer from the standard in a way that matters for security (for example a signature that is carried into a package it no longer signs).
- A page that makes the renderer (`DRIT.Xps.Rendering`) hang, crash or use memory or time out of proportion to the size of the file and the size of the image that was asked for.

The following are out of scope:

- Anything that needs the attacker to control the machine, the process or the options the application passes (the size and count limits in `XpsReadOptions` are the application's to set).
- The verification of digital signatures: DRIT.Xps does not verify them (see the README), and a package that is signed is refused for rewriting unless `AllowSignedPackageRewrite` is set.
- Vulnerabilities in the .NET runtime. The package dependencies are `DRIT.Drawing` (used only by the rendering code in `DRIT.Xps.Rendering`; an architecture test keeps the reader and writer free of it) and `System.Memory` (on `netstandard2.0`); the build fails on a known vulnerability in a dependency.

## What the reader does with untrusted input

- A document type declaration (DTD) in any XML part is refused, and nothing external is resolved.
- Element nesting deeper than 256 levels is refused.
- Sizes are counted on the bytes actually inflated, not on what the archive declares: at most 10,000 parts, 128 MB per part and 256 MB in total by default (`XpsReadOptions`).
- Malformed abbreviated geometry is reported and skipped; it cannot stall the parser.

## What the renderer does with untrusted input

- The image size is checked against `XpsImageSaveOptions.MaxPixels` (100 megapixels by default) before any memory is allocated.
- A coordinate or a transform beyond 1e9, or a transform that cannot be inverted, makes the element be skipped and reported in `XpsRenderDiagnostics`.
- A dash pattern that would produce more than 200,000 dashes on one path, or whose period is below a twentieth of a pixel, is drawn as a solid stroke.
- Element nesting is limited to 256 levels, as in the reader, and rendering observes a `CancellationToken` between elements.
- Fonts come from the package and are parsed by `DRIT.Drawing`. A font that cannot be read is reported once (and remembered, so a thousand runs do not retry it)
  and its runs are left out; there is no fallback to installed fonts. The decoded fonts are kept per renderer up to 256 MB of font files, then the cache is
  emptied. A glyph id the font does not have is left out; a run with more than 200,000 glyphs is cut there and reported; a glyph position beyond 1e9 skips the run.
- Images are decoded by `DRIT.Drawing` with its decode limits set to 64 megapixels, 30,000 pixels on a side and 512 MB decoded: a PNG that claims 100,000 x 100,000 pixels is refused
  before anything is allocated, and reported once (a failed image is remembered). The decoded images are kept up to 512 MB, then the cache is emptied. A tile (viewport) of any size, from
  a billionth of a unit to a thousand million, costs the same: nothing is built per tile. A shape filled with an image is worked on in bands of at most two million pixels, so memory
  stays fixed however large the shape is.
- Gradients cost a table of 4,096 colours per brush (made once, from the stops: tens of thousands of stops are sorted in well under a second) and a few multiplications per pixel; no
  coordinate or radius makes the work grow, and a degenerate brush (no stops, a radius of 0, start and end the same, a transform that cannot be inverted) is drawn as one colour or not at all.
- Layers (the opacity of a group, opacity masks) are off-screen bitmaps of the size of the element's bounds cut to the clip, so a small group on a big page is small. A page may have 16 layers
  open at once and 128 million layer pixels in total (compositing alone costs about a second per 10 million pixels, and what is drawn into them more); a layer beyond that is not made and the opacity is applied to each element of the
  group instead (`OpacityApproximated`, once per page). An opacity mask is rendered over the area of its layer, and one that would cover more than 64 million pixels is left out
  (`OpacityMaskNotDrawn`). A group whose clip leaves nothing is not drawn at all.
- A visual brush is drawn into a tile bitmap of at most 4,096 pixels on a side and 16 million pixels (a larger tile is drawn smaller, `BrushApproximated`); up to eight tile bitmaps are kept
  per page (128 MB). Visual brushes may be nested eight deep, and a visual that reaches its own brush is not drawn (`BrushNotDrawn`); on a vector target at most 256 tiles are replayed, more are one bitmap.
- A vector image is a recording that is written at the end: its canvas is limited by `MaxPixels` like a bitmap (an EMF is written on a canvas of 600 dpi, which is a number of coordinates, not of pixels, and a page
  that would not fit 16-bit coordinates there is written coarser). What a format cannot express is a bitmap of the part that needs it at `RasterFallbackDpi` (1 to 1,200), drawn in bands of at most two million pixels like
  every image brush, so the memory of a fallback is bounded by the same rules; a layer in an EMF is rasterized by the drawing library at most 64 megapixels at a time. A WMF is limited to 30,000 units a side (16-bit coordinates), a part of it that is a bitmap is at most 32 megapixels, and the page is replayed behind such a part at most 4 million commands in all (then the paper is the backdrop). A tiled brush on a vector target is replayed up to 256 tiles, then it is a bitmap.
- What the renderer cannot draw is reported, never drawn wrongly without a word.

## Supported Versions

Only the latest release on the `main` branch receives security fixes.
