// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
namespace Periapsis.Data.Scene;

/// <summary>
/// Facility type: assembly building or spaceplane hangar.
/// </summary>
public enum EditorFacility
{
    VAB,  // Vehicle Assembly Building
    SPH,  // Spaceplane Hangar
}

/// <summary>
/// Resolves an editor facility + tier combination to the interior scene file and root transform,
/// then extracts the interior geometry with the crew subtree and other non-building elements
/// excluded (docs/038a block 2).
///
/// <para>The six interior scenes are identified by their scene-file names in docs/14 §6.1.
/// This catalogue maps the scene file to its facility+tier combination. The tier mapping
/// is derived empirically by building each scene and examining its content; the names
/// (VABlvl2 vs VAB_lev1_interior) are inconsistent with tier numbering, so we follow
/// the interior root node name rather than inferring from file/folder names.</para>
/// </summary>
public sealed class EditorInteriorCatalogue
{
    /// <summary>
    /// Scene-file → (facility, tier) mapping. Derived from docs/14 §6.1 with facility+tier
    /// assignment from interior root names and measured geometry (docs/038a block 4).
    /// </summary>
    private static readonly Dictionary<string, (EditorFacility Facility, int Tier)> SceneFileMapping = new()
    {
        // SPH (Spaceplane Hangar) scenes
        { "level12", (EditorFacility.SPH, 1) },  // SPHlvl1.unity / SPH-1_Interior
        { "level13", (EditorFacility.SPH, 2) },  // SPHlvl2.unity / SPH-2_Interior
        { "level14", (EditorFacility.SPH, 3) },  // SPHmodern.unity / SPHmodern_Interior

        // VAB (Vehicle Assembly Building) scenes
        { "level15", (EditorFacility.VAB, 1) },  // VABlvl2.unity / VAB_lev1_interior
        { "level16", (EditorFacility.VAB, 2) },  // VABlvl3.unity / vab_interior_lev3
        { "level17", (EditorFacility.VAB, 3) },  // VABmodern.unity / VABmodern_Interior
    };

    /// <summary>
    /// Root GameObject names for each scene's interior geometry.
    /// These are the scene roots that contain the building geometry (excluding crew, baked lights, sphere, etc).
    /// </summary>
    private static readonly Dictionary<string, string> InteriorRootNames = new()
    {
        { "level12", "SPHlvl1" },
        { "level13", "SPHlvl2" },
        { "level14", "SPHmodern" },
        { "level15", "VABlvl2" },
        { "level16", "VABlvl3" },
        { "level17", "VABmodern" },
    };

    /// <summary>
    /// GameObject names to exclude from extraction (applied before descending into them).
    /// These are non-building elements present in the scene files:
    /// - Crew: animated ground-staff rigs (~5,400 nodes of SkinnedMeshRenderer per scene)
    /// - Baked lights: static lightmap data (out of scope)
    /// - Shadow/bounds planes and stray roots (scene scaffolding)
    /// </summary>
    private static readonly HashSet<string> ExcludedNames = new(StringComparer.Ordinal)
    {
        // Crew subtrees (~5,400 nodes of SkinnedMeshRenderer rigs, out of scope)
        "SPHCrew",
        "VABCrew",

        // NOTE: the baked-light groups (Bakelights / VAB_Interior_BakeLights / Lighting_Baked) are
        // NO LONGER excluded. They were dropped while light parameters were invented placeholders,
        // on the reasoning that they only supplement a lightmap this project does not load. But with
        // Light (classId 108) decoded, they ARE the interiors' illumination — 386 of level16's
        // lights live in that group — and without them a room lit only by the handful of "realtime"
        // lights stays dark, which is what sent the first attempt looking for a global light.
        // They carry no geometry, so the cost is Light components, not renderers.

        // Lens-flare billboards: flat quads carrying an additive glow sprite that the original
        // draws on top of a lit scene. They hold a MeshFilter and NO Light component (measured:
        // 12 of 12 under SpotlightFlares, 1 of 1 under lamp_flare1), so they are not lights and
        // dropping them costs no illumination — drawn with an opaque shader they render as black
        // octagons hanging in mid-air, which is worse than not drawing them at all.
        //
        // NOT excluded, and deliberately so: level16's "FloosLights" holds 13
        // model_vab_interior_lights_flood_single nodes, which are the physical floodlight housings
        // — real building geometry, not sprites.
        "SpotlightFlares",
        "lamp_flare1",

        // Scene utility objects
        "ShadowPlane",
        "EditorBounds",
        "Sphere",  // Stray empty root in five of the six scenes
    };

    /// <summary>The scene file (bare name, <c>level12</c>...) of a facility's interior at a tier, or null when there is none (plan 546: the ambient crew is read from the same scene).</summary>
    public static string? SceneFileName(EditorFacility facility, int tier)
    {
        foreach (var (file, (fac, tierNum)) in SceneFileMapping)
        {
            if (fac == facility && tierNum == tier)
                return file;
        }
        return null;
    }

    /// <summary>The name of the scene's root object (the interior's root), or null for an unknown scene file.</summary>
    public static string? InteriorRootName(string sceneFile) => InteriorRootNames.TryGetValue(sceneFile, out var name) ? name : null;

