using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using DRIT.Xps.Model;

namespace DRIT.Xps.Packaging.Opc;

/// <summary>What the package and each of its parts have in common: the relationships read from <c>_rels</c>.</summary>
internal abstract class ZipPackageRelationshipBase
{
    /// <summary>The relationships of this source, in the order they were read.</summary>
    internal ZipPackageRelationshipCollection Relationships { get; } = new();

    /// <summary>Problems met while the relationships of this source were read (they did not stop the read).</summary>
    internal List<string> ReadProblems { get; } = new();

    internal void ReadRelationships(string xml, string source)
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

            var relationship = new ZipPackageRelationship
            {
                Id = element.GetAttribute("Id"),
                RelationshipType = element.GetAttribute("Type"),
                TargetMode = element.GetAttribute("TargetMode").Equals("External", StringComparison.OrdinalIgnoreCase)
                    ? XpsTargetMode.External
                    : XpsTargetMode.Internal,
                SourceUri = string.IsNullOrEmpty(source)
                    ? new Uri("\\", UriKind.Relative)
                    : new Uri(source, UriKind.Relative),
            };

            try
            {
                relationship.TargetUri = new Uri(element.GetAttribute("Target"), UriKind.RelativeOrAbsolute);
            }
            catch (UriFormatException)
            {
                relationship.TargetUri = new Uri("Invalid:URI%20" + Uri.EscapeDataString(element.GetAttribute("Target")), UriKind.RelativeOrAbsolute);
            }

            if (Relationships.TryGetById(relationship.Id, out _))
            {
                // the first relationship with an id wins; the package is damaged but still readable
                ReadProblems.Add("The relationship id '" + relationship.Id + "' is used more than once; the later relationship (type "
                    + relationship.RelationshipType + ") was ignored.");
                continue;
            }

            Relationships.Add(relationship);
        }
    }
}
