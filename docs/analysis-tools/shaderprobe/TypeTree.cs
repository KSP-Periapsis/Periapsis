// Type-tree-driven object reader and writer. The reader turns an object's bytes into a generic value tree and
// reports how many bytes it consumed (the oracle: a correct tree consumes exactly the object's byteSize). The
// writer is the exact inverse, verified by round-trip in the `roundtrip` mode before it is trusted for anything.
using System.Text;

sealed class SStruct
{
    public List<(string Name, object? Value)> Fields = new();
    public object? this[string name]
    {
        get => Fields.First(f => f.Name == name).Value;
        set { int i = Fields.FindIndex(f => f.Name == name); Fields[i] = (name, value); }
    }
}

sealed class SMap { public List<(object? K, object? V)> Pairs = new(); }

// A string field whose bytes are not valid UTF-8 (TextAssets carrying binary payloads). Kept raw so the writer
// reproduces it exactly.
sealed class RawStr { public byte[] B = Array.Empty<byte>(); }

static class TT
{
    static readonly Encoding Strict = new UTF8Encoding(false, true);
    static bool IsArray(TTNode n) => n.Children.Count == 1 && n.Children[0].Type == "Array";

    public sealed class Reader
    {
        readonly byte[] B; public int P; readonly int Base;
        public List<(int fileIdAt, int pathIdAt, string type)> PPtrs = new();
        public Reader(byte[] b, int start) { B = b; P = start; Base = start; }
        void Align() => P = Base + ((P - Base + 3) & ~3);

        public object? Read(TTNode n)
        {
            object? v;
            if (n.Type.StartsWith("PPtr<")) PPtrs.Add((P, P + 4, n.Type));
            switch (n.Type)
            {
                case "bool": v = B[P] != 0; P += 1; break;
                case "SInt8": v = (sbyte)B[P]; P += 1; break;
                case "UInt8": case "char": v = B[P]; P += 1; break;
                case "SInt16": case "short": v = BitConverter.ToInt16(B, P); P += 2; break;
                case "UInt16": case "unsigned short": v = BitConverter.ToUInt16(B, P); P += 2; break;
                case "SInt32": case "int": v = BitConverter.ToInt32(B, P); P += 4; break;
                case "UInt32": case "unsigned int": case "Type*": v = BitConverter.ToUInt32(B, P); P += 4; break;
                case "float": v = BitConverter.ToSingle(B, P); P += 4; break;
                case "SInt64": case "long long": case "FileSize": v = BitConverter.ToInt64(B, P); P += 8; break;
                case "UInt64": case "unsigned long long": v = BitConverter.ToUInt64(B, P); P += 8; break;
                case "double": v = BitConverter.ToDouble(B, P); P += 8; break;
                case "string":
                {
                    int len = BitConverter.ToInt32(B, P); P += 4;
                    if (len < 0 || P + len > B.Length) throw new InvalidDataException($"string length {len} at {P - 4}");
                    try { v = Strict.GetString(B, P, len); }
                    catch (DecoderFallbackException) { v = new RawStr { B = B.AsSpan(P, len).ToArray() }; }
                    P += len;
                    if (n.Children.Count > 0 && n.Children[0].Align) Align();
                    break;
                }
                case "TypelessData":
                {
                    int len = BitConverter.ToInt32(B, P); P += 4;
                    v = B.AsSpan(P, len).ToArray(); P += len;
                    break;
                }
                default:
                    if (IsArray(n))
                    {
                        var arr = n.Children[0];
                        int count = BitConverter.ToInt32(B, P); P += 4;
                        if (count < 0 || count > 50_000_000) throw new InvalidDataException($"array count {count} at {P - 4} ({n})");
                        var elem = arr.Children[1];
                        if (n.Type == "map")
                        {
                            var m = new SMap();
                            for (int i = 0; i < count; i++)
                            {
                                var pr = (SStruct)Read(elem)!;
                                m.Pairs.Add((pr.Fields[0].Value, pr.Fields[1].Value));
                            }
                            v = m;
                        }
                        else if (elem.Children.Count == 0 && (elem.Type == "UInt8" || elem.Type == "char"))
                        {
                            v = B.AsSpan(P, count).ToArray(); P += count;   // byte vectors kept as byte[]
                        }
                        else
                        {
                            var l = new List<object?>(count);
                            for (int i = 0; i < count; i++) l.Add(Read(elem));
                            v = l;
                        }
                        if (arr.Align) Align();
                    }
                    else if (n.Children.Count == 0)
                    {
                        throw new InvalidDataException($"unknown leaf type '{n.Type}' size {n.ByteSize}");
                    }
                    else
                    {
                        var s = new SStruct();
                        foreach (var c in n.Children) s.Fields.Add((c.Name, Read(c)));
                        v = s;
                    }
                    break;
            }
            if (n.Align) Align();
            return v;
        }
    }

    public sealed class Writer
    {
        public readonly MemoryStream S = new();
        void Align() { while (S.Length % 4 != 0) S.WriteByte(0); }
        void W(byte[] b) => S.Write(b);

        public void Write(TTNode n, object? v)
        {
            switch (n.Type)
            {
                case "bool": S.WriteByte((bool)v! ? (byte)1 : (byte)0); break;
                case "SInt8": S.WriteByte((byte)(sbyte)v!); break;
                case "UInt8": case "char": S.WriteByte((byte)v!); break;
                case "SInt16": case "short": W(BitConverter.GetBytes((short)v!)); break;
                case "UInt16": case "unsigned short": W(BitConverter.GetBytes((ushort)v!)); break;
                case "SInt32": case "int": W(BitConverter.GetBytes((int)v!)); break;
                case "UInt32": case "unsigned int": case "Type*": W(BitConverter.GetBytes((uint)v!)); break;
                case "float": W(BitConverter.GetBytes((float)v!)); break;
                case "SInt64": case "long long": case "FileSize": W(BitConverter.GetBytes((long)v!)); break;
                case "UInt64": case "unsigned long long": W(BitConverter.GetBytes((ulong)v!)); break;
                case "double": W(BitConverter.GetBytes((double)v!)); break;
                case "string":
                {
                    var b = v is RawStr rs ? rs.B : Encoding.UTF8.GetBytes((string)v!);
                    W(BitConverter.GetBytes(b.Length)); W(b);
                    if (n.Children.Count > 0 && n.Children[0].Align) Align();
                    break;
                }
                case "TypelessData":
                {
                    var b = (byte[])v!; W(BitConverter.GetBytes(b.Length)); W(b); break;
                }
                default:
                    if (IsArray(n))
                    {
                        var arr = n.Children[0]; var elem = arr.Children[1];
                        if (v is SMap m)
                        {
                            W(BitConverter.GetBytes(m.Pairs.Count));
                            foreach (var (k, val) in m.Pairs)
                            {
                                var pr = new SStruct(); pr.Fields.Add((elem.Children[0].Name, k)); pr.Fields.Add((elem.Children[1].Name, val));
                                Write(elem, pr);
                            }
                        }
                        else if (v is byte[] bytes) { W(BitConverter.GetBytes(bytes.Length)); W(bytes); }
                        else
                        {
                            var l = (List<object?>)v!;
                            W(BitConverter.GetBytes(l.Count));
                            foreach (var e in l) Write(elem, e);
                        }
                        if (arr.Align) Align();
                    }
                    else
                    {
                        var s = (SStruct)v!;
                        for (int i = 0; i < n.Children.Count; i++) Write(n.Children[i], s.Fields[i].Value);
                    }
                    break;
            }
            if (n.Align) Align();
        }
    }
}
