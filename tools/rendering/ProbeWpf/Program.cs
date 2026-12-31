// Usage: ProbeWpf <file.xps> <out-folder> <pixel-width> [page-index ...]
// Renders the pages (all when none is named) through System.Windows.Xps.Packaging + DocumentPaginator and writes <name>_p<N>.png at the given pixel width.
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shape = System.Windows.Shapes.Shape;
using System.Windows.Xps.Packaging;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: ProbeWpf <file.xps> <out-folder> <pixel-width> [page-index ...]");
            return 2;
        }

        var path = Path.GetFullPath(args[0]);
        var folder = Path.GetFullPath(args[1]);
        var width = int.Parse(args[2]);
        Directory.CreateDirectory(folder);

        using var document = new XpsDocument(path, FileAccess.Read);
        var sequence = document.GetFixedDocumentSequence();
        var paginator = sequence.DocumentPaginator;
        var wanted = args.Skip(3).Select(int.Parse).ToList();
        for (var i = 0; i < paginator.PageCount; i++)
        {
            if (wanted.Count > 0 && !wanted.Contains(i)) continue;
            using var page = paginator.GetPage(i);
            var size = page.Size;
            LayOutBrushVisuals(page.Visual); // a visual that a VisualBrush holds is not in a tree that is laid out: without this WPF draws nothing for it
            var scale = width / size.Width;
            var height = (int)Math.Round(size.Height * scale);

            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(Brushes.White, null, new Rect(0, 0, size.Width, size.Height));
            }

            var host = new ContainerVisual();
            host.Children.Add(visual);
            host.Children.Add(page.Visual);
            host.Transform = new ScaleTransform(scale, scale);

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var output = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + "_p" + (i + 1).ToString("00") + ".png");
            using var stream = File.Create(output);
            encoder.Save(stream);
            Console.WriteLine(output + " " + width + "x" + height);
        }

        return 0;
    }

    private static void LayOutBrushVisuals(DependencyObject element)
    {
        switch (element)
        {
            case Shape shape:
                Prepare(shape.Fill);
                Prepare(shape.Stroke);
                break;
            case Glyphs glyphs:
                Prepare(glyphs.Fill);
                break;
        }

        if (element is UIElement ui)
        {
            Prepare(ui.OpacityMask);
        }

        foreach (var child in LogicalTreeHelper.GetChildren(element))
        {
            if (child is DependencyObject next)
            {
                LayOutBrushVisuals(next);
            }
        }
    }

    private static void Prepare(Brush? brush)
    {
        if (brush is VisualBrush { Visual: UIElement visual })
        {
            visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            visual.Arrange(new Rect(visual.DesiredSize));
            LayOutBrushVisuals(visual);
        }
    }
}
