// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Shaders;

/// <summary>A structure value read through a type tree: ordered (field name, value) pairs.</summary>
public sealed class TypeTreeStruct
{
    public List<KeyValuePair<string, object?>> Fields { get; } = new List<KeyValuePair<string, object?>>();

    public object? this[string name]
    {
        get
        {
            foreach (var f in Fields)
                if (f.Key == name) return f.Value;
            throw new KeyNotFoundException(name);
        }
        set
        {
            for (var i = 0; i < Fields.Count; i++)
            {
                if (Fields[i].Key != name) continue;
                Fields[i] = new KeyValuePair<string, object?>(name, value);
                return;
            }
            throw new KeyNotFoundException(name);
        }
    }

    public void Add(string name, object? value) => Fields.Add(new KeyValuePair<string, object?>(name, value));
}

/// <summary>A <c>map</c> value: ordered key/value pairs.</summary>
public sealed class TypeTreeMap
{
    public List<KeyValuePair<object?, object?>> Pairs { get; } = new List<KeyValuePair<object?, object?>>();
}

/// <summary>A string whose bytes are not valid UTF-8; kept raw so the writer reproduces it exactly (docs/27 §3.4).</summary>
public sealed class TypeTreeRawString
{
    public TypeTreeRawString(byte[] bytes) => Bytes = bytes;
    public byte[] Bytes { get; }
}

/// <summary>Where a <c>PPtr</c> sits inside an object, as absolute positions in the buffer that was read.</summary>
public readonly struct PPtrLocation
{
    public PPtrLocation(int fileIdAt, int pathIdAt, string type)
    {
        FileIdAt = fileIdAt;
        PathIdAt = pathIdAt;
        Type = type;
    }

    public int FileIdAt { get; }
    public int PathIdAt { get; }
    public string Type { get; }
}

