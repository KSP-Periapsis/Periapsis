// The named arguments of custom attributes whose type lives in another assembly (the field/property names a mod's attribute
// usage binds to). Metadata only.
using System.Reflection.Metadata;

static class Attrs
{
    public static void Print(MetadataReader md, Names prov, Func<string?, bool> keep)
    {
        Console.WriteLine("# attribute usages (ctor args | named args: kind name)");
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var h in md.CustomAttributes)
        {
            var ca = md.GetCustomAttribute(h);
            if (ca.Constructor.Kind != HandleKind.MemberReference) continue;
            var mr = md.GetMemberReference((MemberReferenceHandle)ca.Constructor);
            if (mr.Parent.Kind != HandleKind.TypeReference) continue;
            var (asm, name) = prov.RefInfo((TypeReferenceHandle)mr.Parent);
            if (!keep(asm)) continue;
            CustomAttributeValue<string> v;
            try { v = ca.DecodeValue(new AttrTypes(prov)); }
            catch (Exception e) { seen.Add($"C\t{name}\t(undecodable: {e.GetType().Name})"); continue; }
            foreach (var n in v.NamedArguments)
                seen.Add($"N\t{name}\t{n.Kind} {n.Type} {n.Name}");
            seen.Add($"C\t{name}\t({string.Join(", ", v.FixedArguments.Select(a => a.Type))})");
            // Enum-valued constructor arguments are compiled-in constants of the referenced API: print them with their owner.
            if (v.FixedArguments.Any(a => a.Type.Contains("[Assembly-CSharp]")) && ca.Parent.Kind == HandleKind.TypeDefinition)
                seen.Add($"V\t{name}\t{md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)ca.Parent).Name)}\t({string.Join(", ", v.FixedArguments.Select(a => a.Value is System.Collections.IEnumerable e && a.Value is not string ? "[" + string.Join(",", e.Cast<CustomAttributeTypedArgument<string>>().Select(x => x.Value)) + "]" : a.Value))})");
        }
        foreach (var s in seen) Console.WriteLine(s);
    }

    private sealed class AttrTypes : ICustomAttributeTypeProvider<string>
    {
        private readonly Names _p;
        public AttrTypes(Names p) => _p = p;
        public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
        public string GetSystemType() => "Type";
        public string GetSZArrayType(string e) => e + "[]";
        public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => _p.GetTypeFromDefinition(r, h, k);
        public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => _p.GetTypeFromReference(r, h, k);
        public string GetTypeFromSerializedName(string n) => n;
        public PrimitiveTypeCode GetUnderlyingEnumType(string t) => PrimitiveTypeCode.Int32; // [H] every enum an attribute names is int-based
        public bool IsSystemType(string t) => t.EndsWith("System.Type");
    }
}
