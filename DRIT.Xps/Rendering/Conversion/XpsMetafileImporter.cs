using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DRIT.Drawing;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>Which rules the metafile player follows when it draws (see <see cref="XpsMetafileImportOptions.Profile"/>).</summary>
public enum XpsMetafileProfile
{
    /// <summary>The behaviour of the Windows player: what GDI and GDI+ draw, and what the Microsoft XPS Document Writer makes of it.</summary>
    Gdi = 0,

    /// <summary>The behaviour of Microsoft Office when it draws a picture (a hairline is a fixed fraction of a point, a placeholder header is ignored).</summary>
    Office = 1,
}

/// <summary>How text of a metafile is written to the page.</summary>
public enum XpsMetafileTextMode
{
    /// <summary>
    /// Glyphs of a font that is embedded in the package (a subset of the font, with the glyphs that the page uses), so that the text can be selected and searched. A text that cannot be written that way
    /// (the font does not allow embedding or is not a TrueType font, the text needs right-to-left or combining layout) is written as outlines and reported as <see cref="XpsConversionDiagnosticCodes.TextWrittenAsOutlines"/>.
    /// </summary>
    Glyphs = 0,

    /// <summary>The outlines of the letters as paths: the appearance is exact and needs no font on the machine that shows the page, but the text cannot be selected.</summary>
    Outlines = 1,
}

/// <summary>What the conversion does with raster operations that depend on what is under them (AND, OR, XOR with the destination), which XPS cannot do.</summary>
public enum XpsMetafileRasterMode
{
    /// <summary>The source is drawn as if the operation was a copy, and the page is reported with <c>RasterOperationApproximated</c>.</summary>
    Approximate = 0,

    /// <summary>
    /// A metafile that uses such an operation becomes a page with one picture of what it draws (two pixels for each XPS unit, at most 64 million), reported as <see cref="XpsConversionDiagnosticCodes.RasterOperationsFlattened"/>;
    /// the page is exact and no longer vector. Other metafiles are not changed.
    /// </summary>
    Flatten = 1,
}

/// <summary>Options of <see cref="XpsMetafileImporter"/>.</summary>
public sealed class XpsMetafileImportOptions
{
    /// <summary>Gets or sets which rules the metafile player follows. The default is <see cref="XpsMetafileProfile.Gdi"/>.</summary>
    public XpsMetafileProfile Profile { get; set; } = XpsMetafileProfile.Gdi;

    /// <summary>
    /// Gets or sets the width of the page in XPS units (1/96 inch); the picture is scaled to it. Zero keeps the size of the metafile (its frame), and a height that is given alone
    /// keeps the aspect ratio. A size above 65,536 units is refused.
    /// </summary>
    public double PageWidth { get; set; }

    /// <summary>Gets or sets the height of the page in XPS units; see <see cref="PageWidth"/>.</summary>
    public double PageHeight { get; set; }

    /// <summary>Gets or sets the markup family of the package. The default is <see cref="XpsFormat.Xps"/>.</summary>
    public XpsFormat Format { get; set; } = XpsFormat.Xps;

    /// <summary>Gets or sets what is done with raster operations that XPS cannot do. The default is <see cref="XpsMetafileRasterMode.Approximate"/>.</summary>
    public XpsMetafileRasterMode RasterOperations { get; set; } = XpsMetafileRasterMode.Approximate;

    /// <summary>Gets or sets how text is written. The default is <see cref="XpsMetafileTextMode.Glyphs"/>.</summary>
    public XpsMetafileTextMode Text { get; set; } = XpsMetafileTextMode.Glyphs;
}

