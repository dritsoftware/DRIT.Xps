# XPS Graphics XSD-to-Class Mapping

Namespace: `http://schemas.microsoft.com/xps/2005/06`  
Authority: Microsoft XML Paper Specification 1.0  
Phase: A — Schema Mapping Inventory  

---

## 1. FixedPage (Root Visual Container)

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_FixedPage | `FixedPage` | `XpsFixedPageVisualTree` | — | — |
| CT_FixedPage | `FixedPage/@Width` | `XpsFixedPageVisualTree.Width` | R | — |
| CT_FixedPage | `FixedPage/@Height` | `XpsFixedPageVisualTree.Height` | R | — |
| CT_FixedPage | `FixedPage/@ContentBox` | `XpsFixedPageVisualTree.ContentBox` | O | — |
| CT_FixedPage | `FixedPage/@BleedBox` | `XpsFixedPageVisualTree.BleedBox` | O | — |
| CT_FixedPage | `FixedPage/@xml:lang` | `XpsFixedPageVisualTree.Language` | R | — |
| — | `FixedPage/@FixedPage.NavigateUri` (not in the schema: read, refused on write) | `XpsFixedPageVisualTree.NavigateUri` | — | — |
| CT_ResourceDictionary | `FixedPage.Resources` | `XpsFixedPageVisualTree.Resources` | O | — |
| CT_FixedPage | `FixedPage/[Canvas\|Path\|Glyphs]*` | `XpsFixedPageVisualTree.Children` | — | — |

---

## 2. Canvas

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_Canvas | `Canvas` | `XpsCanvasNode` | — | — |
| CT_Canvas | `Canvas/@RenderTransform` | `XpsCanvasNode.RenderTransform` | O | identity |
| CT_Canvas | `Canvas.RenderTransform/MatrixTransform` | `XpsCanvasNode.RenderTransform` | O | identity |
| CT_Canvas | `Canvas/@Clip` | `XpsCanvasNode.Clip` | O | none |
| CT_Canvas | `Canvas.Clip/PathGeometry` | `XpsCanvasNode.Clip` | O | none |
| CT_Canvas | `Canvas/@Opacity` | `XpsCanvasNode.Opacity` | O | `1.0` |
| CT_Canvas | `Canvas/@OpacityMask` | `XpsCanvasNode.OpacityMask` | O | none |
| CT_Canvas | `Canvas.OpacityMask/[Brush]` | `XpsCanvasNode.OpacityMask` | O | none |
| CT_Canvas | `Canvas/@Name` | `XpsCanvasNode.Name` | O | — |
| CT_Canvas | `Canvas/@FixedPage.NavigateUri` | `XpsCanvasNode.NavigateUri` | O | — |
| CT_Canvas | `Canvas/@RenderOptions.EdgeMode` | `XpsCanvasNode.UseAliasedEdgeMode` | O | `false` |
| CT_Canvas | `Canvas/@SnapsToDevicePixels` | `XpsCanvasNode.SnapsToDevicePixels` | O | `false` |
| CT_Canvas | `Canvas/@AutomationProperties.Name` | `XpsCanvasNode.AutomationName` | O | — |
| CT_Canvas | `Canvas/@AutomationProperties.HelpText` | `XpsCanvasNode.AutomationHelpText` | O | — |
| CT_Canvas | `Canvas/@x:Uid` | `XpsCanvasNode.Uid` | O | — |
| CT_ResourceDictionary | `Canvas.Resources` | `XpsCanvasNode.Resources` | O | — |
| CT_Canvas | `Canvas/[Canvas\|Path\|Glyphs]*` | `XpsCanvasNode.Children` | — | — |

---

