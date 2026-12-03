// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// The terrain stand-ins a planet-pack mod reads: the quality presets (<c>PQSCache.PresetList</c>, read from the install's settings file), the map
/// camera's zoom limit and its target list, the atmosphere component's planet, and the terrain quality setting. Each test names the member it checks.
/// </summary>
[Collection("NativeWorld")]
public sealed class TerrainStandInTests
{
    /// <summary>The TERRAIN node's shape in the install's settings file (three qualities; the values are the fixture's own).</summary>
    private const string SettingsText = """
        SETTINGS_FILE_VERSION = 1.3.0
        TERRAIN
        {
            preset = Default
            version = 1.12.5
            PRESET
            {
                name = Low
                PLANET
                {
                    name = Kerbin
                    minDistance = 4
                    minSubdivision = 1
                    maxSubdivision = 8
                }
                PLANET
                {
                    name = Mun
                    minDistance = 2.5
                    minSubdivision = 0
                    maxSubdivision = 6
                }
            }
            PRESET
            {
                name = Default
                PLANET
                {
                    name = Kerbin
                    minDistance = 4
                    minSubdivision = 1
                    maxSubdivision = 9
                }
            }
            PRESET
            {
                name = High
                PLANET
                {
                    name = Kerbin
                    minDistance = 4
                    minSubdivision = 2
                    maxSubdivision = 10
                }
            }
        }
        """;

    [Fact]
    public void Preset_list_reads_the_terrain_node_in_order()
    {
        var list = PQSCache.ReadPresetList(ConfigNode.Parse(SettingsText));

        // Plan 2056: the host reports the highest preset (the one its own terrain is drawn at); the install's selection is kept beside it.
        Assert.Equal("High", list.preset);
        Assert.Equal("Default", list.InstallPreset);
        Assert.Equal(new[] { "Low", "Default", "High" }, list.presets.Select(p => p.name).ToArray());
        var low = list.presets[0].spherePresets;
        Assert.Equal(2, low.Count);
        Assert.Equal("Kerbin", low[0].name);
        Assert.Equal(4.0, low[0].minDistance, 9);
        Assert.Equal(1, low[0].minSubdivision);
        Assert.Equal(8, low[0].maxSubdivision);
        Assert.Equal(2.5, low[1].minDistance, 9);
        Assert.Equal(0, low[1].minSubdivision);
        Assert.Equal(10, list.presets[2].spherePresets[0].maxSubdivision);
    }

