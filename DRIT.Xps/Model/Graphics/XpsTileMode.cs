namespace DRIT.Xps.Model.Graphics;

/// <summary>
/// Controls how a tile brush fills its target area when the tile is smaller than
/// the target region.
/// Maps to XSD type <c>ST_TileMode</c>.
/// </summary>
public enum XpsTileMode
{
    /// <summary>
    /// The tile is painted once; remaining area is transparent.  XPS default.
    /// </summary>
    None,

    /// <summary>The tile is repeated to fill the area.</summary>
    Tile,

    /// <summary>The tile is flipped horizontally on each repeat in X.</summary>
    FlipX,

    /// <summary>The tile is flipped vertically on each repeat in Y.</summary>
    FlipY,

    /// <summary>The tile is flipped both horizontally and vertically on each repeat.</summary>
    FlipXY,
}
