using System;
using System.Collections.Generic;
using DRIT.Drawing.Brushes;
using DRIT.Drawing.Colors;
using DRIT.Drawing.Drawing2D;
using DRIT.Drawing.Enums;
using DRIT.Drawing.Geometry;
using DRIT.Drawing.Imaging;
using DRIT.Drawing.Pens;
using DRIT.Drawing.Text;
using DRIT.Drawing.Vector;
using DRIT.Drawing.Vector.Commands;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Rendering.Internal;

namespace DRIT.Xps.Rendering.Conversion;

/// <summary>
/// Writes a <see cref="VectorScene"/> (the recording of drawing operations that the metafile player, the SVG reader and a recording surface make) as the visual tree of an XPS page.
/// A scene state (world transformation, clip, saved states, page unit) becomes the structure of the tree: the transformation is the <c>RenderTransform</c> of each path, and the clip
/// (which a scene keeps in device coordinates) is a canvas around the paths that it clips, so that the transformation does not move it.
/// </summary>
internal sealed class XpsSceneWriter
{
    private readonly VectorScene _scene;
    private readonly ConversionLog _log;
    private readonly XpsFixedPageVisualTree _tree;
    private readonly SceneImages _images;
    private readonly SceneBrushes _brushes;
    private Point _renderingOrigin;
    private readonly SceneResources _resources;
    private readonly double _unitX;
    private readonly double _unitY;
    private readonly double _dpiX;
    private readonly double _dpiY;
    private readonly double _pagePixelsX;
    private readonly double _pagePixelsY;

    private Affine _world = Affine.Identity;
    private GraphicsUnit _pageUnit = GraphicsUnit.Pixel;
    private double _pageScale = 1.0;
    private bool _aliased;
    private ClipState _clip = ClipState.Unclipped;

    // XML of a page may not be nested deeper than 256 elements: a hostile scene that opens more layers or clips is drawn without the surplus ones
    private const int MaxOpenCanvases = 100;

    private readonly Stack<bool> _layers = new();
    private readonly Stack<Frame> _saved = new();
    private readonly Dictionary<SaveStateCommand, int> _savedDepth = new();
    private readonly List<OpenCanvas> _open = new();

    private XpsSceneWriter(VectorScene scene, double pageWidth, double pageHeight, ConversionLog log, SceneResources resources)
    {
        _scene = scene;
        _log = log;
        _resources = resources;
        _images = resources.Images;
        _brushes = new SceneBrushes(resources.Images, log, 96.0 / (scene.DpiX > 0 ? scene.DpiX : 96.0), 96.0 / (scene.DpiY > 0 ? scene.DpiY : 96.0));
        _tree = new XpsFixedPageVisualTree { Width = pageWidth, Height = pageHeight, Language = "und" };
        _dpiX = scene.DpiX > 0 ? scene.DpiX : 96.0;
        _dpiY = scene.DpiY > 0 ? scene.DpiY : 96.0;
        _unitX = 96.0 / _dpiX;
        _unitY = 96.0 / _dpiY;
        _pagePixelsX = pageWidth / _unitX;
        _pagePixelsY = pageHeight / _unitY;
    }

    /// <summary>
    /// The page for the scene. <paramref name="pageWidth"/> and <paramref name="pageHeight"/> are in XPS units (1/96 inch); the scene is drawn from its own pixels (at its resolution) to those units
    /// without scaling to the page, so a page of the size of the scene shows all of it.
    /// The images and fonts that the page draws with are collected in <paramref name="resources"/>: the page refers to their parts, which the caller adds to the package.
    /// </summary>
    internal static XpsFixedPageVisualTree Write(VectorScene scene, double pageWidth, double pageHeight, ConversionLog log, SceneResources resources)
    {
        var writer = new XpsSceneWriter(scene, pageWidth, pageHeight, log, resources);
        foreach (var command in scene.Commands)
        {
            writer.Apply(command);
        }

        Prune(writer._tree.Children);
        return writer._tree;
    }