    /// <summary>
    /// Resolve a facility + tier combination to the interior scene file and extract its geometry.
    /// Returns the extracted FacilityModelResult with crew subtree and other non-geometry elements excluded.
    /// </summary>
    /// <param name="dataDirectory">The KSP_x64_Data directory.</param>
    /// <param name="facility">The facility type (VAB or SPH).</param>
    /// <param name="tier">The facility tier (1, 2, or 3).</param>
    /// <returns>The extracted interior geometry, or an empty result if the combination is not found.</returns>
    public static FacilityModelResult ExtractInterior(
        string dataDirectory,
        EditorFacility facility,
        int tier)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);

        // Find the scene file for this facility+tier.
        string? sceneFile = null;
        foreach (var (file, (fac, tierNum)) in SceneFileMapping)
        {
            if (fac == facility && tierNum == tier)
            {
                sceneFile = file;
                break;
            }
        }

        if (sceneFile == null)
            return new FacilityModelResult();

        // Open the scene file (bare filename without extension, like level12, level13, etc).
        var sceneFilePath = Path.Combine(dataDirectory, sceneFile);
        if (!File.Exists(sceneFilePath))
            return new FacilityModelResult();

        var sf = SerializedFile.Open(sceneFilePath);
        var hierarchy = SceneHierarchy.Build(sf);
        var workspace = new AssetWorkspace(dataDirectory);

        // Find the interior root transform by name.
        var interiorRootName = InteriorRootNames[sceneFile];
        long? rootTransformPathId = null;

        foreach (var (transformPathId, transform) in hierarchy.TransformsByPathId)
        {
            // Only look at root transforms (father == {0,0}).
            if (transform.Father.FileId != 0 || transform.Father.PathId != 0)
                continue;

            var go = hierarchy.GameObjectsByPathId.TryGetValue(transform.GameObject.PathId, out var g) ? g : null;
            if (go?.Name == interiorRootName)
            {
                rootTransformPathId = transformPathId;
                break;
            }
        }

        if (rootTransformPathId == null)
            return new FacilityModelResult();

        // Create an extractor and extract with exclusions applied.
        // Plan 546: the scene's legacy animations (the tier-3 interiors' truck loops and elevators) play.
        var extractor = new FacilityModelExtractor(dataDirectory, sceneFilePath, sf, workspace) { IncludeAnimation = true };
        var result = extractor.ExtractFromTransform(rootTransformPathId.Value, shouldExcludeSubtree: (name) =>
            ExcludedNames.Contains(name));

        return new FacilityModelResult
        {
            RootNode = result.RootNode,
            MeshFilterCount = result.MeshFilterCount,
            InternalCount = result.InternalCount,
            ExternalCount = result.ExternalCount,
            NullCount = result.NullCount,
            DanglingCount = result.DanglingCount,
            DistinctMeshNames = result.DistinctMeshNames,
            MeshesByPathId = result.MeshesByPathId,
            MaterialsByGoName = result.MaterialsByGoName,
            TextureReferences = result.TextureReferences,
            BuildVolume = ReadBuildVolume(sf, hierarchy),
        };
    }

    /// <summary>
    /// Read the editor build volume from the scene's <c>EditorBounds</c> node.
    ///
    /// <para><b>Provenance.</b> <c>EditorBounds</c> carries one 164-byte <c>MonoBehaviour</c> in all
    /// six interiors. Past the standard MonoBehaviour header (GameObject PPtr, enabled + align,
    /// MonoScript PPtr, an empty name string) the payload opens with two <c>Vector3</c>s. They are a
    /// centre and its HALF-EXTENTS, established by an invariant that only that reading produces:
    /// <c>centre.y == extent.y</c> in <b>6 of 6</b> scenes, which puts the volume's floor exactly at
    /// <c>y = 0</c> — the same plane the floor raycast finds. Read as full sizes the bottoms would be
    /// 4, 5.5, 8, 16, 20.75 and 19.5, a set with no pattern and no relation to the floor.</para>
    ///
    /// <para>The volumes that come out are the expected shapes: the hangar's is wide and low
    /// (25 x 16 x 35 at tier 1), the assembly building's tall and narrow (32 x 64 x 26), and both
    /// grow with tier.</para>
    /// </summary>
    private static BuildVolume? ReadBuildVolume(SerializedFile sf, SceneHierarchy hierarchy)
    {
        foreach (var (goPathId, go) in hierarchy.FindGameObjectsByName(n => n == "EditorBounds"))
        {
            foreach (var (fileId, componentPathId) in go.Components)
            {
                if (fileId != 0 || componentPathId == 0) continue;

                ObjectEntry? entry = null;
                foreach (var o in sf.Objects)
                {
                    if (o.PathId != componentPathId) continue;
                    entry = o;
                    break;
                }
                if (entry == null) continue;
                if (entry.TypeId < 0 || entry.TypeId >= sf.Types.Count) continue;
                if (sf.Types[entry.TypeId].ClassId != 114) continue;

                var bytes = sf.ReadObjectBytes(entry);
                if (bytes.Length < 56) continue;

                return new BuildVolume
                {
                    CentreX = BitConverter.ToSingle(bytes, 32),
                    CentreY = BitConverter.ToSingle(bytes, 36),
                    CentreZ = BitConverter.ToSingle(bytes, 40),
                    ExtentX = BitConverter.ToSingle(bytes, 44),
                    ExtentY = BitConverter.ToSingle(bytes, 48),
                    ExtentZ = BitConverter.ToSingle(bytes, 52),
                };
            }
        }

        return null;
    }
}
