using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>
/// An OPC package read from a zip archive: every part with its bytes, its content type and its relationships. Reading is limited
/// (<see cref="ZipPackageReadLimits"/>) and counts the bytes that are actually inflated. The package is not writable: the writer
/// builds a package from the model (see <c>XpsPackageWriter</c>).
/// </summary>
internal sealed class ZipPackage : ZipPackageRelationshipBase, IDisposable
{
    private sealed class ContentType
    {
        public ContentType(string name)
        {
            Name = name;
        }

        public string Name { get; }
    }

    private readonly Dictionary<string, ZipPackagePart> _parts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ContentType> _contentTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stream _backingStream;
    private readonly bool _leaveOpen;

    /// <summary>
    /// Reads the package in <paramref name="stream"/>. The package owns the stream (it is closed by <see cref="Dispose"/>) unless
    /// <paramref name="leaveOpen"/> is set.
    /// </summary>
    internal ZipPackage(Stream stream, ZipPackageReadLimits limits, bool leaveOpen)
    {
        _backingStream = stream;
        _leaveOpen = leaveOpen;
        ReadFromStream(stream, limits);
    }

    /// <summary>Reads the package in <paramref name="stream"/> with the default limits; the package owns the stream.</summary>
    internal static ZipPackage Open(Stream stream) => new(stream, ZipPackageReadLimits.Default, leaveOpen: false);

    /// <summary>Opens the package in <paramref name="path"/> for reading; other readers may share the file.</summary>
    internal static ZipPackage Open(string path)
    {
        var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return Open(file);
        }
        catch
        {
            // the file is not a package (or is damaged): do not keep it locked
            file.Dispose();
            throw;
        }
    }

    internal ZipPackagePart GetPart(Uri partUri)
    {
        if (_parts.TryGetValue(GetUriKey(partUri.OriginalString), out var part))
        {
            return part;
        }

        throw new InvalidOperationException("Part does not exist: " + partUri.OriginalString);
    }

    internal bool PartExists(Uri partUri) => _parts.ContainsKey(GetUriKey(partUri.OriginalString));

    internal Uri ResolvePartUri(Uri sourceUri, Uri targetUri) => ZipPackUriHelper.ResolvePartUri(sourceUri, targetUri);

    internal IEnumerable<ZipPackagePart> GetParts() => _parts.Values;

    public void Dispose()
    {
        if (!_leaveOpen)
        {
            _backingStream.Dispose();
        }
    }

    private void ReadFromStream(Stream stream, ZipPackageReadLimits limits)
    {
        var relationshipPartsByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var hasContentTypeXml = false;
        long totalBytes = 0;

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > limits.MaxEntryCount)
        {
            throw new InvalidDataException("Package contains too many parts.");
        }

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName))
            {
                continue;
            }

            var normalizedEntryName = entry.FullName.Replace('\\', '/');
            if (normalizedEntryName.EndsWith("/", StringComparison.Ordinal))
            {
                // a folder entry written by a zip tool: not a part, it has no content and no content type
                continue;
            }

            using var entryStream = entry.Open();
            var bytes = ReadEntryBytes(entryStream, entry.FullName, limits, ref totalBytes);

            if (normalizedEntryName.Equals("[content_types].xml", StringComparison.OrdinalIgnoreCase))
            {
                AddContentTypes(Encoding.UTF8.GetString(bytes));
                hasContentTypeXml = true;
                continue;
            }

            if (normalizedEntryName.Equals("_rels/.rels", StringComparison.OrdinalIgnoreCase))
            {
                ReadRelationships(Encoding.UTF8.GetString(bytes), string.Empty);
                continue;
            }

            if (normalizedEntryName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                relationshipPartsByPath[GetUriKey(normalizedEntryName)] = Encoding.UTF8.GetString(bytes);
                continue;
            }

            var key = GetUriKey(normalizedEntryName);
            if (_parts.ContainsKey(key))
            {
                throw new InvalidDataException("The package holds the part '" + key + "' more than once (part names are compared without regard to case).");
            }

            _parts.Add(key, new ZipPackagePart(new Uri(key, UriKind.Relative), bytes));
        }

        if (!hasContentTypeXml)
        {
            throw new InvalidDataException("The file is not a valid OPC package because [Content_Types].xml was not found.");
        }

        foreach (var pair in _parts)
        {
            var partPath = pair.Key;
            var part = pair.Value;

            var fileName = Path.GetFileName(partPath);
            var parentPath = partPath.Substring(0, partPath.Length - fileName.Length);
            var relPath = GetUriKey(parentPath + "_rels/" + fileName + ".rels");
            if (relationshipPartsByPath.TryGetValue(relPath, out var relationshipsXml))
            {
                part.ReadRelationships(relationshipsXml, part.Uri.OriginalString);
            }

            if (_contentTypes.TryGetValue(partPath, out var partContentType))
            {
                part.ContentType = partContentType.Name;
                continue;
            }

            var extension = Path.GetExtension(partPath);
            if (extension.Length > 1 && _contentTypes.TryGetValue(extension.Substring(1), out var extensionContentType))
            {
                part.ContentType = extensionContentType.Name;
            }
        }
    }

    // The size a zip central directory declares is only a claim (some runtimes do not enforce it while inflating), so the
    // limits are applied to the bytes that are actually produced.
    private static byte[] ReadEntryBytes(Stream source, string name, ZipPackageReadLimits limits, ref long totalBytes)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            totalBytes += read;
            if (memory.Length + read > limits.MaxPartBytes)
            {
                throw new InvalidDataException("Part '" + name + "' exceeds the maximum part size of " + limits.MaxPartBytes + " bytes.");
            }

            if (totalBytes > limits.MaxTotalBytes)
            {
                throw new InvalidDataException("Package exceeds max uncompressed byte limit.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    // Defaults are keyed by extension, overrides by part name; a part name never equals an extension (it starts with '/').
    private void AddContentTypes(string xml)
    {
        var document = new XmlDocument();
        XmlHelper.LoadXmlSafe(document, xml, Encoding.UTF8);
        if (document.DocumentElement is null)
        {
            return;
        }

        foreach (XmlNode node in document.DocumentElement.ChildNodes)
        {
            if (node is not XmlElement element)
            {
                continue;
            }

            var extension = element.GetAttribute("Extension");
            if (string.IsNullOrEmpty(extension))
            {
                _contentTypes[GetUriKey(element.GetAttribute("PartName"))] = new ContentType(element.GetAttribute("ContentType"));
            }
            else
            {
                _contentTypes[extension] = new ContentType(element.GetAttribute("ContentType"));
            }
        }
    }

    private static string GetUriKey(string uri) => uri.StartsWith("/", StringComparison.Ordinal) ? uri : "/" + uri;
}