    [Fact]
    public void Preset_list_is_empty_without_a_terrain_node_or_an_install_root()
    {
        var none = PQSCache.ReadPresetList(ConfigNode.Parse("SETTINGS_FILE_VERSION = 1.3.0\n"));
        Assert.Equal("", none.preset);
        Assert.Empty(none.presets);

        Assert.Empty(PQSCache.ReadPresetList(string.Empty).presets);
        // A folder without a settings file: the file is missing, so nothing is read and nothing is created.
        var folder = Path.Combine("no-such-install-1819", Guid.NewGuid().ToString("N"));
        Assert.Empty(PQSCache.ReadPresetList(folder).presets);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Atmosphere_component_has_an_instance_planet_that_starts_unassigned()
    {
        var field = typeof(AtmosphereFromGround).GetField("planet");
        Assert.NotNull(field);
        Assert.False(field.IsStatic);
        Assert.Equal(typeof(CelestialBody), field.FieldType);
        var component = new GameObject("atmosphere").AddComponent<AtmosphereFromGround>();
        Assert.Null(component.planet);
    }

    [Fact]
    public void Planetarium_camera_has_an_instance_zoom_limit_defaulting_to_ten()
    {
        var field = typeof(PlanetariumCamera).GetField("minDistance");
        Assert.NotNull(field);
        Assert.False(field.IsStatic);
        Assert.Equal(typeof(float), field.FieldType);
        var camera = new GameObject("map camera").AddComponent<PlanetariumCamera>();
        Assert.Equal(10f, camera.minDistance);
        camera.minDistance = 25f; // a plain field: a mod's write is kept
        Assert.Equal(25f, camera.minDistance);
    }

    [Fact]
    public void Planetarium_camera_has_an_empty_target_list_and_its_own_transform()
    {
        var field = typeof(PlanetariumCamera).GetField("targets");
        Assert.NotNull(field);
        Assert.False(field.IsStatic);
        Assert.Equal(typeof(List<MapObject>), field.FieldType);
        // Plan 2001: the camera's list is filled from the sim's bodies when it is made, and the NativeWorld collection shares one world, so bodies
        // that an earlier test mirrored into it (the editor's, the Kopernicus tests') would be listed here. This camera is made with none: the list is
        // swapped for an empty one for the make, and put back when the test ends.
        var flight = FlightGlobals.fetch;
        var savedBodies = flight.bodies;
        PlanetariumCamera camera;
        try
        {
            flight.bodies = new List<CelestialBody>();
            camera = new GameObject("map camera").AddComponent<PlanetariumCamera>();
        }
        finally
        {
            flight.bodies = savedBodies;
        }
        Assert.Empty(camera.targets);
        camera.targets.Add(new GameObject("target").AddComponent<MapObject>()); // a mod's Find and Where work on the list as on the original's
        Assert.Single(camera.targets);
        Assert.NotNull(camera.GetCameraTransform());
        Assert.Same(camera.GetCameraTransform(), camera.GetCameraTransform()); // one object, made on first use (plan 1842)
    }

    [Fact]
    public void Terrain_quality_setting_is_a_static_int_matching_the_install()
    {
        var field = typeof(GameSettings).GetField("TERRAIN_SHADER_QUALITY");
        Assert.NotNull(field);
        Assert.True(field.IsStatic);
        Assert.Equal(typeof(int), field.FieldType);
        Assert.Equal(0, GameSettings.TERRAIN_SHADER_QUALITY); // the install's settings.cfg value
    }

    [Fact]
    public void Map_view_open_state_can_be_set_by_a_mod_and_reads_the_heads_state()
    {
        var property = typeof(MapView).GetProperty("MapIsEnabled");
        Assert.NotNull(property);
        var setter = property.SetMethod;
        Assert.NotNull(setter);
        Assert.True(setter.IsStatic);
        bool before = MapView.MapIsEnabled;
        MapView.MapIsEnabled = !before; // a mod's write is accepted and changes nothing
        Assert.Equal(before, MapView.MapIsEnabled);
    }

    [Fact]
    public void Components_in_children_fill_a_callers_list_after_clearing_it()
    {
        var host = new GameObject("host");
        host.AddComponent<PlanetariumCamera>();
        var stale = new GameObject("stale").AddComponent<PlanetariumCamera>();
        var found = new List<PlanetariumCamera> { stale, stale }; // a stale list is cleared, not appended to
        host.transform.GetComponentsInChildren(true, found);
        Assert.Single(found);
        host.transform.GetComponentsInChildren(true, found);
        Assert.Single(found);
    }

    [Fact]
    public void Discoverable_objects_scenario_type_loads_and_no_proto_scenario_is_removed()
    {
        Assert.True(typeof(ScenarioModule).IsAssignableFrom(typeof(ScenarioDiscoverableObjects)));
        var game = new global::Game();
        Assert.False(game.RemoveProtoScenarioModule(typeof(ScenarioDiscoverableObjects)));
    }

    [Fact]
    public void Space_centre_has_no_instance_here_and_its_transform_is_null()
    {
        Assert.True(typeof(MonoBehaviour).IsAssignableFrom(typeof(SpaceCenter)));
        var instance = typeof(SpaceCenter).GetField("Instance"); // a static field, read off the type by a mod
        Assert.NotNull(instance);
        Assert.True(instance.IsStatic);
        Assert.Null(SpaceCenter.Instance);
        Assert.Null(new GameObject("centre").AddComponent<SpaceCenter>().SpaceCenterTransform);
    }

    [Fact]
    public void Save_settings_exists_and_writes_nothing_here()
    {
        var method = typeof(GameSettings).GetMethod("SaveSettings", Type.EmptyTypes);
        Assert.NotNull(method);
        Assert.True(method.IsStatic);
        Assert.Equal(typeof(void), method.ReturnType);
        GameSettings.SaveSettings(); // no file is named or written; the call returns
    }

    [Fact]
    public void Sphere_preset_constructor_keeps_its_four_values()
    {
        var sphere = new PQSCache.PQSSpherePreset("Duna", 3.5, 1, 7);
        Assert.Equal("Duna", sphere.name);
        Assert.Equal(3.5, sphere.minDistance, 9);
        Assert.Equal(1, sphere.minSubdivision);
        Assert.Equal(7, sphere.maxSubdivision);
    }
}
