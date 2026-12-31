# The graphics layer (experimental)

`XpsFixedPage` carries a page as its XML (`RawXml`), which is how a package is read and written without loss. The graphics layer reads that XML into a typed tree of canvases, paths, glyph runs, brushes and resource dictionaries, and writes a tree back. It is in the namespaces `DRIT.Xps.Model.Graphics`, `DRIT.Xps.Serialization.GraphicsReader` and `DRIT.Xps.Serialization.GraphicsWriter`.

**It is experimental.** It is not connected to the page model, and the shape of its types may change before 1.0. To change the content of a page you read it with the layer, change the tree, write it with `XpsGraphicsWriter` and put the text back into `RawXml`. See the [example](../examples/Graphics.md).

## What it follows

The layer follows the standard, checked with the Windows SDK's `isXPS`; on the test corpus every page that is read, mapped and written again is conformant:

- the brush units and the gradient mapping mode are required and always written (`Absolute`, the only value the schema has);
- `x:Key` uses the namespace of the standard, and a `ResourceDictionary` may be inline or a remote `Source` part;
- numbers follow the markup grammar (no `NaN`, `Infinity`, exponent in colours or white space) and are written so that they read back as the same number; colours may be `#RRGGBB`, `#AARRGGBB`, `sc#r,g,b`, `sc#a,r,g,b` and `ContextColor`;
- a `UnicodeString` that starts with `{` is written with the `{}` escape and read without it;
- `XpsGraphicsWriter.Validate` reports what cannot be written validly (a number that is not finite, a colour channel out of range, an enum value that is not a member, a node, brush or resource of a type the writer does not know) and what would be left out; `WriteFixedPage` throws `InvalidOperationException` for the errors instead of writing them;
- `Canvas.Uid` (`x:Uid`) is read, but is not part of the XPS schema and is not written.

## Limits

The typed model reads the 2005 namespace only. OpenXPS pages are carried and written back by the package model, but the graphics layer does not read them.

The [graphics schema map](xps-graphics-xsd-map.md) shows how the types of the schema map to the types of the layer.
