# DRIT.Xps Corpus

Baseline sample corpus for XPS read/write and validation scenarios.

## Layout
- minimal
- multi-document
- fixedpage-edge
- unknown-parts
- malformed
- rendering (pages made by `DRIT.Xps.Rendering.UnitTests`: `SyntheticCorpus`; three with paths only, two with text and two with images (made from formulas by the encoders of `DRIT.Drawing`), one with 25 gradients, a stroke, a circle and text, and one with 24 cells of group opacity, opacity masks, visual brushes and aliased edges over a striped backdrop, set in `XpsTestSans`, which is Lato Regular
  reduced to ASCII and renamed under the SIL Open Font License, see `test/DRIT.Xps.Rendering.UnitTests/Fonts/Lato-OFL.txt`; they are what the comparison with
  MuPDF in `tools/rendering` measures)

Each sample directory contains:
- one .xps package
- one .snapshot.json metadata expectation file