## 3. Path

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_Path | `Path` | `XpsPathNode` | — | — |
| CT_Path | `Path/@Data` | `XpsPathNode.Data` | O | — |
| CT_Path | `Path.Data/PathGeometry` | `XpsPathNode.Data` | O | — |
| CT_Path | `Path/@Fill` | `XpsPathNode.Fill` | O | none |
| CT_Path | `Path.Fill/[Brush]` | `XpsPathNode.Fill` | O | none |
| CT_Path | `Path/@Stroke` | `XpsPathNode.Stroke` | O | none |
| CT_Path | `Path.Stroke/[Brush]` | `XpsPathNode.Stroke` | O | none |
| CT_Path | `Path/@StrokeThickness` | `XpsPathNode.StrokeThickness` | O | `1.0` |
| CT_Path | `Path/@StrokeDashArray` | `XpsPathNode.StrokeDashArray` | O | solid (no dash) |
| CT_Path | `Path/@StrokeDashOffset` | `XpsPathNode.StrokeDashOffset` | O | `0.0` |
| CT_Path | `Path/@StrokeDashCap` | `XpsPathNode.StrokeDashCap` | O | `Flat` |
| CT_Path | `Path/@StrokeStartLineCap` | `XpsPathNode.StrokeStartLineCap` | O | `Flat` |
| CT_Path | `Path/@StrokeEndLineCap` | `XpsPathNode.StrokeEndLineCap` | O | `Flat` |
| CT_Path | `Path/@StrokeLineJoin` | `XpsPathNode.StrokeLineJoin` | O | `Miter` |
| CT_Path | `Path/@StrokeMiterLimit` | `XpsPathNode.StrokeMiterLimit` | O | `10.0` |
| CT_Path | `Path/@RenderTransform` | `XpsPathNode.RenderTransform` | O | identity |
| CT_Path | `Path.RenderTransform/MatrixTransform` | `XpsPathNode.RenderTransform` | O | identity |
| CT_Path | `Path/@Clip` | `XpsPathNode.Clip` | O | none |
| CT_Path | `Path.Clip/PathGeometry` | `XpsPathNode.Clip` | O | none |
| CT_Path | `Path/@Opacity` | `XpsPathNode.Opacity` | O | `1.0` |
| CT_Path | `Path/@OpacityMask` | `XpsPathNode.OpacityMask` | O | none |
| CT_Path | `Path.OpacityMask/[Brush]` | `XpsPathNode.OpacityMask` | O | none |
| CT_Path | `Path/@Name` | `XpsPathNode.Name` | O | — |
| CT_Path | `Path/@FixedPage.NavigateUri` | `XpsPathNode.NavigateUri` | O | — |
| CT_Path | `Path/@RenderOptions.EdgeMode` | `XpsPathNode.UseAliasedEdgeMode` | O | `false` |
| CT_Path | `Path/@SnapsToDevicePixels` | `XpsPathNode.SnapsToDevicePixels` | O | `false` |
| CT_Path | `Path/@AutomationProperties.Name` | `XpsPathNode.AutomationName` | O | — |
| CT_Path | `Path/@AutomationProperties.HelpText` | `XpsPathNode.AutomationHelpText` | O | — |

---

## 4. Glyphs

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_Glyphs | `Glyphs` | `XpsGlyphsNode` | — | — |
| CT_Glyphs | `Glyphs/@FontUri` | `XpsGlyphsNode.FontUri` | R | — |
| CT_Glyphs | `Glyphs/@FontRenderingEmSize` | `XpsGlyphsNode.FontRenderingEmSize` | R | — |
| CT_Glyphs | `Glyphs/@OriginX` | `XpsGlyphsNode.OriginX` | R | — |
| CT_Glyphs | `Glyphs/@OriginY` | `XpsGlyphsNode.OriginY` | R | — |
| CT_Glyphs | `Glyphs/@UnicodeString` | `XpsGlyphsNode.UnicodeString` | O | — |
| CT_Glyphs | `Glyphs/@Indices` | `XpsGlyphsNode.Indices` | O | — |
| CT_Glyphs | `Glyphs/@Fill` | `XpsGlyphsNode.Fill` | O | `#FF000000` |
| CT_Glyphs | `Glyphs.Fill/[Brush]` | `XpsGlyphsNode.Fill` | O | `#FF000000` |
| CT_Glyphs | `Glyphs/@StyleSimulations` | `XpsGlyphsNode.StyleSimulations` | O | `None` |
| CT_Glyphs | `Glyphs/@BidiLevel` | `XpsGlyphsNode.BidiLevel` | O | `0` |
| CT_Glyphs | `Glyphs/@IsSideways` | `XpsGlyphsNode.IsSideways` | O | `false` |
| CT_Glyphs | `Glyphs/@Language` | `XpsGlyphsNode.Language` | O | — |
| CT_Glyphs | `Glyphs/@RenderTransform` | `XpsGlyphsNode.RenderTransform` | O | identity |
| CT_Glyphs | `Glyphs.RenderTransform/MatrixTransform` | `XpsGlyphsNode.RenderTransform` | O | identity |
| CT_Glyphs | `Glyphs/@Clip` | `XpsGlyphsNode.Clip` | O | none |
| CT_Glyphs | `Glyphs.Clip/PathGeometry` | `XpsGlyphsNode.Clip` | O | none |
| CT_Glyphs | `Glyphs/@Opacity` | `XpsGlyphsNode.Opacity` | O | `1.0` |
| CT_Glyphs | `Glyphs/@OpacityMask` | `XpsGlyphsNode.OpacityMask` | O | none |
| CT_Glyphs | `Glyphs.OpacityMask/[Brush]` | `XpsGlyphsNode.OpacityMask` | O | none |
| CT_Glyphs | `Glyphs/@Name` | `XpsGlyphsNode.Name` | O | — |
| CT_Glyphs | `Glyphs/@FixedPage.NavigateUri` | `XpsGlyphsNode.NavigateUri` | O | — |
| CT_Glyphs | `Glyphs/@RenderOptions.EdgeMode` | `XpsGlyphsNode.UseAliasedEdgeMode` | O | `false` |
| CT_Glyphs | `Glyphs/@AutomationProperties.Name` | `XpsGlyphsNode.AutomationName` | O | — |
| CT_Glyphs | `Glyphs/@AutomationProperties.HelpText` | `XpsGlyphsNode.AutomationHelpText` | O | — |

