// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the wavelength colour off each atmosphere shell component (docs/16 §9.1, §9.3, plan 240).
/// </summary>
/// <remarks>
/// <para>
/// A shell is a <c>MonoBehaviour</c> of scriptId <c>6BC69BCE55E9D444B0588E4B1BF2B148</c>, a child of the
/// scaled-space body root. Its owning GameObject is the shell (<c>"Atmosphere"</c>), and the body is that
/// GameObject's parent. The body is therefore named by data, not by a table in this file.
/// </para>
/// <para>
/// The <c>Color</c> sits at <c>customDataStart+48</c> (R, G, B, A as float32). Its channels are per-channel
/// wavelengths in micrometres <c>[P]</c> (docs/16 §9.3). Kerbin's triple is stored as zero, and the caller
/// decides what to do with that (plan 240 gives it a project-chosen fallback).
/// </para>
/// <para>
/// Derived from the bytes of the shipped asset files only. No loader, decompiled or otherwise, was consulted.
/// </para>
/// </remarks>
public static class AtmosphereVisualReader
{
    /// <summary>ScriptId of the atmosphere shell <c>MonoBehaviour</c> (docs/16 §9.1).</summary>
    public static readonly byte[] ShellScriptId = CelestialBodyReader.ParseHex("6BC69BCE55E9D444B0588E4B1BF2B148");

    /// <summary>Offset of the wavelength <c>Color</c> from <c>customDataStart</c> (docs/16 §9.3).</summary>
    private const int WavelengthColourOffset = 48;

    /// <summary>
    /// Reads every atmosphere shell in <paramref name="sf"/>. A shell whose owning body cannot be resolved still
    /// appears, with a <c>null</c> <see cref="AtmosphereShellVisual.BodyName"/>, so the count is the corpus count.
    /// </summary>
    public static IReadOnlyList<AtmosphereShellVisual> ReadShells(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var hierarchy = SceneHierarchy.Build(sf);
        var results = new List<AtmosphereShellVisual>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, ShellScriptId))
                continue;

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;
            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                continue;

            long customDataStart = mbBase.Value.CustomDataStart;
            if (customDataStart + WavelengthColourOffset + 16 > objEnd)
                continue;

            long at = customDataStart + WavelengthColourOffset;
            results.Add(new AtmosphereShellVisual(
                ResolveBodyName(hierarchy, obj.PathId),
                BitConverter.ToSingle(sf.RawBytes, (int)at + 0),
                BitConverter.ToSingle(sf.RawBytes, (int)at + 4),
                BitConverter.ToSingle(sf.RawBytes, (int)at + 8)));
        }

        return results;
    }

    /// <summary>
    /// The shell's GameObject is the body's child, so the body is the name of that GameObject's parent.
    /// Returns <c>null</c> when any link of that chain is missing.
    /// </summary>
    private static string? ResolveBodyName(SceneHierarchy hierarchy, long shellComponentPathId)
    {
        if (hierarchy.GetGameObjectPathIdOfComponent(shellComponentPathId) is not long shellGoPathId)
            return null;

        var shellTransform = hierarchy.GetTransformOfGameObject(shellGoPathId);
        if (shellTransform is null)
            return null;

        var father = shellTransform.Father;
        if (father.FileId != 0 || father.PathId == 0)
            return null;
        if (!hierarchy.TransformsByPathId.TryGetValue(father.PathId, out var parentTransform))
            return null;

        var parentGo = parentTransform.GameObject;
        if (parentGo.FileId != 0 || !hierarchy.GameObjectsByPathId.TryGetValue(parentGo.PathId, out var body))
            return null;

        return body.Name;
    }
}

/// <summary>
/// One atmosphere shell as read from the install: the owning body's name and the decoded wavelength triple, in
/// micrometres (docs/16 §9.3). A zero triple is stored as zero and is not reinterpreted here.
/// </summary>
/// <param name="BodyName">Name of the body whose scaled-space root holds the shell (a data literal), or <c>null</c>.</param>
/// <param name="WavelengthRMicrometres">Red-channel wavelength, µm, as stored.</param>
/// <param name="WavelengthGMicrometres">Green-channel wavelength, µm, as stored.</param>
/// <param name="WavelengthBMicrometres">Blue-channel wavelength, µm, as stored.</param>
public readonly record struct AtmosphereShellVisual(
    string? BodyName,
    float WavelengthRMicrometres,
    float WavelengthGMicrometres,
    float WavelengthBMicrometres)
{
    /// <summary>True when all three channels are zero as stored (within 1e-6 µm).</summary>
    public bool IsZeroTriple =>
        Math.Abs(WavelengthRMicrometres) < 1e-6f &&
        Math.Abs(WavelengthGMicrometres) < 1e-6f &&
        Math.Abs(WavelengthBMicrometres) < 1e-6f;
}
