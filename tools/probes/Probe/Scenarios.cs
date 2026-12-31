using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Options;
using DRIT.Xps.Packaging.Opc;
using DRIT.Xps.Serialization;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;

internal static class Scenarios
{
    private const string Fp = "http://schemas.microsoft.com/xps/2005/06";

    internal static int Run(string[] args)
    {
        if (args.Length < 2 || args[0] != "scn")
        {
            Console.WriteLine("Probe scn <corpus dir out | bomb | bomb-lying | bomb-many | dtd | laughs | nonseekable | disposed | openfile | geom <data> | deep <n> | determinism | graphics | glyphlang | uri | rels | folders | api | parsers | readopts | unknownparts>");
            return 2;
        }

        var rest = args.Skip(2).ToArray();
        switch (args[1])
        {
            case "corpus": return Corpus(rest[0], rest[1]);
            case "bomb": return Bomb(300, lying: false);
            case "bomb-lying": return Bomb(int.Parse(rest.Length > 0 ? rest[0] : "200"), lying: true);
            case "bomb-many": return BombMany();
            case "dtd": return Dtd();
            case "laughs": return Laughs();
            case "nonseekable": return NonSeekable();
            case "disposed": return Disposed();
            case "openfile": return OpenFile();
            case "geom": return Geom(rest[0]);
            case "deep": return Deep(int.Parse(rest[0]));
            case "determinism": return Determinism();
            case "graphics": return Graphics();
            case "glyphlang": return GlyphLang();
            case "uri": return Uri();
            case "rels": return Rels();
            case "folders": return Folders();
            case "api": return Api();
            case "parsers": return Parsers();
            case "readopts": return ReadOpts();
            case "unknownparts": return UnknownParts(rest[0], rest[1]);
            case "isxps": return IsxpsFile(rest[0]);
            case "reread": return Reread(rest[0]);
            case "resources": return Resources();
            case "writer-edge": return WriterEdge();
            case "mapcorpus": return MapCorpus(rest[0], rest[1]);
            case "utf16": return Utf16();
            case "generated": return Generated(rest.Length > 0 ? rest[0] : Path.GetTempPath());
            case "render": return RenderPages(rest);
            default: Console.WriteLine("unknown scenario"); return 2;
        }
    }

    // ---- render ----------------------------------------------------------------------------------------------------

