using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>
/// Unity SerializedFile reader (docs/14 §3–§6). Parses the header, type table, and object table
/// from KSP_x64_Data/*.assets files. Engine-agnostic — no Unity types.
/// Corpus: 39 files, Steam build 03190, Unity 2019.4.18f1, version 21.
/// </summary>
public sealed class SerializedFile
{
    public SerializedFileHeader Header { get; }
    public IReadOnlyList<TypeEntry> Types { get; }
    public IReadOnlyList<ObjectEntry> Objects { get; }

    internal byte[] RawBytes { get; }

    private SerializedFile(byte[] data, SerializedFileHeader header, List<TypeEntry> types, List<ObjectEntry> objects)
    {
        RawBytes = data;
        Header = header;
        Types = types;
        Objects = objects;
    }

    public static SerializedFile Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        if (data.Length < 16)
            throw new InvalidDataException("file too short for SerializedFile header");

        var header = SerializedFileHeader.Read(data);
        if (header.FileSize != (uint)data.Length)
            throw new InvalidDataException(
                $"fileSize mismatch: header says {header.FileSize}, actual {data.Length}");

        var le = new LittleEndianReader(data, header.TypeTableStart);

        var types = new List<TypeEntry>(header.TypeCount);
        for (int i = 0; i < header.TypeCount; i++)
        {
            var entry = new TypeEntry
            {
                ClassId = le.ReadInt32(),
                IsStrippedType = le.ReadByte() != 0,
                ScriptTypeIndex = le.ReadInt16(),
            };
            if (entry.ClassId == 114)
            {
                entry.ScriptId = le.ReadBytes(16);
            }
            entry.OldTypeHash = le.ReadBytes(16);
            types.Add(entry);
        }

        int objectCount = le.ReadInt32();
        if (objectCount < 0 || objectCount > 2_000_000)
        {
            throw new InvalidDataException(
                $"implausible objectCount {objectCount} at pos {le.Position} " +
                $"(typeCount={header.TypeCount}, typeTableStart={header.TypeTableStart}, " +
                $"version={header.Version}, fileSize={header.FileSize}, dataOffset={header.DataOffset})");
        }

        le.Align4();

        var objects = new List<ObjectEntry>(objectCount);
        for (int i = 0; i < objectCount; i++)
        {
            objects.Add(new ObjectEntry
            {
                PathId = le.ReadInt64(),
                ByteOffset = le.ReadUInt32(),
                ByteSize = le.ReadUInt32(),
                TypeId = le.ReadInt32(),
            });
        }

        return new SerializedFile(data, header, types, objects);
    }

    /// <summary>
    /// Get the absolute byte offset in the file for an object's data.
    /// </summary>
    public long GetObjectOffset(ObjectEntry obj) => Header.DataOffset + obj.ByteOffset;

    /// <summary>
    /// Get the raw bytes of an object's data region.
    /// </summary>
    public ReadOnlySpan<byte> GetObjectData(ObjectEntry obj)
    {
        long start = GetObjectOffset(obj);
        return new ReadOnlySpan<byte>(RawBytes, (int)start, (int)obj.ByteSize);
    }

    /// <summary>
    /// Find all objects of a given Unity classId (e.g. 28 = Texture2D).
    /// </summary>
    public IEnumerable<(ObjectEntry Object, int ClassId)> EnumerateByClassId(int classId)
    {
        foreach (var obj in Objects)
        {
            if (obj.TypeId >= 0 && obj.TypeId < Types.Count && Types[obj.TypeId].ClassId == classId)
                yield return (obj, classId);
        }
    }
}

public sealed class SerializedFileHeader
{
    public uint MetadataSize { get; private set; }
    public uint FileSize { get; private set; }
    public uint Version { get; private set; }
    public uint DataOffset { get; private set; }
    public byte Endianness { get; private set; }
    public string UnityVersion { get; private set; } = "";
    public int TargetPlatform { get; private set; }
    public bool EnableTypeTree { get; private set; }
    public int TypeCount { get; private set; }
    public int TypeTableStart { get; private set; }

    public static SerializedFileHeader Read(byte[] data)
    {
        var h = new SerializedFileHeader();

        // First four fields are unconditionally big-endian (docs/14 §3).
        var be = new BigEndianReader(data, 0);
        h.MetadataSize = be.ReadUInt32();
        h.FileSize = be.ReadUInt32();
        h.Version = be.ReadUInt32();
        h.DataOffset = be.ReadUInt32();

        h.Endianness = data[be.Position];
        be.Position += 4; // endianness + 3 reserved bytes

        // Unity version is a null-terminated ASCII string (variable length)
        int versionStart = be.Position;
        while (be.Position < data.Length && data[be.Position] != 0)
            be.Position++;
        h.UnityVersion = System.Text.Encoding.ASCII.GetString(data, versionStart, be.Position - versionStart);
        be.Position++; // skip NUL

        // Remaining header fields are little-endian (match file endianness, which is 0=LE for all corpus files)
        h.TargetPlatform = BitConverter.ToInt32(data, be.Position);
        be.Position += 4;

        h.EnableTypeTree = data[be.Position] != 0;
        be.Position += 1; // just the bool byte — no padding before TypeCount

        h.TypeCount = BitConverter.ToInt32(data, be.Position);
        be.Position += 4;

        h.TypeTableStart = be.Position;
        return h;
    }
}

public sealed class TypeEntry
{
    public int ClassId { get; init; }
    public bool IsStrippedType { get; init; }
    public short ScriptTypeIndex { get; init; }
    public byte[]? ScriptId { get; set; }
    public byte[] OldTypeHash { get; set; } = Array.Empty<byte>();
}

public sealed class ObjectEntry
{
    public long PathId { get; init; }
    public uint ByteOffset { get; init; }
    public uint ByteSize { get; init; }
    public int TypeId { get; init; }
}
