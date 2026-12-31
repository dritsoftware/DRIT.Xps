# DRIT.Xps

A managed .NET library for reading, writing and rendering XPS (XML Paper Specification) and OpenXPS packages.

- **Reads and writes packages without loss.** What the library does not interpret (parts, relationships, content types, the XML of the sequence and the documents, the bytes of a page that you did not change) is written back as it was.
- **Reads untrusted files within limits.** No DTDs, bounded nesting, and size limits counted on the bytes actually inflated.
- **Renders pages** to PNG, JPEG, TIFF, BMP and GIF, and to SVG, EMF and WMF as vector output, with [DRIT.Drawing](https://www.nuget.org/packages/DRIT.Drawing).
- **Converts metafiles** (EMF, EMF+ and WMF) to XPS with shapes, clips, gradients, images and embedded-font text (experimental, `XpsMetafileImporter`).
- Pure managed code for `netstandard2.0` and `net8.0`. The only dependencies are `DRIT.Drawing` and, on `netstandard2.0`, `System.Memory`.

**Status: pre-release.** The package model is checked against a corpus of 35 real files (Excel, other converters, Apache POI and others): no package that the Windows SDK's `isXPS` validator accepts fails it after a read and a write. The typed graphics layer is **experimental** (see [The graphics layer](#the-graphics-layer)), and the public API is not frozen before 1.0.

## Install

```
dotnet add package DRIT.Xps
```

## Getting started

```csharp
using DRIT.Xps.Model;

var package = XpsPackage.Load("in.xps");                 // or Load(stream); OpenXPS (.oxps) is read the same way
foreach (var page in package.Documents[0].Pages)
{
    Console.WriteLine($"{page.Width} x {page.Height} ({page.Language})");
}

package.Documents[0].Pages.RemoveAt(0);                  // edit the model
package.Save("out.xps");                                 // or Save(stream)
```

`XpsPackage` is the root of the model. It is not `System.Windows.Xps.Packaging.XpsDocument`, so a WPF project can use both. `XpsPackageReader` and `XpsPackageWriter` are what `Load` and `Save` call; use them when you need options (`XpsReadOptions`, `XpsWriteOptions`).

## Rendering pages

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");                                        // XPS or OpenXPS
package.Save("page1.png", new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 1200 });   // one page, 1200 pixels wide

using var renderer = new XpsRenderer(package);                                  // for several pages, or to draw into your own surface
for (var i = 0; i < renderer.PageCount; i++)
{
    var diagnostics = new XpsRenderDiagnostics();
    var bytes = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Jpeg) { PageIndex = i, Dpi = 150, Width = 0, Diagnostics = diagnostics });
    foreach (var entry in diagnostics.Items) Console.WriteLine(entry);           // what was not drawn
}
```

The option names follow `ImageSaveOptions` of `DRIT.Pdf`:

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

`XpsRenderer.Render` draws a page into a `Graphics` that you own.

### What is drawn

- **Paths**: fills and strokes with solid sRGB and scRGB colours and alpha, fill rules, caps, joins and miter limits, dashes, hairlines; arcs and Bézier curves; clips of any shape; transforms and nested canvases.
- **Text**: glyph runs are drawn as outlines from the fonts embedded in the package (obfuscated `.odttf` parts; TrueType, and OpenType with TrueType or CFF outlines; font collections with `FontUri="...#n"`), placed by the rules of the standard (`Indices` with advances, offsets and clusters, right-to-left runs, sideways runs, bold and italic simulation). There is no fallback to installed fonts: a run whose font is missing or unreadable is reported (`FontUnavailable`) and left out.
- **Images**: image brushes fill and stroke any shape and text, with the viewbox and viewport, the tile modes `None`, `Tile`, `FlipX`, `FlipY` and `FlipXY`, the brush transform and the opacity. `DRIT.Drawing` decodes PNG, JPEG, TIFF, GIF, BMP and JPEG XR. An image that cannot be decoded (a damaged file, a size over the limits) is reported (`ImageUnavailable`) and its brush left out.
- **Gradients**: linear and radial gradient brushes (every spread method, the radial origin anywhere, the gradient transform, stops in any order or beyond 0 and 1, alpha in the stops, blending in sRGB or in linear scRGB) fill and stroke shapes and text, as section 18.3 of the standard describes.
- **Compositing**: the opacity of a canvas, of a path with a fill and a stroke, or of any element applies to the element as one object (where two parts of a group overlap, the overlap is not darker). Opacity masks with a solid, gradient, image or visual brush. Visual brushes (drawn once into a tile bitmap and tiled; on a vector target such as `SvgImage` they are replayed once per tile, up to 256 tiles). `RenderOptions.EdgeMode="Aliased"`.
- **Colours**: sRGB, scRGB (with the sRGB curve) and colours that name a profile (`ContextColor`). The profile is not applied: the colour space in its header decides how the channels are read (gray; RGB as sRGB; CMYK as a typical SWOP profile shows it), and `ColorApproximated` says so. A context colour can therefore differ from a colour-managed renderer.

### What is reported instead of dropped

`XpsRenderDiagnostics` lists what was not drawn or was approximated: the colour profile of an image (`ImageApproximated`), a visual brush that leads back to itself or is nested in more than eight others (`BrushNotDrawn`), and the layers of a page that has more of them than the limits allow (`OpacityApproximated`; see [SECURITY.md](SECURITY.md)).

### Vector output

`XpsImageSaveFormat.Svg`, `Emf` and `Wmf` write the page as drawing commands from the same drawing pass (paths, text as outlines, clips, images, gradients, groups with opacity and opacity masks in SVG). What a format cannot express is drawn as a bitmap at `RasterFallbackDpi` and reported (`RasterFallback`). `Wmf` writes a placeable WMF: opaque polygons, rectangle clips and 24-bit images; what needs alpha is a bitmap drawn over the page. What each format keeps as vector, and how close it is to the bitmap in a browser and in GDI+, is in [docfx_project/handbook/VECTOR_OUTPUT.md](docfx_project/handbook/VECTOR_OUTPUT.md).

### How close is it

Measured against MuPDF (`tools/rendering`) on the committed pages, fewer than 1% of the pixels of paths and text differ, and the ink of text lines lies within a pixel of MuPDF's. Text is filled as outlines without hinting, so its edges differ slightly from a renderer that hints.

## What it reads

- The package: root relationships, the fixed document sequence, the fixed documents and their pages, in XPS (namespace `http://schemas.microsoft.com/xps/2005/06`) and in OpenXPS (`http://schemas.openxps.org/oxps/v1.0`, `.oxps`).
- Every page as its **raw XML** (`XpsFixedPage.RawXml`) plus its size (`Width`, `Height`) and language (`Language`, `xml:lang`).
- Every part's relationships, and every other part's bytes and content type (`XpsPackage.UnknownParts`, `PartContentTypes`, `PartRelationships`; the relationships of the sequence, documents and pages are on those objects).
- Problems that do not stop the read, with the part they belong to, in `XpsPackage.Issues` (a missing page, a page that is not well-formed, a relationship to a part that is not there, an invalid part name).
- Pages as a typed graphics model (`XpsGraphicsReader`, experimental): canvases, paths with abbreviated or expanded geometry, glyph runs, solid (sRGB, scRGB and ICC `ContextColor`), gradient, image and visual brushes, and resource dictionaries, inline or held in another part.

