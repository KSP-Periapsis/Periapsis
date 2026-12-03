// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1631 (owner decision a): points a mod DLL's references to a few framework types at the game stand-in assembly (<c>Assembly-CSharp</c>), which
/// defines a restricted type of the same name. Only the resolution scope of the type reference changes (one coded index in the TypeRef table); the
/// names, member references and code stay as they are, so the mod's calls bind to the stand-in's members of the same signature. A DLL that names none of
/// the listed types is loaded from its file unchanged.
/// </summary>
public static class ModAssemblyRewriter
{
    /// <summary>The framework types redirected to the stand-in, by namespace and name: the binary formatter (SCANsat's coverage save) and, plan 1635, the
    /// application domain (Contract Configurator makes its settings types in a dynamic assembly through a domain method this runtime dropped).</summary>
    public static IReadOnlyList<(string Namespace, string Name)> Redirected { get; } = new[]
    {
        ("System.Runtime.Serialization.Formatters.Binary", "BinaryFormatter"),
        ("System", "AppDomain"),
    };

    private static readonly HashSet<string> FrameworkScopes = new(StringComparer.OrdinalIgnoreCase)
    {
        "mscorlib", "netstandard", "System.Runtime", "System.Runtime.Serialization.Formatters",
    };

    /// <summary>
    /// Plan 1750: the types a mod built against the single engine assembly names as <c>UnityEngine</c> that this stand-in set keeps in a module assembly
    /// (IMGUI, text, input). Their references are pointed at <c>Assembly-CSharp</c>, which forwards each name (<c>Stubs/Assembly-CSharp/UnityModuleForwards.cs</c>).
    /// A name is listed here and there, once.
    /// </summary>
    public static IReadOnlyDictionary<string, Type> UnityEngineForwards { get; } = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["UnityEngine.GUI"] = typeof(UnityEngine.GUI),
        ["UnityEngine.GUIStyle"] = typeof(UnityEngine.GUIStyle),
        ["UnityEngine.GUIStyleState"] = typeof(UnityEngine.GUIStyleState),
        ["UnityEngine.GUIContent"] = typeof(UnityEngine.GUIContent),
        ["UnityEngine.GUILayout"] = typeof(UnityEngine.GUILayout),
        ["UnityEngine.GUILayoutOption"] = typeof(UnityEngine.GUILayoutOption),
        ["UnityEngine.GUISkin"] = typeof(UnityEngine.GUISkin),
        ["UnityEngine.Event"] = typeof(UnityEngine.Event),
        ["UnityEngine.EventType"] = typeof(UnityEngine.EventType),
        ["UnityEngine.FontStyle"] = typeof(UnityEngine.FontStyle),
        ["UnityEngine.TextAnchor"] = typeof(UnityEngine.TextAnchor),
        ["UnityEngine.Input"] = typeof(UnityEngine.Input),
    };

    /// <summary>
    /// Plan 1750: the module type a <c>UnityEngine</c> reference names (its full name, a nested type as <c>Outer+Inner</c>), or null when this set does
    /// not forward it. The census reads members through it, since a forwarded name is not a type of the assembly it is referenced from.
    /// </summary>
    public static Type? ForwardedType(string fullName)
    {
        var outer = fullName.Split('+')[0];
        if (!UnityEngineForwards.TryGetValue(outer, out var type))
            return null;
        return outer == fullName ? type : type.Assembly.GetType(fullName, false);
    }

    /// <summary>The DLL's bytes with the listed type references pointed at <c>Assembly-CSharp</c>, or null when it has none (or no reference to that assembly).</summary>
    public static byte[]? Rewrite(string path, out int redirected)
    {
        redirected = 0;
        var bytes = File.ReadAllBytes(path);
        using var pe = new PEReader(new MemoryStream(bytes, writable: false));
        if (!pe.HasMetadata)
            return null;
        var md = pe.GetMetadataReader();
        AssemblyReferenceHandle? game = null;
        foreach (var h in md.AssemblyReferences)
            if (md.GetString(md.GetAssemblyReference(h).Name) == "Assembly-CSharp")
                game = h;
        if (game is null)
            return null;
        var rows = new List<int>();
        int? shimRow = null; // Plan 1768: the TypeRef row of the stand-in class the location shim lives on (the first of LocationShimClasses it names)
        string? shimName = null;
        var assemblyRows = new HashSet<int>(); // the TypeRef rows of System.Reflection.Assembly (the framework's)
        foreach (var h in md.TypeReferences)
        {
            var tr = md.GetTypeReference(h);
            if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference)
                continue;
            var scope = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
            string ns = md.GetString(tr.Namespace), name = md.GetString(tr.Name);
            if (string.Equals(scope, "UnityEngine", StringComparison.Ordinal) && UnityEngineForwards.ContainsKey(ns + "." + name))
            {
                rows.Add(MetadataTokens.GetRowNumber(h));
                continue;
            }
            if (scope == "Assembly-CSharp" && ns.Length == 0 && Array.IndexOf(LocationShimClasses, name) is var shimAt and >= 0
                && (shimRow is null || Array.IndexOf(LocationShimClasses, shimName) > shimAt))
            {
                shimRow = MetadataTokens.GetRowNumber(h);
                shimName = name;
            }
            if (!FrameworkScopes.Contains(scope))
                continue;
            if (Redirected.Any(r => r.Namespace == ns && r.Name == name))
                rows.Add(MetadataTokens.GetRowNumber(h));
            if (ns == "System.Reflection" && name == "Assembly")
                assemblyRows.Add(MetadataTokens.GetRowNumber(h));
        }
        // Plan 1768: a call to Assembly.get_Location (or get_CodeBase) is a MemberRef whose class is the framework's Assembly type. Its class is
        // retargeted to the stand-in part module, whose instance method of the same signature reports the stand-in's real install path. A
        // member reference names its class in its first column (a MemberRefParent coded index), so only that column changes.
        var members = new List<int>();
        if (shimRow is { } shim && assemblyRows.Count > 0)
            foreach (var h in md.MemberReferences)
            {
                var mr = md.GetMemberReference(h);
                if (mr.Parent.Kind == HandleKind.TypeReference && assemblyRows.Contains(MetadataTokens.GetRowNumber(mr.Parent))
                    && LocationMembers.Contains(md.GetString(mr.Name)))
                    members.Add(MetadataTokens.GetRowNumber(h));
            }
        if (rows.Count == 0 && members.Count == 0)
            return null;
        // The ResolutionScope coded index is the row's first column; its width is the row's size less the two string-heap indices.
        var stringIndex = md.GetHeapSize(HeapIndex.String) >= 0x10000 ? 4 : 2;
        var value = (MetadataTokens.GetRowNumber(game.Value) << 2) | 2; // tag 2: AssemblyRef
        if (rows.Count > 0)
        {
            var rowSize = md.GetTableRowSize(TableIndex.TypeRef);
            var scopeSize = rowSize - 2 * stringIndex;
            var table = pe.PEHeaders.MetadataStartOffset + md.GetTableMetadataOffset(TableIndex.TypeRef);
            foreach (var row in rows)
            {
                var at = table + (row - 1) * rowSize;
                if (scopeSize == 2)
                    BitConverter.TryWriteBytes(bytes.AsSpan(at, 2), (ushort)value);
                else
                    BitConverter.TryWriteBytes(bytes.AsSpan(at, 4), value);
            }
        }
        if (members.Count > 0 && shimRow is { } shimTypeRow)
        {
            // The class column is the first of MemberRef's three (class, name, signature): its width is the row less the name and blob indices.
            var blobIndex = md.GetHeapSize(HeapIndex.Blob) >= 0x10000 ? 4 : 2;
            var memberRowSize = md.GetTableRowSize(TableIndex.MemberRef);
            var classSize = memberRowSize - stringIndex - blobIndex;
            var memberTable = pe.PEHeaders.MetadataStartOffset + md.GetTableMetadataOffset(TableIndex.MemberRef);
            var classValue = (shimTypeRow << 3) | 1; // MemberRefParent tag 1: TypeRef
            foreach (var row in members)
            {
                var at = memberTable + (row - 1) * memberRowSize;
                if (classSize == 2)
                    BitConverter.TryWriteBytes(bytes.AsSpan(at, 2), (ushort)classValue);
                else
                    BitConverter.TryWriteBytes(bytes.AsSpan(at, 4), classValue);
            }
        }
        redirected = rows.Count + members.Count;
        return bytes;
    }

    /// <summary>
    /// Plan 1768: the stand-in classes whose <c>get_Location</c> and <c>get_CodeBase</c> instance methods answer for an Assembly object, in order of
    /// preference. A mod DLL must name one of them (a TypeRef row, which this rewrite does not add); KSPe's install root reads through
    /// <c>ConfigNode</c>, a part module names <c>PartModule</c>.
    /// </summary>
    private static readonly string[] LocationShimClasses = { "ConfigNode", "PartModule" };

    private static readonly string[] LocationMembers = { "get_Location", "get_CodeBase" };
}
