using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsWriter;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Builds small one-page packages from a visual tree, so that a rendering test is a few lines: describe the page, render it, look at pixels.
/// </summary>
internal static class SyntheticPages
{
    /// <summary>An empty page tree of the given size in XPS units (1/96 inch).</summary>
    internal static XpsFixedPageVisualTree Tree(double width = 200, double height = 100) =>
        new() { Width = width, Height = height, Language = "en-US" };

    /// <summary>A package with one document that has the given pages, in the given markup family.</summary>
    internal static XpsPackage Package(XpsFormat format, params XpsFixedPageVisualTree[] pages)
    {
        var package = new XpsPackage { Format = format };
        var document = new XpsFixedDocument();
        package.Documents.Add(document);

        var writer = new XpsGraphicsWriter();
        for (var i = 0; i < pages.Length; i++)
        {
            var tree = pages[i];
            document.Pages.Add(new XpsFixedPage
            {
                PageIndex = i + 1,
                Width = tree.Width,
                Height = tree.Height,
                Language = tree.Language ?? "und",
                PartUri = "/Documents/1/Pages/" + (i + 1) + ".fpage",
                RawXml = writer.WriteFixedPage(tree, format),
            });
        }

        return package;
    }

    /// <summary>A package with one page whose markup is <paramref name="pageXml"/> as it is (to test what the writer would refuse).</summary>
    internal static XpsPackage PackageFromXml(string pageXml, double width = 100, double height = 50, XpsFormat format = XpsFormat.Xps)
    {
        var package = new XpsPackage { Format = format };
        var document = new XpsFixedDocument();
        document.Pages.Add(new XpsFixedPage { PageIndex = 1, Width = width, Height = height, Language = "en-US", PartUri = "/Documents/1/Pages/1.fpage", RawXml = pageXml });
        package.Documents.Add(document);
        return package;
    }

    /// <summary>The markup of a page of the given size, in the namespace of <paramref name="format"/>, around <paramref name="body"/>.</summary>
    internal static string PageXml(string body, double width = 100, double height = 50, XpsFormat format = XpsFormat.Xps, string attributes = "")
    {
        var ns = format == XpsFormat.OpenXps ? "http://schemas.openxps.org/oxps/v1.0" : "http://schemas.microsoft.com/xps/2005/06";
        return "<FixedPage xmlns=\"" + ns + "\" Width=\"" + width + "\" Height=\"" + height + "\" xml:lang=\"en-US\" " + attributes + ">" + body + "</FixedPage>";
    }

    /// <summary>A package (XPS 1.0 markup) with one page.</summary>
    internal static XpsPackage Package(XpsFixedPageVisualTree page) => Package(XpsFormat.Xps, page);

    /// <summary>A package with one page that <paramref name="build"/> fills.</summary>
    internal static XpsPackage Package(Action<XpsFixedPageVisualTree> build, double width = 200, double height = 100, XpsFormat format = XpsFormat.Xps)
    {
        var tree = Tree(width, height);
        build(tree);
        return Package(format, tree);
    }

    /// <summary>
    /// Adds a resource part (a font, an image) to <paramref name="package"/> and lists it among the required resources of <paramref name="page"/>,
    /// as a producer does.
    /// </summary>
    internal static void AddResource(XpsPackage package, XpsFixedPage page, string partName, string contentType, byte[] bytes)
    {
        package.UnknownParts[partName] = bytes;
        package.PartContentTypes[partName] = contentType;
        var type = package.Format == XpsFormat.OpenXps ? XpsRelationshipTypes.OpenXpsRequiredResource : XpsRelationshipTypes.RequiredResource;
        page.Relationships.Add(new XpsRelationship { Id = "rId" + (page.Relationships.Count + 1), RelationshipType = type, TargetUri = partName });
    }

    internal static XpsSolidColorBrush Solid(byte r, byte g, byte b, byte a = 255) => new() { Color = XpsColor.FromArgb(a, r, g, b) };

    /// <summary>A closed rectangle path filled with <paramref name="fill"/>.</summary>
    internal static XpsPathNode Rect(double x, double y, double width, double height, XpsBrush fill)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(x, y), IsClosed = true };
        figure.Segments.Add(new XpsPolyLineSegment
        {
            Points = new[] { new XpsPoint(x + width, y), new XpsPoint(x + width, y + height), new XpsPoint(x, y + height) },
        });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return new XpsPathNode { Data = geometry, Fill = fill };
    }

    /// <summary>A horizontal or vertical stroke from (x1, y1) to (x2, y2).</summary>
    internal static XpsPathNode Line(double x1, double y1, double x2, double y2, XpsBrush stroke, double thickness = 1)
    {
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(x1, y1), IsFilled = false };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(x2, y2) } });
        var geometry = new XpsPathGeometry();
        geometry.Figures.Add(figure);
        return new XpsPathNode { Data = geometry, Stroke = stroke, StrokeThickness = thickness };
    }

    /// <summary>The package written to a stream and read again, as a file on disk would reach a consumer.</summary>
    internal static XpsPackage SavedAndReloaded(XpsPackage package)
    {
        using var stream = new MemoryStream();
        package.Save(stream);
        stream.Position = 0;
        return XpsPackage.Load(stream);
    }
}