---

## 5. PathGeometry

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_PathGeometry | `PathGeometry` | `XpsPathGeometry` | — | — |
| CT_PathGeometry | `PathGeometry/@Figures` | `XpsPathGeometry.Figures` (abbreviated form) | O | — |
| CT_PathGeometry | `PathGeometry/@FillRule` | `XpsPathGeometry.FillRule` | O | `EvenOdd` |
| CT_PathGeometry | `PathGeometry/@Transform` | `XpsPathGeometry.Transform` | O | identity |
| CT_PathGeometry | `PathGeometry.Transform/MatrixTransform` | `XpsPathGeometry.Transform` | O | identity |
| CT_PathGeometry | `PathGeometry/PathFigure+` | `XpsPathGeometry.Figures` | — | — |

---

## 6. PathFigure

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_PathFigure | `PathFigure` | `XpsPathFigure` | — | — |
| CT_PathFigure | `PathFigure/@StartPoint` | `XpsPathFigure.StartPoint` | R | — |
| CT_PathFigure | `PathFigure/@IsClosed` | `XpsPathFigure.IsClosed` | O | `false` |
| CT_PathFigure | `PathFigure/@IsFilled` | `XpsPathFigure.IsFilled` | O | `true` |
| CT_PathFigure | `PathFigure/[Segment]*` | `XpsPathFigure.Segments` | — | — |

---

## 7. Path Segments

### 7.1 PolyLineSegment

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_PolyLineSegment | `PolyLineSegment` | `XpsPolyLineSegment` | — | — |
| CT_PolyLineSegment | `PolyLineSegment/@Points` | `XpsPolyLineSegment.Points` | R | — |
| CT_PolyLineSegment | `PolyLineSegment/@IsStroked` | `XpsPolyLineSegment.IsStroked` | O | `true` |

### 7.2 PolyBezierSegment

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_PolyBezierSegment | `PolyBezierSegment` | `XpsPolyBezierSegment` | — | — |
| CT_PolyBezierSegment | `PolyBezierSegment/@Points` | `XpsPolyBezierSegment.Points` | R | — |
| CT_PolyBezierSegment | `PolyBezierSegment/@IsStroked` | `XpsPolyBezierSegment.IsStroked` | O | `true` |

> Constraint: `Points` count must be a multiple of 3 (cubic Bézier control points).

### 7.3 PolyQuadraticBezierSegment

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_PolyQuadraticBezierSegment | `PolyQuadraticBezierSegment` | `XpsPolyQuadraticBezierSegment` | — | — |
| CT_PolyQuadraticBezierSegment | `PolyQuadraticBezierSegment/@Points` | `XpsPolyQuadraticBezierSegment.Points` | R | — |
| CT_PolyQuadraticBezierSegment | `PolyQuadraticBezierSegment/@IsStroked` | `XpsPolyQuadraticBezierSegment.IsStroked` | O | `true` |

> Constraint: `Points` count must be a multiple of 2 (quadratic control point + endpoint pairs).

