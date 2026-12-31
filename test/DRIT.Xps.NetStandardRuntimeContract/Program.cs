using System;
using System.IO;
using System.Linq;
using DRIT.Xps.Model;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;
using DRIT.Xps.Validation;

namespace DRIT.Xps.NetStandardRuntimeContract;

internal static class Program
{
    // DRIT.Xps draws pages with DRIT.Drawing (namespace DRIT.Xps.Rendering). The netstandard2.0 asset must load it and draw on .NET Framework too: a
    // page with a red rectangle must come back as a PNG that DRIT.Drawing reads at the right size, with the rectangle where it belongs.
    private static bool RenderingDrawsOnThisRuntime()
    {
        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        document.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Path Data=\"M 0,0 L 48,0 L 48,36 L 0,36 Z\" Fill=\"#FFFF0000\"/></FixedPage>",
        });
        package.Documents.Add(document);

        var png = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { Width = 64 });
        if (png.Length < 8 || png[0] != 0x89 || png[1] != (byte)'P' || png[2] != (byte)'N' || png[3] != (byte)'G')
        {
            return false;
        }

        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png)))
        {
            // the page is 96 x 72 units: 64 pixels wide gives 48 high; the rectangle covers the top left quarter
            var inside = bitmap.GetPixel(10, 10);
            var outside = bitmap.GetPixel(50, 40);
            return bitmap.Width == 64 && bitmap.Height == 48 && inside.R == 255 && inside.G == 0 && outside.R == 255 && outside.G == 255;
        }
    }

    // Text needs the font engine of DRIT.Drawing on this runtime too: a glyph of the test font (a box, x 100..900 and y 0..700 of 1000 units) at em 40 must
    // come back as ink where the box is and nowhere else.
    private static bool TextDrawsOnThisRuntime()
    {
        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        var page = new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Glyphs FontUri=\"/Resources/Fonts/box.ttf\" FontRenderingEmSize=\"40\" OriginX=\"10\" OriginY=\"60\" UnicodeString=\"A\" Fill=\"#FF000000\"/></FixedPage>",
        };
        document.Pages.Add(page);
        package.Documents.Add(document);
        package.UnknownParts["/Resources/Fonts/box.ttf"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "XpsBox.ttf"));
        package.PartContentTypes["/Resources/Fonts/box.ttf"] = "application/vnd.ms-opentype";

        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
        var png = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { Width = 96, Diagnostics = diagnostics });
        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png)))
        {
            // the box is x 14..46 and y 32..60 (the glyph is 28 units high above the baseline at 60)
            var inside = bitmap.GetPixel(30, 46);
            var outside = bitmap.GetPixel(60, 46);
            return diagnostics.Count == 0 && inside.R < 40 && outside.R > 240;
        }
    }

    // Images: a 2 x 2 PNG made by DRIT.Drawing on this runtime (green, red / blue, yellow) is the brush of a rectangle; the pixel in its middle of the top left
    // quarter is red and the rectangle's outside stays white.
    private static bool ImagesDrawOnThisRuntime()
    {
        byte[] image;
        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(2, 2))
        using (var memory = new MemoryStream())
        {
            bitmap.SetPixel(0, 0, DRIT.Drawing.Colors.Color.FromArgb(255, 255, 0, 0));
            bitmap.SetPixel(1, 0, DRIT.Drawing.Colors.Color.FromArgb(255, 0, 255, 0));
            bitmap.SetPixel(0, 1, DRIT.Drawing.Colors.Color.FromArgb(255, 0, 0, 255));
            bitmap.SetPixel(1, 1, DRIT.Drawing.Colors.Color.FromArgb(255, 255, 255, 0));
            bitmap.Save(memory, DRIT.Drawing.Imaging.ImageFormat.Png);
            image = memory.ToArray();
        }

        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        document.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Path Data=\"M 10,10 L 50,10 L 50,40 L 10,40 Z\"><Path.Fill><ImageBrush ImageSource=\"/Resources/a.png\" Viewbox=\"0,0,2,2\" ViewboxUnits=\"Absolute\" "
                + "Viewport=\"10,10,40,30\" ViewportUnits=\"Absolute\" TileMode=\"None\"/></Path.Fill></Path></FixedPage>",
        });
        package.Documents.Add(document);
        package.UnknownParts["/Resources/a.png"] = image;
        package.PartContentTypes["/Resources/a.png"] = "image/png";

        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
        var png = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { Width = 96, Diagnostics = diagnostics });
        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png)))
        {
            var red = bitmap.GetPixel(14, 14);
            var yellow = bitmap.GetPixel(46, 36);
            var outside = bitmap.GetPixel(5, 5);
            return diagnostics.Count == 0 && red.R > 200 && red.G < 60 && yellow.R > 200 && yellow.G > 200 && yellow.B < 60 && outside.R > 240 && outside.G > 240;
        }
    }

    // Gradients and context colours: a horizontal red-to-blue gradient across the page (the middle is purple) and a CMYK context colour (cyan: 0, 173, 239).
    private static bool GradientsDrawOnThisRuntime()
    {
        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        document.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Path Data=\"M 0,0 L 96,0 L 96,36 L 0,36 Z\"><Path.Fill><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"96,0\"><LinearGradientBrush.GradientStops>"
                + "<GradientStop Color=\"#FFFF0000\" Offset=\"0\"/><GradientStop Color=\"#FF0000FF\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush></Path.Fill></Path>"
                + "<Path Data=\"M 0,36 L 96,36 L 96,72 L 0,72 Z\" Fill=\"ContextColor /Resources/p.icc 1.0,1,0,0,0\"/></FixedPage>",
        });
        package.Documents.Add(document);

        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
        var png = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { Width = 96, Diagnostics = diagnostics });
        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png)))
        {
            var left = bitmap.GetPixel(2, 18);
            var middle = bitmap.GetPixel(48, 18);
            var cyan = bitmap.GetPixel(48, 54);
            return left.R > 240 && left.B < 15 && middle.R > 110 && middle.R < 145 && middle.B > 110 && middle.B < 145
                && cyan.R < 5 && cyan.G > 165 && cyan.G < 180 && cyan.B > 230;
        }
    }

    // Compositing: a group with opacity (the overlap of its two rectangles is not darker), an opacity mask (a ramp: half black in the middle) and a visual brush (a 4 x 4 square in every 8 x 8 tile).
    private static bool CompositingDrawsOnThisRuntime()
    {
        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        document.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Canvas Opacity=\"0.5\"><Path Data=\"M 0,0 L 40,0 L 40,40 L 0,40 Z\" Fill=\"#FF000000\"/><Path Data=\"M 20,20 L 60,20 L 60,40 L 20,40 Z\" Fill=\"#FF000000\"/></Canvas>"
                + "<Path Data=\"M 0,40 L 96,40 L 96,56 L 0,56 Z\" Fill=\"#FF000000\"><Path.OpacityMask><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"96,0\"><LinearGradientBrush.GradientStops>"
                + "<GradientStop Color=\"#00000000\" Offset=\"0\"/><GradientStop Color=\"#FF000000\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush></Path.OpacityMask></Path>"
                + "<Path Data=\"M 0,56 L 96,56 L 96,72 L 0,72 Z\"><Path.Fill><VisualBrush Viewbox=\"0,0,8,8\" ViewboxUnits=\"Absolute\" Viewport=\"0,0,8,8\" ViewportUnits=\"Absolute\" TileMode=\"Tile\"><VisualBrush.Visual>"
                + "<Canvas><Path Data=\"M 0,0 L 4,0 L 4,4 L 0,4 Z\" Fill=\"#FF000000\"/></Canvas></VisualBrush.Visual></VisualBrush></Path.Fill></Path></FixedPage>",
        });
        package.Documents.Add(document);

        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
        var png = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { Width = 96, Diagnostics = diagnostics });
        using (var bitmap = new DRIT.Drawing.Imaging.Bitmap(new MemoryStream(png)))
        {
            var single = bitmap.GetPixel(10, 10);
            var overlap = bitmap.GetPixel(30, 30);
            var masked = bitmap.GetPixel(48, 48);
            var tile = bitmap.GetPixel(2, 58);
            var between = bitmap.GetPixel(6, 58);
            return diagnostics.Count == 0
                && Math.Abs(single.R - 127) < 4 && Math.Abs(overlap.R - 127) < 4 && Math.Abs(masked.R - 127) < 6
                && tile.R < 5 && between.R > 250;
        }
    }

    // Vector output: the page of the compositing check as SVG (a group with opacity, a mask, a tiled visual) and as EMF (a group is one image) is written and the SVG is read again.
    private static bool VectorOutputWorksOnThisRuntime()
    {
        var package = new XpsPackage();
        var document = new XpsFixedDocument { DocumentIndex = 1 };
        document.Pages.Add(new XpsFixedPage
        {
            PageIndex = 1,
            Width = 96,
            Height = 72,
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\" xml:lang=\"en-US\">"
                + "<Canvas Opacity=\"0.5\" Clip=\"M 0,0 L 96,0 L 96,40 L 0,40 Z\"><Path Data=\"M 0,0 L 40,0 L 40,40 L 0,40 Z\" Fill=\"#FF000000\"/><Path Data=\"M 20,20 L 60,20 L 60,40 L 20,40 Z\" Fill=\"#FF000000\"/></Canvas>"
                + "<Path Data=\"M 0,40 L 96,40 L 96,72 L 0,72 Z\"><Path.Fill><LinearGradientBrush MappingMode=\"Absolute\" StartPoint=\"0,0\" EndPoint=\"96,0\"><LinearGradientBrush.GradientStops>"
                + "<GradientStop Color=\"#FFFF0000\" Offset=\"0\"/><GradientStop Color=\"#FF0000FF\" Offset=\"1\"/></LinearGradientBrush.GradientStops></LinearGradientBrush></Path.Fill></Path></FixedPage>",
        });
        package.Documents.Add(document);

        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
        var svgBytes = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Svg) { Width = 96, Diagnostics = diagnostics });
        var emfBytes = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Emf) { Width = 96 });
        var wmfBytes = DRIT.Xps.Rendering.XpsPackageRenderingExtensions.RenderToImage(
            package, new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Wmf) { Width = 96 });
        var svg = System.Text.Encoding.UTF8.GetString(svgBytes);
        if (wmfBytes.Length < 100 || BitConverter.ToUInt32(wmfBytes, 0) != 0x9AC6CDD7u)
        {
            return false;
        }

        if (diagnostics.Count != 0 || svg.IndexOf("<g opacity=\"0.5\"", StringComparison.Ordinal) < 0 || svg.IndexOf("<linearGradient", StringComparison.Ordinal) < 0 || emfBytes.Length < 100)
        {
            return false;
        }

        using (var drawn = new DRIT.Drawing.Imaging.SvgImage(new MemoryStream(svgBytes)))
        using (var bitmap = drawn.RenderToBitmap(96, 72))
        {
            var group = bitmap.GetPixel(30, 30);
            var gradient = bitmap.GetPixel(48, 56);
            return group.A > 0 && Math.Abs(group.R - 127) < 6 && gradient.R > 110 && gradient.R < 145 && gradient.B > 110 && gradient.B < 145;
        }
    }

    private static int Main()
    {
        try
        {
            var source = new XpsPackage();
            var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
            fixedDocument.Pages.Add(new XpsFixedPage
            {
                PageIndex = 1,
                Width = 96,
                Height = 72,
                RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"96\" Height=\"72\"><Canvas Name=\"contract\" /></FixedPage>",
            });
            source.Documents.Add(fixedDocument);

            using (var stream = new MemoryStream())
            using (var secondStream = new MemoryStream())
            {
                var writer = new XpsPackageWriter();
                var options = new XpsWriteOptions { DeterministicOutput = true };
                writer.Write(source, stream, options);
                writer.Write(source, secondStream, options);
                if (!stream.ToArray().SequenceEqual(secondStream.ToArray()))
                {
                    return 1;
                }

                stream.Position = 0;
                XpsPackage roundTripped = new XpsPackageReader().Read(stream);
                if (roundTripped.Documents.Count != 1 ||
                    roundTripped.Documents[0].Pages.Count != 1 ||
                    roundTripped.Documents[0].Pages[0].Width != 96 ||
                    roundTripped.Documents[0].Pages[0].Height != 72 ||
                    (roundTripped.Documents[0].Pages[0].RawXml?.IndexOf("contract",
                        StringComparison.Ordinal) ?? -1) < 0)
                {
                    return 1;
                }
                if (!new XpsValidator().Validate(roundTripped).IsValid)
                {
                    return 1;
                }

                return RenderingDrawsOnThisRuntime() && TextDrawsOnThisRuntime() && ImagesDrawOnThisRuntime() && GradientsDrawOnThisRuntime() && CompositingDrawsOnThisRuntime() && VectorOutputWorksOnThisRuntime() ? 0 : 1;
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
