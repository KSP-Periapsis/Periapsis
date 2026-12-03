// Unity SerializedFile (metadata versions 17..21): header, type table with optional type trees, object table,
// script-type table, externals, and the raw bytes of each type entry so a type can be re-emitted verbatim into a
// synthesised file. Layout is Unity's public serialisation container, as assetprobe already reads it for the
// type-tree-less player files; this reader adds the type-tree blob.
using System.Text;

sealed class TTNode
{
    public ushort Version; public byte Level; public byte TypeFlags;
    public string Type = "", Name = "";
    public int ByteSize, Index, MetaFlag;
    public List<TTNode> Children = new();
    public bool Align => (MetaFlag & 0x4000) != 0;
    public override string ToString() => $"{Type} {Name}";
}

sealed class SType
{
    public int ClassId; public bool Stripped; public short ScriptTypeIndex;
    public byte[]? ScriptId; public byte[] OldTypeHash = new byte[16];
    public TTNode? Root;
    public byte[] Raw = Array.Empty<byte>();   // the whole entry as stored, for verbatim re-emission
}

sealed class SObject
{
    public long PathId; public long Start; public uint Size; public int TypeIndex;
    public int Cls16 = -1, Script16 = -1, Stripped8 = -1;   // version 15 object record: class id, script index, stripped byte
}

sealed class SExternal
{
    public string TempEmpty = ""; public byte[] Guid = new byte[16]; public int Type; public string Path = "";
}

sealed class SFile
{
    public string Name = "";
    public byte[] B = Array.Empty<byte>();
    public uint Version, DataOffset;
    public string UnityVersion = "";
    public int Platform;
    public bool TypeTrees;
    public uint MetadataSize; public int MetaEnd;   // plan 2031: the header's metadata size, and where the reader stopped
    public List<SType> Types = new();
    public List<SObject> Objects = new();
    public List<SExternal> Externals = new();
    public int ClassOf(SObject o) => Types[o.TypeIndex].ClassId;
    public ReadOnlySpan<byte> Bytes(SObject o) => B.AsSpan((int)(DataOffset + o.Start), (int)o.Size);
}

static class CommonStrings
{
    // Unity's shared type-tree string table. Read from the install's own engine binary rather than embedded:
    // the table sits in UnityPlayer.dll as a run of NUL-terminated ASCII names beginning "AABB", "AnimationClip".
    public static Dictionary<uint, string> Load(string installRoot)
    {
        var b = File.ReadAllBytes(Path.Combine(installRoot, "UnityPlayer.dll"));
        var sig = Encoding.ASCII.GetBytes("AABB\0AnimationClip\0");
        int i = b.AsSpan().IndexOf(sig);
        if (i < 0) throw new InvalidDataException("common-string table not found in UnityPlayer.dll");
        var d = new Dictionary<uint, string>();
        int j = i;
        while (true)
        {
            int k = j; while (b[k] != 0) k++;
            if (k == j || b.AsSpan(j, k - j).ToArray().Any(c => c < 32 || c > 126)) break;
            d[(uint)(j - i)] = Encoding.ASCII.GetString(b, j, k - j);
            j = k + 1;
        }
        return d;
    }
}

static class SFileReader
{
    public static Dictionary<uint, string> Common = new();

    sealed class R
    {
        public byte[] B; public int P; public bool Big;
        public R(byte[] b, int p) { B = b; P = p; }
        public uint U32() { uint v = Big ? (uint)(B[P] << 24 | B[P + 1] << 16 | B[P + 2] << 8 | B[P + 3]) : BitConverter.ToUInt32(B, P); P += 4; return v; }
        public int I32() => (int)U32();
        public ushort U16() { ushort v = Big ? (ushort)(B[P] << 8 | B[P + 1]) : BitConverter.ToUInt16(B, P); P += 2; return v; }
        public long I64() { long v = BitConverter.ToInt64(B, P); P += 8; return v; }
        public byte U8() => B[P++];
        public byte[] Bytes(int n) { var r = B.AsSpan(P, n).ToArray(); P += n; return r; }
        public string CStr() { int s = P; while (B[P] != 0) P++; var r = Encoding.UTF8.GetString(B, s, P - s); P++; return r; }
        public void Align(int n) => P = (P + n - 1) / n * n;
    }