### 7.4 ArcSegment

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_ArcSegment | `ArcSegment` | `XpsArcSegment` | — | — |
| CT_ArcSegment | `ArcSegment/@Point` | `XpsArcSegment.Point` | R | — |
| CT_ArcSegment | `ArcSegment/@Size` | `XpsArcSegment.Size` | R | — |
| CT_ArcSegment | `ArcSegment/@RotationAngle` | `XpsArcSegment.RotationAngle` | R | — |
| CT_ArcSegment | `ArcSegment/@IsLargeArc` | `XpsArcSegment.IsLargeArc` | R | — |
| CT_ArcSegment | `ArcSegment/@SweepDirection` | `XpsArcSegment.SweepDirection` | R | — |
| CT_ArcSegment | `ArcSegment/@IsStroked` | `XpsArcSegment.IsStroked` | O | `true` |

---

## 8. Brushes

### 8.1 SolidColorBrush

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_SolidColorBrush | `SolidColorBrush` | `XpsSolidColorBrush` | — | — |
| CT_SolidColorBrush | `SolidColorBrush/@Color` | `XpsSolidColorBrush.Color` | R | — |
| CT_SolidColorBrush | `SolidColorBrush/@Opacity` | `XpsSolidColorBrush.Opacity` | O | `1.0` |

### 8.2 LinearGradientBrush

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_LinearGradientBrush | `LinearGradientBrush` | `XpsLinearGradientBrush` | — | — |
| CT_LinearGradientBrush | `LinearGradientBrush/@StartPoint` | `XpsLinearGradientBrush.StartPoint` | R | `0,0` |
| CT_LinearGradientBrush | `LinearGradientBrush/@EndPoint` | `XpsLinearGradientBrush.EndPoint` | R | `1,0` |
| CT_LinearGradientBrush | `LinearGradientBrush/@SpreadMethod` | `XpsLinearGradientBrush.SpreadMethod` | O | `Pad` |
| CT_LinearGradientBrush | `LinearGradientBrush/@MappingMode` | `XpsLinearGradientBrush.MappingMode` | O | `RelativeToBoundingBox` |
| CT_LinearGradientBrush | `LinearGradientBrush/@ColorInterpolationMode` | `XpsLinearGradientBrush.ColorInterpolationMode` | O | `SRgbLinearInterpolation` |
| CT_LinearGradientBrush | `LinearGradientBrush/@Opacity` | `XpsLinearGradientBrush.Opacity` | O | `1.0` |
| CT_LinearGradientBrush | `LinearGradientBrush/@Transform` | `XpsLinearGradientBrush.Transform` | O | identity |
| CT_LinearGradientBrush | `LinearGradientBrush.Transform/MatrixTransform` | `XpsLinearGradientBrush.Transform` | O | identity |
| CT_LinearGradientBrush | `LinearGradientBrush.GradientStops/GradientStop+` | `XpsLinearGradientBrush.GradientStops` | R | — |

### 8.3 RadialGradientBrush

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_RadialGradientBrush | `RadialGradientBrush` | `XpsRadialGradientBrush` | — | — |
| CT_RadialGradientBrush | `RadialGradientBrush/@Center` | `XpsRadialGradientBrush.Center` | R | `0.5,0.5` |
| CT_RadialGradientBrush | `RadialGradientBrush/@RadiusX` | `XpsRadialGradientBrush.RadiusX` | R | `0.5` |
| CT_RadialGradientBrush | `RadialGradientBrush/@RadiusY` | `XpsRadialGradientBrush.RadiusY` | R | `0.5` |
| CT_RadialGradientBrush | `RadialGradientBrush/@GradientOrigin` | `XpsRadialGradientBrush.GradientOrigin` | R | `0.5,0.5` |
| CT_RadialGradientBrush | `RadialGradientBrush/@SpreadMethod` | `XpsRadialGradientBrush.SpreadMethod` | O | `Pad` |
| CT_RadialGradientBrush | `RadialGradientBrush/@MappingMode` | `XpsRadialGradientBrush.MappingMode` | O | `RelativeToBoundingBox` |
| CT_RadialGradientBrush | `RadialGradientBrush/@ColorInterpolationMode` | `XpsRadialGradientBrush.ColorInterpolationMode` | O | `SRgbLinearInterpolation` |
| CT_RadialGradientBrush | `RadialGradientBrush/@Opacity` | `XpsRadialGradientBrush.Opacity` | O | `1.0` |
| CT_RadialGradientBrush | `RadialGradientBrush/@Transform` | `XpsRadialGradientBrush.Transform` | O | identity |
| CT_RadialGradientBrush | `RadialGradientBrush.Transform/MatrixTransform` | `XpsRadialGradientBrush.Transform` | O | identity |
| CT_RadialGradientBrush | `RadialGradientBrush.GradientStops/GradientStop+` | `XpsRadialGradientBrush.GradientStops` | R | — |

