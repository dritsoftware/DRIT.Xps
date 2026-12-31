# Rendering comparison tools

Measures how far our page rendering is from an independent renderer, and stops it from getting worse. Part of the rendering plan (section 7, level B), which is not published.

| File | What it is |
|---|---|
| `run-baseline.ps1` | the one command: builds the probe, renders the corpus with our renderer, runs `compare.py`, checks (or with `-Update` rewrites) the baseline |
| `compare.py` | renders the same pages with MuPDF (PyMuPDF), computes the metrics, writes a report, applies the ratchet. `python compare.py selftest` tests the tool itself |
| `baseline/rendering-baseline.tsv` | the committed numbers for `test/corpus` and `test/corpus-real` (files that may be redistributed) |
| `baseline/rendering-baseline-review.tsv` | the numbers for the review corpus: files of other producers (a commercial converter, Excel's XPS printer, a Windows OpenXPS print) that are **not** in the repository |

## Run

Needs Python 3 with `pymupdf`, `numpy` and `pillow`, and the .NET 8 SDK.

```
pwsh tools/rendering/run-baseline.ps1                              # check the committed corpus against its baseline
pwsh tools/rendering/run-baseline.ps1 -ReviewCorpus D:\xps         # and the review corpus (or set XPS_REVIEW_CORPUS)
pwsh tools/rendering/run-baseline.ps1 -Update                      # accept the current numbers (review the diff of the tsv)
```

The images and the full report (`report.tsv`) go to `%TEMP%\xps-rendering` (`-Out` changes it).

## Metrics

Per page, at the pixel size our renderer produced (800 pixels wide by default):

- `mae`: mean absolute difference over R, G and B (0 to 255).
- `diff_pct`: the share of pixels that still differ by more than 48 levels in some channel after a 1-pixel tolerance (a pixel is equal when a pixel of its
  3 x 3 neighbourhood in the other image is equal within 48 levels), measured in both directions, the larger share kept. This is the number the ratchet uses.
- `ink_ref`, `ink_ours`: the share of non-white pixels in MuPDF's image and in ours. **Read `diff_pct` together with `ink_ref`:** a page with little ink is
  "close" to a white page, which is why the baseline of the phase-0 stub (a white page) is low for sparse pages and high for the review corpus.

## Ink boxes (text)

`inkboxes.py` checks where the text is, not only how many pixels differ: for every text line MuPDF finds, it takes the bounding box of the dark pixels inside the
line's window in both images and compares left, top, right and bottom (default tolerance 1 pixel). Render at the width you want to measure at (1240 pixels is 150 dpi for
A4) and give it the manifest of that render:

```
dotnet tools/probes/Probe/bin/Release/net8.0/Probe.dll scn render %TEMP%\xps-150 1240 <corpus folder>
python -I tools/rendering/inkboxes.py --manifest %TEMP%\xps-150\manifest.tsv --width 1240
```

On the review corpus 483 of 496 lines are within a pixel and none is off by more than 2. The other 13: 6 are lines of `02_email-print` whose top and bottom differ by 2 pixels (hinting), 6 are one-digit axis
labels where the anti-aliased edge of a small glyph crosses the "dark" threshold, and 1 is a one-pixel speck. (This check found a real defect: text whose `Indices` stop before the text does, as Office writes
`;;,95` for `is html `, lost the characters after the last entry: 12 lines had no ink. Another set of lines, `Asia Pacific` in the charts written by `DRIT.Spreadsheet`, reads `Pacificc` in WPF,
MuPDF and here alike: the producer wrote the ligature glyph `fi` without a cluster mapping, so the second `i` is still in the text when the indices end.)

## The WPF oracle

`ProbeWpf` (Windows only, net8.0-windows, not part of any build) renders a page through WPF's own document paginator: `dotnet build tools/rendering/ProbeWpf/ProbeWpf.csproj -c Release`,
then `dotnet tools/rendering/ProbeWpf/bin/Release/net8.0-windows/ProbeWpf.dll <file.xps> <out-folder> <pixel-width> [page ...]`. It is the third opinion when MuPDF and our renderer
differ: for the placement of glyphs in right-to-left runs whose advance differs from the glyph's own, WPF and MuPDF agree to the pixel and the renderer follows them.
The two text pages of the corpus differ from WPF in 0.52% and 0.60% of their pixels; the image pages in 2.4% (`images-basic`, where WPF and MuPDF differ from each other by 2.6%) and 3.7%
(`images-tiles`). For images WPF decided two things: images are enlarged with bilinear interpolation (MuPDF and WPF agree to the digit), and the interpolation of a tile that is the whole
image wraps around at the tile's edge (WPF; MuPDF clamps), which is what the renderer does: on the tiled regions of `images-tiles` it differs from WPF in 0.16% to 1.7% and from MuPDF in 1% to 7%.