    public static SFile Read(byte[] b, string name)
    {
        var f = new SFile { B = b, Name = name };
        var r = new R(b, 0) { Big = true };
        f.MetadataSize = r.U32();        // metadata size
        uint fileSize = r.U32();
        f.Version = r.U32();
        f.DataOffset = r.U32();
        if (f.Version < 15 || f.Version > 21) throw new NotSupportedException($"SerializedFile version {f.Version}");
        if (fileSize != b.Length) throw new InvalidDataException($"declared size {fileSize} != {b.Length}");
        byte endian = r.U8(); r.P += 3;
        r.Big = endian != 0;
        f.UnityVersion = r.CStr();
        f.Platform = r.I32();
        f.TypeTrees = r.U8() != 0;
        int nTypes = r.I32();
        for (int i = 0; i < nTypes; i++) f.Types.Add(ReadType(r, f, false));

        int nObj = r.I32();
        for (int i = 0; i < nObj; i++)
        {
            r.Align(4);
            var o = new SObject { PathId = r.I64(), Start = r.U32(), Size = r.U32(), TypeIndex = r.I32() };
            if (f.Version < 16)
            {
                // pre-16 files store the class id here, not an index into the type table
                int cls = o.TypeIndex; o.Cls16 = (short)r.U16(); o.Script16 = (short)r.U16(); o.Stripped8 = r.U8();
                o.TypeIndex = f.Types.FindIndex(t => t.ClassId == cls);
            }
            else if (f.Version == 16) { r.U16(); r.U8(); }
            f.Objects.Add(o);
        }
        int nScript = r.I32();
        for (int i = 0; i < nScript; i++) { r.I32(); r.Align(4); r.I64(); }
        int nExt = r.I32();
        for (int i = 0; i < nExt; i++)
            f.Externals.Add(new SExternal { TempEmpty = r.CStr(), Guid = r.Bytes(16), Type = r.I32(), Path = r.CStr() });
        if (f.Version >= 20)
        {
            int nRef = r.I32();
            for (int i = 0; i < nRef; i++) ReadType(r, f, true);
        }
        r.CStr();                        // user information
        f.MetaEnd = r.P;
        return f;
    }

    static SType ReadType(R r, SFile f, bool isRef)
    {
        int start = r.P;
        var t = new SType { ClassId = r.I32() };
        if (f.Version >= 16) t.Stripped = r.U8() != 0;
        if (f.Version >= 17) t.ScriptTypeIndex = (short)r.U16();
        if ((isRef && t.ScriptTypeIndex >= 0) || (f.Version >= 16 ? t.ClassId == 114 : t.ClassId < 0)) t.ScriptId = r.Bytes(16);
        t.OldTypeHash = r.Bytes(16);
        if (f.TypeTrees)
        {
            int nNodes = r.I32(), strLen = r.I32();
            int nodeSize = f.Version >= 19 ? 32 : 24;
            int nodeStart = r.P;
            int strStart = nodeStart + nNodes * nodeSize;
            string Str(uint off)
            {
                if ((off & 0x80000000) != 0)
                    return Common.TryGetValue(off & 0x7FFFFFFF, out var s) ? s : $"<common:{off & 0x7FFFFFFF}>";
                int k = strStart + (int)off; while (r.B[k] != 0) k++;
                return Encoding.UTF8.GetString(r.B, strStart + (int)off, k - strStart - (int)off);
            }
            var flat = new List<TTNode>();
            for (int i = 0; i < nNodes; i++)
            {
                var n = new TTNode { Version = r.U16(), Level = r.U8(), TypeFlags = r.U8() };
                n.Type = Str(r.U32()); n.Name = Str(r.U32());
                n.ByteSize = r.I32(); n.Index = r.I32(); n.MetaFlag = r.I32();
                if (f.Version >= 19) r.I64();
                flat.Add(n);
            }
            r.P = strStart + strLen;
            var stack = new Stack<TTNode>();
            foreach (var n in flat)
            {
                while (stack.Count > 0 && stack.Peek().Level >= n.Level) stack.Pop();
                if (stack.Count > 0) stack.Peek().Children.Add(n); else t.Root = n;
                stack.Push(n);
            }
            if (f.Version >= 21)
            {
                if (isRef) { r.CStr(); r.CStr(); r.CStr(); }
                else { int nd = r.I32(); r.P += 4 * nd; }
            }
        }
        t.Raw = r.B.AsSpan(start, r.P - start).ToArray();
        return t;
    }

    public static string Dump(TTNode n, int depth = 0, int maxDepth = 99)
    {
        var sb = new StringBuilder();
        void Go(TTNode x, int d)
        {
            if (d > maxDepth) return;
            sb.Append(new string(' ', 2 * d)).Append(x.Type).Append(' ').Append(x.Name)
              .Append("  size=").Append(x.ByteSize).Append(x.Align ? "  [align]" : "").Append('\n');
            foreach (var c in x.Children) Go(c, d + 1);
        }
        Go(n, depth);
        return sb.ToString();
    }
}