    // ---- commands ---------------------------------------------------------------------------------------------------------------------

    private void Apply(DrawingCommand command)
    {
        switch (command)
        {
            case SetTransformCommand c:
                _world = Affine.From(c.Transform);
                break;
            case ResetTransformCommand:
                _world = Affine.Identity;
                break;
            case MultiplyTransformCommand c:
                Multiply(Affine.From(c.Matrix), c.Order);
                break;
            case RotateTransformCommand c:
            {
                var radians = c.Angle * Math.PI / 180.0;
                var cos = Math.Cos(radians);
                var sin = Math.Sin(radians);
                Multiply(new Affine(cos, sin, -sin, cos, 0, 0), c.Order);
                break;
            }

            case ScaleTransformCommand c:
                Multiply(Affine.Scaling(c.Sx, c.Sy), c.Order);
                break;
            case TranslateTransformCommand c:
                Multiply(Affine.Translation(c.Dx, c.Dy), c.Order);
                break;
            case SetClipCommand c:
                SetClip(c);
                break;
            case ResetClipCommand:
                _clip = ClipState.Unclipped;
                break;
            case TranslateClipCommand c:
                _clip = _clip.Translated(c.Dx * _unitX, c.Dy * _unitY);
                break;
            case SetHintCommand c:
                SetHint(c.Value);
                break;
            case SetPageUnitCommand c:
                _pageUnit = c.PageUnit;
                break;
            case SetPageScaleCommand c:
                _pageScale = c.PageScale;
                break;
            case SetRenderingOriginCommand c:
                _renderingOrigin = c.Origin;
                _brushes.RenderingOrigin = c.Origin;
                break;
            case SaveStateCommand c:
                _saved.Push(new Frame(_world, _pageUnit, _pageScale, _aliased, _clip, _renderingOrigin));
                _savedDepth[c] = _saved.Count;
                break;
            case RestoreStateCommand c:
                Restore(c.Save);
                break;
            case DrawPathCommand c:
                DrawPath(c.Pen, c.Path);
                break;
            case FillPathCommand c:
                FillPath(c.Brush, c.Path, c.FillMode);
                break;
            case ClearCommand c:
                Clear(c.Color);
                break;
            case BeginLayerCommand c:
                BeginLayer(c.Options);
                break;
            case EndLayerCommand:
                EndLayer();
                break;
            case DrawStringCommand c:
                DrawString(c);
                break;
            case DrawImageCommand c:
                DrawImage(c.Image, c.Attr, new[]
                {
                    new PointF(c.DestRect.Left, c.DestRect.Top),
                    new PointF(c.DestRect.Right, c.DestRect.Top),
                    new PointF(c.DestRect.Left, c.DestRect.Bottom),
                }, c.SrcRect, c.SrcUnit);
                break;
            case DrawImageAffineCommand c:
                DrawImage(c.Image, c.Attr, c.DestPoints, c.SrcRect, c.SrcUnit);
                break;
        }
    }

    private void Multiply(Affine matrix, MatrixOrder order) =>
        _world = order == MatrixOrder.Append ? Affine.Compose(_world, matrix) : Affine.Compose(matrix, _world);

    private void SetHint(object value)
    {
        switch (value)
        {
            case SmoothingMode mode:
                // aliased edges only when the scene said so: a scene that never mentions smoothing is not drawn aliased
                _aliased = mode == SmoothingMode.None || mode == SmoothingMode.HighSpeed;
                break;
            case GraphicsUnit unit:
                _pageUnit = unit;
                break;
            case float scale:
                _pageScale = scale;
                break;
        }
    }