/// <summary>
/// Type-tree-driven object reader and its exact inverse (docs/27 §3.4). The reader reports bytes consumed, which is
/// the oracle: a correct tree consumes exactly the object's declared size. Byte vectors come back as <c>byte[]</c>
/// and are never interpreted. Plan 216, ported from <c>analysis-tools/shaderprobe</c>.
/// </summary>
public static class TypeTree
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    private static bool IsArray(TypeTreeNode n) => n.Children.Count == 1 && n.Children[0].Type == "Array";

    public sealed class Reader
    {
        private readonly byte[] _b;
        private readonly int _base;
        private readonly int _limit;

        public Reader(byte[] b, int start, int limit = -1)
        {
            _b = b;
            Position = start;
            _base = start;
            _limit = limit < 0 ? b.Length : limit;
        }

        public int Position { get; private set; }

        /// <summary>Bytes consumed since the start.</summary>
        public int Consumed => Position - _base;

        public List<PPtrLocation> PPtrs { get; } = new List<PPtrLocation>();

        /// <summary>
        /// Values are built only down to this depth (the root is 0); deeper nodes are walked for size and PPtr
        /// positions but return null. The walk, and so the consumed-bytes oracle, is the same either way.
        /// </summary>
        public int MaxValueDepth { get; set; } = int.MaxValue;

        private int _depth;

        private void Align() => Position = _base + ((Position - _base + 3) & ~3);

        private void Need(int n)
        {
            if (n < 0 || Position + n > _limit)
                throw new InvalidDataException($"read of {n} bytes at {Position} runs past the object");
        }

        public object? Read(TypeTreeNode n)
        {
            object? v;
            if (n.Type.StartsWith("PPtr<", StringComparison.Ordinal)) PPtrs.Add(new PPtrLocation(Position, Position + 4, n.Type));
            var keep = _depth <= MaxValueDepth;
            if (!keep)
            {
                Skip(n);
                return null;
            }
            switch (n.Type)
            {
                case "bool": Need(1); v = _b[Position] != 0; Position += 1; break;
                case "SInt8": Need(1); v = (sbyte)_b[Position]; Position += 1; break;
                case "UInt8":
                case "char": Need(1); v = _b[Position]; Position += 1; break;
                case "SInt16":
                case "short": Need(2); v = BitConverter.ToInt16(_b, Position); Position += 2; break;
                case "UInt16":
                case "unsigned short": Need(2); v = BitConverter.ToUInt16(_b, Position); Position += 2; break;
                case "SInt32":
                case "int": Need(4); v = BitConverter.ToInt32(_b, Position); Position += 4; break;
                case "UInt32":
                case "unsigned int":
                case "Type*": Need(4); v = BitConverter.ToUInt32(_b, Position); Position += 4; break;
                case "float": Need(4); v = BitConverter.ToSingle(_b, Position); Position += 4; break;
                case "SInt64":
                case "long long":
                case "FileSize": Need(8); v = BitConverter.ToInt64(_b, Position); Position += 8; break;
                case "UInt64":
                case "unsigned long long": Need(8); v = BitConverter.ToUInt64(_b, Position); Position += 8; break;
                case "double": Need(8); v = BitConverter.ToDouble(_b, Position); Position += 8; break;
                case "string":
                {
                    Need(4);
                    var len = BitConverter.ToInt32(_b, Position);
                    Position += 4;
                    Need(len);
                    try
                    {
                        v = StrictUtf8.GetString(_b, Position, len);
                    }
                    catch (DecoderFallbackException)
                    {
                        v = new TypeTreeRawString(Copy(_b, Position, len));
                    }
                    Position += len;
                    if (n.Children.Count > 0 && n.Children[0].Align) Align();
                    break;
                }
                case "TypelessData":
                {
                    Need(4);
                    var len = BitConverter.ToInt32(_b, Position);
                    Position += 4;
                    Need(len);
                    v = Copy(_b, Position, len);
                    Position += len;
                    break;
                }
                default:
                    if (IsArray(n))
                    {
                        var arr = n.Children[0];
                        if (arr.Children.Count < 2) throw new InvalidDataException($"array node {n} without element type");
                        Need(4);
                        var count = BitConverter.ToInt32(_b, Position);
                        Position += 4;
                        if (count < 0 || count > _limit - Position) throw new InvalidDataException($"array count {count} at {Position - 4} ({n})");
                        var elem = arr.Children[1];
                        if (n.Type == "map")
                        {
                            var m = new TypeTreeMap();
                            for (var i = 0; i < count; i++)
                            {
                                var pr = (TypeTreeStruct?)ReadChild(elem);
                                m.Pairs.Add(pr == null
                                    ? new KeyValuePair<object?, object?>(null, null)
                                    : new KeyValuePair<object?, object?>(pr.Fields[0].Value, pr.Fields[1].Value));
                            }
                            v = m;
                        }
                        else if (elem.Children.Count == 0 && (elem.Type == "UInt8" || elem.Type == "char"))
                        {
                            Need(count);
                            v = Copy(_b, Position, count); // byte vectors kept opaque
                            Position += count;
                        }
                        else
                        {
                            var l = new List<object?>(Math.Min(count, 4096));
                            for (var i = 0; i < count; i++) l.Add(ReadChild(elem));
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
                        var s = new TypeTreeStruct();
                        foreach (var c in n.Children) s.Add(c.Name, ReadChild(c));
                        v = s;
                    }
                    break;
            }
            if (n.Align) Align();
            return v;
        }

        private object? ReadChild(TypeTreeNode c)
        {
            _depth++;
            try { return Read(c); }
            finally { _depth--; }
        }

        /// <summary>The same walk as <see cref="Read"/>, building nothing (PPtrs are recorded by the caller).</summary>
        private void Skip(TypeTreeNode n)
        {
            var size = PrimitiveSize(n.Type);
            if (size > 0)
            {
                Need(size);
                Position += size;
            }
            else if (n.Type == "string" || n.Type == "TypelessData")
            {
                Need(4);
                var len = BitConverter.ToInt32(_b, Position);
                Position += 4;
                Need(len);
                Position += len;
                if (n.Type == "string" && n.Children.Count > 0 && n.Children[0].Align) Align();
            }
            else if (IsArray(n))
            {
                var arr = n.Children[0];
                if (arr.Children.Count < 2) throw new InvalidDataException($"array node {n} without element type");
                Need(4);
                var count = BitConverter.ToInt32(_b, Position);
                Position += 4;
                if (count < 0 || count > _limit - Position) throw new InvalidDataException($"array count {count} at {Position - 4} ({n})");
                var elem = arr.Children[1];
                var elemSize = elem.Children.Count == 0 ? PrimitiveSize(elem.Type) : -1;
                if (elemSize > 0 && !elem.Align && !elem.Type.StartsWith("PPtr<", StringComparison.Ordinal))
                {
                    Need(count * elemSize);
                    Position += count * elemSize;
                }
                else
                {
                    for (var i = 0; i < count; i++) ReadChild(elem);
                }
                if (arr.Align) Align();
            }
            else if (n.Children.Count == 0)
            {
                throw new InvalidDataException($"unknown leaf type '{n.Type}' size {n.ByteSize}");
            }
            else
            {
                foreach (var c in n.Children) ReadChild(c);
            }
            if (n.Align) Align();
        }
    }

    private static int PrimitiveSize(string type)
    {
        switch (type)
        {
            case "bool":
            case "SInt8":
            case "UInt8":
            case "char": return 1;
            case "SInt16":
            case "short":
            case "UInt16":
            case "unsigned short": return 2;
            case "SInt32":
            case "int":
            case "UInt32":
            case "unsigned int":
            case "Type*":
            case "float": return 4;
            case "SInt64":
            case "long long":
            case "FileSize":
            case "UInt64":
            case "unsigned long long":
            case "double": return 8;
            default: return -1;
        }
    }

    public sealed class Writer
    {
        private readonly MemoryStream _s = new MemoryStream();

        public byte[] ToArray() => _s.ToArray();

        private void Align()
        {
            while (_s.Length % 4 != 0) _s.WriteByte(0);
        }

        private void W(byte[] b) => _s.Write(b, 0, b.Length);

        public void Write(TypeTreeNode n, object? v)
        {
            switch (n.Type)
            {
                case "bool": _s.WriteByte((bool)v! ? (byte)1 : (byte)0); break;
                case "SInt8": _s.WriteByte((byte)(sbyte)v!); break;
                case "UInt8":
                case "char": _s.WriteByte((byte)v!); break;
                case "SInt16":
                case "short": W(BitConverter.GetBytes((short)v!)); break;
                case "UInt16":
                case "unsigned short": W(BitConverter.GetBytes((ushort)v!)); break;
                case "SInt32":
                case "int": W(BitConverter.GetBytes((int)v!)); break;
                case "UInt32":
                case "unsigned int":
                case "Type*": W(BitConverter.GetBytes((uint)v!)); break;
                case "float": W(BitConverter.GetBytes((float)v!)); break;
                case "SInt64":
                case "long long":
                case "FileSize": W(BitConverter.GetBytes((long)v!)); break;
                case "UInt64":
                case "unsigned long long": W(BitConverter.GetBytes((ulong)v!)); break;
                case "double": W(BitConverter.GetBytes((double)v!)); break;
                case "string":
                {
                    var b = v is TypeTreeRawString rs ? rs.Bytes : Encoding.UTF8.GetBytes((string)v!);
                    W(BitConverter.GetBytes(b.Length));
                    W(b);
                    if (n.Children.Count > 0 && n.Children[0].Align) Align();
                    break;
                }
                case "TypelessData":
                {
                    var b = (byte[])v!;
                    W(BitConverter.GetBytes(b.Length));
                    W(b);
                    break;
                }
                default:
                    if (IsArray(n))
                    {
                        var arr = n.Children[0];
                        var elem = arr.Children[1];
                        if (v is TypeTreeMap m)
                        {
                            W(BitConverter.GetBytes(m.Pairs.Count));
                            foreach (var kv in m.Pairs)
                            {
                                var pr = new TypeTreeStruct();
                                pr.Add(elem.Children[0].Name, kv.Key);
                                pr.Add(elem.Children[1].Name, kv.Value);
                                Write(elem, pr);
                            }
                        }
                        else if (v is byte[] bytes)
                        {
                            W(BitConverter.GetBytes(bytes.Length));
                            W(bytes);
                        }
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
                        var s = (TypeTreeStruct)v!;
                        for (var i = 0; i < n.Children.Count; i++) Write(n.Children[i], s.Fields[i].Value);
                    }
                    break;
            }
            if (n.Align) Align();
        }
    }

    private static byte[] Copy(byte[] b, int off, int len)
    {
        var r = new byte[len];
        Buffer.BlockCopy(b, off, r, 0, len);
        return r;
    }
}

