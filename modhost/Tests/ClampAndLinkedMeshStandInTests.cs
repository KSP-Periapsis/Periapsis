// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using CompoundParts;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1836: the part-load null references of ReStock's launch clamp and linked mesh. The clamp finds its tower transforms in OnLoad only outside a game
/// scene (the loading scene builds the prefab, the instance then takes the prefab's references); the linked mesh's line was never set by the stand-in.
/// </summary>
[Collection("NativeWorld")]
public sealed class ClampAndLinkedMeshStandInTests
{
    /// <summary>A clamp module shaped as ReStock's: its tower transform is found by name in OnLoad when no game scene is loaded.</summary>
    public sealed class ClampLikeModule : LaunchClamp
    {
        public Transform? towerStretch;

        /// <summary>What each OnLoad saw: the game flag and the tower transform (prefab first, then the flight instance).</summary>
        public static readonly List<(bool IsGame, Transform? Stretch)> Loads = new();

        public override void OnLoad(ConfigNode node)
        {
            if (!HighLogic.LoadedSceneIsGame)
                towerStretch = part.FindModelTransform(trf_towerStretch_name);
            Loads.Add((HighLogic.LoadedSceneIsGame, towerStretch));
            base.OnLoad(node);
        }
    }

    private const string ClampText = """
        PART
        {
            name = tm_clamp
            title = Test clamp
            MODULE
            {
                name = LaunchClamp
                trf_towerStretch_name = obj_stretch
            }
        }
        """;

    private const string LinkText = """
        PART
        {
            name = tm_link
            title = Test link
            MODULE
            {
                name = CModuleLinkedMesh
                lineObjName = line
            }
        }
        """;

    [Fact]
    public void Launch_clamp_tower_is_found_by_the_prefab_load_and_the_flight_instance_keeps_its_own_copy()
    {
        var world = new NativeWorld(null, null, null);
        world.Mirror(new VesselView("Home", true, 70000, Vessel.Situations.PRELAUNCH, 70, 0, 0, "LaunchPad", ""));
        ClampLikeModule.Loads.Clear();
        var part = PartCatalogue.FromText(ClampText).ByName["tm_clamp"];
        var host = NativePartHost.Create(world, part, n => n == "LaunchClamp" ? typeof(ClampLikeModule) : null, 7,
            Array.Empty<(string Clip, double Seconds)>(), PartModule.StartState.PreLaunch, null, null, Model("clamp", "obj_stretch", "obj_girder"));

        // The prefab loads in the loading scene (not a game scene), so its OnLoad finds the tower; the instance loads in the flight and gets the
        // prefab's field copied over, which must be the instance's own object, not the prefab's.
        Assert.Equal(2, ClampLikeModule.Loads.Count);
        Assert.False(ClampLikeModule.Loads[0].IsGame);
        Assert.NotNull(ClampLikeModule.Loads[0].Stretch);
        Assert.True(ClampLikeModule.Loads[1].IsGame);

        var prefab = host.Part.partInfo.partPrefab;
        var tower = ((ClampLikeModule)host.Modules[0].Module).towerStretch;
        Assert.NotNull(tower);
        Assert.Equal("obj_stretch", tower.name);
        Assert.True(tower.IsChildOf(host.Part.transform));
        Assert.False(tower.IsChildOf(prefab.transform));
        Assert.True(HighLogic.LoadedSceneIsGame); // the prefab's load restores the flight's flag
    }

    [Fact]
    public void Linked_mesh_stand_in_sets_its_line_from_the_config_name_on_load()
    {
        var world = new NativeWorld(null, null, null);
        world.Mirror(new VesselView("Home", true, 70000, Vessel.Situations.PRELAUNCH, 70, 0, 0, "LaunchPad", ""));
        var part = PartCatalogue.FromText(LinkText).ByName["tm_link"];
        var host = NativePartHost.Create(world, part, n => n == "CModuleLinkedMesh" ? typeof(CModuleLinkedMesh) : null, 8,
            Array.Empty<(string Clip, double Seconds)>(), PartModule.StartState.Editor, null, null, Model("link", "line", "anchor"));

        var link = (CModuleLinkedMesh)host.Modules[0].Module;
        Assert.NotNull(link.line);
        Assert.Equal("line", link.line.name);
        Assert.True(link.line.IsChildOf(host.Part.transform));
    }

    /// <summary>A model: one root object with the named children, as the .mu reader builds it (a part's model is these objects under its root).</summary>
    private static List<ObjectNode> Model(string root, params string[] children)
    {
        var nodes = children.Select(c => new ObjectNode(c, new float[3], new float[] { 0, 0, 0, 1 }, new float[] { 1, 1, 1 }, Array.Empty<MeshData>(), Array.Empty<ObjectNode>())).ToList();
        return new List<ObjectNode> { new ObjectNode(root, new float[3], new float[] { 0, 0, 0, 1 }, new float[] { 1, 1, 1 }, Array.Empty<MeshData>(), nodes) };
    }
}
