// Usage: MetafileProbe xps <corpus-folder> <out-folder> <pixel-width> [filter]   (see XpsCorpus.cs)
// Usage: MetafileProbe render <corpus-folder> <out-folder> <pixel-width> [filter]
// Reads <corpus>/manifest.tsv, plays every file with GDI+ (out/gdi/<file>.png) and with DRIT.Drawing (out/ours/<file>.png) at the same pixel size, and writes
// out/render.tsv: file, the size each player reports, the time each took, and the error if one failed. The metrics are computed by compare_render.py.
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Ours = DRIT.Drawing;
using OursImaging = DRIT.Drawing.Imaging;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length >= 4 && args[0] == "render")
        {
            return Render(args[1], args[2], int.Parse(args[3]), args.Length > 4 ? args[4] : null);
        }

        if (args.Length >= 4 && args[0] == "xps")
        {
            return XpsCorpus.Run(args[1], args[2], int.Parse(args[3]), args.Length > 4 ? args[4] : null);
        }

        if (args.Length >= 2 && args[0] == "emfplus")
        {
            return EmfPlusExperiment.Run(args[1]);
        }

        if (args.Length >= 4 && args[0] == "play")
        {
            return PlayOne.Run(args[1], args[2], int.Parse(args[3]));
        }

        if (args.Length >= 4 && args[0] == "roundtrip")
        {
            return RoundTripCorpus.Run(args[1], args[2], int.Parse(args[3]), args.Length > 4 ? args[4] : null);
        }

        if (args.Length >= 1 && args[0] == "dpi")
        {
            using var r = Graphics.FromHwnd(IntPtr.Zero);
            Console.WriteLine($"screen graphics dpi {r.DpiX} x {r.DpiY}");
            return 0;
        }

        if (args.Length >= 2 && args[0] == "info")
        {
            foreach (var f in args.Skip(1))
            {
                using var m = new Metafile(f);
                var h = m.GetMetafileHeader();
                Console.WriteLine($"{Path.GetFileName(f)} type={h.Type} bounds={h.Bounds} dpi={h.DpiX}x{h.DpiY} size={m.Width}x{m.Height} physical={m.PhysicalDimension} resolution={m.HorizontalResolution}x{m.VerticalResolution} plus={h.IsEmfPlus()} dual={h.IsEmfPlusDual()} only={h.IsEmfPlusOnly()}");
            }

            return 0;
        }

        if (args.Length >= 2 && args[0] == "gen")
        {
            return Synth.Generate(args[1], args.Length > 2 ? args[2] : null);
        }

        if (args.Length >= 2 && args[0] == "diag")
        {
            return Diagnose(args[1], args.Length > 2 ? args[2] : null);
        }

        Console.Error.WriteLine("usage: MetafileProbe gen <folder> [scene-filter]   (synthetic EMF+ files written by GDI+, in the layout of the corpus)");
        Console.Error.WriteLine("usage: MetafileProbe diag <corpus-folder> [name-filter]");
        Console.Error.WriteLine("usage: MetafileProbe render <corpus-folder> <out-folder> <pixel-width> [name-filter]");
        Console.Error.WriteLine("usage: MetafileProbe xps <corpus-folder> <out-folder> <pixel-width> [name-filter]   (convert to XPS, render both ways)");
        return 2;
    }

    private static int Render(string corpus, string output, int width, string? filter)
    {
        var gdiFolder = Path.Combine(output, "gdi");
        var oursFolder = Path.Combine(output, "ours");
        Directory.CreateDirectory(gdiFolder);
        Directory.CreateDirectory(oursFolder);
        var lines = File.ReadAllLines(Path.Combine(corpus, "manifest.tsv")).Skip(1).Select(l => l.Split('\t')).ToList();
        // the report is appended file by file, and the file in progress is noted first: when a player kills the process (stack overflow, out of memory) the next
        // run records that file as a crash and goes on, so one command always finishes the corpus (run it again while it exits with code 3)
        var reportPath = Path.Combine(output, "render.tsv");
        var currentPath = Path.Combine(output, "current.txt");
        var done = new HashSet<string>();
        if (File.Exists(reportPath))
        {
            foreach (var l in File.ReadAllLines(reportPath).Skip(1)) done.Add(l.Split('\t')[0]);
        }
        else
        {
            File.WriteAllText(reportPath, "file\tgdi_w\tgdi_h\tours_w\tours_h\tgdi_ms\tours_ms\tgdi_error\tours_error\n");
        }

        if (File.Exists(currentPath))
        {
            var crashed = File.ReadAllText(currentPath).Trim();
            if (crashed.Length > 0 && done.Add(crashed))
            {
                File.AppendAllText(reportPath, crashed + "\t0\t0\t0\t0\t0\t0\t\tprocess crash (stack overflow or out of memory)\n");
            }
        }

        foreach (var row in lines)
        {
            var name = row[0];
            if (done.Contains(name))
            {
                continue;
            }

            File.WriteAllText(currentPath, name);
            if (filter != null && !name.Contains(filter) && !row[3].Contains(filter))
            {
                continue;
            }

            var path = Path.Combine(corpus, "files", name);
            int gw = 0, gh = 0, ow = 0, oh = 0;
            string gError = "", oError = "";
            long gMs = 0, oMs = 0;
            var watch = Stopwatch.StartNew();
            try
            {
                using var metafile = new Metafile(path);
                gw = metafile.Width;
                gh = metafile.Height;
                var height = Math.Max(1, (int)Math.Round(width * (double)gh / Math.Max(1, gw)));
                height = Math.Min(height, width * 8);
                using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(metafile, new Rectangle(0, 0, width, height));
                }

                bitmap.Save(Path.Combine(gdiFolder, name + ".png"), ImageFormat.Png);
                oursHeight[name] = height;
            }
            catch (Exception e)
            {
                gError = Short(e);
            }

            gMs = watch.ElapsedMilliseconds;
            watch.Restart();
            try
            {
                var height = oursHeight.TryGetValue(name, out var h) ? h : width;
                var task = Task.Run(() =>
                {
                    using var metafile = new OursImaging.Metafile(path);
                    ow = metafile.Width;
                    oh = metafile.Height;
                    using var bitmap = new OursImaging.Bitmap(width, height, DRIT.Drawing.Enums.PixelFormat.Format32bppArgb);
                    using (var g = Ours.Graphics.FromImage(bitmap))
                    {
                        g.Clear(DRIT.Drawing.Colors.Color.White);
                        g.DrawImage(metafile, new DRIT.Drawing.Geometry.Rectangle(0, 0, width, height));
                    }

                    bitmap.Save(Path.Combine(oursFolder, name + ".png"), OursImaging.ImageFormat.Png);
                });
                if (!task.Wait(TimeSpan.FromSeconds(20)))
                {
                    oError = "timeout 20 s";
                }
                else if (task.IsFaulted)
                {
                    oError = Short(task.Exception!.GetBaseException());
                }
            }
            catch (Exception e)
            {
                oError = Short(e.GetBaseException());
            }

            oMs = watch.ElapsedMilliseconds;
            File.AppendAllText(reportPath, $"{name}\t{gw}\t{gh}\t{ow}\t{oh}\t{gMs}\t{oMs}\t{gError}\t{oError}\n");
            if (oError.StartsWith("timeout"))
            {
                // the player's thread is still running and cannot be stopped: leave the process, the caller starts it again for the rest
                File.Delete(currentPath);
                Environment.Exit(3);
            }
        }

        File.Delete(currentPath);
        Console.WriteLine("rendered " + lines.Count + " files to " + output);
        Environment.Exit(0);
        return 0;
    }

    // the diagnostics of the public player for each file: which records it did not play exactly
    private static int Diagnose(string corpus, string? filter)
    {
        foreach (var row in File.ReadAllLines(Path.Combine(corpus, "manifest.tsv")).Skip(1).Select(l => l.Split('\t')))
        {
            var name = row[0];
            if (filter != null && !name.Contains(filter) && !row[3].Contains(filter)) continue;
            try
            {
                var result = OursImaging.MetafilePlayer.Play(File.ReadAllBytes(Path.Combine(corpus, "files", name)), new OursImaging.MetafilePlaybackOptions { TargetWidth = 800 });
                Console.WriteLine(name + "\t" + row[3] + "\t" + string.Join(",", result.Diagnostics.Select(d => d.Code + ":" + d.Count)) + "\tcommands=" + result.Scene.Commands.Count + " native=" + result.NativeSize.Width + "x" + result.NativeSize.Height);
            }
            catch (Exception e)
            {
                Console.WriteLine(name + "\t" + row[3] + "\tERROR " + Short(e));
            }
        }

        return 0;
    }

    private static readonly Dictionary<string, int> oursHeight = new();

    private static string Short(Exception e)
    {
        var text = (e.GetType().Name + ": " + e.Message).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > 120 ? text.Substring(0, 120) : text;
    }
}
