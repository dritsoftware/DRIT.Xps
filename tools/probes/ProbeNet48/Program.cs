using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DRIT.Xps.Serialization;

// The netstandard2.0 build is what a .NET Framework application loads. System.IO.Compression on .NET Framework does not
// stop an entry at the size its central directory declares; this probe shows whether the size guard of XpsPackageReader holds.
internal static class Program
{
    private static byte[] Bytes(string s) { return Encoding.UTF8.GetBytes(s); }

    private static int Main(string[] args)
    {
        var megabytes = args.Length > 0 ? int.Parse(args[0]) : 200;
        var lying = args.Length < 2 || args[1] != "honest";
        const string fp = "http://schemas.microsoft.com/xps/2005/06";
        byte[] package;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                Action<string, byte[]> add = (name, data) => { var e = zip.CreateEntry(name); using (var s = e.Open()) s.Write(data, 0, data.Length); };
                add("[Content_Types].xml", Bytes("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\"/></Types>"));
                add("_rels/.rels", Bytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/xps/2005/06/fixedrepresentation\" Target=\"FixedDocSeq.fdseq\"/></Relationships>"));
                add("FixedDocSeq.fdseq", Bytes("<FixedDocumentSequence xmlns=\"" + fp + "\"><DocumentReference Source=\"/Documents/1/FixedDoc.fdoc\"/></FixedDocumentSequence>"));
                add("Documents/1/FixedDoc.fdoc", Bytes("<FixedDocument xmlns=\"" + fp + "\"><PageContent Source=\"Pages/1.fpage\"/></FixedDocument>"));
                var entry = zip.CreateEntry("Documents/1/Pages/1.fpage");
                using (var stream = entry.Open())
                {
                    var head = Bytes("<FixedPage xmlns=\"" + fp + "\" Width=\"1\" Height=\"1\" xml:lang=\"en\"><!--");
                    stream.Write(head, 0, head.Length);
                    var chunk = new byte[1024 * 1024];
                    for (var i = 0; i < chunk.Length; i++) chunk[i] = (byte)'a';
                    for (var i = 0; i < megabytes; i++) stream.Write(chunk, 0, chunk.Length);
                    var tail = Bytes("--></FixedPage>");
                    stream.Write(tail, 0, tail.Length);
                }
            }

            package = ms.ToArray();
        }

        if (lying)
        {
            for (var i = 0; i + 30 < package.Length; i++)
            {
                if (package[i] == 0x50 && package[i + 1] == 0x4B && package[i + 2] == 0x03 && package[i + 3] == 0x04) Patch(package, i + 22);
                if (package[i] == 0x50 && package[i + 1] == 0x4B && package[i + 2] == 0x01 && package[i + 3] == 0x02) Patch(package, i + 24);
            }
        }

        Console.WriteLine("runtime " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + "; package " + package.Length / 1024 + " KB, content " + megabytes + " MB, central directory claims 1,000 bytes: " + lying);
        var sw = Stopwatch.StartNew();
        try
        {
            var doc = new XpsPackageReader().Read(new MemoryStream(package));
            Console.WriteLine("READ OK after " + sw.ElapsedMilliseconds + " ms, raw page xml length " + doc.Documents[0].Pages[0].RawXml.Length);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.GetType().Name + " after " + sw.ElapsedMilliseconds + " ms: " + ex.Message);
        }

        Console.WriteLine("peak working set " + Process.GetCurrentProcess().PeakWorkingSet64 / 1024 / 1024 + " MB");
        return 0;
    }

    private static void Patch(byte[] data, int offset)
    {
        var current = BitConverter.ToUInt32(data, offset);
        if (current < 100000) return;
        BitConverter.GetBytes(1000u).CopyTo(data, offset);
    }
}
