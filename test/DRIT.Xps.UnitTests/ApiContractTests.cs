using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DRIT.Xps.Model;
using DRIT.Xps.Model.Graphics;
using DRIT.Xps.Options;
using DRIT.Xps.Serialization;
using DRIT.Xps.Serialization.GraphicsReader;
using DRIT.Xps.Serialization.GraphicsWriter;
using DRIT.Xps.Validation;

namespace DRIT.Xps.UnitTests;

/// <summary>
/// The public surface is a contract (the compile-time check is <c>PublicAPI.Unshipped.txt</c>); these tests keep its shape: what is
/// public, what is sealed, what a member may expose, and that nothing public is unreachable.
/// </summary>
[TestClass]
public sealed class ApiContractTests
{
    private static readonly Assembly Library = typeof(XpsPackage).Assembly;

    private static IReadOnlyList<Type> PublicTypes => Library.GetExportedTypes();

    private static readonly string[] EntryPoints =
    {
        "DRIT.Xps.Model.XpsPackage",
        "DRIT.Xps.Serialization.XpsPackageReader",
        "DRIT.Xps.Serialization.XpsPackageWriter",
        "DRIT.Xps.Serialization.GraphicsReader.XpsGraphicsReader",
        "DRIT.Xps.Serialization.GraphicsWriter.XpsGraphicsWriter",
        "DRIT.Xps.Validation.XpsValidator",
        "DRIT.Xps.Model.XpsFontObfuscation",
        "DRIT.Xps.Model.Graphics.XpsGlyphIndices",
        "DRIT.Xps.Rendering.XpsRenderer",
        "DRIT.Xps.Rendering.XpsPackageRenderingExtensions",
        "DRIT.Xps.Rendering.XpsRenderDiagnosticCodes",
        "DRIT.Xps.Rendering.Conversion.XpsMetafileImporter",
        "DRIT.Xps.Rendering.Conversion.XpsConversionDiagnosticCodes",
        "DRIT.Xps.Options.XpsReadOptions",
        "DRIT.Xps.Options.XpsWriteOptions",
        "DRIT.Xps.XpsContentTypes",
        "DRIT.Xps.XpsPartPaths",
        "DRIT.Xps.XpsRelationshipTypes",
    };

    [TestMethod]
    public void PublicTypes_AreInTheExpectedNamespaces()
    {
        var allowed = new HashSet<string>
        {
            "DRIT.Xps",
            "DRIT.Xps.Model",
            "DRIT.Xps.Model.Graphics",
            "DRIT.Xps.Options",
            "DRIT.Xps.Rendering",
            "DRIT.Xps.Rendering.Conversion",
            "DRIT.Xps.Serialization",
            "DRIT.Xps.Serialization.GraphicsReader",
            "DRIT.Xps.Serialization.GraphicsWriter",
            "DRIT.Xps.Validation",
        };

        var strays = PublicTypes.Where(t => !allowed.Contains(t.Namespace ?? string.Empty)).Select(t => t.FullName).ToList();

        Assert.AreEqual(0, strays.Count, "public types outside the expected namespaces: " + string.Join(", ", strays));
    }

    [TestMethod]
    public void Plumbing_IsNotPublic()
    {
        // the XML mirrors (DTOs), the mapper, the OPC layer and the part serializers are implementation detail
        var leaked = PublicTypes.Where(t =>
                t.Name.EndsWith("Dto", StringComparison.Ordinal)
                || t.Name.StartsWith("Zip", StringComparison.Ordinal)
                || t.Name.StartsWith("IPackage", StringComparison.Ordinal)
                || t.Name.EndsWith("Serializer", StringComparison.Ordinal)
                || t.Name == "XpsGraphicsMapper"
                || t.Name.StartsWith("MapResult", StringComparison.Ordinal)
                || t.Name == "XpsGraphicsDtoReader")
            .Select(t => t.FullName)
            .ToList();

        Assert.AreEqual(0, leaked.Count, "plumbing types that are public: " + string.Join(", ", leaked));
    }

    [TestMethod]
    public void Surface_StaysSmall()
    {
        // 114 public types before the surface was reviewed; the model, the graphics model, two options, the reader, the writer, validation, and the
        // eight types of the rendering API (DRIT.Xps.Rendering), and the eight of the metafile import (DRIT.Xps.Rendering.Conversion: the importer, its options,
        // its result, the profile, the text mode, the raster mode, and the diagnostic with its codes)
        Assert.IsTrue(PublicTypes.Count <= 82, "the surface has " + PublicTypes.Count + " public types; add to it on purpose (and to PublicAPI.Unshipped.txt)");
    }

    [TestMethod]
    public void PublicClasses_AreSealedStaticOrAbstractBases()
    {
        // the graphics model has abstract bases (a node, a brush, a segment, a transform); nothing else is meant to be derived from
        var unsealed = PublicTypes
            .Where(t => t.IsClass && !t.IsSealed && !t.IsAbstract)
            .Select(t => t.FullName)
            .ToList();

        Assert.AreEqual(0, unsealed.Count, "unsealed concrete classes: " + string.Join(", ", unsealed));
    }

