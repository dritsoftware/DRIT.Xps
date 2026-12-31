using System;
using System.Runtime.InteropServices;
using System.Threading;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Xps.Model.Graphics;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// Fills a shape with a brush that has a colour at every device pixel (an image brush, a gradient brush). The shape is drawn in white on a transparent bitmap, band by band, which gives its anti-aliased coverage; the colour of the
/// brush (<see cref="IBrushSampler"/>) is then put into those pixels, scaled by the coverage and the opacity, and the band is drawn on the page, so the clip,
/// the compositing and the edges of the shape are the page's own. The bands keep the memory use fixed however large the shape is.
/// </summary>
internal static class BrushRenderer
{
    /// <summary>The most pixels a band has (a band is 4 bytes per pixel, held twice).</summary>
    internal const int BandPixels = 2_000_000;

    /// <summary>
    /// Paints. <paramref name="shape"/> draws the shape (a fill or a stroke) in the colour it is given, with the transform of the graphics it is given already set;
    /// <paramref name="deviceBounds"/> are the device bounds of what it draws (the area to work on). With a <paramref name="scale"/> other than 1 the work is done on a grid of
    /// <paramref name="scale"/> pixels for each pixel of the graphics (the sampler must be made for that grid) and drawn back at the size of the graphics' pixels: a vector image's
    /// stand-in for what it cannot express.
    /// </summary>
    internal static void Paint(
        DrawingGraphics graphics, IBrushSampler sampler, double opacity, RectangleF deviceBounds, Action<DrawingGraphics, Color> shape, CancellationToken cancellation, double scale = 1.0)
    {
        if (!sampler.IsUsable || !(opacity > 0))
        {
            return;
        }

        var s = (float)scale;
        var visible = RenderClip.VisibleDevice(graphics);
        if (s != 1f)
        {
            visible = new RectangleF(visible.Left * s, visible.Top * s, visible.Width * s, visible.Height * s);
            deviceBounds = new RectangleF(deviceBounds.Left * s, deviceBounds.Top * s, deviceBounds.Width * s, deviceBounds.Height * s);
        }

        var left = (int)Math.Floor(Math.Max(deviceBounds.Left, visible.Left)) - 1;
        var top = (int)Math.Floor(Math.Max(deviceBounds.Top, visible.Top)) - 1;
        var right = (int)Math.Ceiling(Math.Min(deviceBounds.Right, visible.Right)) + 1;
        var bottom = (int)Math.Ceiling(Math.Min(deviceBounds.Bottom, visible.Bottom)) + 1;
        left = Math.Max(left, (int)Math.Floor(visible.Left));
        top = Math.Max(top, (int)Math.Floor(visible.Top));
        right = Math.Min(right, (int)Math.Ceiling(visible.Right));
        bottom = Math.Min(bottom, (int)Math.Ceiling(visible.Bottom));
        var width = right - left;
        if (width <= 0 || bottom <= top || float.IsNaN(deviceBounds.Left) || float.IsNaN(deviceBounds.Top))
        {
            return;
        }

        var world = graphics.Transform;
        var bandHeight = Math.Max(1, BandPixels / width);
        var factor = (float)Math.Min(1.0, opacity);
        for (var bandTop = top; bandTop < bottom; bandTop += bandHeight)
        {
            cancellation.ThrowIfCancellationRequested();
            var height = Math.Min(bandHeight, bottom - bandTop);
            using var bitmap = new Bitmap(width, height);

            // the coverage of the shape: white, anti-aliased
            using (var mask = DrawingGraphics.FromImage(bitmap))
            {
                mask.SmoothingMode = graphics.SmoothingMode; // anti-aliased unless the element asks for aliased edges
                mask.PixelOffsetMode = graphics.PixelOffsetMode;
                using var transform = world.Clone();
                if (s != 1f)
                {
                    transform.Scale(s, s, MatrixOrder.Append);
                }

                transform.Translate(-left, -bandTop, MatrixOrder.Append);
                mask.Transform = transform;
                shape(mask, Color.White);
                mask.Flush();
            }

            var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[width * 4];
                for (var y = 0; y < height; y++)
                {
                    var address = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(address, row, 0, row.Length);
                    var any = false;
                    for (var x = 0; x < width; x++)
                    {
                        var o = x * 4;
                        var coverage = row[o + 3];
                        if (coverage == 0)
                        {
                            continue;
                        }

                        sampler.Sample(left + x, bandTop + y, out var b, out var g, out var r, out var a);
                        if (!(a > 0))
                        {
                            row[o + 3] = 0;
                            continue;
                        }

                        // premultiplied colour to straight, the alpha scaled by the shape's coverage and the opacity
                        var unscale = 255f / a;
                        row[o] = ToByte(b * unscale);
                        row[o + 1] = ToByte(g * unscale);
                        row[o + 2] = ToByte(r * unscale);
                        row[o + 3] = ToByte(a * coverage / 255f * factor);
                        any = true;
                    }

                    if (!any)
                    {
                        Array.Clear(row, 0, row.Length);
                    }

                    Marshal.Copy(row, 0, address, row.Length);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            // onto the page: pixel for pixel in device space (the clip of the graphics is in device space too)
            var interpolation = graphics.InterpolationMode;
            var state = graphics.Save();
            try
            {
                graphics.ResetTransform();
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.DrawImage(bitmap, new RectangleF(left / s, bandTop / s, width / s, height / s), new RectangleF(0, 0, width, height), GraphicsUnit.Pixel);
            }
            finally
            {
                graphics.Restore(state);
                graphics.InterpolationMode = interpolation;
            }
        }
    }

    private static byte ToByte(float value) => value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)(value + 0.5f);
}
