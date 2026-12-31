using System;
using DRIT.Xps.Model;

namespace DRIT.Xps;

/// <summary>The XML namespaces and start relationship types of the two markup families.</summary>
internal static class XpsNamespaces
{
    internal const string Xps2005 = "http://schemas.microsoft.com/xps/2005/06";

    internal const string OpenXps = "http://schemas.openxps.org/oxps/v1.0";

    internal static string For(XpsFormat format) => format == XpsFormat.OpenXps ? OpenXps : Xps2005;

    internal static string StartRelationshipType(XpsFormat format) =>
        format == XpsFormat.OpenXps ? XpsRelationshipTypes.OpenXpsFixedRepresentation : XpsRelationshipTypes.FixedRepresentation;

    internal static bool IsStartRelationship(string relationshipType) =>
        string.Equals(relationshipType, XpsRelationshipTypes.FixedRepresentation, StringComparison.OrdinalIgnoreCase)
        || string.Equals(relationshipType, XpsRelationshipTypes.OpenXpsFixedRepresentation, StringComparison.OrdinalIgnoreCase);

    internal static bool IsKnown(string namespaceName) => namespaceName == Xps2005 || namespaceName == OpenXps;

    internal static XpsFormat FormatOf(string namespaceName) => namespaceName == OpenXps ? XpsFormat.OpenXps : XpsFormat.Xps;
}