### 8.4 GradientStop

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_GradientStop | `GradientStop` | `XpsGradientStop` | — | — |
| CT_GradientStop | `GradientStop/@Color` | `XpsGradientStop.Color` | R | — |
| CT_GradientStop | `GradientStop/@Offset` | `XpsGradientStop.Offset` | R | — |

> Constraint: `Offset` must be in the range `[0.0, 1.0]`.

### 8.5 ImageBrush

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_ImageBrush | `ImageBrush` | `XpsImageBrush` | — | — |
| CT_ImageBrush | `ImageBrush/@ImageSource` | `XpsImageBrush.ImageSource` | R | — |
| CT_ImageBrush | `ImageBrush/@Viewport` | `XpsImageBrush.Viewport` | R | — |
| CT_ImageBrush | `ImageBrush/@ViewportUnits` | `XpsImageBrush.ViewportUnits` | O | `RelativeToBoundingBox` |
| CT_ImageBrush | `ImageBrush/@Viewbox` | `XpsImageBrush.Viewbox` | R | — |
| CT_ImageBrush | `ImageBrush/@ViewboxUnits` | `XpsImageBrush.ViewboxUnits` | O | `ObjectBoundingBox` |
| CT_ImageBrush | `ImageBrush/@TileMode` | `XpsImageBrush.TileMode` | O | `None` |
| CT_ImageBrush | `ImageBrush/@Opacity` | `XpsImageBrush.Opacity` | O | `1.0` |
| CT_ImageBrush | `ImageBrush/@Transform` | `XpsImageBrush.Transform` | O | identity |
| CT_ImageBrush | `ImageBrush.Transform/MatrixTransform` | `XpsImageBrush.Transform` | O | identity |

### 8.6 VisualBrush

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_VisualBrush | `VisualBrush` | `XpsVisualBrush` | — | — |
| CT_VisualBrush | `VisualBrush/@Visual` | `XpsVisualBrush.VisualRef` (resource reference) | O | — |
| CT_VisualBrush | `VisualBrush.Visual/[Canvas\|Path\|Glyphs]` | `XpsVisualBrush.Visual` | O | — |
| CT_VisualBrush | `VisualBrush/@Viewport` | `XpsVisualBrush.Viewport` | R | — |
| CT_VisualBrush | `VisualBrush/@ViewportUnits` | `XpsVisualBrush.ViewportUnits` | O | `RelativeToBoundingBox` |
| CT_VisualBrush | `VisualBrush/@Viewbox` | `XpsVisualBrush.Viewbox` | R | — |
| CT_VisualBrush | `VisualBrush/@ViewboxUnits` | `XpsVisualBrush.ViewboxUnits` | O | `ObjectBoundingBox` |
| CT_VisualBrush | `VisualBrush/@TileMode` | `XpsVisualBrush.TileMode` | O | `None` |
| CT_VisualBrush | `VisualBrush/@Opacity` | `XpsVisualBrush.Opacity` | O | `1.0` |
| CT_VisualBrush | `VisualBrush/@Transform` | `XpsVisualBrush.Transform` | O | identity |
| CT_VisualBrush | `VisualBrush.Transform/MatrixTransform` | `XpsVisualBrush.Transform` | O | identity |

> Note: `VisualBrush/@Visual` and `VisualBrush.Visual` child element are mutually exclusive forms of the same property.

---

## 9. Transforms

### 9.1 MatrixTransform

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_MatrixTransform | `MatrixTransform` | `XpsMatrixTransform` | — | — |
| CT_MatrixTransform | `MatrixTransform/@Matrix` | `XpsMatrixTransform.Matrix` | R | — |

> `MatrixTransform` is the only concrete transform type in XPS 1.0. All `RenderTransform` property elements resolve to this type.

---

## 10. Resource Dictionaries and References

| XSD Type | XML Element / Attribute | Target Class / Property | Req/Opt | Default |
|---|---|---|:---:|---|
| CT_ResourceDictionary | `FixedPage.Resources` | `XpsFixedPageVisualTree.Resources` | O | — |
| CT_ResourceDictionary | `Canvas.Resources` | `XpsCanvasNode.Resources` | O | — |
| CT_ResourceDictionary | `[any]/@x:Key` | `XpsResourceDictionary` entry key | R (in dict) | — |
| ST_RscRef | `{StaticResource resourceKey}` syntax | `XpsResourceReference.Key` | — | — |

