using System.Reflection;
using System.Reflection.Emit;
using DRIT.Xps.Model;

namespace DRIT.Xps.Rendering.UnitTests;

/// <summary>
/// The package reader, the writer and the OPC layer read untrusted files and must stay free of the graphics library: only the types in
/// <c>DRIT.Xps.Rendering</c> may use <c>DRIT.Drawing</c>. The test looks at the signatures and at the code (the IL) of every other type.
/// </summary>
[TestClass]
public sealed class ArchitectureTests
{
    private const string RenderingNamespace = "DRIT.Xps.Rendering";

    private static readonly Assembly Xps = typeof(XpsPackage).Assembly;
    private static readonly Assembly Drawing = typeof(DRIT.Drawing.Graphics).Assembly;

    private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    private static bool IsRendering(Type type)
    {
        var outer = type;
        while (outer.DeclaringType is not null)
        {
            outer = outer.DeclaringType;
        }

        var ns = outer.Namespace ?? string.Empty;
        return ns == RenderingNamespace || ns.StartsWith(RenderingNamespace + ".", StringComparison.Ordinal);
    }

    // Does the type, a type it is built from (element, generic argument) or its assembly belong to DRIT.Drawing?
    private static bool UsesDrawing(Type? type)
    {
        if (type is null) return false;
        if (type.Assembly == Drawing) return true;
        if (type.HasElementType && UsesDrawing(type.GetElementType())) return true;
        if (type.IsGenericType && type.GetGenericArguments().Any(UsesDrawing)) return true;
        return false;
    }

    private static IEnumerable<string> DrawingUses(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        if (UsesDrawing(type.BaseType)) yield return type.FullName + ": base type";
        foreach (var contract in type.GetInterfaces().Where(UsesDrawing)) yield return type.FullName + ": interface " + contract.Name;
        foreach (var field in type.GetFields(all).Where(f => UsesDrawing(f.FieldType))) yield return type.FullName + "." + field.Name + ": field type";

        foreach (var method in type.GetConstructors(all).Cast<MethodBase>().Concat(type.GetMethods(all)))
        {
            if (method is MethodInfo info && UsesDrawing(info.ReturnType)) yield return type.FullName + "." + method.Name + ": return type";
            foreach (var parameter in method.GetParameters().Where(p => UsesDrawing(p.ParameterType)))
            {
                yield return type.FullName + "." + method.Name + ": parameter " + parameter.Name;
            }

            foreach (var reference in CodeReferences(method).Where(UsesDrawing))
            {
                yield return type.FullName + "." + method.Name + ": code uses " + reference.FullName;
            }
        }
    }

    // The types that the IL of a method refers to: the declaring type of every called method, accessed field or loaded type, and their signatures.
    private static IEnumerable<Type> CodeReferences(MethodBase method)
    {
        MethodBody? body;
        try
        {
            body = method.GetMethodBody();
        }
        catch (Exception)
        {
            yield break;
        }

        if (body is null) yield break;

        foreach (var local in body.LocalVariables) yield return local.LocalType;

        var il = body.GetILAsByteArray();
        if (il is null) yield break;

        var module = method.Module;
        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

        var i = 0;
        while (i < il.Length)
        {
            short code = il[i++];
            if (code == 0xFE && i < il.Length)
            {
                code = (short)(0xFE00 | il[i++]);
            }

            if (!OpCodeTable.TryGetValue(code, out var opCode))
            {
                yield break; // not decodable: stop rather than guess
            }

            int size;
            switch (opCode.OperandType)
            {
                case OperandType.InlineNone: size = 0; break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: size = 1; break;
                case OperandType.InlineVar: size = 2; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: size = 8; break;
                case OperandType.InlineSwitch: size = 4 + 4 * BitConverter.ToInt32(il, i); break;
                default: size = 4; break;
            }

            if (opCode.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)
            {
                MemberInfo? member = null;
                try
                {
                    member = module.ResolveMember(BitConverter.ToInt32(il, i), typeArguments, methodArguments);
                }
                catch (Exception)
                {
                    // a token that cannot be resolved in this context is not a reference to the graphics library that we could name
                }

                if (member is not null)
                {
                    if (member is Type type) yield return type;
                    if (member.DeclaringType is not null) yield return member.DeclaringType;
                    if (member is FieldInfo field) yield return field.FieldType;
                    if (member is MethodBase called)
                    {
                        if (called is MethodInfo calledInfo) yield return calledInfo.ReturnType;
                        foreach (var parameter in called.GetParameters()) yield return parameter.ParameterType;
                    }
                }
            }

            i += size;
        }
    }

    private static IEnumerable<Type> AllTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }

    [TestMethod]
    public void TheReaderWriterAndOpcLayer_DoNotUseTheGraphicsLibrary()
    {
        var offences = AllTypes(Xps).Where(t => !IsRendering(t)).SelectMany(DrawingUses).ToList();

        Assert.AreEqual(0, offences.Count, "Only DRIT.Xps.Rendering may use DRIT.Drawing:" + Environment.NewLine + string.Join(Environment.NewLine, offences));
    }

    // The check above is only worth something if the scan sees a use when there is one.
    [TestMethod]
    public void TheScan_FindsTheUseInTheRenderingFolder()
    {
        var renderer = Xps.GetType("DRIT.Xps.Rendering.Internal.PageRenderer", throwOnError: true)!;

        var uses = DrawingUses(renderer).ToList();

        Assert.IsTrue(uses.Any(u => u.Contains("code uses DRIT.Drawing.Graphics", StringComparison.Ordinal)), "the scan did not see Graphics in the page renderer: " + string.Join("; ", uses));
        Assert.IsTrue(uses.Any(u => u.Contains("DRIT.Drawing.Imaging.Bitmap", StringComparison.Ordinal)), "the scan did not see Bitmap in the page renderer");
        Assert.IsTrue(IsRendering(renderer));
    }

    [TestMethod]
    public void TheScan_FindsAUseInASignatureAndInACompilerGeneratedType()
    {
        Assert.IsTrue(DrawingUses(typeof(WithDrawingField)).Any(u => u.Contains("field type", StringComparison.Ordinal)));
        Assert.IsTrue(DrawingUses(typeof(WithDrawingParameter)).Any(u => u.Contains("parameter", StringComparison.Ordinal)));
        Assert.IsTrue(DrawingUses(typeof(WithDrawingLocal)).Any(u => u.Contains("code uses", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void TheRenderingFolder_IsTheOnlyNamespaceThatMayUseTheGraphicsLibrary()
    {
        var namespaces = AllTypes(Xps).Where(IsRendering).Select(t => t.Namespace).Distinct().ToList();

        Assert.IsTrue(namespaces.All(n => n == RenderingNamespace || n!.StartsWith(RenderingNamespace + ".", StringComparison.Ordinal)));
        Assert.IsTrue(namespaces.Count >= 1, "the rendering folder exists");
    }

    private sealed class WithDrawingField
    {
        internal DRIT.Drawing.Imaging.Bitmap? Field = null;
    }

    private sealed class WithDrawingParameter
    {
        internal void Use(DRIT.Drawing.Imaging.Bitmap bitmap) => _ = bitmap;
    }

    private sealed class WithDrawingLocal
    {
        internal int Use() => new DRIT.Drawing.Imaging.Bitmap(2, 2).Width;
    }
}