/// <summary>The package that a metafile was converted to, with what the conversion did not carry over.</summary>
public sealed class XpsMetafileImportResult
{
    internal XpsMetafileImportResult(XpsPackage package, double pageWidth, double pageHeight, IReadOnlyList<XpsConversionDiagnostic> diagnostics)
    {
        Package = package;
        PageWidth = pageWidth;
        PageHeight = pageHeight;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the package: one document with one page that shows the picture.</summary>
    public XpsPackage Package { get; }

    /// <summary>Gets the width of the page in XPS units.</summary>
    public double PageWidth { get; }

    /// <summary>Gets the height of the page in XPS units.</summary>
    public double PageHeight { get; }

    /// <summary>
    /// Gets what was approximated or left out, each kind once with its count: the approximations of the metafile player and those of the XPS writer
    /// (<see cref="XpsConversionDiagnosticCodes"/>). Empty when the conversion is exact.
    /// </summary>
    public IReadOnlyList<XpsConversionDiagnostic> Diagnostics { get; }
}

/// <summary>
/// Converts a Windows metafile (EMF, EMF+ or WMF) to XPS: the records are played into a scene of paths, clips and transformations, and the scene is written as the page of a package.
/// </summary>
/// <remarks>
/// Experimental: the surface and the output may change before they are declared stable. Shapes (fills, strokes, clips, transformations), gradients, hatches and textures, images and text
/// (embedded glyph runs or outlines, see <see cref="XpsMetafileTextMode"/>) are converted. <see cref="XpsMetafileImportResult.Diagnostics"/> says what could not be carried over exactly: the codes
/// of <see cref="XpsConversionDiagnosticCodes"/> for the XPS writer, and the codes of the metafile player (for example <c>RasterOperationApproximated</c>).
/// </remarks>
public static class XpsMetafileImporter
{
    private const double MaxPageSize = 65536;

    /// <summary>Converts the metafile in the bytes with the default options.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="metafile"/> is null.</exception>
    /// <exception cref="InvalidDataException">The bytes are not a metafile that can be read, or are larger than the limit of the player (256 MiB).</exception>
    public static XpsMetafileImportResult Import(byte[] metafile) => Import(metafile, new XpsMetafileImportOptions());

    /// <summary>Converts the metafile in the bytes.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="metafile"/> is null.</exception>
    /// <exception cref="InvalidDataException">The bytes are not a metafile that can be read, or are larger than the limit of the player (256 MiB).</exception>
    /// <exception cref="ArgumentOutOfRangeException">A page size is negative, not a number, or above 65,536 units.</exception>
    public static XpsMetafileImportResult Import(byte[] metafile, XpsMetafileImportOptions? options)
    {
        if (metafile is null)
        {
            throw new ArgumentNullException(nameof(metafile));
        }

        options ??= new XpsMetafileImportOptions();
        CheckSize(options.PageWidth, nameof(options));
        CheckSize(options.PageHeight, nameof(options));

        var played = MetafilePlayer.Play(metafile, new MetafilePlaybackOptions
        {
            Profile = options.Profile == XpsMetafileProfile.Office ? MetafilePlaybackProfile.Office : MetafilePlaybackProfile.Gdi,
            TargetWidth = options.PageWidth,
            TargetHeight = options.PageHeight,
        });

        var (width, height) = PageSize(played.NativeSize.Width, played.NativeSize.Height, options.PageWidth, options.PageHeight);
        var log = new ConversionLog();
        var scene = played.Scene;
        var flatten = options.RasterOperations == XpsMetafileRasterMode.Flatten && played.Diagnostics.Any(d => d.Code == "RasterOperationApproximated");
        if (flatten)
        {
            scene = Flatten(metafile, width, height);
            log.Add(XpsConversionDiagnosticCodes.RasterOperationsFlattened);
        }

        foreach (var diagnostic in played.Diagnostics)
        {
            if (flatten && diagnostic.Code == "RasterOperationApproximated")
            {
                continue;
            }

            log.Add(diagnostic.Code, diagnostic.Description, diagnostic.Count);
        }

        var resources = new SceneResources(options.Text);
        var tree = XpsSceneWriter.Write(scene, width, height, log, resources);
        return new XpsMetafileImportResult(PackageOf(tree, resources.Parts(), options.Format), width, height, log.ToList());
    }

    /// <summary>Converts the metafile in the stream (read to its end) with the default options.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="metafile"/> is null.</exception>
    /// <exception cref="InvalidDataException">The stream is not a metafile that can be read, or is larger than the limit of the player (256 MiB).</exception>
    public static XpsMetafileImportResult Import(Stream metafile) => Import(metafile, new XpsMetafileImportOptions());