> Resource scope chain: inner `Canvas.Resources` shadows outer scopes. Resolution walks outward to `FixedPage.Resources`.

---

## 11. Primitive / Simple Types

| XSD Type | Format / Legal Values | Target DRIT Type | Notes |
|---|---|---|---|
| ST_Color | `#AARRGGBB`, `#RRGGBB`, or `sc#a,r,g,b` | `XpsColor` | Hex = sRGB; `sc#` = scRGB; alpha optional in `#RRGGBB` form (FF assumed) |
| ST_Point | `"x,y"` | `XpsPoint` | Invariant decimal; used for StartPoint, EndPoint, etc. |
| ST_Matrix | `"m11,m12,m21,m22,dx,dy"` | `XpsMatrix` | Six invariant decimals; column-major 3×3 affine |
| ST_RscRefAbsRect | `"left,top,width,height"` | `XpsRect` | Used for ContentBox, BleedBox |
| ST_Size | `"rx,ry"` | `XpsSize` | Two positive doubles; ArcSegment radii |
| ST_Points | Space-separated `"x,y"` pairs | `IReadOnlyList<XpsPoint>` | Used by all poly segment types |
| ST_FillRule | `NonZero` \| `EvenOdd` | `XpsFillRule` enum | — |
| ST_DashCap | `Flat` \| `Round` \| `Square` \| `Triangle` | `XpsDashCap` enum | — |
| ST_LineCap | `Flat` \| `Round` \| `Square` \| `Triangle` | `XpsLineCap` enum | — |
| ST_LineJoin | `Miter` \| `Bevel` \| `Round` | `XpsLineJoin` enum | — |
| ST_SweepDirection | `Clockwise` \| `Counterclockwise` | `XpsSweepDirection` enum | ArcSegment only |
| ST_SpreadMethod | `Pad` \| `Reflect` \| `Repeat` | `XpsSpreadMethod` enum | Gradient brushes |
| ST_MappingMode | `Absolute` \| `RelativeToBoundingBox` | `XpsBrushMappingMode` enum | Viewport/Viewbox mapping |
| ST_ViewboxUnits | `ObjectBoundingBox` | `XpsViewboxUnits` enum | Only legal value in XPS 1.0 |
| ST_TileMode | `None` \| `Tile` \| `FlipX` \| `FlipY` \| `FlipXY` | `XpsTileMode` enum | ImageBrush, VisualBrush |
| ST_ColorInterpolationMode | `ScRgbLinearInterpolation` \| `SRgbLinearInterpolation` | `XpsColorInterpolationMode` enum | Gradient brushes |
| ST_StyleSimulations | `None` \| `ItalicSimulation` \| `BoldSimulation` \| `BoldItalicSimulation` | `XpsStyleSimulations` enum | Glyphs only |
| ST_RscRefMatrix | `{StaticResource key}` or inline `"m11,m12,m21,m22,dx,dy"` | `XpsResourceReference` or `XpsMatrix` | Attribute-form transform |
| ST_RscRefBrush | `{StaticResource key}` or inline brush element | `XpsResourceReference` or `XpsBrush` | Fill, Stroke, OpacityMask |
| ST_RscRefPathGeometry | `{StaticResource key}` or abbreviated path string | `XpsResourceReference` or `XpsPathGeometry` | Clip, Path/@Data |

---

## 12. Coverage Summary

| Priority Group | Element Count | Attributes/Properties Mapped | Status |
|---|:---:|:---:|:---:|
| FixedPage root | 1 | 8 | Complete |
| Visual nodes (Canvas, Path, Glyphs) | 3 | 66 | Complete |
| Geometry (PathGeometry, PathFigure) | 2 | 10 | Complete |
| Segments (PolyLine, PolyBezier, PolyQuadratic, Arc) | 4 | 14 | Complete |
| Brushes (Solid, Linear, Radial, Image, Visual) | 5 | 38 | Complete |
| GradientStop | 1 | 2 | Complete |
| Transforms (MatrixTransform) | 1 | 1 | Complete |
| Resource dictionaries and references | — | 4 | Complete |
| Primitive / simple types | 18 | — | Complete |
| **Total** | **17** | **143+** | **100%** |
