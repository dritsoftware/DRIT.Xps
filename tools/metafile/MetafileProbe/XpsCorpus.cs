// Usage: MetafileProbe xps <corpus-folder> <out-folder> <pixel-width> [filter]
// Converts every file of the corpus to XPS with XpsMetafileImporter (out/xps/<file>.xps), renders the page with XpsRenderer (out/xps/<file>.png) and draws the metafile with
// DRIT.Drawing at the same size (out/ours/<file>.png), and writes out/xps.tsv: the page size, the time of each step, the size of the package, the diagnostics and the error.
// compare_xps.py judges the pictures; isxps-corpus.ps1 judges the packages.
using System.Diagnostics;
using DRIT.Xps.Rendering;
using DRIT.Xps.Rendering.Conversion;
using Ours = DRIT.Drawing;
using OursImaging = DRIT.Drawing.Imaging;

internal static class XpsCorpus
{
    internal static int Run(string corpus, string output, int width, string? filter)
    {
        var xpsFolder = Path.Combine(output, "xps");
        var oursFolder = Path.Combine(output, "ours");
        Directory.CreateDirectory(xpsFolder);
        Directory.CreateDirectory(oursFolder);
        var reportPath = Path.Combine(output, "xps.tsv");
        var currentPath = Path.Combine(output, "current.txt");
        var done = new HashSet<string>();
        if (File.Exists(reportPath))
        {
            foreach (var l in File.ReadAllLines(reportPath).Skip(1)) done.Add(l.Split('\t')[0]);
        }
        else
        {
            File.WriteAllText(reportPath, "file\tpage_w\tpage_h\timport_ms\trender_ms\txps_bytes\tdiagnostics\terror\n");
        }

        // a file that killed the process (stack overflow, out of memory) is recorded by the next run, which goes on after it
        if (File.Exists(currentPath))
        {
            var crashed = File.ReadAllText(currentPath).Trim();
            if (crashed.Length > 0 && done.Add(crashed))
            {
                File.AppendAllText(reportPath, crashed + "\t0\t0\t0\t0\t0\t\tprocess crash (stack overflow or out of memory)\n");
            }
        }

        foreach (var row in File.ReadAllLines(Path.Combine(corpus, "manifest.tsv")).Skip(1).Select(l => l.Split('\t')))
        {
            var name = row[0];
            if (done.Contains(name) || (filter != null && !name.Contains(filter) && !row[3].Contains(filter)))
            {
                continue;
            }

            File.WriteAllText(currentPath, name);
            var bytes = File.ReadAllBytes(Path.Combine(corpus, "files", name));
            double pageW = 0, pageH = 0;
            long importMs = 0, renderMs = 0, size = 0;
            var diagnostics = "";
            var error = "";
            var watch = Stopwatch.StartNew();
            try
            {
                var task = Task.Run(() =>
                {
                    var result = XpsMetafileImporter.Import(bytes);
                    pageW = result.PageWidth;
                    pageH = result.PageHeight;
                    diagnostics = string.Join(",", result.Diagnostics.Select(d => d.Code + ":" + d.Count));
                    importMs = watch.ElapsedMilliseconds;
                    var xpsPath = Path.Combine(xpsFolder, name + ".xps");
                    result.Package.Save(xpsPath);
                    size = new FileInfo(xpsPath).Length;

                    var height = Math.Min(Math.Max(1, (int)Math.Round(width * pageH / pageW)), width * 8);
                    watch.Restart();
                    var png = result.Package.RenderToImage(new XpsImageSaveOptions(XpsImageSaveFormat.Png) { Width = width, Height = height });
                    File.WriteAllBytes(Path.Combine(xpsFolder, name + ".png"), png);
                    renderMs = watch.ElapsedMilliseconds;

                    using var metafile = new OursImaging.Metafile(new MemoryStream(bytes));
                    using var bitmap = new OursImaging.Bitmap(width, height, DRIT.Drawing.Enums.PixelFormat.Format32bppArgb);
                    using (var g = Ours.Graphics.FromImage(bitmap))
                    {
                        g.Clear(DRIT.Drawing.Colors.Color.White);
                        g.DrawImage(metafile, new DRIT.Drawing.Geometry.Rectangle(0, 0, width, height));
                    }

                    bitmap.Save(Path.Combine(oursFolder, name + ".png"), OursImaging.ImageFormat.Png);
                });
                if (!task.Wait(TimeSpan.FromSeconds(60)))
                {
                    error = "timeout 60 s";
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

            File.AppendAllText(reportPath, $"{name}\t{pageW:0.###}\t{pageH:0.###}\t{importMs}\t{renderMs}\t{size}\t{diagnostics}\t{error}\n");
            if (error.StartsWith("timeout"))
            {
                File.Delete(currentPath);
                Environment.Exit(3);
            }
        }

        File.Delete(currentPath);
        Console.WriteLine("converted the corpus to " + xpsFolder);
        Environment.Exit(0);
        return 0;
    }

    private static string Short(Exception e)
    {
        var text = e.GetType().Name + ": " + e.Message;
        text = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > 160 ? text.Substring(0, 160) : text;
    }
}