    // render <outDir> <width> <file-or-dir>...: one PNG per page of every .xps/.oxps found, and manifest.tsv (id, page, png, source, error, notes) that
    // tools/rendering/compare.py reads. `notes` lists what the renderer reported it did not draw (diagnostic code and count, per page).
    private static int RenderPages(string[] rest)
    {
        if (rest.Length < 3)
        {
            Console.WriteLine("render <outDir> <width> <file-or-dir>...");
            return 2;
        }

        var outDir = rest[0];
        var width = int.Parse(rest[1]);
        Directory.CreateDirectory(outDir);

        var manifest = new StringBuilder("id\tpage\tpng\tsource\terror\tnotes\n");
        var files = 0;
        var rendered = 0;
        foreach (var input in rest.Skip(2))
        {
            var sources = Directory.Exists(input)
                ? Directory.GetFiles(input, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".xps", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".oxps", StringComparison.OrdinalIgnoreCase))
                    .Where(f => !f.Contains("malformed", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.Ordinal)
                    .Select(f => (Path: f, Id: Path.ChangeExtension(Path.GetRelativePath(input, f), null)!.Replace('\\', '/').Replace('/', '_')))
                : new[] { (Path: input, Id: Path.GetFileNameWithoutExtension(input)) };

            foreach (var (path, id) in sources)
            {
                files++;
                try
                {
                    var package = XpsPackage.Load(path);
                    using var renderer = new DRIT.Xps.Rendering.XpsRenderer(package);
                    for (var i = 0; i < renderer.PageCount; i++)
                    {
                        var diagnostics = new DRIT.Xps.Rendering.XpsRenderDiagnostics();
                        var options = new DRIT.Xps.Rendering.XpsImageSaveOptions(DRIT.Xps.Rendering.XpsImageSaveFormat.Png) { PageIndex = i, Width = width, Diagnostics = diagnostics };
                        var png = renderer.RenderToImage(options);
                        var name = id + "_p" + (i + 1).ToString("00") + ".png";
                        File.WriteAllBytes(Path.Combine(outDir, name), png);
                        var notes = string.Join(" ", diagnostics.Items.Select(d => d.Code + "x" + d.Count));
                        manifest.Append(id).Append('\t').Append(i + 1).Append('\t').Append(name).Append('\t').Append(path).Append("\t\t").Append(notes).Append('\n');
                        rendered++;
                    }
                }
                catch (Exception ex)
                {
                    manifest.Append(id).Append("\t0\t\t").Append(path).Append('\t').Append(Trunc(ex.GetType().Name + ": " + ex.Message, 200)).Append("\t\n");
                }
            }
        }

        File.WriteAllText(Path.Combine(outDir, "manifest.tsv"), manifest.ToString());
        Console.WriteLine("render: " + files + " files, " + rendered + " pages -> " + outDir);
        return 0;
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static string Trunc(string? s, int n = 140)
    {
        s = (s ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        return s.Length <= n ? s : s.Substring(0, n) + "...";
    }

    private static byte[] Zip(params (string Name, byte[] Data)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            foreach (var (name, data) in entries)
            {
                var e = zip.CreateEntry(name);
                using var s = e.Open();
                s.Write(data, 0, data.Length);
            }
        }
        return ms.ToArray();
    }

    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    private static string ContentTypes() =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
        + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
        + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
        + "<Override PartName=\"/FixedDocSeq.fdseq\" ContentType=\"application/vnd.ms-package.xps-fixeddocumentsequence+xml\"/>"
        + "<Override PartName=\"/Documents/1/FixedDoc.fdoc\" ContentType=\"application/vnd.ms-package.xps-fixeddocument+xml\"/>"
        + "<Override PartName=\"/Documents/1/Pages/1.fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\"/></Types>";

    private static string RootRels(string extra = "") =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/xps/2005/06/fixedrepresentation\" Target=\"FixedDocSeq.fdseq\"/>" + extra + "</Relationships>";

    private static string Seq(string source = "/Documents/1/FixedDoc.fdoc", string prolog = "") =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + prolog + "<FixedDocumentSequence xmlns=\"" + Fp + "\"><DocumentReference Source=\"" + source + "\"/></FixedDocumentSequence>";

    private static string Doc() =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><FixedDocument xmlns=\"" + Fp + "\"><PageContent Source=\"Pages/1.fpage\"/></FixedDocument>";

    private static string Page(string body = "", string prolog = "", string width = "816") =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + prolog + "<FixedPage xmlns=\"" + Fp + "\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" Width=\"" + width + "\" Height=\"1056\" xml:lang=\"en-US\">" + body + "</FixedPage>";

    private static byte[] MinimalPackage(string page, string seq = "", string doc = "", params (string, byte[])[] extra)
    {
        var entries = new List<(string, byte[])>
        {
            ("[Content_Types].xml", Bytes(ContentTypes())),
            ("_rels/.rels", Bytes(RootRels())),
            ("FixedDocSeq.fdseq", Bytes(seq.Length > 0 ? seq : Seq())),
            ("Documents/1/FixedDoc.fdoc", Bytes(doc.Length > 0 ? doc : Doc())),
            ("Documents/1/Pages/1.fpage", Bytes(page)),
        };
        entries.AddRange(extra);
        return Zip(entries.ToArray());
    }

    private static string Mb(long bytes) => (bytes / 1024 / 1024) + " MB";

    private static string Peak() => Mb(Process.GetCurrentProcess().PeakWorkingSet64);

    // ---- corpus ----------------------------------------------------------------------------------------------------

    private static int Corpus(string dir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var rows = new List<string> { "file\tsource_isxps\tread\tdocs\tpages\tunknown_parts\tdiagnostics\twrite\toutput_isxps\tfirst_output_problems" };
        int srcPass = 0, readOk = 0, writeOk = 0, outPass = 0, total = 0, worse = 0;
        foreach (var path in Directory.EnumerateFiles(dir).Where(p => p.EndsWith(".xps", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".oxps", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal))
        {
            total++;
            var name = Path.GetFileName(path);
            var src = Isxps.Run(path);
            if (src.Verdict == "Pass") srcPass++;

            string read = "ok";
            XpsPackage? doc = null;
            try
            {
                using var fs = File.OpenRead(path);
                doc = new XpsPackageReader().Read(fs);
                readOk++;
            }
            catch (Exception ex)
            {
                read = ex.GetType().Name + ": " + Trunc(ex.Message, 90);
            }

            string write = "-";
            string output = "-";
            string problems = "";
            if (doc is not null)
            {
                var outPath = Path.Combine(outDir, name);
                try
                {
                    using (var fs = File.Create(outPath))
                    {
                        new XpsPackageWriter().Write(doc, fs);
                    }

                    write = "ok";
                    writeOk++;
                    var o = Isxps.Run(outPath);
                    output = Isxps.Summary(o);
                    if (o.Verdict == "Pass") outPass++;
                    if (src.Verdict == "Pass" && o.Verdict != "Pass") worse++;
                    problems = string.Join(" | ", o.Problems.Where(p => !src.Problems.Contains(p)).Take(4).Select(p => Trunc(p, 160)));
                }
                catch (Exception ex)
                {
                    write = ex.GetType().Name + ": " + Trunc(ex.Message, 90);
                }
            }

            var pages = doc?.Documents.Sum(d => d.Pages.Count) ?? 0;
            rows.Add($"{name}\t{Isxps.Summary(src)}\t{read}\t{doc?.Documents.Count ?? 0}\t{pages}\t{doc?.UnknownParts.Count ?? 0}\t{doc?.Diagnostics.Count ?? 0}\t{write}\t{output}\t{problems}");
            Console.WriteLine($"{name,-48} src={Isxps.Summary(src),-24} read={read,-12} out={output}");
        }

        File.WriteAllLines(Path.Combine(outDir, "corpus.tsv"), rows);
        Console.WriteLine($"files {total}; source passes isxps {srcPass}; read ok {readOk}; write ok {writeOk}; output passes isxps {outPass}; source passed but output fails {worse}");
        return 0;
    }

    // ---- limits ----------------------------------------------------------------------------------------------------

    private static byte[] BigZeroPackage(int megabytes, bool lying)
    {
        byte[] page;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] data)
                {
                    var e = zip.CreateEntry(name);
                    using var s = e.Open();
                    s.Write(data, 0, data.Length);
                }

                Add("[Content_Types].xml", Bytes(ContentTypes()));
                Add("_rels/.rels", Bytes(RootRels()));
                Add("FixedDocSeq.fdseq", Bytes(Seq()));
                Add("Documents/1/FixedDoc.fdoc", Bytes(Doc()));
                var entry = zip.CreateEntry("Documents/1/Pages/1.fpage");
                using var stream = entry.Open();
                var head = Bytes("<?xml version=\"1.0\"?><FixedPage xmlns=\"" + Fp + "\" Width=\"1\" Height=\"1\" xml:lang=\"en\"><!--");
                stream.Write(head, 0, head.Length);
                var chunk = new byte[1024 * 1024];
                Array.Fill(chunk, (byte)'a');
                for (var i = 0; i < megabytes; i++) stream.Write(chunk, 0, chunk.Length);
                var tail = Bytes("--></FixedPage>");
                stream.Write(tail, 0, tail.Length);
            }

