using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DRIT.Xps.Serialization;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// Judges what the library writes with an independent oracle: <c>isXPS.exe</c> of the Windows SDK, which validates the package
/// (OPC rules, part names, content types, relationships) and every XML part against the XPS schemas. A package that is read and
/// written again must not have a problem that the package it came from did not have. Needs Windows with the SDK installed;
/// otherwise the tests are inconclusive.
/// </summary>
[TestClass]
public sealed class ConformanceGateTests
{
    private static string NewWorkFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "drit-xps-gate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    // test/corpus: packages the library's authors made; test/corpus-real: files other software wrote (only ones that may be redistributed)
    private static string FindCorpusRoot(string folder = "corpus")
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "test", folder);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("test/" + folder + " was not found above " + AppContext.BaseDirectory);
    }

    private static string Slashed(string path) => path.Replace('\\', '/');

    // Round-trips `source` and returns what isXPS finds wrong with the output and not with the source.
    private static IReadOnlyList<string> NewProblems(string source, string workFolder)
    {
        var sourceVerdict = Isxps.Run(Slashed(source));
        Assert.AreNotEqual("Timeout", sourceVerdict.Verdict, "isXPS timed out on " + source);

        var output = Path.Combine(workFolder, "out-" + Path.GetFileName(source));
        using (var input = File.OpenRead(source))
        using (var file = File.Create(output))
        {
            var model = new XpsPackageReader().Read(input);
            new XpsPackageWriter().Write(model, file);
        }

        var outputVerdict = Isxps.Run(Slashed(output));
        Assert.AreNotEqual("Timeout", outputVerdict.Verdict, "isXPS timed out on the output for " + source);
        Assert.AreNotEqual("Unreadable", outputVerdict.Verdict, "isXPS could not read the output for " + source);
        return outputVerdict.Problems.Except(sourceVerdict.Problems).ToList();
    }

    [TestMethod]
    public void RoundTrip_OfTheCorpus_AddsNoProblemTheSourceDidNotHave()
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        var work = NewWorkFolder();
        try
        {
            var failures = new List<string>();
            var sources = Directory.GetFiles(FindCorpusRoot(), "*.xps", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(FindCorpusRoot("corpus-real"), "*.xps", SearchOption.AllDirectories))
                .Where(path => !path.Contains("malformed", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Assert.IsTrue(sources.Any(path => path.Contains("apache-poi", StringComparison.OrdinalIgnoreCase)), "the real-producer sample is missing");
            foreach (var source in sources)
            {
                var added = NewProblems(source, work);
                failures.AddRange(added.Select(problem => Path.GetFileName(source) + ": " + problem));
            }

            Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RoundTrip_OfAPackageWithPartRelationshipsAndMixedContentTypes_AddsNoProblem(bool openXps)
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        var work = NewWorkFolder();
        try
        {
            var entries = openXps
                ? PackageFidelityTests.SampleEntries("http://schemas.openxps.org/oxps/v1.0", "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation")
                : PackageFidelityTests.SampleEntries();
            var source = Path.Combine(work, openXps ? "sample.oxps" : "sample.xps");
            File.WriteAllBytes(source, PackageFidelityTests.Zip(entries));

            var added = NewProblems(source, work);

            Assert.AreEqual(0, added.Count, string.Join(Environment.NewLine, added));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [TestMethod]
    public void PackageGeneratedFromTheModel_HasNoProblem()
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        var work = NewWorkFolder();
        try
        {
            var model = new DRIT.Xps.Model.XpsPackage();
            model.Documents.Add(new DRIT.Xps.Model.XpsFixedDocument());
            model.Documents[0].Pages.Add(new DRIT.Xps.Model.XpsFixedPage { Width = 816, Height = 1056, Language = "hu-HU" });
            model.Documents[0].Pages.Add(new DRIT.Xps.Model.XpsFixedPage { Width = 595, Height = 842 });
            var path = Path.Combine(work, "generated.xps");
            using (var file = File.Create(path))
            {
                new XpsPackageWriter().Write(model, file);
            }

            var verdict = Isxps.Run(Slashed(path));

            Assert.AreEqual("Pass", verdict.Verdict, string.Join(Environment.NewLine, verdict.Problems));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [DataTestMethod]
    [DataRow(DRIT.Xps.Model.XpsFormat.Xps, "xps")]
    [DataRow(DRIT.Xps.Model.XpsFormat.OpenXps, "oxps")]
    public void PackageMadeFromAMetafile_HasNoProblem(DRIT.Xps.Model.XpsFormat format, string extension)
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        // a filled and stroked rectangle inside a clip, a dashed line, a pen of width 0, a picture, a line of text: what the conversion writes for shapes, images and text
        var wmf = new DRIT.Xps.Rendering.UnitTests.TinyWmf()
            .WindowOrg(0, 0).WindowExt(200, 100)
            .SolidBrush(255, 0, 0).SolidPen(0, 0, 255, 3).SolidPen(0, 128, 0, 0)
            .Select(0).Select(1)
            .IntersectClipRect(10, 10, 150, 90)
            .Rectangle(20, 20, 120, 80)
            .Select(2).MoveTo(0, 0).LineTo(200, 100)
            .StretchDib(30, 30, 60, 40, 2, 2, (x, y) => (x + y) % 2 == 0 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)0, (byte)255))
            .TextOut("Text 123", 100, 70)
            .ToBytes(200, 100);
        var work = NewWorkFolder();
        try
        {
            var result = DRIT.Xps.Rendering.Conversion.XpsMetafileImporter.Import(wmf, new DRIT.Xps.Rendering.Conversion.XpsMetafileImportOptions { Format = format });
            var path = Path.Combine(work, "metafile." + extension);
            result.Package.Save(path);

            var verdict = Isxps.Run(Slashed(path));

            Assert.AreEqual("Pass", verdict.Verdict, string.Join(Environment.NewLine, verdict.Problems));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // The odttf form of a system font: the first 32 bytes are XORed with the key that the GUID in the part name gives (the 16 bytes
    // of the GUID written without dashes, in reverse order). isXPS opens the font, so the bytes must be a real font.
    private static byte[] ObfuscatedFont(string partName)
    {
        var fontPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "cour.ttf");
        if (!File.Exists(fontPath))
        {
            Assert.Inconclusive("No system font to embed: " + fontPath);
        }

        var font = File.ReadAllBytes(fontPath);
        var hex = Path.GetFileNameWithoutExtension(partName).Replace("-", string.Empty);
        var key = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            key[15 - i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        for (var i = 0; i < 32; i++)
        {
            font[i] ^= key[i % 16];
        }

        return font;
    }

    // A tiny valid PNG (1 x 1)
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    // Two pages with web and internal hyperlinks, named elements listed as link targets of their pages, and a document outline
    // that points at them.
    [DataTestMethod]
    [DataRow(DRIT.Xps.Model.XpsFormat.Xps)]
    [DataRow(DRIT.Xps.Model.XpsFormat.OpenXps)]
    public void PackageWithHyperlinksLinkTargetsAndAnOutline_HasNoProblem(DRIT.Xps.Model.XpsFormat format)
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        var work = NewWorkFolder();
        try
        {
            var openXps = format == DRIT.Xps.Model.XpsFormat.OpenXps;
            var document = new DRIT.Xps.Model.XpsFixedDocument();
            foreach (var (name, uri) in new[] { ("first", "https://example.com/"), ("second", "../FixedDoc.fdoc#first") })
            {
                var tree = new DRIT.Xps.Model.Graphics.XpsFixedPageVisualTree { Width = 816, Height = 1056, Language = "en-US" };
                var figure = new DRIT.Xps.Model.Graphics.XpsPathFigure { StartPoint = new DRIT.Xps.Model.Graphics.XpsPoint(10, 10) };
                figure.Segments.Add(new DRIT.Xps.Model.Graphics.XpsPolyLineSegment { Points = new[] { new DRIT.Xps.Model.Graphics.XpsPoint(100, 10), new DRIT.Xps.Model.Graphics.XpsPoint(100, 30) } });
                var geometry = new DRIT.Xps.Model.Graphics.XpsPathGeometry();
                geometry.Figures.Add(figure);
                var canvas = new DRIT.Xps.Model.Graphics.XpsCanvasNode { Name = name, NavigateUri = uri };
                canvas.Children.Add(new DRIT.Xps.Model.Graphics.XpsPathNode
                {
                    Data = geometry,
                    NavigateUri = uri,
                    Fill = new DRIT.Xps.Model.Graphics.XpsSolidColorBrush { Color = DRIT.Xps.Model.Graphics.XpsColor.Black },
                });
                tree.Children.Add(canvas);

                var page = new DRIT.Xps.Model.XpsFixedPage { RawXml = new DRIT.Xps.Serialization.GraphicsWriter.XpsGraphicsWriter().WriteFixedPage(tree, format), Language = "en-US" };
                page.LinkTargets.Add(name);
                document.Pages.Add(page);
            }

            var structureNs = openXps ? "http://schemas.openxps.org/oxps/v1.0/documentstructure" : "http://schemas.microsoft.com/xps/2005/06/documentstructure";
            var structure = "<DocumentStructure xmlns=\"" + structureNs + "\"><DocumentStructure.Outline><DocumentOutline xml:lang=\"en-US\">"
                + "<OutlineEntry OutlineLevel=\"1\" OutlineTarget=\"../FixedDoc.fdoc#first\" Description=\"First\"/>"
                + "<OutlineEntry OutlineLevel=\"2\" OutlineTarget=\"../FixedDoc.fdoc#second\" Description=\"Second\"/>"
                + "</DocumentOutline></DocumentStructure.Outline></DocumentStructure>";
            const string structurePart = "/Documents/1/Structure/DocStructure.struct";
            document.Relationships.Add(new DRIT.Xps.Model.XpsRelationship
            {
                Id = "rId1",
                RelationshipType = openXps ? "http://schemas.openxps.org/oxps/v1.0/documentstructure" : XpsRelationshipTypes.DocumentStructure,
                TargetUri = structurePart,
            });

            var model = new DRIT.Xps.Model.XpsPackage { Format = format };
            model.Documents.Add(document);
            model.UnknownParts[structurePart] = System.Text.Encoding.UTF8.GetBytes(structure);
            model.PartContentTypes[structurePart] = XpsContentTypes.DocumentStructure;

            var path = Path.Combine(work, openXps ? "links.oxps" : "links.xps");
            using (var file = File.Create(path))
            {
                new XpsPackageWriter().Write(model, file);
            }

            var verdict = Isxps.Run(Slashed(path));

            Assert.AreEqual("Pass", verdict.Verdict, string.Join(Environment.NewLine, verdict.Problems));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // A page written by the graphics writer (image and gradient brushes, an unfilled figure, a glyph run with a language and a
    // string that starts with '{', a resource dictionary), inside a package that holds the font and the image it names.
    [DataTestMethod]
    [DataRow(DRIT.Xps.Model.XpsFormat.Xps)]
    [DataRow(DRIT.Xps.Model.XpsFormat.OpenXps)]
    public void PageWrittenByTheGraphicsWriter_HasNoProblem(DRIT.Xps.Model.XpsFormat format)
    {
        if (Isxps.ExePath() is null)
        {
            OracleGate.Unavailable(Oracle.Isxps, "isxps.exe (Windows SDK) was not found.");
        }

        var work = NewWorkFolder();
        try
        {
            var fontName = "/Resources/Fonts/" + Guid.NewGuid().ToString().ToUpperInvariant() + ".odttf";
            // OpenXPS requires references in markup to be relative to the page part (/Documents/1/Pages/1.fpage); XPS accepts both forms
            var up = format == DRIT.Xps.Model.XpsFormat.OpenXps ? "../../.." : string.Empty;
            var tree = new DRIT.Xps.Model.Graphics.XpsFixedPageVisualTree { Width = 816, Height = 1056, Language = "en-US" };
            tree.Resources = new DRIT.Xps.Model.Graphics.XpsResourceDictionary();
            tree.Resources.Entries["b0"] = new DRIT.Xps.Model.Graphics.XpsSolidColorBrush { Color = DRIT.Xps.Model.Graphics.XpsColor.Black };
            var canvas = new DRIT.Xps.Model.Graphics.XpsCanvasNode { Uid = "c1" };
            var figure = new DRIT.Xps.Model.Graphics.XpsPathFigure { StartPoint = new DRIT.Xps.Model.Graphics.XpsPoint(10, 10), IsFilled = false };
            figure.Segments.Add(new DRIT.Xps.Model.Graphics.XpsPolyLineSegment { Points = new[] { new DRIT.Xps.Model.Graphics.XpsPoint(100, 10), new DRIT.Xps.Model.Graphics.XpsPoint(100, 100) } });
            var geometry = new DRIT.Xps.Model.Graphics.XpsPathGeometry();
            geometry.Figures.Add(figure);
            // an arc in a figure that is not filled is written as a structured element: its RotationAngle is required, also when it is 0
            var arcFigure = new DRIT.Xps.Model.Graphics.XpsPathFigure { StartPoint = new DRIT.Xps.Model.Graphics.XpsPoint(200, 10), IsFilled = false };
            arcFigure.Segments.Add(new DRIT.Xps.Model.Graphics.XpsArcSegment
            {
                Point = new DRIT.Xps.Model.Graphics.XpsPoint(260, 10),
                Size = new DRIT.Xps.Model.Graphics.XpsSize(30, 30),
                SweepDirection = DRIT.Xps.Model.Graphics.XpsSweepDirection.Clockwise,
            });
            geometry.Figures.Add(arcFigure);
            canvas.Children.Add(new DRIT.Xps.Model.Graphics.XpsPathNode
            {
                Data = geometry,
                Fill = new DRIT.Xps.Model.Graphics.XpsImageBrush
                {
                    ImageSource = up + "/Resources/Images/1.png",
                    Viewport = new DRIT.Xps.Model.Graphics.XpsRect(0, 0, 100, 100),
                    Viewbox = new DRIT.Xps.Model.Graphics.XpsRect(0, 0, 1, 1),
                },
                Stroke = new DRIT.Xps.Model.Graphics.XpsLinearGradientBrush
                {
                    StartPoint = new DRIT.Xps.Model.Graphics.XpsPoint(0, 0),
                    EndPoint = new DRIT.Xps.Model.Graphics.XpsPoint(100, 0),
                    GradientStops =
                    {
                        new DRIT.Xps.Model.Graphics.XpsGradientStop { Color = DRIT.Xps.Model.Graphics.XpsColor.Black, Offset = 0 },
                        new DRIT.Xps.Model.Graphics.XpsGradientStop { Color = DRIT.Xps.Model.Graphics.XpsColor.FromArgb(255, 255, 0, 0), Offset = 1 },
                    },
                },
            });
            canvas.Children.Add(new DRIT.Xps.Model.Graphics.XpsGlyphsNode
            {
                FontUri = up + fontName,
                FontRenderingEmSize = 12,
                OriginX = 10,
                OriginY = 200,
                UnicodeString = "{Hello}",
                Language = "hu-HU",
                Fill = new DRIT.Xps.Model.Graphics.XpsSolidColorBrush { Color = DRIT.Xps.Model.Graphics.XpsColor.Black },
            });
            tree.Children.Add(canvas);

            var model = new DRIT.Xps.Model.XpsPackage { Format = format };
            model.Documents.Add(new DRIT.Xps.Model.XpsFixedDocument());
            var page = new DRIT.Xps.Model.XpsFixedPage { Width = 816, Height = 1056, Language = "en-US", RawXml = new DRIT.Xps.Serialization.GraphicsWriter.XpsGraphicsWriter().WriteFixedPage(tree, format) };
            var required = format == DRIT.Xps.Model.XpsFormat.OpenXps ? XpsRelationshipTypes.OpenXpsRequiredResource : XpsRelationshipTypes.RequiredResource;
            page.Relationships.Add(new DRIT.Xps.Model.XpsRelationship { Id = "rId1", RelationshipType = required, TargetUri = fontName });
            page.Relationships.Add(new DRIT.Xps.Model.XpsRelationship { Id = "rId2", RelationshipType = required, TargetUri = "/Resources/Images/1.png" });
            model.Documents[0].Pages.Add(page);
            model.UnknownParts[fontName] = ObfuscatedFont(fontName);
            model.PartContentTypes[fontName] = "application/vnd.ms-package.obfuscated-opentype";
            model.UnknownParts["/Resources/Images/1.png"] = Png;
            model.PartContentTypes["/Resources/Images/1.png"] = "image/png";

            var path = Path.Combine(work, format == DRIT.Xps.Model.XpsFormat.OpenXps ? "graphics.oxps" : "graphics.xps");
            using (var file = File.Create(path))
            {
                new XpsPackageWriter().Write(model, file);
            }

            var verdict = Isxps.Run(Slashed(path));

            Assert.AreEqual("Pass", verdict.Verdict, string.Join(Environment.NewLine, verdict.Problems));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }
}
