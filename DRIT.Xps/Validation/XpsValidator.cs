using System;
using System.Collections.Generic;
using DRIT.Xps.Model;
using DRIT.Xps.Packaging.Opc;

namespace DRIT.Xps.Validation;

/// <summary>
/// Checks a model for what would make the package it is written as invalid: the start relationship, at least one document, valid part
/// names, relationships (of the package and of every part) that point to parts that are not there, and link target names that are
/// not valid or are used twice in a fixed document.
/// </summary>
public sealed class XpsValidator
{
    /// <summary>Checks <paramref name="document"/> for what would make the package it is written as invalid; nothing is changed.</summary>
    public ValidationResult Validate(XpsPackage document)
    {
        var result = new ValidationResult();
        var knownParts = BuildKnownParts(document, out var partNames);

        ValidateMandatoryFixedRepresentation(document, result);
        ValidateHasDocuments(document, result);
        ValidatePartNames(partNames, result);
        ValidateRelationshipTargets(document, knownParts, result);
        ValidateLinkTargets(document, result);

        return result;
    }

    private static void ValidateLinkTargets(XpsPackage document, ValidationResult result)
    {
        for (var d = 0; d < document.Documents.Count; d++)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var page in document.Documents[d].Pages)
            {
                foreach (var name in page.LinkTargets)
                {
                    string? problem = !XpsElementName.IsValid(name) ? "is not a valid XPS name"
                        : !names.Add(name) ? "is used more than once"
                        : null;
                    if (problem is not null)
                    {
                        result.Issues.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            Code = "XPS006",
                            Message = "The link target name '" + name + "' of fixed document " + (d + 1) + " " + problem + ".",
                        });
                    }
                }
            }
        }
    }

    private static void ValidateMandatoryFixedRepresentation(XpsPackage document, ValidationResult result)
    {
        var found = false;
        foreach (var relationship in document.RootRelationships)
        {
            if (XpsNamespaces.IsStartRelationship(relationship.RelationshipType))
            {
                found = true;
                break;
            }
        }

        if (!found)
        {
            result.Issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = "XPS001",
                Message = "Mandatory fixed representation root relationship is missing.",
            });
        }
    }

    private static void ValidateHasDocuments(XpsPackage document, ValidationResult result)
    {
        if (document.Documents.Count == 0)
        {
            result.Issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = "XPS003",
                Message = "The document sequence has no fixed document: the schema requires at least one DocumentReference.",
            });
        }
    }

    private static void ValidatePartNames(List<(string Name, ValidationSeverity Severity)> partNames, ValidationResult result)
    {
        foreach (var (name, severity) in partNames)
        {
            var problem = OpcPartName.Validate(name);
            if (problem is not null)
            {
                result.Issues.Add(new ValidationIssue
                {
                    Severity = severity,
                    Code = "XPS004",
                    Message = "'" + name + "' is not a valid part name: " + problem + ".",
                });
            }
        }
    }

    private static void ValidateRelationshipTargets(XpsPackage document, HashSet<string> knownParts, ValidationResult result)
    {
        void Check(string owner, IEnumerable<XpsRelationship> relationships)
        {
            foreach (var relationship in relationships)
            {
                if (relationship.TargetMode == XpsTargetMode.External)
                {
                    continue;
                }

                Uri target;
                try
                {
                    target = new Uri(relationship.TargetUri, UriKind.RelativeOrAbsolute);
                }
                catch (UriFormatException)
                {
                    result.Issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "XPS005",
                        Message = "The target of relationship '" + relationship.Id + "' of " + (owner == "/" ? "the package" : owner)
                            + " is not a valid URI: " + relationship.TargetUri,
                    });
                    continue;
                }

                if (target.IsAbsoluteUri)
                {
                    continue; // names something outside the package
                }

                var source = owner == "/" ? (string.IsNullOrWhiteSpace(relationship.SourceUri) ? "\\" : relationship.SourceUri) : owner;
                var resolved = ZipPackUriHelper.ResolvePartUri(new Uri(source, UriKind.Relative), target);
                var key = NormalizeUri(resolved.OriginalString);
                if (!knownParts.Contains(key))
                {
                    result.Issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "XPS002",
                        Message = "Relationship target part is missing: " + key,
                    });
                }
            }
        }

        Check("/", document.RootRelationships);
        Check(SequenceName(document), document.SequenceRelationships);
        for (var d = 0; d < document.Documents.Count; d++)
        {
            var fixedDocument = document.Documents[d];
            Check(DocumentName(fixedDocument, d), fixedDocument.Relationships);
            for (var p = 0; p < fixedDocument.Pages.Count; p++)
            {
                Check(PageName(fixedDocument.Pages[p], d, p), fixedDocument.Pages[p].Relationships);
            }
        }

        foreach (var pair in document.PartRelationships)
        {
            Check(NormalizeUri(pair.Key), pair.Value);
        }
    }

    private static HashSet<string> BuildKnownParts(XpsPackage document, out List<(string Name, ValidationSeverity Severity)> partNames)
    {
        var names = new List<(string Name, ValidationSeverity Severity)>();
        var parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string name, ValidationSeverity severity)
        {
            parts.Add(name);
            names.Add((name, severity));
        }

        Add(SequenceName(document), ValidationSeverity.Error);
        for (var d = 0; d < document.Documents.Count; d++)
        {
            var fixedDocument = document.Documents[d];
            Add(DocumentName(fixedDocument, d), ValidationSeverity.Error);
            for (var p = 0; p < fixedDocument.Pages.Count; p++)
            {
                Add(PageName(fixedDocument.Pages[p], d, p), ValidationSeverity.Error);
            }
        }

        // a part that was read keeps the name it had, valid or not: it is a warning, not an error
        foreach (var unknown in document.UnknownParts.Keys)
        {
            Add(NormalizeUri(unknown), ValidationSeverity.Warning);
        }

        partNames = names;
        return parts;
    }

    private static string SequenceName(XpsPackage document) =>
        NormalizeUri(string.IsNullOrWhiteSpace(document.SequencePartUri) ? XpsPartPaths.FixedDocumentSequence : document.SequencePartUri!);

    private static string DocumentName(XpsFixedDocument fixedDocument, int index) =>
        NormalizeUri(string.IsNullOrWhiteSpace(fixedDocument.PartUri) ? XpsPartPaths.FixedDocument(index + 1) : fixedDocument.PartUri!);

    private static string PageName(XpsFixedPage page, int documentIndex, int pageIndex) =>
        NormalizeUri(string.IsNullOrWhiteSpace(page.PartUri) ? XpsPartPaths.FixedPage(documentIndex + 1, pageIndex + 1) : page.PartUri!);

    private static string NormalizeUri(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("/", StringComparison.Ordinal) ? normalized : "/" + normalized;
    }
}
