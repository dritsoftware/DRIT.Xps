using System.Globalization;
using System.Text;
using DRIT.Drawing.Imaging;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// Compares a rendered PNG with a committed golden signature (<c>Golden/&lt;name&gt;.golden.txt</c>) within a tolerance. The signature is text, not an image:
/// the average colour (alpha, red, green, blue) of every square of <see cref="Cell"/> by <see cref="Cell"/> pixels, so it holds where things are and what colour
/// they are, but not the exact anti-aliasing, which another version of the drawing library may change. A difference fails the test and writes the rendered image as
/// <c>&lt;name&gt;.actual.png</c> to the temporary folder, so it can be looked at. <c>DRIT_XPS_UPDATE_GOLDEN=1</c> rewrites the signature in the source folder instead;
/// the diff of the text is what a reviewer looks at (the rendered image is written next to the test results, and is not committed).
/// </summary>
internal static class GoldenImages
{
    internal const string UpdateVariable = "DRIT_XPS_UPDATE_GOLDEN";

    /// <summary>The side of a square of the signature, in pixels.</summary>
    internal const int Cell = 8;

    /// <summary>The largest difference of a channel of the average of a square that still counts as equal.</summary>
    internal const int DefaultCellTolerance = 12;

    private const string Header = "DRIT.Xps golden signature 1";

    internal static void Verify(string name, byte[] png, int cellTolerance = DefaultCellTolerance, double allowedDifferentCellShare = 0.0)
    {
        var signature = Signature(png);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var target = Path.Combine(SourceGoldenFolder(), name + ".golden.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, signature, new UTF8Encoding(false));
            return;
        }

        var golden = Path.Combine(AppContext.BaseDirectory, "Golden", name + ".golden.txt");
        if (!File.Exists(golden))
        {
            Assert.Fail("The golden signature '" + name + "' does not exist. Render the page and review it, then run the tests once with " + UpdateVariable + "=1 to create it.");
        }

        var difference = Compare(File.ReadAllText(golden), signature, cellTolerance, out var message);
        if (difference > allowedDifferentCellShare)
        {
            var actual = Path.Combine(Path.GetTempPath(), "DRIT.Xps.Rendering.UnitTests", name + ".actual.png");
            Directory.CreateDirectory(Path.GetDirectoryName(actual)!);
            File.WriteAllBytes(actual, png);
            Assert.Fail("The rendering differs from the golden signature '" + name + "': " + message + ". Rendered image: " + actual);
        }
    }

    /// <summary>The signature of a PNG: a header line, the size, and one line of squares per row, each square as the eight hexadecimal digits of its average colour (A, R, G, B).</summary>
    internal static string Signature(byte[] png)
    {
        using var bitmap = new Bitmap(new MemoryStream(png));
        var text = new StringBuilder();
        text.Append(Header).Append('\n');
        text.Append(bitmap.Width.ToString(CultureInfo.InvariantCulture)).Append('x').Append(bitmap.Height.ToString(CultureInfo.InvariantCulture)).Append(" cell ").Append(Cell.ToString(CultureInfo.InvariantCulture)).Append('\n');
        for (var top = 0; top < bitmap.Height; top += Cell)
        {
            for (var left = 0; left < bitmap.Width; left += Cell)
            {
                long a = 0, r = 0, g = 0, b = 0, count = 0;
                for (var y = top; y < Math.Min(top + Cell, bitmap.Height); y++)
                {
                    for (var x = left; x < Math.Min(left + Cell, bitmap.Width); x++)
                    {
                        var c = bitmap.GetPixel(x, y);
                        a += c.A;
                        r += c.R;
                        g += c.G;
                        b += c.B;
                        count++;
                    }
                }

                if (left > 0) text.Append(' ');
                text.Append(((a + count / 2) / count).ToString("x2", CultureInfo.InvariantCulture)).Append(((r + count / 2) / count).ToString("x2", CultureInfo.InvariantCulture))
                    .Append(((g + count / 2) / count).ToString("x2", CultureInfo.InvariantCulture)).Append(((b + count / 2) / count).ToString("x2", CultureInfo.InvariantCulture));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The share of squares (0 to 1) whose average differs by more than <paramref name="cellTolerance"/> in any channel; 1 when the sizes differ.</summary>
    internal static double Compare(string expected, string actual, int cellTolerance, out string message)
    {
        var e = expected.Replace("\r\n", "\n").Split('\n');
        var a = actual.Replace("\r\n", "\n").Split('\n');
        if (e.Length < 2 || e[0] != Header)
        {
            message = "the golden signature is not in the format " + Header;
            return 1;
        }

        if (e[1] != a[1] || e.Length != a.Length)
        {
            message = "the size is " + a[1] + ", the golden signature is " + e[1];
            return 1;
        }

        long different = 0, total = 0;
        var first = string.Empty;
        for (var row = 2; row < e.Length; row++)
        {
            var left = e[row].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var right = a[row].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
            {
                total++;
                var worst = 0;
                for (var channel = 0; channel < 4; channel++)
                {
                    worst = Math.Max(worst, Math.Abs(int.Parse(left[i].Substring(channel * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        - int.Parse(right[i].Substring(channel * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                }

                if (worst > cellTolerance)
                {
                    if (different == 0) first = "first difference in the square at x " + (i * Cell) + ", y " + ((row - 2) * Cell) + ": expected " + left[i] + " (AARRGGBB), got " + right[i];
                    different++;
                }
            }
        }

        var share = total == 0 ? 0 : (double)different / total;
        message = different == 0 ? "equal" : different + " of " + total + " squares differ (" + (share * 100).ToString("0.###", CultureInfo.InvariantCulture) + "%); " + first;
        return share;
    }

    private static string SourceGoldenFolder()
    {
        // the test assembly is in <test project>/bin/<config>/<tfm>: the source folder is the one that holds the project file
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DRIT.Xps.Rendering.UnitTests.csproj")))
            {
                return Path.Combine(directory.FullName, "Golden");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The source folder of the test project was not found above " + AppContext.BaseDirectory);
    }
}
