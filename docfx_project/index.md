# DRIT.Xps Documentation

DRIT.Xps is a managed .NET library for reading, writing and rendering XPS (XML Paper Specification) and OpenXPS packages. It has no native dependencies and targets `netstandard2.0` and `net8.0`.

## Start here

- [Examples](examples/index.md): read, edit, validate and render packages
- [API reference](api-landing/index.md)
- [DRIT.Xps product page](/drit-xps/)
- [DR-IT documentation index](/docs/index.html)

## Installation

```powershell
dotnet add package DRIT.Xps
```

## Capabilities

- **Lossless round trips:** parts, relationships, content types, the XML of the sequence and the documents, and the bytes of every page you did not change are kept.
- **Untrusted files:** DTDs are refused, nesting is bounded, and part counts and sizes are limited on the bytes actually inflated.
- **Rendering:** pages are drawn with [DRIT.Drawing](https://www.nuget.org/packages/DRIT.Drawing) to PNG, JPEG, TIFF, BMP and GIF, and to SVG, EMF and WMF; what could not be drawn is reported.
- **Metafiles:** `XpsMetafileImporter` converts EMF, EMF+ and WMF files to XPS (experimental); see [Metafiles](handbook/metafiles.md).
- **Validation and conformance:** `XpsValidator`, and a test corpus judged by the Windows SDK's `isXPS`.

**Pre-release.** The typed graphics layer is experimental and the public API is not frozen before 1.0.
