using System;
using System.Collections.Generic;
using DRIT.Xps.Model;
using DRIT.Xps.Serialization.Mapping;
using DRIT.Xps.Serialization.XsdDto;

namespace DRIT.Xps.Serialization.GraphicsReader;

/// <summary>
/// Reads the XML of a FixedPage into a visual tree (<see cref="DRIT.Xps.Model.Graphics.XpsFixedPageVisualTree"/>).
/// </summary>
/// <remarks>
/// <b>Experimental.</b> The graphics layer (this reader, <see cref="DRIT.Xps.Serialization.GraphicsWriter.XpsGraphicsWriter"/> and the types of
/// <c>DRIT.Xps.Model.Graphics</c>) is not connected to the package model: a page is carried as its XML
/// (<see cref="XpsFixedPage.RawXml"/>), which is how a package is read and written without loss. To work with a page's content, read it with
/// this reader, change the tree, write it with the writer and put the text back into <c>RawXml</c>; the three steps are the supported path,
/// and the shape of the types may still change before 1.0.
/// </remarks>
public sealed class XpsGraphicsReader
{
    private readonly XpsGraphicsDtoReader _reader = new();
    private readonly XpsGraphicsMapper _mapper = new();

    /// <summary>
    /// Reads <paramref name="xml"/>. A remote resource dictionary the page names is not loaded (the result says so in
    /// <see cref="XpsGraphicsReadResult.Diagnostics"/>); use the overloads to load it.
    /// </summary>
    /// <exception cref="System.IO.InvalidDataException">The XML declares a DTD or is nested too deeply (see <see cref="XpsPackageReader"/>).</exception>
    public XpsGraphicsReadResult ReadFixedPage(string xml)
    {
        if (xml is null) throw new ArgumentNullException(nameof(xml));
        return Run(diagnostics => _reader.ReadFixedPage(xml, diagnostics));
    }

    /// <summary>
    /// Reads <paramref name="xml"/> and loads the remote resource dictionaries it names through <paramref name="loadRemoteDictionary"/>.
    /// </summary>
    public XpsGraphicsReadResult ReadFixedPage(string xml, XpsRemoteDictionaryLoader loadRemoteDictionary)
    {
        if (xml is null) throw new ArgumentNullException(nameof(xml));
        if (loadRemoteDictionary is null) throw new ArgumentNullException(nameof(loadRemoteDictionary));
        return Run(diagnostics => _reader.ReadFixedPage(xml, loadRemoteDictionary, diagnostics));
    }

    /// <summary>
    /// Reads <paramref name="page"/> of <paramref name="package"/>; the remote resource dictionaries it names are loaded from the parts of the package.
    /// </summary>
    public XpsGraphicsReadResult ReadFixedPage(XpsPackage package, XpsFixedPage page)
    {
        if (package is null) throw new ArgumentNullException(nameof(package));
        if (page is null) throw new ArgumentNullException(nameof(page));
        return Run(diagnostics => _reader.ReadFixedPage(package, page, diagnostics));
    }

    private XpsGraphicsReadResult Run(Func<IList<string>, XpsFixedPageDto> read)
    {
        var diagnostics = new List<string>();
        var mapped = _mapper.MapFixedPage(read(diagnostics));
        return new XpsGraphicsReadResult(mapped.Value, mapped.Issues, diagnostics);
    }
}