    /// <summary>Converts the metafile in the stream (read to its end).</summary>
    /// <exception cref="ArgumentNullException"><paramref name="metafile"/> is null.</exception>
    /// <exception cref="InvalidDataException">The stream is not a metafile that can be read, or is larger than the limit of the player (256 MiB).</exception>
    public static XpsMetafileImportResult Import(Stream metafile, XpsMetafileImportOptions? options)
    {
        if (metafile is null)
        {
            throw new ArgumentNullException(nameof(metafile));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = metafile.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > 256L * 1024 * 1024)
            {
                throw new InvalidDataException("The metafile is larger than the limit of 256 MiB.");
            }

            buffer.Write(chunk, 0, read);
        }

        return Import(buffer.ToArray(), options);
    }

    /// <summary>Converts the metafile in the file with the default options.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static XpsMetafileImportResult ImportFile(string path) => ImportFile(path, new XpsMetafileImportOptions());

    /// <summary>Converts the metafile in the file.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static XpsMetafileImportResult ImportFile(string path, XpsMetafileImportOptions? options)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        using var stream = File.OpenRead(path);
        return Import(stream, options);
    }

    // the size the player gives the picture: a size that is given alone keeps the aspect ratio of the metafile
    private static (double Width, double Height) PageSize(double nativeWidth, double nativeHeight, double width, double height)
    {
        nativeWidth = Math.Max(1.0, nativeWidth);
        nativeHeight = Math.Max(1.0, nativeHeight);
        if (width <= 0 && height <= 0)
        {
            return (nativeWidth, nativeHeight);
        }

        if (width <= 0)
        {
            width = height * nativeWidth / nativeHeight;
        }
        else if (height <= 0)
        {
            height = width * nativeHeight / nativeWidth;
        }

        return (Math.Max(1.0, width), Math.Max(1.0, height));
    }

    private static void CheckSize(double value, string name)
    {
        if (double.IsNaN(value) || value < 0 || value > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(name, "A page size must be a number from 0 to 65,536.");
        }
    }

    // the page as one picture, drawn by the library from the metafile itself (two pixels for each XPS unit, fewer when that would be more than 64 million)
    private static VectorScene Flatten(byte[] bytes, double width, double height)
    {
        var scale = 2.0;
        while (scale > 0.05 && Math.Ceiling(width * scale) * Math.Ceiling(height * scale) > 64.0 * 1024 * 1024)
        {
            scale /= 2;
        }

        var pixelsWide = Math.Max(1, (int)Math.Ceiling(width * scale));
        var pixelsHigh = Math.Max(1, (int)Math.Ceiling(height * scale));
        var scene = new VectorScene { Width = Math.Max(1, (int)Math.Ceiling(width)), Height = Math.Max(1, (int)Math.Ceiling(height)) };
        using var picture = new DRIT.Drawing.Imaging.Metafile(new MemoryStream(bytes));
        var bitmap = new Bitmap(pixelsWide, pixelsHigh);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.DrawImage(picture, new RectangleF(0, 0, pixelsWide, pixelsHigh));
        }

        scene.Commands.Add(new DrawImageCommand(bitmap, new RectangleF(0, 0, (float)width, (float)height), new RectangleF(0, 0, pixelsWide, pixelsHigh), GraphicsUnit.Pixel, null));
        return scene;
    }

    private static XpsPackage PackageOf(Model.Graphics.XpsFixedPageVisualTree tree, IReadOnlyList<SceneResourcePart> parts, XpsFormat format)
    {
        var package = new XpsPackage { Format = format };
        var document = new XpsFixedDocument();
        package.Documents.Add(document);
        var page = new XpsFixedPage
        {
            PageIndex = 1,
            Width = tree.Width,
            Height = tree.Height,
            Language = tree.Language ?? "und",
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = new Serialization.GraphicsWriter.XpsGraphicsWriter().WriteFixedPage(tree, format),
        };
        document.Pages.Add(page);

        // the images and fonts, as the resources that the page requires
        var relationship = format == XpsFormat.OpenXps ? XpsRelationshipTypes.OpenXpsRequiredResource : XpsRelationshipTypes.RequiredResource;
        foreach (var image in parts)
        {
            package.UnknownParts[image.PartName] = image.Data;
            package.PartContentTypes[image.PartName] = image.ContentType;
            page.Relationships.Add(new XpsRelationship { Id = "rId" + (page.Relationships.Count + 1), RelationshipType = relationship, TargetUri = image.PartName });
        }

        return package;
    }
}
