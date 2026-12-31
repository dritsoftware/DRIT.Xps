using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using DRIT.Xps.Model;

namespace DRIT.Xps.Serialization;

/// <summary>
/// Reads minimal FixedPage information used by the model (XPS and OpenXPS pages).
/// </summary>
internal sealed class FixedPageSerializer
{
    public XpsFixedPage Read(string xml, ICollection<string>? diagnostics = null)
    {
        var page = new XpsFixedPage { RawXml = xml };

        XDocument doc;
        try
        {
            doc = XpsXml.Parse(xml);
        }
        catch (InvalidDataException)
        {
            // a DTD or hostile nesting is a refusal, not a recoverable parse problem
            throw;
        }
        catch (Exception ex)
        {
            diagnostics?.Add("FixedPage XML parse failure: " + ex.Message);
            return page;
        }

        var root = doc.Root;
        if (root is null || root.Name.LocalName != "FixedPage" || !XpsNamespaces.IsKnown(root.Name.NamespaceName))
        {
            diagnostics?.Add("FixedPage root element is missing or invalid.");
            return page;
        }

        var language = (string?)root.Attribute(XNamespace.Xml + "lang");
        if (!string.IsNullOrWhiteSpace(language))
        {
            page.Language = language!;
        }

        if (TryParseDoubleAttribute(root, "Width", out var width))
        {
            page.Width = width;
        }
        else
        {
            diagnostics?.Add("FixedPage Width attribute missing or invalid; default width preserved.");
        }

        if (TryParseDoubleAttribute(root, "Height", out var height))
        {
            page.Height = height;
        }
        else
        {
            diagnostics?.Add("FixedPage Height attribute missing or invalid; default height preserved.");
        }

        return page;
    }

    public string Write(XpsFixedPage page) => Write(page, XpsFormat.Xps);

    public string Write(XpsFixedPage page, XpsFormat format)
    {
        if (!string.IsNullOrWhiteSpace(page.RawXml))
        {
            return ApplyEditedAttributes(page) ?? XpsXmlText.ForUtf8(page.RawXml!);
        }

        var ns = (XNamespace)XpsNamespaces.For(format);
        var root = new XElement(
            ns + "FixedPage",
            new XAttribute("Width", page.Width.ToString("0.###", CultureInfo.InvariantCulture)),
            new XAttribute("Height", page.Height.ToString("0.###", CultureInfo.InvariantCulture)),
            new XAttribute(XNamespace.Xml + "lang", string.IsNullOrWhiteSpace(page.Language) ? "und" : page.Language));

        return XpsXmlText.Document(root);
    }

    /// <summary>
    /// The bytes of the page part. A page that was read and not changed is written as it was read (its encoding, byte order
    /// mark and every byte of markup); a changed one is written as UTF-8.
    /// </summary>
    internal byte[] WriteBytes(XpsFixedPage page, XpsFormat format)
    {
        if (page.SourceBytes is not null
            && page.SourceXml is not null
            && string.Equals(page.RawXml, page.SourceXml, StringComparison.Ordinal)
            && page.Width.Equals(page.SourceWidth)
            && page.Height.Equals(page.SourceHeight)
            && string.Equals(page.Language, page.SourceLanguage, StringComparison.Ordinal))
        {
            return page.SourceBytes;
        }

        return XpsXmlText.EncodeUtf8(Write(page, format));
    }

    // A page read from a package keeps its markup, but its Width, Height and Language are model properties: when one was edited
    // the edit is applied to the markup (the rest of the page is untouched).
    private static string? ApplyEditedAttributes(XpsFixedPage page)
    {
        if (page.SourceXml is null
            || !string.Equals(page.RawXml, page.SourceXml, StringComparison.Ordinal)
            || (page.Width.Equals(page.SourceWidth) && page.Height.Equals(page.SourceHeight)
                && string.Equals(page.Language, page.SourceLanguage, StringComparison.Ordinal)))
        {
            return null;
        }

        var document = XpsXml.Parse(page.RawXml!);
        var root = document.Root;
        if (root is null)
        {
            return null;
        }

        root.SetAttributeValue("Width", page.Width.ToString("0.###", CultureInfo.InvariantCulture));
        root.SetAttributeValue("Height", page.Height.ToString("0.###", CultureInfo.InvariantCulture));
        root.SetAttributeValue(XNamespace.Xml + "lang", string.IsNullOrWhiteSpace(page.Language) ? "und" : page.Language);
        return XpsXmlText.Document(document);
    }

    private static bool TryParseDoubleAttribute(XElement element, string attributeName, out double value)
    {
        value = default;
        var text = (string?)element.Attribute(attributeName);
        return !string.IsNullOrWhiteSpace(text)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