    private void Restore(SaveStateCommand save)
    {
        if (!_savedDepth.TryGetValue(save, out var depth))
        {
            return;
        }

        Frame? frame = null;
        while (_saved.Count >= depth && _saved.Count > 0)
        {
            frame = _saved.Pop();
        }

        if (frame is { } f)
        {
            _world = f.World;
            _pageUnit = f.PageUnit;
            _pageScale = f.PageScale;
            _aliased = f.Aliased;
            _clip = f.Clip;
            _renderingOrigin = f.RenderingOrigin;
            _brushes.RenderingOrigin = f.RenderingOrigin;
        }
    }

    private void SetClip(SetClipCommand command)
    {
        var next = ClipState.From(command.Clip, _unitX, _unitY, _pagePixelsX, _pagePixelsY, _log);
        if (command.Mode == CombineMode.Intersect)
        {
            next = Combine(_clip, next);
        }
        else if (command.Mode != CombineMode.Replace)
        {
            _log.Add(XpsConversionDiagnosticCodes.ClipApproximated);
        }

        _clip = next;
    }

    private static ClipState Combine(ClipState first, ClipState second)
    {
        if (first.IsEmpty || second.IsEmpty)
        {
            return ClipState.Nothing;
        }

        if (first.Items.Count == 0)
        {
            return second;
        }

        if (second.Items.Count == 0)
        {
            return first;
        }

        return ClipState.Chain(first, second);
    }

    // ---- state ------------------------------------------------------------------------------------------------------------------------

    /// <summary>The transformation from the coordinates of a path to XPS units: the world transformation, the page unit and scale, and the resolution of the scene.</summary>
    private Affine Total()
    {
        return Affine.Compose(Affine.Compose(_world, PageFactor()), Affine.Scaling(_unitX, _unitY));
    }

    // device pixels per page unit, as the Graphics of the library has it
    private Affine PageFactor()
    {
        double PerUnit(double dpi) => _pageUnit switch
        {
            GraphicsUnit.Display => dpi / 75.0,
            GraphicsUnit.Document => dpi / 300.0,
            GraphicsUnit.Inch => dpi,
            GraphicsUnit.Millimeter => dpi / 25.4,
            GraphicsUnit.Point => dpi / 72.0,
            _ => 1.0,
        };

        return Affine.Scaling(PerUnit(_dpiX) * _pageScale, PerUnit(_dpiY) * _pageScale);
    }

    private static XpsMatrixTransform? RenderTransform(Affine total) =>
        total.M11 == 1 && total.M12 == 0 && total.M21 == 0 && total.M22 == 1 && total.Dx == 0 && total.Dy == 0
            ? null
            : new XpsMatrixTransform { Matrix = new XpsMatrix(total.M11, total.M12, total.M21, total.M22, total.Dx, total.Dy) };

    // ---- drawing ----------------------------------------------------------------------------------------------------------------------

    private void FillPath(Brush brush, GraphicsPath path, FillMode fillMode)
    {
        if (_clip.IsEmpty)
        {
            return;
        }

        var total = Total();
        if (!total.IsUsable)
        {
            return;
        }

        var fill = _brushes.Map(brush, total);
        if (fill is null)
        {
            return;
        }

        FillPath(fill, path, fillMode, total);
    }

    private void FillPath(XpsBrush fill, GraphicsPath path, FillMode fillMode, Affine total)
    {
        var geometry = SceneGeometry.FromPath(path, 1, 1, fillMode == FillMode.Winding ? XpsFillRule.NonZero : XpsFillRule.EvenOdd, out var invalid);
        if (geometry is null)
        {
            if (invalid)
            {
                _log.Add(XpsConversionDiagnosticCodes.InvalidGeometrySkipped);
            }

            return;
        }

        Append(new XpsPathNode { Data = geometry, Fill = fill, RenderTransform = RenderTransform(total), UseAliasedEdgeMode = _aliased });
    }

    // ---- text -------------------------------------------------------------------------------------------------------------------------