            page = ms.ToArray();
        }

        if (!lying) return page;

        // make the central directory and the local header claim 1,000 bytes of content for every entry (the data is unchanged)
        for (var i = 0; i + 30 < page.Length; i++)
        {
            if (page[i] == 0x50 && page[i + 1] == 0x4B && page[i + 2] == 0x03 && page[i + 3] == 0x04) PatchSize(page, i + 22);
            if (page[i] == 0x50 && page[i + 1] == 0x4B && page[i + 2] == 0x01 && page[i + 3] == 0x02) PatchSize(page, i + 24);
        }

        return page;
    }

    private static void PatchSize(byte[] data, int offset)
    {
        var current = BitConverter.ToUInt32(data, offset);
        if (current < 100_000) return; // leave the small entries alone
        BitConverter.GetBytes(1000u).CopyTo(data, offset);
    }

    private static int Bomb(int megabytes, bool lying)
    {
        var package = BigZeroPackage(megabytes, lying);
        Console.WriteLine($"package {package.Length / 1024} KB, content {megabytes} MB, lying central directory: {lying}");
        var sw = Stopwatch.StartNew();
        try
        {
            var doc = new XpsPackageReader().Read(new MemoryStream(package));
            Console.WriteLine($"READ OK after {sw.ElapsedMilliseconds} ms, pages {doc.Documents.Sum(d => d.Pages.Count)}, raw xml length {doc.Documents[0].Pages[0].RawXml?.Length}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{ex.GetType().Name} after {sw.ElapsedMilliseconds} ms: {Trunc(ex.Message)}");
        }

        Console.WriteLine("peak working set " + Peak());
        return 0;
    }

    private static int BombMany()
    {
        // 9,999 entries of 20 KB each (about 200 MB): inside both guards, and all of it is held in memory several times
        var entries = new List<(string, byte[])>
        {
            ("[Content_Types].xml", Bytes(ContentTypes())),
            ("_rels/.rels", Bytes(RootRels())),
            ("FixedDocSeq.fdseq", Bytes(Seq())),
            ("Documents/1/FixedDoc.fdoc", Bytes(Doc())),
            ("Documents/1/Pages/1.fpage", Bytes(Page())),
        };
        var blob = new byte[20 * 1024];
        for (var i = 0; i < 9_990; i++) entries.Add(("Resources/blob" + i + ".bin", blob));
        var package = Zip(entries.ToArray());
        Console.WriteLine($"package {package.Length / 1024} KB, {entries.Count} entries");
        var sw = Stopwatch.StartNew();
        var doc = new XpsPackageReader().Read(new MemoryStream(package));
        Console.WriteLine($"READ OK after {sw.ElapsedMilliseconds} ms, unknown parts {doc.UnknownParts.Count}, peak working set {Peak()}");
        return 0;
    }

    // ---- XML hardening ---------------------------------------------------------------------------------------------

    private static int Dtd()
    {
        // an internal entity in the page, and one that names the part a DocumentReference points at
        var prolog = "<!DOCTYPE FixedPage [<!ENTITY w \"816\">]>";
        var page = Page(prolog: prolog, width: "&w;");
        var seqProlog = "<!DOCTYPE FixedDocumentSequence [<!ENTITY d \"/Documents/1/FixedDoc.fdoc\">]>";
        var package = MinimalPackage(page, Seq("&d;", seqProlog));
        XpsPackage doc;
        try
        {
            doc = new XpsPackageReader().Read(new MemoryStream(package));
        }
        catch (InvalidDataException ex)
        {
            Console.WriteLine("REFUSED: " + ex.Message);
            return 0;
        }

        Console.WriteLine($"document sequence with an entity Source read: {doc.Documents.Count} document(s), diagnostics: {string.Join("; ", doc.Diagnostics)}");
        var p = doc.Documents[0].Pages[0];
        Console.WriteLine($"page width from entity: {p.Width} (816 means the entity was expanded); raw xml keeps DOCTYPE: {p.RawXml!.Contains("DOCTYPE")}");
        using var ms = new MemoryStream();
        new XpsPackageWriter().Write(doc, ms);
        using var zip = new ZipArchive(new MemoryStream(ms.ToArray()));
        using var reader = new StreamReader(zip.GetEntry("Documents/1/Pages/1.fpage")!.Open());
        Console.WriteLine("DOCTYPE written back to the saved page: " + reader.ReadToEnd().Contains("DOCTYPE"));
        return 0;
    }

    private static int Laughs()
    {
        var sb = new StringBuilder("<!DOCTYPE FixedPage [<!ENTITY l0 \"lol\">");
        for (var i = 1; i <= 9; i++)
        {
            sb.Append($"<!ENTITY l{i} \"");
            for (var k = 0; k < 10; k++) sb.Append($"&l{i - 1};");
            sb.Append("\">");
        }
        sb.Append("]>");
        var page = Page("<Canvas Name=\"&l9;\"/>", sb.ToString());
        var package = MinimalPackage(page);
        var sw = Stopwatch.StartNew();
        try
        {
            var doc = new XpsPackageReader().Read(new MemoryStream(package));
            Console.WriteLine($"READ OK after {sw.ElapsedMilliseconds} ms; diagnostics: {string.Join("; ", doc.Diagnostics.Select(d => Trunc(d)))}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{ex.GetType().Name} after {sw.ElapsedMilliseconds} ms: {Trunc(ex.Message)}");
        }

        Console.WriteLine("peak working set " + Peak());
        return 0;
    }

    // ---- stream handling -------------------------------------------------------------------------------------------

    private sealed class ForwardOnlyStream : Stream
    {
        private readonly Stream _inner;
        public ForwardOnlyStream(Stream inner) { _inner = inner; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static int NonSeekable()
    {
        var package = MinimalPackage(Page());
        try
        {
            new XpsPackageReader().Read(new ForwardOnlyStream(new MemoryStream(package)));
            Console.WriteLine("read from a forward-only stream: OK");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"read from a forward-only stream: {ex.GetType().Name}: {Trunc(ex.Message)}");
        }

        return 0;
    }

    private static int Disposed()
    {
        var package = MinimalPackage(Page());
        var ms = new MemoryStream(package);
        new XpsPackageReader().Read(ms);
        Console.WriteLine($"caller's stream after Read: CanRead={ms.CanRead} (false means the reader closed it)");
        var output = new MemoryStream();
        new XpsPackageWriter().Write(new XpsPackageReader().Read(new MemoryStream(package)), output);
        Console.WriteLine($"caller's stream after Write: CanWrite={output.CanWrite}, length {output.Length}");
        return 0;
    }

    private static int OpenFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "xps-probe-not-a-package.txt");
        File.WriteAllText(path, "this is not a package");
        try { new XpsPackageReader().Read(path); }
        catch (Exception ex) { Console.WriteLine($"XpsPackageReader.Read(not a package): {ex.GetType().Name}: {Trunc(ex.Message)}"); }
        try
        {
            File.Delete(path);
            Console.WriteLine("file can be deleted after the failed Open: the handle was released");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"file cannot be deleted after the failed Open: {ex.GetType().Name} (the handle leaked)");
        }

        var real = Path.Combine(Path.GetTempPath(), "xps-probe-readonly.xps");
        File.WriteAllBytes(real, MinimalPackage(Page()));
        File.SetAttributes(real, FileAttributes.ReadOnly);
        try
        {
            new XpsPackageReader().Read(real);
            Console.WriteLine("XpsPackageReader.Read(read-only file): OK");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"XpsPackageReader.Read(read-only file): {ex.GetType().Name}: {Trunc(ex.Message)}");
        }
        finally
        {
            File.SetAttributes(real, FileAttributes.Normal);
            File.Delete(real);
        }

        return 0;
    }

    // ---- parsers and visual tree -----------------------------------------------------------------------------------

    private static XpsFixedPageVisualTree? Map(string pageXml, out IList<string> diagnostics, out IReadOnlyList<DRIT.Xps.Validation.ValidationIssue> issues)
    {
        var result = new XpsGraphicsReader().ReadFixedPage(pageXml);
        diagnostics = result.Diagnostics.ToList();
        issues = result.Issues;
        return result.Tree;
    }

    private static int Geom(string data)
    {
        var xml = Page("<Path Data=\"" + data + "\" Fill=\"#FF000000\"/>");
        var tree = Map(xml, out var diag, out var issues);
        var path = (XpsPathNode)tree!.Children[0];
        Console.WriteLine($"Data=\"{data}\" -> figures {path.Data?.Figures.Count}; segments {path.Data?.Figures.Sum(f => f.Segments.Count)}; issues: {string.Join("; ", issues.Select(i => i.Code))}");
        return 0;
    }

    private static int Deep(int depth)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < depth; i++) sb.Append("<Canvas>");
        for (var i = 0; i < depth; i++) sb.Append("</Canvas>");
        var xml = Page(sb.ToString());
        Console.WriteLine($"nesting depth {depth}");
        XpsFixedPageVisualTree? tree;
        IList<string> diag;
        IReadOnlyList<DRIT.Xps.Validation.ValidationIssue> issues;
        try
        {
            tree = Map(xml, out diag, out issues);
        }
        catch (InvalidDataException ex)
        {
            Console.WriteLine("REFUSED: " + ex.Message);
            return 0;
        }

        Console.WriteLine($"mapped, top-level children {tree!.Children.Count}");
        return 0;
    }

    // A package built from nothing but the model (pages written by FixedPageSerializer and by the graphics writer), judged by isXPS.
    private static int Generated(string outDir)
    {
        var tree = new XpsFixedPageVisualTree { Width = 816, Height = 1056 };
        tree.Children.Add(new XpsCanvasNode());
        var document = new XpsPackage();
        var fixedDocument = new XpsFixedDocument { DocumentIndex = 1 };
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 1, Width = 816, Height = 1056 });
        fixedDocument.Pages.Add(new XpsFixedPage { PageIndex = 2, Width = 816, Height = 1056, Language = "hu-HU", RawXml = new XpsGraphicsWriter().WriteFixedPage(tree) });
        document.Documents.Add(fixedDocument);

        Directory.CreateDirectory(outDir);
        var path = Path.Combine(outDir, "generated.xps");
        using (var file = File.Create(path))
            new XpsPackageWriter().Write(document, file);

        var result = Isxps.Run(path.Replace('\\', '/'));
        Console.WriteLine($"isXPS on a generated package: {Isxps.Summary(result)}");
        foreach (var problem in result.Problems) Console.WriteLine("  " + problem);
        return 0;
    }

    private static int Parsers()
    {
        var parser = typeof(XpsPackageReader).Assembly.GetType("DRIT.Xps.Serialization.Mapping.XpsPrimitiveParser")!;
        bool Try(string method, string? value, out object? result)
        {
            var m = parser.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            var parameters = new object?[] { value, null };
            var ok = (bool)m.Invoke(null, parameters)!;
            result = parameters[1];
            return ok;
        }

        foreach (var color in new[] { "#FF8040", "#80FF8040", "sc#1,0.5,0.25,0.125", "sc#0.5,0.25,0.125", "#GGGGGG", " 12345", "#12345 ", "/Resources/p.icc #FF,0.1,0.2,0.3", "sc#1,NaN,0,0" })
        {
            var ok = Try("TryParseColor", color, out var r);
            Console.WriteLine($"color \"{color}\" -> {(ok ? r!.ToString() : "REJECTED")}");
        }

        foreach (var point in new[] { "1,2", "1, 2", "NaN,Infinity", "1e400,2", "1;2" })
        {
            var ok = Try("TryParsePoint", point, out var r);
            Console.WriteLine($"point \"{point}\" -> {(ok ? r!.ToString() : "REJECTED")}");
        }

        var points = parser.GetMethod("ParsePoints", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        foreach (var text in new[] { "1,2 3,4", "1, 2 3, 4", "1,2  3,4  5", "1 2 3 4" })
        {
            var list = (System.Collections.IEnumerable)points.Invoke(null, new object?[] { text })!;
            Console.WriteLine($"points \"{text}\" -> {list.Cast<object>().Count()} point(s) kept, no diagnostic");
        }

        // abbreviated data that must keep every figure
        foreach (var data in new[] { "M 0,0 L 10,0 10,10 Z M 20,20 L 30,30", "M 0,0 L 10,0 Z m 5,5 l 5,5", "M10,10 L20,20 z L 30,30", "F1 M 0,0 L 1,1", "M 0,0 A 5,5 0 0 1 10,10", "M 0,0 L 1e2,3" })
        {
            var tree = Map(Page("<Path Data=\"" + data + "\"/>"), out _, out var issues);
            var geometry = ((XpsPathNode)tree!.Children[0]).Data!;
            var starts = string.Join(" ", geometry.Figures.Select(f => f.StartPoint.ToString()));
            Console.WriteLine($"data \"{data}\" -> figures [{starts}] segments {geometry.Figures.Sum(f => f.Segments.Count)}; issues {string.Join(",", issues.Select(i => i.Code))}");
        }

        return 0;
    }

    private static int Graphics()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        var tree = new XpsFixedPageVisualTree { Width = 816, Height = 1056, Language = "en-US" };
        var image = new XpsImageBrush { ImageSource = "/Resources/a.png", Viewport = new XpsRect(0, 0, 100, 100), Viewbox = new XpsRect(0, 0, 1, 1) };
        var gradient = new XpsLinearGradientBrush { StartPoint = new XpsPoint(0, 0), EndPoint = new XpsPoint(1, 0) };
        gradient.GradientStops.Add(new XpsGradientStop { Color = XpsColor.Black, Offset = 0 });
        gradient.GradientStops.Add(new XpsGradientStop { Color = XpsColor.FromArgb(255, 255, 0, 0), Offset = 1 });
        var geometry = new XpsPathGeometry();
        var figure = new XpsPathFigure { StartPoint = new XpsPoint(10, 10), IsClosed = true, IsFilled = false };
        figure.Segments.Add(new XpsPolyLineSegment { Points = new[] { new XpsPoint(90, 10), new XpsPoint(90, 90) } });
        geometry.Figures.Add(figure);
        tree.Children.Add(new XpsPathNode { Data = geometry, Fill = image });
        tree.Children.Add(new XpsPathNode { Data = geometry, Fill = gradient, Stroke = new XpsSolidColorBrush { Color = XpsColor.Black } });

        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);
        Console.WriteLine(xml);
        Console.WriteLine();
        Console.WriteLine("figure written with IsFilled=false: " + (xml.Contains("IsFilled") ? "kept" : "LOST (abbreviated form has no IsFilled)"));

        var doc = new XpsPackage();
        var fd = new XpsFixedDocument { DocumentIndex = 1 };
        fd.Pages.Add(new XpsFixedPage { RawXml = xml });
        doc.Documents.Add(fd);
        doc.UnknownParts["/Resources/a.png"] = png;
        var path = Path.Combine(Path.GetTempPath(), "xps-probe-graphics.xps");
        using (var fs = File.Create(path)) new XpsPackageWriter().Write(doc, fs);
        var r = Isxps.Run(path);
        Console.WriteLine("isxps on a package built from the writer's output: " + Isxps.Summary(r));
        foreach (var p in r.Problems.Take(12)) Console.WriteLine("  " + Trunc(p, 220));

        // the mapper on a real image brush
        var real = Page("<Path Data=\"M 0,0 L 10,0 10,10 Z\"><Path.Fill><ImageBrush ImageSource=\"/Resources/a.png\" Viewbox=\"0,0,1,1\" Viewport=\"0,0,100,100\" ViewboxUnits=\"Absolute\" ViewportUnits=\"Absolute\"/></Path.Fill></Path>");
        Map(real, out _, out var issues);
        Console.WriteLine("mapping a valid ImageBrush (ViewboxUnits=Absolute): " + (issues.Count == 0 ? "no issue" : string.Join("; ", issues.Select(i => i.Code + ": " + i.Message))));
        return 0;
    }

    private static int GlyphLang()
    {
        var tree = new XpsFixedPageVisualTree { Width = 10, Height = 10, Language = "en-US" };
        tree.Children.Add(new XpsGlyphsNode { FontUri = "/Resources/f.odttf", FontRenderingEmSize = 12, UnicodeString = "{Hello}", Language = "en-US" });
        try
        {
            Console.WriteLine(new XpsGraphicsWriter().WriteFixedPage(tree));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"writing a Glyphs element with Language set: {ex.GetType().Name}: {Trunc(ex.Message)}");
        }

        tree.Children.Clear();
        tree.Children.Add(new XpsGlyphsNode { FontUri = "/Resources/f.odttf", FontRenderingEmSize = 12, UnicodeString = "{Hello}" });
        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);
        Console.WriteLine("UnicodeString \"{Hello}\" written as: " + xml.Substring(xml.IndexOf("UnicodeString", StringComparison.Ordinal), 24) + "   (the standard requires the {} prefix)");
        var read = Page("<Glyphs FontUri=\"/f.odttf\" FontRenderingEmSize=\"12\" OriginX=\"0\" OriginY=\"0\" UnicodeString=\"{}{Hello}\" xml:lang=\"hu-HU\"/>");
        var mapped = Map(read, out _, out _);
        var glyphs = (XpsGlyphsNode)mapped!.Children[0];
        Console.WriteLine($"reading UnicodeString=\"{{}}{{Hello}}\": model has \"{glyphs.UnicodeString}\"; xml:lang=hu-HU read as Language \"{glyphs.Language}\"");
        return 0;
    }

    // ---- determinism and structure ---------------------------------------------------------------------------------

    private static int Determinism()
    {
        byte[] Write()
        {
            var doc = new XpsPackageReader().Read(new MemoryStream(MinimalPackage(Page())));
            using var ms = new MemoryStream();
            new XpsPackageWriter().Write(doc, ms, new XpsWriteOptions { DeterministicOutput = true });
            return ms.ToArray();
        }

        var first = Write();
        Thread.Sleep(2100);
        var second = Write();
        Console.WriteLine($"DeterministicOutput=true, two writes 2.1 s apart: {(first.AsSpan().SequenceEqual(second) ? "identical bytes" : "DIFFERENT bytes")} ({first.Length} / {second.Length})");
        return 0;
    }

    // the URI helper is internal now (the OPC layer is not public API): the probe reaches it by reflection
    private static string UriHelper(string method, System.Uri source, System.Uri target)
    {
        var type = typeof(XpsPackage).Assembly.GetType("DRIT.Xps.Packaging.Opc.ZipPackUriHelper", throwOnError: true)!;
        var call = type.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        return ((System.Uri)call.Invoke(null, new object[] { source, target })!).OriginalString;
    }

    private static int Uri()
    {
        void Resolve(string source, string target, string expected)
        {
            var actual = UriHelper("ResolvePartUri", new System.Uri(source, UriKind.RelativeOrAbsolute), new System.Uri(target, UriKind.RelativeOrAbsolute));
            Console.WriteLine($"{(actual == expected ? "ok  " : "BAD ")} Resolve({source}, {target}) = {actual}   expected {expected}");
        }

        Resolve("/Documents/1/FixedDoc.fdoc", "Pages/1.fpage", "/Documents/1/Pages/1.fpage");
        Resolve("/Documents/1/FixedDoc.fdoc", "./Pages/1.fpage", "/Documents/1/Pages/1.fpage");
        Resolve("/Documents/1/FixedDoc.fdoc", "Pages/./1.fpage", "/Documents/1/Pages/1.fpage");
        Resolve("/Documents/1/FixedDoc.fdoc", "Pages/x/../1.fpage", "/Documents/1/Pages/1.fpage");
        Resolve("/Documents/1/Pages/1.fpage", "../../../Resources/f.odttf", "/Resources/f.odttf");
        Resolve("/Documents/1/Pages/1.fpage", "../../../../Resources/f.odttf", "/Resources/f.odttf");
        Resolve("/Documents/1/FixedDoc.fdoc", "Pages\\1.fpage", "/Documents/1/Pages/1.fpage");
        Resolve("/Documents/1/FixedDoc.fdoc", "/Resources/a b.png", "/Resources/a b.png");
        Resolve("/Documents/1/FixedDoc.fdoc", "mailto:a@b.c", "mailto:a@b.c");
        Resolve("/Documents/1/Pages/1.fpage", "/Resources/../Resources/x.png", "/Resources/x.png");

        void Relative(string source, string target, string expected)
        {
            var actual = UriHelper("GetRelativeUri", new System.Uri(source, UriKind.Relative), new System.Uri(target, UriKind.Relative));
            Console.WriteLine($"{(actual == expected ? "ok  " : "BAD ")} Relative({source}, {target}) = {actual}   expected {expected}");
        }

        Relative("/Documents/1/FixedDoc.fdoc", "/Documents/1/Pages/1.fpage", "Pages/1.fpage");
        Relative("/Documents/1/FixedDoc.fdoc", "/documents/1/pages/1.fpage", "pages/1.fpage");
        Relative("/FixedDocSeq.fdseq", "/Documents/1/FixedDoc.fdoc", "Documents/1/FixedDoc.fdoc");
        Relative("/Documents/1/Pages/1.fpage", "/Resources/f.odttf", "../../../Resources/f.odttf");
        Relative("/Documents/1/FixedDoc.fdoc", "Documents/1/Pages/1.fpage", "Pages/1.fpage");
        return 0;
    }

    private static int Rels()
    {
        // 1. two relationships of one id in the root relationships
        var duplicate = RootRels("<Relationship Id=\"rId1\" Type=\"http://example.org/other\" Target=\"x.xml\"/>");
        TryRead("duplicate relationship id", Zip(("[Content_Types].xml", Bytes(ContentTypes())), ("_rels/.rels", Bytes(duplicate)), ("FixedDocSeq.fdseq", Bytes(Seq())), ("Documents/1/FixedDoc.fdoc", Bytes(Doc())), ("Documents/1/Pages/1.fpage", Bytes(Page()))));

        // 2. a relationship id that is not rId<N>
        var named = RootRels("<Relationship Id=\"PictureId1\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail\" Target=\"thumb.png\"/>");
        TryRead("non-rId id on a root relationship", Zip(("[Content_Types].xml", Bytes(ContentTypes())), ("_rels/.rels", Bytes(named)), ("thumb.png", new byte[] { 1 }), ("FixedDocSeq.fdseq", Bytes(Seq())), ("Documents/1/FixedDoc.fdoc", Bytes(Doc())), ("Documents/1/Pages/1.fpage", Bytes(Page()))));

        // 3. the OPC layer is internal and read-only now (it had a public write API with a relationship id counter that went down,
        //    no way to save, and a second unused implementation: all deleted), so there is no package API left to probe here
        return 0;
    }

    private static void TryRead(string label, byte[] package)
    {
        try
        {
            var doc = new XpsPackageReader().Read(new MemoryStream(package));
            Console.WriteLine($"{label}: read OK; root relationships {doc.RootRelationships.Count}; diagnostics {doc.Diagnostics.Count}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{label}: {ex.GetType().Name}: {Trunc(ex.Message)}");
        }
    }

    private static int Folders()
    {
        // an archive with explicit folder entries (zip tools add them), then written back
        var package = Zip(
            ("[Content_Types].xml", Bytes(ContentTypes())),
            ("_rels/", new byte[0]),
            ("_rels/.rels", Bytes(RootRels())),
            ("Documents/", new byte[0]),
            ("Documents/1/", new byte[0]),
            ("FixedDocSeq.fdseq", Bytes(Seq())),
            ("Documents/1/FixedDoc.fdoc", Bytes(Doc())),
            ("Documents/1/Pages/1.fpage", Bytes(Page())));
        var doc = new XpsPackageReader().Read(new MemoryStream(package));
        Console.WriteLine("unknown parts read from an archive with folder entries: " + string.Join(", ", doc.UnknownParts.Keys));
        var path = Path.Combine(Path.GetTempPath(), "xps-probe-folders.xps");
        using (var fs = File.Create(path)) new XpsPackageWriter().Write(doc, fs);
        var r = Isxps.Run(path);
        Console.WriteLine("isxps on the rewritten package: " + Isxps.Summary(r));
        foreach (var p in r.Problems.Take(6)) Console.WriteLine("  " + Trunc(p, 200));
        return 0;
    }

    private static int UnknownParts(string source, string outDir)
    {
        Directory.CreateDirectory(outDir);
        using var fs = File.OpenRead(source);
        var doc = new XpsPackageReader().Read(fs);
        Console.WriteLine($"{Path.GetFileName(source)}: documents {doc.Documents.Count}, unknown parts {doc.UnknownParts.Count}");
        foreach (var key in doc.UnknownParts.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(40)) Console.WriteLine($"  {key} ({doc.UnknownParts[key].Length} bytes)");
        var output = Path.Combine(outDir, Path.GetFileName(source));
        using (var o = File.Create(output)) new XpsPackageWriter().Write(doc, o);
        using var zip = ZipFile.OpenRead(output);
        Console.WriteLine("output entries: " + string.Join(", ", zip.Entries.Select(e => e.FullName).Where(n => n.Contains("_rels")).Take(20)));
        using var types = new StreamReader(zip.GetEntry("[Content_Types].xml")!.Open());
        Console.WriteLine(types.ReadToEnd());
        return 0;
    }

    private static int MapCorpus(string dir, string outDir)
    {
        // every page of every readable file through the DTO reader and the mapper (issue codes), then through the graphics writer
        // (the rewritten page is put back into the package and judged by isXPS)
        Directory.CreateDirectory(outDir);
        var codes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var diagnostics = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var examples = new Dictionary<string, string>();
        int pages = 0, filesTried = 0, markupFail = 0, markupPass = 0, writerCrash = 0;
        var errorClasses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(dir).Where(p => p.EndsWith(".xps", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".oxps", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal))
        {
            XpsPackage doc;
            try { using var fs = File.OpenRead(path); doc = new XpsPackageReader().Read(fs); }
            catch { continue; }
            filesTried++;
            var crashed = false;
            foreach (var page in doc.Documents.SelectMany(d => d.Pages))
            {
                if (string.IsNullOrEmpty(page.RawXml)) continue;
                pages++;
                var mapped = new XpsGraphicsReader().ReadFixedPage(doc, page);
                var diag = mapped.Diagnostics;
                foreach (var issue in mapped.Issues)
                {
                    codes.TryGetValue(issue.Code, out var n); codes[issue.Code] = n + 1;
                    examples.TryAdd(issue.Code, Path.GetFileName(path) + ": " + issue.Message);
                }

                foreach (var d in diag)
                {
                    var key = System.Text.RegularExpressions.Regex.Replace(d, @"""[^""]*""|<[^>]*>", "_");
                    diagnostics.TryGetValue(key, out var n); diagnostics[key] = n + 1;
                    examples.TryAdd("D:" + key, Path.GetFileName(path) + ": " + d);
                }

                try { page.RawXml = new XpsGraphicsWriter().WriteFixedPage(mapped.Tree, doc.Format); }
                catch (Exception ex) { crashed = true; writerCrash++; examples.TryAdd("W:" + ex.GetType().Name, Path.GetFileName(path) + ": " + Trunc(ex.Message)); }
            }

            if (crashed) continue;
            var outPath = Path.Combine(outDir, Path.GetFileName(path));
            using (var o = File.Create(outPath)) new XpsPackageWriter().Write(doc, o);
            var r = Isxps.Run(outPath);
            var markup = r.Problems.Where(p => p.Contains("Markup is not conformant", StringComparison.Ordinal)).ToList();
            if (markup.Count > 0) markupFail++; else markupPass++;
            foreach (var p in markup)
            {
                foreach (var part in p.Split(" / ").Skip(1).Where(x => x.StartsWith("Info: Error", StringComparison.Ordinal)))
                {
                    var key = System.Text.RegularExpressions.Regex.Replace(part, @"At position \(\d+,\d+\) ", string.Empty).Replace("Info: ", string.Empty);
                    key = System.Text.RegularExpressions.Regex.Replace(key, @"Error #\d+: ", string.Empty);
                    errorClasses.TryGetValue(key, out var n); errorClasses[key] = n + 1;
                }
            }
        }

        Console.WriteLine($"files {filesTried}, pages {pages}; writer crashes {writerCrash}; rewritten packages: markup conformant {markupPass}, not conformant {markupFail}");
        Console.WriteLine("-- mapper issue codes (valid pages unless noted)");
        foreach (var c in codes.OrderByDescending(x => x.Value)) Console.WriteLine($"{c.Value,6}  {c.Key}   e.g. {Trunc(examples[c.Key], 150)}");
        Console.WriteLine("-- DTO reader diagnostics");
        foreach (var c in diagnostics.OrderByDescending(x => x.Value)) Console.WriteLine($"{c.Value,6}  {Trunc(c.Key, 120)}   e.g. {Trunc(examples["D:" + c.Key], 120)}");
        Console.WriteLine("-- isXPS markup errors in the rewritten pages");
        foreach (var c in errorClasses.OrderByDescending(x => x.Value).Take(25)) Console.WriteLine($"{c.Value,6}  {Trunc(c.Key, 200)}");
        foreach (var e in examples.Where(x => x.Key.StartsWith("W:", StringComparison.Ordinal))) Console.WriteLine($"writer exception {e.Key}: {e.Value}");
        return 0;
    }

    private static int Resources()
    {
        // the shapes the standard describes: a ResourceDictionary element inside Canvas.Resources, x:Key in the XPS key namespace
        const string keyNs = "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key";
        var spec = "<?xml version=\"1.0\"?><FixedPage xmlns=\"" + Fp + "\" xmlns:x=\"" + keyNs + "\" Width=\"100\" Height=\"100\" xml:lang=\"en\">"
            + "<FixedPage.Resources><ResourceDictionary><SolidColorBrush x:Key=\"b\" Color=\"#FF0000FF\"/>"
            + "<PathGeometry x:Key=\"g\" Figures=\"M 0,0 L 10,0 10,10 Z\"/></ResourceDictionary></FixedPage.Resources>"
            + "<Path Data=\"{StaticResource g}\" Fill=\"{StaticResource b}\"/></FixedPage>";
        Map(spec, out var diag, out var issues);
        Console.WriteLine("standard shape (ResourceDictionary wrapper, key namespace): diagnostics [" + string.Join("; ", diag) + "] issues [" + string.Join("; ", issues.Select(i => i.Code)) + "]");

        // the same dictionary written by the library's writer, read back by the library's reader
        var tree = new XpsFixedPageVisualTree { Width = 100, Height = 100, Language = "en", Resources = new XpsResourceDictionary() };
        tree.Resources.Entries["b"] = new XpsSolidColorBrush { Color = XpsColor.Black };
        var xml = new XpsGraphicsWriter().WriteFixedPage(tree);
        Console.WriteLine("written: " + xml);
        Map(xml, out var diag2, out _);
        var readBack = new XpsGraphicsReader().ReadFixedPage(xml);
        Console.WriteLine("read back: entries " + (readBack.Tree.Resources?.Entries.Count ?? -1) + " (written 1); diagnostics [" + string.Join("; ", diag2) + "]");

        // second figure of a path that starts with a relative move: the start is relative to where the first figure ended
        var tree2 = Map(Page("<Path Data=\"M 10,10 L 20,20 m 5,5 l 1,1\"/>"), out _, out _);
        var figures = ((XpsPathNode)tree2!.Children[0]).Data!.Figures;
        Console.WriteLine("M 10,10 L 20,20 m 5,5 l 1,1: second figure starts at " + figures[1].StartPoint + " (the standard: 25,25)");
        return 0;
    }

    private static int WriterEdge()
    {
        // 1. no documents; 2. two documents given the same part name; 3. a page whose part name leaves the package
        var doc = new XpsPackage();
        var path = Path.Combine(Path.GetTempPath(), "xps-probe-empty.xps");
        using (var fs = File.Create(path)) new XpsPackageWriter().Write(doc, fs);
        Console.WriteLine("no documents -> isxps: " + string.Join(" || ", Isxps.Run(path).Problems.Select(p => Trunc(p, 220))));

        var two = new XpsPackage();
        foreach (var marker in new[] { "FIRST", "SECOND" })
        {
            var fd = new XpsFixedDocument { DocumentIndex = 1, PartUri = "/Documents/1/FixedDoc.fdoc" };
            fd.Pages.Add(new XpsFixedPage { RawXml = Page("<Canvas Name=\"" + marker + "\"/>") });
            two.Documents.Add(fd);
        }

        using var ms = new MemoryStream();
        new XpsPackageWriter().Write(two, ms);
        using var zip = new ZipArchive(new MemoryStream(ms.ToArray()));
        Console.WriteLine("two documents with one PartUri -> entries " + string.Join(", ", zip.Entries.Select(e => e.FullName).Where(n => n.EndsWith(".fpage", StringComparison.Ordinal) || n.EndsWith(".fdoc", StringComparison.Ordinal))) + " (the second silently replaced the first)");

        foreach (var uri in new[] { "/../evil.fpage", "/Documents/1/Pages/a b.fpage", "/Documents/1/Pages/á.fpage", "Pages\\1.fpage" })
        {
            var d = new XpsPackage();
            var fd = new XpsFixedDocument { DocumentIndex = 1 };
            fd.Pages.Add(new XpsFixedPage { PartUri = uri, RawXml = Page() });
            d.Documents.Add(fd);
            try { using var o = new MemoryStream(); new XpsPackageWriter().Write(d, o); Console.WriteLine($"page PartUri '{uri}': written"); }
            catch (Exception ex) { Console.WriteLine($"page PartUri '{uri}': {ex.GetType().Name}: {Trunc(ex.Message, 80)}"); }
        }

        var pageModel = new XpsFixedPage { Width = 100, Height = 100, RawXml = Page() };
        var again = new XpsPackageReader().Read(new MemoryStream(MinimalPackage(Page())));
        again.Documents[0].Pages[0].Width = 555;
        using var o2 = new MemoryStream();
        new XpsPackageWriter().Write(again, o2);
        var back = new XpsPackageReader().Read(new MemoryStream(o2.ToArray()));
        Console.WriteLine($"page width set to 555 on a page read from a package, written, read again: {back.Documents[0].Pages[0].Width} (RawXml wins over the model)");
        return 0;
    }

    private static int Reread(string dir)
    {
        int ok = 0, total = 0;
        foreach (var path in Directory.EnumerateFiles(dir, "*.xps").OrderBy(p => p, StringComparer.Ordinal))
        {
            total++;
            try
            {
                using var fs = File.OpenRead(path);
                var doc = new XpsPackageReader().Read(fs);
                ok++;
                Console.WriteLine($"{Path.GetFileName(path),-48} reread ok, pages {doc.Documents.Sum(d => d.Pages.Count)}, diagnostics {doc.Diagnostics.Count}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"{Path.GetFileName(path),-48} REREAD FAILS: {ex.GetType().Name}: {Trunc(ex.Message, 100)}");
            }
        }

        Console.WriteLine($"DRIT.Xps output re-read by DRIT.Xps: {ok} of {total}");
        return 0;
    }

    private static int Utf16()
    {
        // a fixed page stored as UTF-16 with a matching declaration, as some producers write it
        var xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?><FixedPage xmlns=\"" + Fp + "\" Width=\"816\" Height=\"1056\" xml:lang=\"hu-HU\"><Canvas Name=\"őû\"/></FixedPage>";
        var page = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
        var package = Zip(("[Content_Types].xml", Bytes(ContentTypes())), ("_rels/.rels", Bytes(RootRels())), ("FixedDocSeq.fdseq", Bytes(Seq())), ("Documents/1/FixedDoc.fdoc", Bytes(Doc())), ("Documents/1/Pages/1.fpage", page));
        var doc = new XpsPackageReader().Read(new MemoryStream(package));
        Console.WriteLine($"UTF-16 page read: width {doc.Documents[0].Pages[0].Width}, diagnostics {doc.Diagnostics.Count}");
        using var ms = new MemoryStream();
        new XpsPackageWriter().Write(doc, ms);
        using var zip = new ZipArchive(new MemoryStream(ms.ToArray()));
        var entry = zip.GetEntry("Documents/1/Pages/1.fpage")!;
        using var buffer = new MemoryStream();
        using (var stream = entry.Open()) stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        var text = Encoding.UTF8.GetString(bytes);
        Console.WriteLine($"written page: first bytes {BitConverter.ToString(bytes.Take(4).ToArray())}, declaration still says utf-16: {text.Contains("utf-16")}");
        try
        {
            System.Xml.Linq.XDocument.Load(new MemoryStream(bytes));
            Console.WriteLine("written page parses as XML");
        }
        catch (Exception ex)
        {
            Console.WriteLine("written page does NOT parse as XML: " + Trunc(ex.Message));
        }

        return 0;
    }

    private static int IsxpsFile(string path)
    {
        var r = Isxps.Run(path);
        Console.WriteLine(Path.GetFileName(path) + ": " + Isxps.Summary(r));
        foreach (var problem in r.Problems) Console.WriteLine("  " + Trunc(problem, 600));
        return 0;
    }

    // ---- public surface --------------------------------------------------------------------------------------------

    private static int ReadOpts()
    {
        foreach (var property in typeof(XpsReadOptions).GetProperties())
        {
            Console.WriteLine($"XpsReadOptions.{property.Name} ({property.PropertyType.Name})");
        }

        // ValidateRelationships and ThrowOnInvalidStructure: a package with a missing page and a broken fixed page
        foreach (var throwOn in new[] { false, true })
        {
            var package = Zip(("[Content_Types].xml", Bytes(ContentTypes())), ("_rels/.rels", Bytes(RootRels())), ("FixedDocSeq.fdseq", Bytes(Seq())), ("Documents/1/FixedDoc.fdoc", Bytes(Doc())));
            try
            {
                new XpsPackageReader().Read(new MemoryStream(package), new XpsReadOptions { ThrowOnInvalidStructure = throwOn, ValidateRelationships = !throwOn });
                Console.WriteLine($"ThrowOnInvalidStructure={throwOn}: a document whose page part is missing reads without an exception");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ThrowOnInvalidStructure={throwOn}, ValidateRelationships={!throwOn}: {ex.GetType().Name}: {Trunc(ex.Message)}");
            }
        }

        return 0;
    }

    private static int Api()
    {
        var assembly = typeof(XpsPackageReader).Assembly;
        var types = assembly.GetExportedTypes();
        Console.WriteLine($"public types: {types.Length}");
        foreach (var group in types.GroupBy(t => t.Namespace).OrderBy(g => g.Key)) Console.WriteLine($"  {group.Key}: {group.Count()}");
        Console.WriteLine("public mutable instance fields: " + string.Join(", ", types.SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Instance)).Select(f => f.DeclaringType!.Name + "." + f.Name)));
        Console.WriteLine("types without a use: " + string.Join(", ", types.Where(t => new[] { "Class1", "ZipEntryAdapter", "ZipInputAdapter", "ZipOutputAdapter", "PackageModelAdapter", "OpenPackagingFileIndexesAdapter", "OpenPackagingFacade" }.Contains(t.Name)).Select(t => t.FullName)));
        var xmlDoc = Path.ChangeExtension(assembly.Location, ".xml");
        Console.WriteLine("XML documentation file next to the assembly: " + File.Exists(xmlDoc));
        var attributes = assembly.GetCustomAttributes().Select(a => a.GetType().Name).OrderBy(n => n).ToList();
        Console.WriteLine("assembly attributes: " + string.Join(", ", attributes));
        return 0;
    }
}
