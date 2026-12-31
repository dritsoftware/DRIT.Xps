// Usage: MetafileProbe roundtrip <corpus-folder> <out-folder> <pixel-width> [filter, or several separated by commas]
// The reverse direction (phase 6): every file of the corpus is converted to XPS (XpsMetafileImporter), the page is written back as an EMF and as a WMF (XpsImageSaveFormat.Emf, .Wmf),
// and the three are drawn with DRIT.Drawing at the same pixel size: out/ours/<file>.png (the original), out/emf/<file>.png and out/wmf/<file>.png (the way back). out/roundtrip.tsv has
// the sizes, the times, the diagnostics of the way back and the errors. compare_roundtrip.py judges the pictures.
using System.Diagnostics;
using DRIT.Xps.Rendering;
using DRIT.Xps.Rendering.Conversion;
using Ours = DRIT.Drawing;
using OursImaging = DRIT.Drawing.Imaging;

internal static class RoundTripCorpus
{
    internal static int Run(string corpus, string output, int width, string? filter)
    {
        var folders = new[] { "ours", "emf", "wmf", "files" };
        foreach (var f in folders) Directory.CreateDirectory(Path.Combine(output, f));
        var reportPath = Path.Combine(output, "roundtrip.tsv");
        var currentPath = Path.Combine(output, "current.txt");
        var done = new HashSet<string>();
        if (File.Exists(reportPath))
        {
            foreach (var l in File.ReadAllLines(reportPath).Skip(1)) done.Add(l.Split('\t')[0]);
        }
        else
        {
            File.WriteAllText(reportPath, "file\temf_bytes\twmf_bytes\temf_ms\twmf_ms\tdiagnostics\terror\n");
        }

        if (File.Exists(currentPath))
        {
            var crashed = File.ReadAllText(currentPath).Trim();
            if (crashed.Length > 0 && done.Add(crashed))
            {
                File.AppendAllText(reportPath, crashed + "\t0\t0\t0\t0\t\tprocess crash (stack overflow or out of memory)\n");
            }
        }

        foreach (var row in File.ReadAllLines(Path.Combine(corpus, "manifest.tsv")).Skip(1).Select(l => l.Split('\t')))
        {
            var name = row[0];
            if (done.Contains(name) || (filter != null && !filter.Split(',').Any(f => name.Contains(f) || row[3].Contains(f))))
            {
                continue;
            }

            File.WriteAllText(currentPath, name);
            var bytes = File.ReadAllBytes(Path.Combine(corpus, "files", name));
            long emfBytes = 0, wmfBytes = 0, emfMs = 0, wmfMs = 0;
            var diagnostics = "";
            var error = "";
            var stage = "import";
            try
            {
                var task = Task.Run(() =>
                {
                    var result = XpsMetafileImporter.Import(bytes);
                    stage = "play original";
                    var height = Math.Min(Math.Max(1, (int)Math.Round(width * result.PageHeight / result.PageWidth)), width * 8);

                    using (var metafile = new OursImaging.Metafile(new MemoryStream(bytes)))
                    {
                        Draw(metafile, width, height, Path.Combine(output, "ours", name + ".png"));
                    }

                    stage = "write EMF";
                    var diag = new XpsRenderDiagnostics();
                    var watch = Stopwatch.StartNew();
                    var emf = result.Package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Emf) { Diagnostics = diag, EmfPlus = Environment.GetEnvironmentVariable("ROUNDTRIP_EMFPLUS") == "1", TextAsText = Environment.GetEnvironmentVariable("ROUNDTRIP_TEXT") == "1" });
                    emfMs = watch.ElapsedMilliseconds;
                    emfBytes = emf.Length;
                    stage = "play EMF";
                    File.WriteAllBytes(Path.Combine(output, "files", name + ".emf"), emf);
                    using (var m = new OursImaging.Metafile(new MemoryStream(emf)))
                    {
                        Draw(m, width, height, Path.Combine(output, "emf", name + ".png"));
                    }

                    stage = "write WMF";
                    watch.Restart();
                    var wmf = result.Package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Wmf) { Diagnostics = diag });
                    wmfMs = watch.ElapsedMilliseconds;
                    wmfBytes = wmf.Length;
                    stage = "play WMF";
                    File.WriteAllBytes(Path.Combine(output, "files", name + ".wmf"), wmf);
                    using (var m = new OursImaging.Metafile(new MemoryStream(wmf)))
                    {
                        Draw(m, width, height, Path.Combine(output, "wmf", name + ".png"));
                    }

                    diagnostics = string.Join(",", diag.Items.Select(d => d.Code).GroupBy(c => c).Select(g => g.Key + ":" + g.Count()));
                });
                if (!task.Wait(TimeSpan.FromSeconds(120)))
                {
                    error = "timeout 120 s in " + stage;
                }
                else if (task.IsFaulted)
                {
                    error = Short(task.Exception!.GetBaseException());
                }
            }
            catch (Exception e)
            {
                error = Short(e.GetBaseException());
            }

            File.AppendAllText(reportPath, $"{name}\t{emfBytes}\t{wmfBytes}\t{emfMs}\t{wmfMs}\t{diagnostics}\t{error}\n");
            if (error.StartsWith("timeout"))
            {
                File.Delete(currentPath);
                Environment.Exit(3);
            }
        }

        File.Delete(currentPath);
        Console.WriteLine("round trip done: " + output);
        Environment.Exit(0);
        return 0;
    }

    private static void Draw(OursImaging.Metafile metafile, int width, int height, string path)
    {
        using var bitmap = new OursImaging.Bitmap(width, height, DRIT.Drawing.Enums.PixelFormat.Format32bppArgb);
        using (var g = Ours.Graphics.FromImage(bitmap))
        {
            g.Clear(DRIT.Drawing.Colors.Color.White);
            g.DrawImage(metafile, new DRIT.Drawing.Geometry.Rectangle(0, 0, width, height));
        }

        bitmap.Save(path, OursImaging.ImageFormat.Png);
    }

    private static string Short(Exception e)
    {
        var text = e.GetType().Name + ": " + e.Message;
        text = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > 160 ? text.Substring(0, 160) : text;
    }
}