    private void DrawString(DrawStringCommand command)
    {
        var text = command.Text;
        if (_clip.IsEmpty || string.IsNullOrEmpty(text))
        {
            return;
        }

        var total = Total();
        if (!total.IsUsable)
        {
            return;
        }

        var fill = _brushes.Map(command.Brush, total);
        if (fill is null)
        {
            return;
        }

        var em = EmSize(command.Font);
        if (!(em > 0) || double.IsInfinity(em))
        {
            _log.Add(XpsConversionDiagnosticCodes.TextNotWritten);
            return;
        }

        if (_resources.Text == XpsMetafileTextMode.Glyphs)
        {
            var reason = TryWriteGlyphs(command, fill, total, em);
            if (reason is null)
            {
                return;
            }

            _log.Add(XpsConversionDiagnosticCodes.TextWrittenAsOutlines, "Text was written as outlines, not as glyphs of an embedded font (for example because " + reason + ").");
        }

        WriteOutlines(command, fill, total, em);
    }

    private void WriteOutlines(DrawStringCommand command, XpsBrush fill, Affine total, double em)
    {
        using var path = new GraphicsPath();
        try
        {
            // the em size of AddString is in world units, like System.Drawing's (DRIT.Drawing 26.12.2916 or later): the em that the layout rectangle is in
            var size = (float)em;
            var given = command.Advances;
            if (given is null)
            {
                path.AddString(command.Text, command.Font.FontFamily, (int)command.Font.Style, size, command.LayoutRect, command.Format);
            }
            else
            {
                // the page gives the place of every letter (the advances of the record): every letter is a string of its own at its place, on the line that starts at the top left of the rectangle
                using var near = command.Format is null ? new StringFormat() : new StringFormat(command.Format);
                near.Alignment = StringAlignment.Near;
                near.LineAlignment = StringAlignment.Near;
                var x = (double)command.LayoutRect.X;
                for (var i = 0; i < command.Text.Length; i++)
                {
                    if (!char.IsWhiteSpace(command.Text[i]))
                    {
                        var box = new RectangleF((float)x, command.LayoutRect.Y, Math.Max(command.LayoutRect.Width, 1f), command.LayoutRect.Height);
                        path.AddString(command.Text[i].ToString(), command.Font.FontFamily, (int)command.Font.Style, size, box, near);
                    }

                    x += given[i];
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException or OverflowException)
        {
            _log.Add(XpsConversionDiagnosticCodes.TextNotWritten, exception.Message);
            return;
        }

        if (path.PointCount > 0)
        {
            FillPath(fill, path, FillMode.Winding, total);
        }
    }

    /// <summary>The size of the em of the font in the units of the world (the coordinates of the layout rectangle).</summary>
    private double EmSize(DRIT.Drawing.Text.Font font)
    {
        var size = (double)font.Size;
        var pixels = font.Unit switch
        {
            GraphicsUnit.Point => size * _dpiY / 72.0,
            GraphicsUnit.Inch => size * _dpiY,
            GraphicsUnit.Millimeter => size * _dpiY / 25.4,
            GraphicsUnit.Document => size * _dpiY / 300.0,
            GraphicsUnit.Display => size * _dpiY / 75.0,
            _ => size,
        };
        var perUnit = PageFactor().M22;
        return perUnit > 0 ? pixels / perUnit : 0;
    }

    /// <summary>
    /// A line of text as a run of glyphs of an embedded subset font, placed as the layout of the library places it (the advances of the font from the left, centre or right of the rectangle, the baseline
    /// one cell ascent below its top). Returns null when it was written, otherwise why it could not be (and nothing was written).
    /// </summary>
    private string? TryWriteGlyphs(DrawStringCommand command, XpsBrush fill, Affine total, double em)
    {
        var format = command.Format;
        if (format is null)
        {
            return "the text has no string format";
        }

        if ((format.FormatFlags & (StringFormatFlags.DirectionRightToLeft | StringFormatFlags.DirectionVertical)) != 0)
        {
            return "the text is right-to-left or vertical";
        }

        if ((format.FormatFlags & StringFormatFlags.NoWrap) == 0 || format.LineAlignment != StringAlignment.Near
            || format.Alignment == StringAlignment.Justify || format.Alignment == StringAlignment.Distributed
            || format.HotkeyPrefix != HotkeyPrefix.None || Math.Abs(format.FirstLineIndent) > 0.001f)
        {
            return "the text is laid out in a way that is not a single line";
        }

        var text = command.Text;
        foreach (var character in text)
        {
            if (!IsPlainCharacter(character))
            {
                return "the text has characters that need shaping or reordering";
            }
        }

        var font = command.Font;
        var entry = _resources.Fonts.Get(font, out var why);
        if (entry is null)
        {
            return why;
        }

        GlyphRun run;
        try
        {
            run = GlyphRun.FromText(text, font, (float)em, new PointF(0, 0));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return exception.Message;
        }

        var glyphs = run.GlyphIndices;
        var advances = run.AdvanceWidths;
        if (glyphs.Length != text.Length || advances.Length != glyphs.Length)
        {
            return "the glyphs of the text do not match its characters";
        }

        // the page gives the place of every letter (the advances of the record, which differ from those of the font when the picture was made with another font or at another resolution)
        var given = command.Advances;
        if (given is not null)
        {
            if (given.Count != glyphs.Length)
            {
                return "the advances of the text do not match its characters";
            }

            advances = new float[glyphs.Length];
            for (var i = 0; i < advances.Length; i++)
            {
                advances[i] = given[i];
            }
        }

        double width = 0;
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (glyphs[i] == 0 || glyphs[i] >= entry.Face.GlyphCount || !(advances[i] >= 0) || float.IsInfinity(advances[i]))
            {
                return "the font '" + font.FontFamily.Name + "' has no glyph for '" + text[i] + "'";
            }

            width += advances[i];
        }

        var rect = command.LayoutRect;
        var left = rect.X + (given is not null ? 0 : format.Alignment == StringAlignment.Center ? (rect.Width - width) / 2 : format.Alignment == StringAlignment.Far ? rect.Width - width : 0);
        var family = font.FontFamily;
        var ascent = family.GetCellAscent(font.Style) / (double)Math.Max(1, family.GetEmHeight(font.Style)) * em;
        var baseline = rect.Y + ascent;

        var entries = new List<XpsGlyphIndexEntry>(glyphs.Length);
        for (var i = 0; i < glyphs.Length; i++)
        {
            entry.Glyphs.Add(glyphs[i]);
            entry.Characters[text[i]] = glyphs[i];
            entries.Add(new XpsGlyphIndexEntry(glyphs[i], advances[i] / em * 100.0, 0, 0, 1, 1));
        }

        var simulations = XpsStyleSimulations.None;
        if ((font.Style & FontStyle.Bold) != 0 && !family.IsStyleAvailable(FontStyle.Bold))
        {
            simulations |= XpsStyleSimulations.BoldSimulation;
        }

        if ((font.Style & FontStyle.Italic) != 0 && !family.IsStyleAvailable(FontStyle.Italic))
        {
            simulations |= XpsStyleSimulations.ItalicSimulation;
        }

        Append(new XpsGlyphsNode
        {
            FontUri = entry.Source,
            FontRenderingEmSize = em,
            OriginX = left,
            OriginY = baseline,
            UnicodeString = text,
            Indices = XpsGlyphIndices.Format(entries),
            Fill = fill,
            StyleSimulations = simulations,
            RenderTransform = RenderTransform(total),
            UseAliasedEdgeMode = _aliased,
        });

        if (font.Underline)
        {
            var (position, thickness) = entry.Face.Underline;
            Decoration(fill, total, left, baseline - position * em, width, thickness * em);
        }

        if (font.Strikeout)
        {
            var (position, thickness) = entry.Face.Strikeout;
            Decoration(fill, total, left, baseline - position * em, width, thickness * em);
        }

        return null;
    }

    private void Decoration(XpsBrush fill, Affine total, double left, double top, double width, double height)
    {
        using var path = new GraphicsPath();
        path.AddRectangle(new RectangleF((float)left, (float)top, (float)width, (float)Math.Max(height, 0.01)));
        FillPath(fill, path, FillMode.Winding, total);
    }

    // a character that is drawn as one glyph, one after the other, without shaping, reordering or combining (Latin, Greek, Cyrillic, symbols, East Asian ideographs)
    private static bool IsPlainCharacter(char character)
    {
        if (character < 0x20 || (character >= 0x7F && character < 0xA0))
        {
            return false;
        }

        if (character <= 0x02FF)
        {
            return true;
        }

        if (character >= 0x0370 && character <= 0x058F)
        {
            return true;
        }

        if (character >= 0x1E00 && character <= 0x1FFF)
        {
            return true;
        }

        if (character >= 0x2010 && character <= 0x2BFF && !(character >= 0x202A && character <= 0x202E) && !(character >= 0x2066 && character <= 0x206F))
        {
            return true;
        }

        return (character >= 0x3000 && character <= 0x9FFF && !(character >= 0x302A && character <= 0x302F) && !(character >= 0x3099 && character <= 0x309A))
            || (character >= 0xFF01 && character <= 0xFFEF);
    }

    /// <summary>
    /// An image: the part of it that <paramref name="source"/> names, in the parallelogram that three points of the destination make (the upper left, upper right and lower left corner).
    /// It is a rectangle of the pixels of that part, filled with the image and moved to the parallelogram, so that the matrix also holds a mirroring or a shear.
    /// </summary>
    private void DrawImage(Image image, ImageAttributes? attributes, PointF[] destination, RectangleF source, GraphicsUnit sourceUnit)
    {
        if (_clip.IsEmpty || destination.Length < 3)
        {
            return;
        }

        var total = Total();
        if (!total.IsUsable)
        {
            return;
        }

        var entry = _images.Get(image, attributes, _log);
        if (entry is null)
        {
            return;
        }

        // the source in pixels, cut to the image
        var (perInchX, perInchY) = SourceUnits(sourceUnit);
        double fx = perInchX == 0 ? 1.0 : image.HorizontalResolution / perInchX;
        double fy = perInchY == 0 ? 1.0 : image.VerticalResolution / perInchY;
        if (!(fx > 0) || !(fy > 0) || double.IsInfinity(fx) || double.IsInfinity(fy))
        {
            fx = fy = 1.0;
        }

        double sx = source.X * fx, sy = source.Y * fy, sw = source.Width * fx, sh = source.Height * fy;
        if (!(sw > 0) || !(sh > 0))
        {
            return;
        }

        double left = Math.Max(sx, 0), top = Math.Max(sy, 0), right = Math.Min(sx + sw, entry.Width), bottom = Math.Min(sy + sh, entry.Height);
        if (!(right > left) || !(bottom > top))
        {
            return;
        }

        double p0x = destination[0].X, p0y = destination[0].Y;
        double ux = (destination[1].X - p0x) / sw, uy = (destination[1].Y - p0y) / sw;
        double vx = (destination[2].X - p0x) / sh, vy = (destination[2].Y - p0y) / sh;

        // pixels of the image to the world: the point (sx, sy) of the image is the first destination point
        var toWorld = new Affine(ux, uy, vx, vy, p0x - sx * ux - sy * vx, p0y - sx * uy - sy * vy);
        var matrix = Affine.Compose(toWorld, total);
        if (!matrix.IsUsable)
        {
            return;
        }

        var rect = new XpsRect(left, top, right - left, bottom - top);
        var brush = new XpsImageBrush { ImageSource = entry.Source, Viewport = rect, Viewbox = rect };
        var geometry = SceneGeometry.Rectangle(left, top, right, bottom, XpsFillRule.NonZero);
        Append(new XpsPathNode { Data = geometry, Fill = brush, RenderTransform = RenderTransform(matrix), UseAliasedEdgeMode = _aliased });
    }

    // units of a source rectangle in one inch (0: the pixel)
    private static (double X, double Y) SourceUnits(GraphicsUnit unit) => unit switch
    {
        GraphicsUnit.Display => (75.0, 75.0),
        GraphicsUnit.Document => (300.0, 300.0),
        GraphicsUnit.Inch => (1.0, 1.0),
        GraphicsUnit.Millimeter => (25.4, 25.4),
        GraphicsUnit.Point => (72.0, 72.0),
        _ => (0.0, 0.0),
    };

    private void DrawPath(Pen pen, GraphicsPath path)
    {
        if (_clip.IsEmpty)
        {
            return;
        }

        var total = Total();
        if (!total.IsUsable)
        {
            return;
        }

        if (pen.CompoundArray.Length >= 2)
        {
            DrawCompoundPath(pen, path, total);
            return;
        }

        var node = ScenePens.Create(pen, _brushes.Map(pen.Brush, total), total.Scale, (_unitX + _unitY) / 2.0, _log);
        if (node is null)
        {
            return;
        }

        var geometry = SceneGeometry.FromPath(path, 1, 1, XpsFillRule.EvenOdd, out var invalid);
        if (geometry is null)
        {
            if (invalid)
            {
                _log.Add(XpsConversionDiagnosticCodes.InvalidGeometrySkipped);
            }

            return;
        }

        node.Data = geometry;
        node.RenderTransform = RenderTransform(total);
        node.UseAliasedEdgeMode = _aliased;
        Append(node);
    }

    // XPS has no compound pens: the parallel stripes of the pen are the outline of the stroke, filled with the brush of the pen
    private void DrawCompoundPath(Pen pen, GraphicsPath path, Affine total)
    {
        var fill = _brushes.Map(pen.Brush, total);
        if (fill is null)
        {
            return;
        }

        using var outline = (GraphicsPath)path.Clone();
        outline.Widen(pen, null, (float)(0.25 / Math.Max(total.Scale, 1e-9)));
        if (outline.PointCount > 0)
        {
            FillPath(fill, outline, FillMode.Winding, total);
        }
    }

    private void Clear(Color color)
    {
        if (_clip.IsEmpty || color.A == 0)
        {
            return;
        }

        var page = SceneGeometry.Rectangle(0, 0, _tree.Width, _tree.Height, XpsFillRule.NonZero);
        Append(new XpsPathNode { Data = page, Fill = new XpsSolidColorBrush { Color = XpsColor.FromArgb(color.A, color.R, color.G, color.B) } });
    }

    // ---- layers -----------------------------------------------------------------------------------------------------------------------

    private void BeginLayer(LayerOptions options)
    {
        var opacity = (double)options.Opacity;
        if (options.OpacityMask is { } mask)
        {
            if (mask is SolidBrush solid)
            {
                opacity *= solid.Color.A / 255.0;
            }
            else
            {
                _log.Add(XpsConversionDiagnosticCodes.LayerMaskNotWritten);
            }
        }

        opacity = double.IsNaN(opacity) ? 1.0 : Math.Max(0.0, Math.Min(1.0, opacity));
        SyncCanvases();
        if (_open.Count >= MaxOpenCanvases)
        {
            _layers.Push(false);
            _log.Add(XpsConversionDiagnosticCodes.NestingLimitReached);
            return;
        }

        _layers.Push(true);
        var canvas = new XpsCanvasNode { Opacity = opacity };
        Container().Add(canvas);
        var baseKeys = new List<string>(_clip.Items.Count);
        foreach (var item in _clip.Items)
        {
            baseKeys.Add(item.Key);
        }

        _open.Add(new OpenCanvas(canvas, string.Empty, baseKeys));
    }

    private void EndLayer()
    {
        if (_layers.Count == 0 || !_layers.Pop())
        {
            return;
        }

        var index = LastLayerIndex();
        if (index >= 0)
        {
            _open.RemoveRange(index, _open.Count - index);
        }
    }

    // ---- structure --------------------------------------------------------------------------------------------------------------------

    private IList<XpsVisualNode> Container() => _open.Count == 0 ? _tree.Children : _open[_open.Count - 1].Canvas.Children;

    private int LastLayerIndex()
    {
        for (var i = _open.Count - 1; i >= 0; i--)
        {
            if (_open[i].BaseKeys is not null)
            {
                return i;
            }
        }

        return -1;
    }

    private void Append(XpsVisualNode node)
    {
        SyncCanvases();
        Container().Add(node);
    }

    // Makes the open canvases the clips of the current state: one canvas per shape of the clip, outermost first. A layer that is open already holds the clip that was set when it began,
    // so the canvases inside it are only the shapes after those (when the clip still starts with them).
    private void SyncCanvases()
    {
        var layer = LastLayerIndex();
        var items = _clip.Items;
        var skip = 0;
        if (layer >= 0)
        {
            var baseKeys = _open[layer].BaseKeys!;
            if (items.Count >= baseKeys.Count)
            {
                var same = true;
                for (var i = 0; i < baseKeys.Count && same; i++)
                {
                    same = string.Equals(items[i].Key, baseKeys[i], StringComparison.Ordinal);
                }

                if (same)
                {
                    skip = baseKeys.Count;
                }
            }
        }

        var first = layer + 1;
        var common = 0;
        while (first + common < _open.Count && skip + common < items.Count
               && string.Equals(_open[first + common].Key, items[skip + common].Key, StringComparison.Ordinal))
        {
            common++;
        }

        _open.RemoveRange(first + common, _open.Count - first - common);
        for (var i = skip + common; i < items.Count; i++)
        {
            if (_open.Count >= MaxOpenCanvases)
            {
                _log.Add(XpsConversionDiagnosticCodes.NestingLimitReached);
                break;
            }

            var canvas = new XpsCanvasNode { Clip = items[i].Geometry };
            Container().Add(canvas);
            _open.Add(new OpenCanvas(canvas, items[i].Key, null));
        }
    }

    // a canvas that was opened for a clip and then got nothing (a layer around nothing) is not written
    private static void Prune(IList<XpsVisualNode> nodes)
    {
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (nodes[i] is XpsCanvasNode canvas)
            {
                Prune(canvas.Children);
                if (canvas.Children.Count == 0)
                {
                    nodes.RemoveAt(i);
                }
            }
        }
    }

    private sealed class OpenCanvas
    {
        internal OpenCanvas(XpsCanvasNode canvas, string key, List<string>? baseKeys)
        {
            Canvas = canvas;
            Key = key;
            BaseKeys = baseKeys;
        }

        internal XpsCanvasNode Canvas { get; }

        internal string Key { get; }

        /// <summary>For a layer, the keys of the clip shapes that were in force when it began (they hold outside it); null for a canvas that is only a clip.</summary>
        internal List<string>? BaseKeys { get; }
    }

    private readonly struct Frame
    {
        internal Frame(Affine world, GraphicsUnit pageUnit, double pageScale, bool aliased, ClipState clip, Point renderingOrigin)
        {
            RenderingOrigin = renderingOrigin;
            World = world;
            PageUnit = pageUnit;
            PageScale = pageScale;
            Aliased = aliased;
            Clip = clip;
        }

        internal Affine World { get; }

        internal GraphicsUnit PageUnit { get; }

        internal double PageScale { get; }

        internal bool Aliased { get; }

        internal ClipState Clip { get; }

        internal Point RenderingOrigin { get; }
    }
}