For gradients WPF is the better oracle: on `gradients` the renderer differs from WPF in 0.8% of the pixels (every one of the 25 cells within 2.3%, the floor being the edge of each cell) and from MuPDF in 5.6%.
MuPDF ignores `ScRgbLinearInterpolation` (it blends in sRGB: 55% of that cell differs) and draws a radial gradient whose origin is on the ellipse (13%), outside it (a cone, 64%) or that repeats around an
off-centre origin (60%) differently from WPF and from the formulas of section 18.3; everywhere else the three agree to within the edge anti-aliasing. Colours that name a profile differ between MuPDF
and WPF by about as much as either differs from the renderer, which does not apply profiles (see the plan, phase 4).

For compositing (`compositing`: 24 cells over a striped backdrop) WPF is the oracle and MuPDF is not: WPF's group opacity, opacity masks (linear, radial, image, visual brush, masks of masks, a mask in a rotated
canvas) and aliased edges match the renderer to the level (0.19% of the pixels of the whole page differ, mean difference 1.2 of 255; the cells with group opacity and masks to 0.0 to 1.2 levels), while MuPDF
applies the opacity of a group to each of its elements (so an overlap is darker: 2.9 to 10 levels of difference in those cells) and leaves seams between the tiles of a rotated visual brush. **`ProbeWpf` lays out the
visuals of visual brushes before it draws** (a visual that a `VisualBrush` holds is not in a tree that WPF has laid out, and WPF draws nothing for it otherwise). The tiled visual brushes (plain, flipped, rotated, nested) differ from WPF by 4.3 to 8.5 levels, the other visual-brush cells by 0.1 to 1.8;
from MuPDF the visual-brush cells differ by 0.6 to 21: the tile is exactly what the page would show drawn directly (pixel for pixel), the rest is the anti-aliasing of the drawing library (see the plan, phase 6: its rasterizer
places the edge of a curved shape a quarter of a pixel to the right of where WPF and MuPDF place it).

## The oracles for vector output

`docfx_project/handbook/VECTOR_OUTPUT.md` has the numbers. SVG is checked in a browser: headless Edge or Chrome draws the `.svg` through an `<img>` and the screenshot is compared with the PNG (the test `Svg_DrawnByABrowser_IsTheDirectRendering`
runs where `DRIT_SVG_BROWSER` or a default install path finds one, and is inconclusive elsewhere). EMF is checked in GDI+: `ProbeGdi` (Windows only, `dotnet build tools/rendering/ProbeGdi/ProbeGdi.csproj -c Release`, then
`dotnet tools/rendering/ProbeGdi/bin/Release/net8.0-windows/ProbeGdi.dll file.emf out.png <width> <height>`) plays a metafile with `System.Drawing`'s own player. Its other modes were what found the EMF+ defects:
`--enum file.emf` lists the records that GDI+ enumerates (it stops where it cannot read one), `--record out.emf` and `--recordclip out.emf` write a metafile with GDI+ itself, to compare record by record with ours.
**GDI+ plays the EMF+ records of a dual metafile and skips the classic ones** (except after a `GetDC` record), which is why the renderer writes classic EMF only.
A WMF is played by GDI+ the same way (`file.wmf` needs its placeable header). Two more modes were what found the WMF defects: `--recordwmf out.wmf` has **GDI** write a WMF (`CreateMetaFile`: a clip region
of two parts, a polygon, a DIB) to read its records byte by byte, and `--gdiplay file.wmf out.png <width> <height>` plays a WMF with GDI's own `PlayMetaFile`, to tell a defect of the file from one of GDI+
(both read the region object of a WMF in device pixels, ignoring the scale of the metafile).

## Ratchet

A page may get worse than its baseline by at most 0.5 percentage points of `diff_pct`; a page that has a baseline and now has an error (no image, wrong
size) fails too. A page that is not in the baseline is reported as new. The thresholds (`THRESHOLD`, `RATCHET_POINTS`) are proposals from the plan, to be
calibrated while the renderer grows; changing one is a deliberate commit.

## What the oracle can and cannot do

- **MuPDF reads XPS 1.0 only.** Given an OpenXPS package it opens the zip as a comic-book archive of its images (`metadata.format` says `zip`) and
  silently renders the thumbnails. `compare.py` therefore renames the OpenXPS namespaces and relationship types to their XPS 1.0 names in memory before
  handing the package to MuPDF (OpenXPS is the same markup in other namespaces), and refuses any file that MuPDF does not open as XPS. No DRIT code is
  involved in that step.
- The `render` scenario of the probe (`tools/probes`) renders the corpus through the public API. The baselines were first written in phase 0 (a white
  page, the **starting distance**) and are rewritten as each phase lands; the diff of the tsv shows what the phase moved.
- Files that our reader refuses (a file that is not a zip, a converter's sequence without a namespace) have no row: they are listed as errors in the run
  and are not part of the baseline.