    [TestMethod]
    public void PublicTypes_DoNotDeriveFromTheConcreteCollections()
    {
        var offenders = PublicTypes.Where(t => Ancestors(t).Any(IsConcreteCollection)).Select(t => t.FullName).ToList();

        Assert.AreEqual(0, offenders.Count, string.Join(", ", offenders));
    }

    [TestMethod]
    public void PublicMembers_DoNotExposeConcreteCollections()
    {
        var offenders = new List<string>();
        foreach (var type in PublicTypes)
        {
            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (var used in SignatureTypes(member))
                {
                    if (IsConcreteCollection(used))
                    {
                        offenders.Add(type.Name + "." + member.Name + " exposes " + used.Name);
                    }
                }
            }
        }

        Assert.AreEqual(0, offenders.Count, string.Join("; ", offenders));
    }

    [TestMethod]
    public void EveryPublicType_IsReachableFromAnEntryPoint()
    {
        var reached = new HashSet<Type>();
        var pending = new Queue<Type>(EntryPoints.Select(name => Library.GetType(name, throwOnError: true)!));
        while (pending.Count > 0)
        {
            var type = pending.Dequeue();
            if (!reached.Add(type))
            {
                continue;
            }

            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (var used in SignatureTypes(member))
                {
                    if (used.Assembly == Library && used.IsPublic || used.IsNestedPublic)
                    {
                        pending.Enqueue(used);
                    }
                }
            }

            if (type.BaseType is { } baseType && baseType.Assembly == Library)
            {
                pending.Enqueue(baseType);
            }

            // a derived type is reached through its base only if something hands out the base: derived types of the graphics model
            foreach (var derived in PublicTypes.Where(t => t.BaseType == type))
            {
                if (type.IsAbstract)
                {
                    pending.Enqueue(derived);
                }
            }
        }

        var unreachable = PublicTypes.Where(t => !reached.Contains(t)).Select(t => t.FullName).ToList();

        Assert.AreEqual(0, unreachable.Count, "public types nothing leads to: " + string.Join(", ", unreachable));
    }

    [TestMethod]
    public void PublicNames_HaveNoInternalVocabulary()
    {
        var offenders = PublicTypes
            .SelectMany(t => new[] { t.Name }.Concat(t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name)))
            .Where(n => n.IndexOf("Dto", StringComparison.Ordinal) >= 0 || n.IndexOf("Batch", StringComparison.Ordinal) >= 0 || n.IndexOf("Phase", StringComparison.Ordinal) >= 0 || n.IndexOf("Migrated", StringComparison.Ordinal) >= 0)
            .Distinct()
            .ToList();

        Assert.AreEqual(0, offenders.Count, string.Join(", ", offenders));
    }

    [TestMethod]
    public void NamesThatCollideWithWpf_AreNotUsed()
    {
        // System.Windows.Xps.Packaging has a public XpsDocument: a WPF user (the likeliest audience) imports both namespaces
        Assert.IsNull(Library.GetType("DRIT.Xps.Model.XpsDocument"));
        Assert.IsNotNull(Library.GetType("DRIT.Xps.Model.XpsPackage"));
    }

    // ── helpers ────────────────────────────────────────────────────────────────

    private static IEnumerable<Type> Ancestors(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }

    private static bool IsConcreteCollection(Type type)
    {
        if (!type.IsGenericType)
        {
            return false;
        }

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(List<>) || definition == typeof(Dictionary<,>) || definition == typeof(System.Collections.ObjectModel.Collection<>);
    }

    // every type that appears in a member's signature, generic arguments and element types included
    private static IEnumerable<Type> SignatureTypes(MemberInfo member)
    {
        var roots = new List<Type>();
        switch (member)
        {
            case PropertyInfo property:
                roots.Add(property.PropertyType);
                roots.AddRange(property.GetIndexParameters().Select(p => p.ParameterType));
                break;
            case FieldInfo field:
                roots.Add(field.FieldType);
                break;
            case MethodBase method:
                roots.AddRange(method.GetParameters().Select(p => p.ParameterType));
                if (method is MethodInfo info)
                {
                    roots.Add(info.ReturnType);
                }

                break;
            case EventInfo @event:
                roots.Add(@event.EventHandlerType!);
                break;
        }

        foreach (var root in roots)
        {
            foreach (var type in Flatten(root))
            {
                yield return type;
            }
        }
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type.HasElementType)
        {
            foreach (var inner in Flatten(type.GetElementType()!))
            {
                yield return inner;
            }

            yield break;
        }

        yield return type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                foreach (var inner in Flatten(argument))
                {
                    yield return inner;
                }
            }
        }
    }

    // ── the entry points ───────────────────────────────────────────────────────

    private static XpsPackage OnePage()
    {
        var package = new XpsPackage();
        package.Documents.Add(new XpsFixedDocument());
        package.Documents[0].Pages.Add(new XpsFixedPage { Width = 200, Height = 100, Language = "en-US" });
        return package;
    }

    [TestMethod]
    public void SaveAndLoad_ThroughAStream_RoundTrip()
    {
        using var stream = new MemoryStream();
        OnePage().Save(stream);
        stream.Position = 0;

        var loaded = XpsPackage.Load(stream);

        Assert.AreEqual(200d, loaded.Documents.Single().Pages.Single().Width);
        Assert.IsTrue(stream.CanRead, "Load must not close the stream");
    }

    [TestMethod]
    public void SaveAndLoad_ThroughAPath_RoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), "drit-xps-api-" + Guid.NewGuid().ToString("N") + ".xps");
        try
        {
            OnePage().Save(path);

            var loaded = XpsPackage.Load(path);

            Assert.AreEqual("en-US", loaded.Documents.Single().Pages.Single().Language);
            File.Delete(path); // the file was released
            Assert.IsFalse(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [TestMethod]
    public void Load_WithOptions_AppliesThem()
    {
        using var stream = new MemoryStream();
        OnePage().Save(stream);
        stream.Position = 0;

        Assert.ThrowsException<InvalidDataException>(() => XpsPackage.Load(stream, new XpsReadOptions { MaxPartBytes = 10 }));
    }

    [TestMethod]
    public void Save_ModelThatCannotBeWritten_LeavesNoFileBehind()
    {
        var path = Path.Combine(Path.GetTempPath(), "drit-xps-api-" + Guid.NewGuid().ToString("N") + ".xps");
        var package = OnePage();
        package.Documents[0].Pages[0].PartUri = "/not a valid name.fpage";

        Assert.ThrowsException<InvalidDataException>(() => package.Save(path));

        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public void GraphicsReader_ReadsAPageWithItsIssuesAndDiagnostics()
    {
        var xml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"100\" Height=\"100\" xml:lang=\"en-US\">"
            + "<Path Data=\"M 0,0 L 5,5\" Fill=\"{StaticResource missing}\"/></FixedPage>";

        var result = new XpsGraphicsReader().ReadFixedPage(xml);

        Assert.AreEqual(100d, result.Tree.Width);
        Assert.IsTrue(result.Issues.Any(i => i.Code == "UNRESOLVED_BRUSH_REF"));
    }

    [TestMethod]
    public void GraphicsReader_PageOfAPackage_LoadsItsRemoteDictionary()
    {
        var package = new XpsPackage();
        package.UnknownParts["/Resources/d.dict"] = new System.Text.UTF8Encoding(false).GetBytes(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/xps/2005/06\" xmlns:x=\"http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key\">"
            + "<SolidColorBrush x:Key=\"rb\" Color=\"#FFFF0000\"/></ResourceDictionary>");
        var page = new XpsFixedPage
        {
            PartUri = "/Documents/1/Pages/1.fpage",
            RawXml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"10\" Height=\"10\" xml:lang=\"en\">"
                + "<FixedPage.Resources><ResourceDictionary Source=\"../../../Resources/d.dict\"/></FixedPage.Resources>"
                + "<Path Data=\"M 0,0 L 5,5\" Fill=\"{StaticResource rb}\"/></FixedPage>",
        };

        var result = new XpsGraphicsReader().ReadFixedPage(package, page);

        Assert.AreEqual(0, result.Issues.Count, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.AreEqual(1, result.Tree.Resources!.RemoteEntries.Count);
    }

    [TestMethod]
    public void GraphicsReader_WithALoader_LoadsTheRemoteDictionary()
    {
        var xml = "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"10\" Height=\"10\" xml:lang=\"en\">"
            + "<FixedPage.Resources><ResourceDictionary Source=\"/Resources/d.dict\"/></FixedPage.Resources></FixedPage>";

        var loaded = new List<string>();
        var result = new XpsGraphicsReader().ReadFixedPage(xml, source =>
        {
            loaded.Add(source);
            return null;
        });

        CollectionAssert.AreEqual(new[] { "/Resources/d.dict" }, loaded);
        Assert.IsTrue(result.Diagnostics.Any(d => d.Contains("is not in the package", StringComparison.Ordinal)));
    }

    [DataTestMethod]
    [DataRow("font a.odttf")]
    [DataRow("sub/dir.ttf")]
    [DataRow("é.png")]
    [DataRow("a\\b.png")]
    public void DocumentResource_NameThatIsNotAValidPartName_IsRefused(string fileName)
    {
        Assert.ThrowsException<ArgumentException>(() => XpsPartPaths.DocumentResource(1, fileName));
    }

    [TestMethod]
    public void DocumentResource_ValidName_IsBuilt()
    {
        Assert.AreEqual("/Documents/2/Resources/A7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf",
            XpsPartPaths.DocumentResource(2, "A7BE8484-D2DA-44B0-9A7C-482F26E78404.odttf"));
    }
}
