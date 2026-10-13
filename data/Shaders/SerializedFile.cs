// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Shaders;

/// <summary>One type-tree node (docs/27 §3.2). Children are rebuilt from the pre-order flattening by level.</summary>
public sealed class TypeTreeNode
{
    public ushort Version { get; internal set; }
    public byte Level { get; internal set; }
    public byte TypeFlags { get; internal set; }
    public string Type { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public int ByteSize { get; internal set; }
    public int Index { get; internal set; }
    public int MetaFlag { get; internal set; }
    public List<TypeTreeNode> Children { get; } = new List<TypeTreeNode>();

    /// <summary>Align to 4 after this node (<c>metaFlag &amp; 0x4000</c>).</summary>
    public bool Align => (MetaFlag & 0x4000) != 0;

    public override string ToString() => $"{Type} {Name}";
}

/// <summary>One entry of a SerializedFile's type table, with its raw bytes kept for verbatim re-emission.</summary>
public sealed class SerializedType
{
    public int ClassId { get; internal set; }
    public bool Stripped { get; internal set; }
    public short ScriptTypeIndex { get; internal set; }
    /// <summary>The 16-byte layout hash (docs/27 §3.5 uses it as an identity check).</summary>
    public byte[] OldTypeHash { get; internal set; } = new byte[16];
    public TypeTreeNode? Root { get; internal set; }
    public byte[] Raw { get; internal set; } = Array.Empty<byte>();
}

public sealed class SerializedObjectInfo
{
    public long PathId { get; internal set; }
    public long Start { get; internal set; }
    public uint Size { get; internal set; }
    public int TypeIndex { get; internal set; }
}

public sealed class SerializedExternal
{
    public string TempEmpty { get; internal set; } = "";
    public byte[] Guid { get; internal set; } = new byte[16];
    public int Type { get; internal set; }
    public string Path { get; internal set; } = "";
}

/// <summary>
/// A SerializedFile, versions 15–21 (docs/27 §3.2). <see cref="Bytes"/> is the whole file when read in full, or the
/// metadata alone when read with <see cref="SerializedFileReader.ReadMetadata"/> (then object data is unavailable).
/// </summary>
public sealed class SerializedFile
{
    public string Name { get; internal set; } = "";
    public byte[] Bytes { get; internal set; } = Array.Empty<byte>();
    public uint Version { get; internal set; }
    public uint DataOffset { get; internal set; }
    public string UnityVersion { get; internal set; } = "";
    public int TargetPlatform { get; internal set; }
    public bool HasTypeTrees { get; internal set; }
    public List<SerializedType> Types { get; } = new List<SerializedType>();
    public List<SerializedObjectInfo> Objects { get; } = new List<SerializedObjectInfo>();
    public List<SerializedExternal> Externals { get; } = new List<SerializedExternal>();

    public int ClassOf(SerializedObjectInfo o) => o.TypeIndex >= 0 && o.TypeIndex < Types.Count ? Types[o.TypeIndex].ClassId : -1;

    /// <summary>Absolute position of an object's first byte in <see cref="Bytes"/>.</summary>
    public int ObjectStart(SerializedObjectInfo o) => checked((int)(DataOffset + o.Start));

    public byte[] ObjectBytes(SerializedObjectInfo o)
    {
        var start = ObjectStart(o);
        if (start + o.Size > Bytes.Length) throw new InvalidDataException($"object {o.PathId} outside the file");
        var r = new byte[o.Size];
        Buffer.BlockCopy(Bytes, start, r, 0, (int)o.Size);
        return r;
    }
}

/// <summary>Reads SerializedFiles (docs/27 §3.2). Plan 216, ported from <c>analysis-tools/shaderprobe</c>.</summary>
public static class SerializedFileReader
{
    private const int HeaderSize = 20;

    /// <summary>Read a whole file held in memory.</summary>
    public static SerializedFile Read(byte[] b, string name, CommonStringTable common)
    {
        var f = ReadCore(b, name, common, b.Length);
        f.Bytes = b;
        return f;
    }

    /// <summary>
    /// Read only the header and metadata of a file on disk (type table, object table): the cheap path for cache
    /// keys, which must not load a several-hundred-megabyte player file.
    /// </summary>
    public static SerializedFile ReadMetadata(string path, CommonStringTable common)
    {
        using var fs = File.OpenRead(path);
        var head = new byte[HeaderSize];
        ReadExactly(fs, head, HeaderSize);
        var metadataSize = BigEndian32(head, 0);
        var fileSize = BigEndian32(head, 4);
        if (fileSize != fs.Length) throw new InvalidDataException($"{path}: declared size {fileSize} != {fs.Length}");
        var total = checked((int)(HeaderSize + metadataSize));
        var b = new byte[total];
        Buffer.BlockCopy(head, 0, b, 0, HeaderSize);
        ReadExactly(fs, b, total - HeaderSize, HeaderSize);
        var f = ReadCore(b, Path.GetFileName(path), common, fs.Length);
        f.Bytes = Array.Empty<byte>();
        return f;
    }

