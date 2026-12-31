# Rendering

## Save a page as an image

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
package.Save("page1.png", new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 1200 });   // the first page, 1200 pixels wide
```

## Render several pages and collect what was not drawn

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
using var renderer = new XpsRenderer(package);

for (var i = 0; i < renderer.PageCount; i++)
{
    var diagnostics = new XpsRenderDiagnostics();
    var bytes = renderer.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Jpeg)
    {
        PageIndex = i,
        Dpi = 150,
        Width = 0,                                       // 0: the size follows from Dpi
        JpegQuality = 90,
        Diagnostics = diagnostics,
    });
    File.WriteAllBytes($"page{i + 1}.jpg", bytes);

    foreach (var entry in diagnostics.Items)
    {
        Console.WriteLine(entry);                        // for example FontUnavailable or ImageUnavailable
    }
}
```

## Refuse a page that would make an oversized image

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
try
{
    package.Save("page1.png", new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Dpi = 600, MaxPixels = 50_000_000 });
}
catch (ArgumentException ex)
{
    Console.WriteLine(ex.Message);                       // thrown before any memory is allocated
}
```

## Write a page as SVG, EMF or WMF

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
var diagnostics = new XpsRenderDiagnostics();

package.Save("page.svg", new XpsImageSaveOptions(XpsImageSaveFormat.Svg) { Width = 1200, RasterFallbackDpi = 200, Diagnostics = diagnostics });
package.Save("page.emf", new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Diagnostics = diagnostics });

foreach (var entry in diagnostics.Items)
{
    Console.WriteLine(entry);                            // RasterFallback says what a format could not express as vectors
}
```

## Leave text or images out

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Rendering;

var package = XpsPackage.Load("in.xps");
package.Save("layout-only.png", new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = 800, RenderText = false, RenderImages = false });
```
