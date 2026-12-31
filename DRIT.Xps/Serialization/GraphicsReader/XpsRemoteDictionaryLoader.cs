namespace DRIT.Xps.Serialization.GraphicsReader;

/// <summary>
/// Supplies the XML of a remote resource dictionary part. <paramref name="source"/> is the <c>Source</c> attribute of the
/// <c>ResourceDictionary</c> element as written (a part name, absolute or relative to the page); the result is the text of
/// that part, or <c>null</c> when the package has no such part.
/// </summary>
public delegate string? XpsRemoteDictionaryLoader(string source);
