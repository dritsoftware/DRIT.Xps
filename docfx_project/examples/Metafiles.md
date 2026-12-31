# Metafiles (EMF, EMF+ and WMF)

The examples that start from a metafile make one first (they save a page of `in.xps` as an EMF), so that each block is complete; use any EMF, EMF+ or WMF file the same way.

## Convert a metafile to XPS

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;
using DRIT.Xps.Rendering.Conversion;

XpsPackage.Load("in.xps").Save("picture.emf", new XpsImageSaveOptions(XpsImageSaveFormat.Emf));

var result = XpsMetafileImporter.ImportFile("picture.emf");
result.Package.Save("picture.xps");                      // one document, one page, sized from the frame of the metafile

foreach (var diagnostic in result.Diagnostics)
{
    Console.WriteLine(diagnostic);                       // what was approximated or left out, each kind once with its count
}
```

## Choose the page size, the text and the rules

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;
using DRIT.Xps.Rendering.Conversion;

var emf = XpsPackage.Load("in.xps").RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf));

var result = XpsMetafileImporter.Import(emf, new XpsMetafileImportOptions
{
    PageWidth = 816,                                     // 8.5 inches in XPS units (1/96 inch); the height keeps the aspect ratio
    Text = XpsMetafileTextMode.Outlines,                 // letters as paths: no font is embedded, the text cannot be selected
    Profile = XpsMetafileProfile.Office,                 // the rules of Microsoft Office for a hairline and a placeholder header
    RasterOperations = XpsMetafileRasterMode.Flatten,    // a metafile that needs the pixels under it becomes one exact picture
    Format = XpsFormat.OpenXps,                          // the markup family of the package
});

Console.WriteLine($"{result.PageWidth} x {result.PageHeight} units, {result.Diagnostics.Count} kinds of approximation");
result.Package.Save("picture.oxps");
```

## Write a page as a metafile with its text kept as text

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
var diagnostics = new XpsRenderDiagnostics();

package.Save("page.emf", new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { TextAsText = true, Diagnostics = diagnostics });
package.Save("page.wmf", new XpsImageSaveOptions(XpsImageSaveFormat.Wmf) { TextAsText = true, Diagnostics = diagnostics });
package.Save("page.svg", new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { TextAsText = true, Diagnostics = diagnostics });

foreach (var entry in diagnostics.Items)
{
    Console.WriteLine(entry);                            // TextWrittenAsOutlines says which run stayed outlines, and why
}
```