/// <summary>
/// The engine's shared type-tree string table (docs/27 §3.3): a run of NUL-terminated ASCII names beginning
/// <c>AABB\0AnimationClip\0</c>, located by that signature in the install's own engine binary and never embedded here.
/// </summary>
public sealed class CommonStringTable
{
    private static readonly byte[] Signature = Encoding.ASCII.GetBytes("AABB\0AnimationClip\0");
    private readonly Dictionary<uint, string> _byOffset;

    private CommonStringTable(Dictionary<uint, string> byOffset) => _byOffset = byOffset;

    /// <summary>An empty table, for files whose trees use no shared strings (tests).</summary>
    public static CommonStringTable Empty { get; } = new CommonStringTable(new Dictionary<uint, string>());

    public int Count => _byOffset.Count;

    public bool TryGet(uint offset, out string value) => _byOffset.TryGetValue(offset, out value!);

    /// <summary>Find the table in an engine binary's bytes; null when the signature is absent.</summary>
    public static CommonStringTable? FromEngineBinary(byte[] b)
    {
        var i = b.AsSpan().IndexOf(Signature);
        if (i < 0) return null;
        var d = new Dictionary<uint, string>();
        var j = i;
        while (j < b.Length)
        {
            var k = j;
            while (k < b.Length && b[k] != 0) k++;
            if (k == j || k >= b.Length) break;
            var printable = true;
            for (var q = j; q < k; q++)
            {
                if (b[q] < 32 || b[q] > 126) { printable = false; break; }
            }
            if (!printable) break;
            d[(uint)(j - i)] = Encoding.ASCII.GetString(b, j, k - j);
            j = k + 1;
        }
        return new CommonStringTable(d);
    }
}
