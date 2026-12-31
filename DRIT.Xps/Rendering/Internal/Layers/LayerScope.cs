using System;
using System.Collections.Generic;
using DRIT.Drawing.Drawing2D;
using DrawingGraphics = DRIT.Drawing.Graphics;

namespace DRIT.Xps.Rendering.Internal;

/// <summary>
/// What a page may spend on layers (the off-screen buffers of group opacity and opacity masks): how many are open at once and how many pixels they have in total.
/// A page that asks for more is drawn without the layers that do not fit (the opacity is then applied to each part, as phase 1 did, and the page says so), so a
/// page cannot make the renderer allocate or composite without bound.
/// </summary>
internal sealed class LayerBudget
{
    /// <summary>The most layers that are open at once (a layer is a bitmap of the size of its area, so nesting is the expensive case).</summary>
    internal const int DefaultMaxLive = 16;

    /// <summary>The most pixels the layers of one page have in total (each is composited once): a few seconds of work, and a quarter of a gigabyte at a time at most.</summary>
    internal const long DefaultMaxPixels = 128_000_000;

    internal int MaxLive = DefaultMaxLive;

    internal long MaxPixels = DefaultMaxPixels;

    internal int Live;
    internal long Pixels;
}

/// <summary>
/// An open layer of the drawing library, ended when the scope is disposed (also when drawing throws, so the graphics is never left with a layer open): pairs
/// <c>BeginLayer</c> with <c>EndLayer</c>, counts the layer against the <see cref="LayerBudget"/>, and holds what the layer's options refer to (the mask brush and
/// its image) until the layer has been ended. <c>default</c> is a scope that holds nothing.
/// </summary>
internal readonly struct LayerScope : IDisposable
{
    private readonly DrawingGraphics? _graphics;
    private readonly LayerBudget? _budget;
    private readonly List<IDisposable>? _owned;

    private LayerScope(DrawingGraphics graphics, LayerBudget budget, List<IDisposable>? owned)
    {
        _graphics = graphics;
        _budget = budget;
        _owned = owned;
    }

    /// <summary>True when a layer is open.</summary>
    internal bool IsOpen => _graphics is not null;

    /// <summary>
    /// Opens a layer of about <paramref name="pixels"/> pixels, unless the budget is spent (then <paramref name="scope"/> is empty and the result false).
    /// <paramref name="owned"/> (disposed after the layer ends) is taken over in either case.
    /// </summary>
    internal static bool TryBegin(DrawingGraphics graphics, LayerBudget budget, LayerOptions options, long pixels, List<IDisposable>? owned, out LayerScope scope)
    {
        if (budget.Live >= budget.MaxLive || budget.Pixels + pixels > budget.MaxPixels)
        {
            DisposeAll(owned);
            scope = default;
            return false;
        }

        try
        {
            graphics.BeginLayer(options);
        }
        catch
        {
            DisposeAll(owned);
            throw;
        }

        budget.Live++;
        budget.Pixels += pixels;
        scope = new LayerScope(graphics, budget, owned);
        return true;
    }

    public void Dispose()
    {
        if (_graphics is null)
        {
            return;
        }

        _budget!.Live--;
        try
        {
            _graphics.EndLayer();
        }
        finally
        {
            DisposeAll(_owned);
        }
    }

    private static void DisposeAll(List<IDisposable>? owned)
    {
        if (owned is null)
        {
            return;
        }

        foreach (var item in owned)
        {
            item.Dispose();
        }
    }
}
