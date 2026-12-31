using System;
using System.Collections.Generic;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Geometry;
using DRIT.Xps.Model.Graphics;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>One shape of a clip, in the coordinates of the XPS page: what is outside it is not drawn.</summary>
internal sealed class ClipItem
{
    internal ClipItem(XpsPathGeometry geometry)
    {
        Geometry = geometry;
        Key = SceneGeometry.Key(geometry);
    }

    internal XpsPathGeometry Geometry { get; }

    /// <summary>Equal for items with the same geometry.</summary>
    internal string Key { get; }
}

/// <summary>
/// The clip of a scene at one moment: the shapes that all have to contain a point for it to be drawn (an intersection, which XPS expresses as nested canvases with a clip each),
/// or nothing at all.
/// </summary>
internal sealed class ClipState
{
    internal static readonly ClipState Unclipped = new(Array.Empty<ClipItem>(), isEmpty: false);

    internal static readonly ClipState Nothing = new(Array.Empty<ClipItem>(), isEmpty: true);

    /// <summary>
    /// A clip of more shapes than this (after the rectangles are merged into one) is written as the rectangles of its pixels: every shape is a canvas inside the one before, and the XML of a page
    /// may not be nested deeper than 256 elements.
    /// </summary>
    internal const int MaxShapes = 24;

    private ClipState(IReadOnlyList<ClipItem> items, bool isEmpty)
    {
        Items = items;
        IsEmpty = isEmpty;
    }

    internal IReadOnlyList<ClipItem> Items { get; }

    /// <summary>True when nothing can be drawn.</summary>
    internal bool IsEmpty { get; }

    /// <summary>
    /// The clip of a region of the scene, which is in device pixels. <paramref name="scaleX"/> and <paramref name="scaleY"/> turn pixels into XPS units; the page size
    /// (in pixels) lets a clip that covers the whole page be left out and gives the rectangle that a cut-out is taken from.
    /// </summary>
    internal static ClipState From(Region region, double scaleX, double scaleY, double pageWidthPixels, double pageHeightPixels, ConversionLog log)
    {
        if (region.IsInfinite())
        {
            return Unclipped;
        }

        if (region.TryGetClipSteps(out var steps))
        {
            var items = new List<ClipItem>();
            // rectangles that are intersected are one rectangle (a metafile that sets a clip rectangle a thousand times has a thousand of them)
            double cutLeft = double.NegativeInfinity, cutTop = double.NegativeInfinity, cutRight = double.PositiveInfinity, cutBottom = double.PositiveInfinity;
            var hasCut = false;
            foreach (var step in steps)
            {
                using (step.Shape)
                {
                    if (step.Shape.PointCount == 0)
                    {
                        if (step.Operation == RegionClipOperation.Intersect)
                        {
                            return Nothing;
                        }

                        continue;
                    }

                    var rule = step.Shape.FillMode == FillMode.Winding ? XpsFillRule.NonZero : XpsFillRule.EvenOdd;
                    var isRectangle = SceneGeometry.TryGetRectangle(step.Shape, out var left, out var top, out var right, out var bottom);
                    if (step.Operation == RegionClipOperation.Intersect)
                    {
                        if (isRectangle && left <= 0 && top <= 0 && right >= pageWidthPixels && bottom >= pageHeightPixels)
                        {
                            continue; // the page is inside it: nothing is cut off
                        }

                        if (isRectangle)
                        {
                            hasCut = true;
                            cutLeft = Math.Max(cutLeft, left);
                            cutTop = Math.Max(cutTop, top);
                            cutRight = Math.Min(cutRight, right);
                            cutBottom = Math.Min(cutBottom, bottom);
                            if (!(cutRight > cutLeft) || !(cutBottom > cutTop))
                            {
                                return Nothing;
                            }

                            continue;
                        }

                        var shape = isRectangle
                            ? SceneGeometry.Rectangle(left * scaleX, top * scaleY, right * scaleX, bottom * scaleY, XpsFillRule.NonZero)
                            : SceneGeometry.FromPath(step.Shape, scaleX, scaleY, rule, out _);
                        if (shape is null)
                        {
                            return Nothing; // a shape without area or with a coordinate that is not a number lets nothing through
                        }

                        items.Add(new ClipItem(shape));
                    }
                    else
                    {
                        if (isRectangle && (right <= 0 || bottom <= 0 || left >= pageWidthPixels || top >= pageHeightPixels))
                        {
                            continue; // the hole is outside the page
                        }

                        var hole = isRectangle
                            ? SceneGeometry.Rectangle(left * scaleX, top * scaleY, right * scaleX, bottom * scaleY, XpsFillRule.EvenOdd)
                            : SceneGeometry.FromPath(step.Shape, scaleX, scaleY, rule, out _);
                        if (hole is not null)
                        {
                            items.Add(new ClipItem(SceneGeometry.Complement(hole, pageWidthPixels * scaleX, pageHeightPixels * scaleY)));
                        }
                    }
                }
            }

            if (hasCut)
            {
                items.Insert(0, new ClipItem(SceneGeometry.Rectangle(cutLeft * scaleX, cutTop * scaleY, cutRight * scaleX, cutBottom * scaleY, XpsFillRule.NonZero)));
            }

            if (items.Count <= MaxShapes)
            {
                return items.Count == 0 ? Unclipped : new ClipState(items, isEmpty: false);
            }
        }

        // a union, exclusive or or complement of shapes: the rectangles of the pixels it covers
        log.Add(XpsConversionDiagnosticCodes.ClipApproximated);
        using var identity = new Matrix();
        var scans = region.GetRegionScans(identity);
        if (scans.Length == 0)
        {
            return Nothing;
        }

        var geometry = new XpsPathGeometry { FillRule = XpsFillRule.NonZero };
        foreach (var scan in scans)
        {
            if (scan.Width > 0 && scan.Height > 0)
            {
                geometry.Figures.Add(SceneGeometry.RectangleFigure(scan.Left * scaleX, scan.Top * scaleY, scan.Right * scaleX, scan.Bottom * scaleY));
            }
        }

        return geometry.Figures.Count == 0 ? Nothing : new ClipState(new[] { new ClipItem(geometry) }, isEmpty: false);
    }

    /// <summary>The clip that lets through what both clips let through.</summary>
    internal static ClipState Chain(ClipState first, ClipState second)
    {
        var items = new List<ClipItem>(first.Items.Count + second.Items.Count);
        items.AddRange(first.Items);
        foreach (var item in second.Items)
        {
            var known = false;
            foreach (var existing in items)
            {
                if (string.Equals(existing.Key, item.Key, StringComparison.Ordinal))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
            {
                items.Add(item);
            }
        }

        return new ClipState(items, isEmpty: false);
    }

    /// <summary>The same clip moved by a distance in XPS units.</summary>
    internal ClipState Translated(double dx, double dy)
    {
        if (IsEmpty || Items.Count == 0 || (dx == 0 && dy == 0))
        {
            return this;
        }

        var items = new List<ClipItem>(Items.Count);
        foreach (var item in Items)
        {
            items.Add(new ClipItem(SceneGeometry.Translate(item.Geometry, dx, dy)));
        }

        return new ClipState(items, isEmpty: false);
    }
}
