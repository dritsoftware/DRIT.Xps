using DRIT.Drawing;
using DRIT.Drawing.Geometry;

namespace DRIT.Xps.Rendering.Internal;

// The clip of a Graphics is in world coordinates, as in GDI+: its bounds are too. Where the work is counted or cut in pixels, the bounds are needed in device pixels.
internal static class RenderClip
{
    /// <summary>The visible part of the clip in device pixels: the bounding box of the visible clip bounds after the transform of the graphics.</summary>
    internal static RectangleF VisibleDevice(Graphics graphics)
    {
        var bounds = graphics.VisibleClipBounds;
        using var matrix = graphics.Transform;
        if (matrix.IsIdentity)
        {
            return bounds;
        }

        var corners = new[] { new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Top), new PointF(bounds.Right, bounds.Bottom), new PointF(bounds.Left, bounds.Bottom) };
        matrix.TransformPoints(corners);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var corner in corners)
        {
            minX = Math.Min(minX, corner.X);
            minY = Math.Min(minY, corner.Y);
            maxX = Math.Max(maxX, corner.X);
            maxY = Math.Max(maxY, corner.Y);
        }

        return new RectangleF(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>The number of device pixels that a layer for the visible clip would cover.</summary>
    internal static long Pixels(Graphics graphics)
    {
        var area = VisibleDevice(graphics);
        return (long)Math.Max(1, area.Width * area.Height);
    }
}
