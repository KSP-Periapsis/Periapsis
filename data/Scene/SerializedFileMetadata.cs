// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// A script type entry from the metadata tail (docs/14 §7.17.1).
/// </summary>
public sealed class ScriptTypeEntry
{
    public int LocalSerializedFileIndex { get; init; }
    public long LocalIdentifierInFile { get; init; }
}

/// <summary>
/// An external file reference from the metadata tail (docs/14 §7.17.1).
/// Resolved 1-based by <c>AssetWorkspace</c>: <c>m_FileID == N ≥ 1</c> → <c>Externals[N − 1]</c>.
/// </summary>
public sealed class ExternalEntry
{
    /// <summary>Leading empty C string (docs/14 §7.17.1 — always empty in the corpus).</summary>
    public string TempEmpty { get; init; } = "";

    /// <summary>16-byte GUID. All-zero for ordinary targets; nonzero for the two Unity builtins.</summary>
    public byte[] Guid { get; init; } = Array.Empty<byte>();

    /// <summary>External type (docs/14 §7.17.1 — always 0 in the corpus).</summary>
    public int Type { get; init; }

    /// <summary>
    /// Path name of the target file (e.g. "sharedassets0.assets", "Library/unity default resources").
    /// Resolution goes through <c>pathName</c>, never through <c>guid</c> — 18 of 20 distinct
    /// <c>pathName</c>s have all-zero GUIDs (docs/14 §7.17.3).
    /// </summary>
    public string PathName { get; init; } = "";
}

/// <summary>
/// The metadata tail of a Unity SerializedFile (docs/14 §7.17.1). Parsed after the object table;
/// contains the scriptTypes array, externals table, ref-type array, and trailing userInformation string.
/// </summary>
public sealed class MetadataTail
{
    public IReadOnlyList<ScriptTypeEntry> ScriptTypes { get; init; } = Array.Empty<ScriptTypeEntry>();
    public IReadOnlyList<ExternalEntry> Externals { get; init; } = Array.Empty<ExternalEntry>();

    /// <summary>
    /// Count of ref-type entries. 0 in 39 of 39 corpus files — the per-entry layout is unexercised
    /// and marked [H] in the spec. The parser reads the count and skips the array.
    /// </summary>
    public int RefTypeCount { get; init; }

    /// <summary>Trailing C string (docs/14 §7.17.1).</summary>
    public string UserInformation { get; init; } = "";

    /// <summary>
    /// Absolute byte position where the metadata region ends. Must equal <c>20 + metadataSize</c>,
    /// not <c>16 + metadataSize</c> and not <c>dataOffset</c> (docs/14 §7.17.1).
    /// </summary>
    public long EndPos { get; init; }
}

/// <summary>
/// Parser for the metadata tail of a Unity SerializedFile (docs/14 §7.17.1).
/// </summary>
internal static class MetadataTailParser
{
    /// <summary>
    /// Parse the metadata tail starting at <paramref name="position"/> (the byte immediately after
    /// the object table). Returns the tail and advances no further than <c>20 + metadataSize</c>.
    /// </summary>
    public static MetadataTail Parse(byte[] data, int position, uint metadataSize)
    {
        var le = new LittleEndianReader(data, position);

        // scriptTypes array
        int scriptTypeCount = le.ReadInt32();
        if (scriptTypeCount < 0 || scriptTypeCount > 1_000_000)
            throw new InvalidDataException($"implausible scriptTypeCount {scriptTypeCount} at pos {le.Position}");

        var scriptTypes = new List<ScriptTypeEntry>(scriptTypeCount);
        for (int i = 0; i < scriptTypeCount; i++)
        {
            scriptTypes.Add(new ScriptTypeEntry
            {
                LocalSerializedFileIndex = le.ReadInt32(),
                // align to 4 — a no-op at this stride (4 + 8 = 12, already 4-aligned after the int64),
                // but retained per docs/14 §7.17.1 which keeps it deliberately.
                LocalIdentifierInFile = le.ReadInt64(),
            });
        }

        // externals array
        int externalsCount = le.ReadInt32();
        if (externalsCount < 0 || externalsCount > 1_000_000)
            throw new InvalidDataException($"implausible externalsCount {externalsCount} at pos {le.Position}");

        var externals = new List<ExternalEntry>(externalsCount);
        for (int i = 0; i < externalsCount; i++)
        {
            externals.Add(new ExternalEntry
            {
                TempEmpty = le.ReadCString(),
                Guid = le.ReadBytes(16),
                Type = le.ReadInt32(),
                PathName = le.ReadCString(),
            });
        }

        // ref-type array — count only; per-entry layout is [H] (unexercised, 0 in 39 of 39).
        int refTypeCount = le.ReadInt32();
        if (refTypeCount < 0 || refTypeCount > 1_000_000)
            throw new InvalidDataException($"implausible refTypeCount {refTypeCount} at pos {le.Position}");

        // refTypeCount is 0 in the entire corpus — skip the array (which is empty).
        // If a future file has refTypeCount > 0, the per-entry layout needs to be determined.

        // trailing userInformation C string
        string userInformation = le.ReadCString();

        // Landing oracle: the metadata region ends at 20 + metadataSize (docs/14 §7.17.1).
        // Not 16 + metadataSize, not dataOffset. The base was derived by a constant 4-byte
        // overshoot across all 39 corpus files.
        long expectedEnd = 20L + metadataSize;
        long actualEnd = le.Position;
        if (actualEnd != expectedEnd)
        {
            throw new InvalidDataException(
                $"metadata tail landing mismatch: parser at {actualEnd}, expected {expectedEnd} " +
                $"(20 + metadataSize={metadataSize}). " +
                $"dataOffset would give a different value — the base is 20, not 16.");
        }

        return new MetadataTail
        {
            ScriptTypes = scriptTypes,
            Externals = externals,
            RefTypeCount = refTypeCount,
            UserInformation = userInformation,
            EndPos = actualEnd,
        };
    }
}
