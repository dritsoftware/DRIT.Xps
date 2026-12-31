# The graphics layer (experimental)

The layer is not connected to the page model and its shape may change before 1.0. The pattern is: read the page into a tree, change the tree, write it, put the text back into `RawXml`.

## Change the solid fills of a page

```csharp
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;

var package = XpsPackage.Load("in.xps");
var page = package.Documents[0].Pages[0];

XpsGraphicsReadResult read = new XpsGraphicsReader().ReadFixedPage(package, page);
foreach (var issue in read.Issues) Console.WriteLine($"{issue.Code}: {issue.Message}");

static void Recolor(IEnumerable<XpsVisualNode> nodes)
{
    foreach (var node in nodes)
    {
        if (node is XpsPathNode { Fill: XpsSolidColorBrush fill })
        {
            fill.Color = XpsColor.FromArgb(255, 200, 30, 30);
        }
        else if (node is XpsCanvasNode canvas)
        {
            Recolor(canvas.Children);
        }
    }
}
Recolor(read.Tree.Children);

var writer = new XpsGraphicsWriter();
foreach (var issue in writer.Validate(read.Tree)) Console.WriteLine($"{issue.Severity} {issue.Message}");

page.RawXml = writer.WriteFixedPage(read.Tree, package.Format);
package.Save("recolored.xps");
```