    private static SerializedFile ReadCore(byte[] b, string name, CommonStringTable common, long actualLength)
    {
        var f = new SerializedFile { Name = name };
        var r = new Reader(b) { Big = true };
        r.U32(); // metadata size
        var fileSize = r.U32();
        f.Version = r.U32();
        f.DataOffset = r.U32();
        if (f.Version < 15 || f.Version > 21) throw new NotSupportedException($"SerializedFile version {f.Version}");
        if (fileSize != actualLength) throw new InvalidDataException($"declared size {fileSize} != {actualLength}");
        var endian = r.U8();
        r.Position += 3;
        r.Big = endian != 0;
        f.UnityVersion = r.CString();
        f.TargetPlatform = r.I32();
        f.HasTypeTrees = r.U8() != 0;
        var nTypes = r.I32();
        for (var i = 0; i < nTypes; i++) f.Types.Add(ReadType(r, f, false, common));

        var nObj = r.I32();
        for (var i = 0; i < nObj; i++)
        {
            r.Align(4);
            var o = new SerializedObjectInfo { PathId = r.I64(), Start = r.U32(), Size = r.U32(), TypeIndex = r.I32() };
            if (f.Version < 16)
            {
                // Pre-16 files store the class id here, not an index into the type table.
                var cls = o.TypeIndex;
                r.U16(); r.U16(); r.U8();
                o.TypeIndex = f.Types.FindIndex(t => t.ClassId == cls);
            }
            else if (f.Version == 16)
            {
                r.U16(); r.U8();
            }
            f.Objects.Add(o);
        }
        var nScript = r.I32();
        for (var i = 0; i < nScript; i++) { r.I32(); r.Align(4); r.I64(); }
        var nExt = r.I32();
        for (var i = 0; i < nExt; i++)
            f.Externals.Add(new SerializedExternal { TempEmpty = r.CString(), Guid = r.Bytes(16), Type = r.I32(), Path = r.CString() });
        if (f.Version >= 20)
        {
            var nRef = r.I32();
            for (var i = 0; i < nRef; i++) ReadType(r, f, true, common);
        }
        r.CString(); // user information
        return f;
    }

    private static SerializedType ReadType(Reader r, SerializedFile f, bool isRef, CommonStringTable common)
    {
        var start = r.Position;
        var t = new SerializedType { ClassId = r.I32() };
        if (f.Version >= 16) t.Stripped = r.U8() != 0;
        if (f.Version >= 17) t.ScriptTypeIndex = (short)r.U16();
        if ((isRef && t.ScriptTypeIndex >= 0) || (f.Version >= 16 ? t.ClassId == 114 : t.ClassId < 0))
            r.Bytes(16); // script id
        t.OldTypeHash = r.Bytes(16);
        if (f.HasTypeTrees)
        {
            int nNodes = r.I32(), strLen = r.I32();
            var nodeSize = f.Version >= 19 ? 32 : 24;
            var strStart = r.Position + nNodes * nodeSize;
            var bytes = r.Buffer;
            string Str(uint off)
            {
                if ((off & 0x80000000) != 0)
                    return common.TryGet(off & 0x7FFFFFFF, out var s)
                        ? s
                        : throw new InvalidDataException($"shared type-tree string {off & 0x7FFFFFFF} not in the table");
                var k = strStart + (int)off;
                while (bytes[k] != 0) k++;
                return Encoding.UTF8.GetString(bytes, strStart + (int)off, k - strStart - (int)off);
            }
            var flat = new List<TypeTreeNode>(nNodes);
            for (var i = 0; i < nNodes; i++)
            {
                var n = new TypeTreeNode { Version = r.U16(), Level = r.U8(), TypeFlags = r.U8() };
                n.Type = Str(r.U32());
                n.Name = Str(r.U32());
                n.ByteSize = r.I32();
                n.Index = r.I32();
                n.MetaFlag = r.I32();
                if (f.Version >= 19) r.I64();
                flat.Add(n);
            }
            r.Position = strStart + strLen;
            var stack = new Stack<TypeTreeNode>();
            foreach (var n in flat)
            {
                while (stack.Count > 0 && stack.Peek().Level >= n.Level) stack.Pop();
                if (stack.Count > 0) stack.Peek().Children.Add(n);
                else t.Root = n;
                stack.Push(n);
            }
            if (f.Version >= 21)
            {
                if (isRef)
                {
                    r.CString(); r.CString(); r.CString();
                }
                else
                {
                    var nd = r.I32();
                    r.Position += 4 * nd;
                }
            }
        }
        t.Raw = r.Bytes(start, r.Position - start);
        return t;
    }

    private static uint BigEndian32(byte[] b, int p) => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]);

    private static void ReadExactly(Stream s, byte[] buf, int count, int offset = 0)
    {
        var got = 0;
        while (got < count)
        {
            var n = s.Read(buf, offset + got, count - got);
            if (n <= 0) throw new EndOfStreamException();
            got += n;
        }
    }

    private sealed class Reader
    {
        public readonly byte[] Buffer;
        public int Position;
        public bool Big;

        public Reader(byte[] b) => Buffer = b;

        public uint U32()
        {
            var b = Buffer;
            var p = Position;
            var v = Big
                ? (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3])
                : (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
            Position += 4;
            return v;
        }

        public int I32() => (int)U32();

        public ushort U16()
        {
            var b = Buffer;
            var p = Position;
            var v = Big ? (ushort)(b[p] << 8 | b[p + 1]) : (ushort)(b[p] | b[p + 1] << 8);
            Position += 2;
            return v;
        }

        public long I64()
        {
            var v = BitConverter.ToInt64(Buffer, Position);
            Position += 8;
            return v;
        }

        public byte U8() => Buffer[Position++];

        public byte[] Bytes(int n)
        {
            var r = Bytes(Position, n);
            Position += n;
            return r;
        }

        public byte[] Bytes(int start, int n)
        {
            var r = new byte[n];
            System.Buffer.BlockCopy(Buffer, start, r, 0, n);
            return r;
        }

        public string CString()
        {
            var s = Position;
            while (Buffer[Position] != 0) Position++;
            var r = Encoding.UTF8.GetString(Buffer, s, Position - s);
            Position++;
            return r;
        }

        public void Align(int n) => Position = (Position + n - 1) / n * n;
    }
}