**Not read:** OpenXPS pages in the graphics layer (the pages are carried and written back; the typed model reads the 2005 namespace only), and digital signatures are not verified.

## What it keeps

`XpsPackageWriter` writes the package from the model:

- the start part under the name it had, and one start relationship that points to it;
- every part with the content type and the relationships it was read with (`[Content_Types].xml` declares each XPS part type as a `Default`, and an `Override` for a part whose type differs from its extension's);
- the XML of the sequence and of the documents, with the page and document references brought in line with the model (the attributes and children of a `PageContent`, such as its size and link targets, stay with it);
- a page that was not changed, byte for byte (its encoding included); a changed `Width`, `Height` or `Language` is applied to the page's XML, a changed `RawXml` is written as UTF-8;
- a fixed entry time, `[Content_Types].xml` and `_rels/.rels` first, then the parts by name: two writes of the same model give the same bytes.

Part names that are not valid OPC part names, and two parts with the same name, make `Write` throw `InvalidDataException`. A digital signature cannot survive a rewrite: a signed package is refused unless `AllowSignedPackageRewrite` is set, and then the signature origin and the signature parts are not written.

## Reading untrusted files

XML read from a package is untrusted and is limited:

- a document type declaration (DTD) is refused (`InvalidDataException`), and nothing external is resolved;
- element nesting deeper than 256 levels is refused;
- sizes are counted on the bytes actually inflated: at most 10,000 parts (`XpsReadOptions.MaxPartCount`), 128 MB per part (`MaxPartBytes`) and 256 MB in total (`MaxUncompressedPackageBytes`);
- malformed abbreviated geometry is reported as an issue and skipped; it cannot hang the parser.

A package that cannot be read at all (no start part, a start part that is not a fixed document sequence, a damaged archive) throws `InvalidDataException`. With `XpsReadOptions.ThrowOnInvalidStructure` the problems that otherwise become `Issues` throw too; `ValidateRelationships` (default on) turns a relationship to a missing part into an issue.

`XpsPackageReader.Read(Stream)` never closes the stream it is given. `Read(string path)` opens the file read-only and releases it. A stream that cannot seek is copied into memory first. See [SECURITY.md](SECURITY.md) for the scope of the policy and how to report a vulnerability.

## The graphics layer

`XpsFixedPage` carries a page as its XML (`RawXml`), which is how a package is read and written without loss. The graphics layer (`XpsGraphicsReader`, `XpsGraphicsWriter` and `DRIT.Xps.Model.Graphics`) is **experimental** and is not connected to the page model. To change the content of a page, read it with the layer, change the visual tree, write it with `XpsGraphicsWriter` and put the text back into `RawXml`. The shape of these types may still change before 1.0.

The layer follows the standard, checked with the Windows SDK's `isXPS` (`ConformanceGateTests`; on the corpus every page that is read, mapped and written again is conformant):

- the brush units and the gradient mapping mode are required and always written (`Absolute`, the only value the schema has);
- `x:Key` uses the namespace of the standard, and a `ResourceDictionary` may be inline or a remote `Source` part;
- numbers follow the markup grammar (no `NaN`, `Infinity`, exponent in colours or white space) and are written so that they read back as the same number; colours may be `#RRGGBB`, `#AARRGGBB`, `sc#r,g,b`, `sc#a,r,g,b` and `ContextColor`;
- a `UnicodeString` that starts with `{` is written with the `{}` escape and read without it;
- `XpsGraphicsWriter.Validate` reports what cannot be written validly (a number that is not finite, a colour channel out of range, an enum value that is not a member, a node, brush or resource of a type the writer does not know) and what would be left out; `WriteFixedPage` throws `InvalidOperationException` for the errors instead of writing them;
- `Canvas.Uid` (`x:Uid`) is read, but is not part of the XPS schema and is not written.

## Known limitations

- The graphics layer is experimental and separate from the package model.
- A package whose producer left out the required-resource relationships of its pages is written back as it was: the library carries the relationships it finds and does not add missing ones.
- PrintTicket and vendor-specific extension parts are carried as bytes with their relationships and content types; they are not interpreted.
- Rendering has no colour management, uses only the fonts embedded in the package, and does not hint text.

## The public API

The public surface is small on purpose:

| Namespace | Holds |
|---|---|
| `DRIT.Xps.Model` | The package model (`XpsPackage`, documents, fixed pages). |
| `DRIT.Xps.Serialization` | The reader and the writer (`XpsPackageReader`, `XpsPackageWriter`). |
| `DRIT.Xps.Options` | `XpsReadOptions` and `XpsWriteOptions`. |
| `DRIT.Xps.Validation` | `XpsValidator`. |
| `DRIT.Xps` | The content types, relationship types and part names of the standard (`XpsContentTypes`, `XpsRelationshipTypes`, `XpsPartPaths`). |
| `DRIT.Xps.Model.Graphics`, `DRIT.Xps.Serialization.GraphicsReader`, `DRIT.Xps.Serialization.GraphicsWriter` | The experimental graphics layer (`XpsGraphicsReader`, `XpsGraphicsWriter`). |
| `DRIT.Xps.Rendering` | `XpsRenderer`, `XpsImageSaveOptions`, `XpsRenderDiagnostics` and a few small types around them. |

Everything else (the OPC package reader, the XML mirrors of the schema, the mapper, the part serializers) is internal.

`DRIT.Xps/PublicAPI.Unshipped.txt` lists every public type and member; a public member that is not listed fails the build (`RS0016`), as does a listed member that is gone (`RS0017`). At the first release the lines move to `PublicAPI.Shipped.txt`, and from then on removing or changing one is a breaking change. `ApiContractTests` keeps the shape (namespaces, sealed classes, no `List<T>` or `Dictionary` in a signature, no public type that nothing leads to).

## Build and test

```
dotnet build DRIT.Xps.sln -c Release
dotnet test test/DRIT.Xps.UnitTests/DRIT.Xps.UnitTests.csproj
dotnet test test/DRIT.Xps.Rendering.UnitTests/DRIT.Xps.Rendering.UnitTests.csproj
```

`ConformanceGateTests` round-trips the committed corpus (`test/corpus`, and `test/corpus-real` with a file another producer wrote) and checks the output with `isxps.exe` of the Windows SDK; on a machine without the SDK those tests are inconclusive. The build treats warnings as errors: an undocumented public member, a change of the public API that is not in `PublicAPI.Unshipped.txt`, and a known vulnerability in a dependency each fail it. `docs/Review/probes` holds the probe programs used by the review.

## More

- [docfx_project](docfx_project): the documentation site: API reference from the XML comments, articles and examples. Build it with `docfx metadata docfx.json` and `docfx build docfx.json` in that folder.
- [docfx_project/handbook/STANDARD.md](docfx_project/handbook/STANDARD.md): the standard, and how conformance is checked.
- [docfx_project/handbook/VECTOR_OUTPUT.md](docfx_project/handbook/VECTOR_OUTPUT.md): what each vector format keeps.
- [Releases](https://github.com/dritsoftware/DRIT.Xps/releases): release notes.
- [CONTRIBUTING.md](CONTRIBUTING.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE), Copyright (c) 2026 DR-IT Ltd. The sample in `test/corpus-real/apache-poi` is under the Apache License 2.0 (see the licence and notice files next to it).
