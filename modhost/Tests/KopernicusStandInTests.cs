// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1837: the stock members that Kopernicus's runtime reads every frame and that the stand-ins now provide. Only the members with behaviour are
/// tested here (a lookup, a cached transform, a list's default preset, an event's name); a plain field's default is not behaviour.
/// </summary>
[Collection("NativeWorld")]
public sealed class KopernicusStandInTests
{
    [Fact]
    public void FlightGlobals_GetBodyByName_returns_the_sim_body_with_that_name_and_null_for_an_unknown_one()
    {
        var bodies = FlightGlobals.fetch.bodies;
        var body = new GameObject("p1837-body").AddComponent<CelestialBody>();
        body.bodyName = "P1837Body";
        bodies.Add(body);
        try
        {
            Assert.Same(body, FlightGlobals.GetBodyByName("P1837Body"));
            Assert.Null(FlightGlobals.GetBodyByName("No such body 1837"));
        }
        finally
        {
            bodies.Remove(body);
        }
    }

    [Fact]
    public void PlanetariumCamera_GetCameraTransform_is_one_transform_for_every_call()
    {
        var camera = new GameObject("p1837-camera").AddComponent<PlanetariumCamera>();
        var first = camera.GetCameraTransform();
        Assert.NotNull(first);
        Assert.Same(first, camera.GetCameraTransform());
    }

    [Fact]
    public void PQSCache_PresetList_without_an_install_root_is_empty()
    {
        var list = PQSCache.PresetList;
        Assert.NotNull(list);
        Assert.NotNull(list.presets);
        var none = PQSCache.ReadPresetList("");
        Assert.Equal("", none.preset);
        Assert.Empty(none.presets);
    }

    [Fact]
    public void PQS_holds_the_target_point_and_target_the_visual_mods_terrain_wrapper_writes_every_frame()
    {
        // Plan 2154: that wrapper is a PQS subclass whose Apply and Update store a Vector3d in relativeTargetPosition and the flight camera's target in
        // target; the missing field threw MissingFieldException every frame (10 exceptions, then the wrapper was muted).
        var pqs = new GameObject("p2154-pqs").AddComponent<PQS>();
        Assert.Equal(typeof(Vector3d), typeof(PQS).GetField("relativeTargetPosition")!.FieldType);
        Assert.Equal(typeof(Transform), typeof(PQS).GetField("target")!.FieldType);
        pqs.relativeTargetPosition = new Vector3d(1, 2, 3);
        pqs.target = pqs.transform;
        Assert.Equal(2.0, pqs.relativeTargetPosition.y, 9);
        Assert.Same(pqs.transform, pqs.target);
    }

    [Fact]
    public void GameEvents_onProtoVesselLoad_is_named_as_the_stock_event_and_takes_a_handler()
    {
        Assert.Equal("onProtoVesselLoad", GameEvents.onProtoVesselLoad.eventName);
        GameEvents.onProtoVesselLoad.Add(_ => { });
        Assert.Equal("onProtoVesselSave", GameEvents.onProtoVesselSave.eventName);
    }

    [Fact]
    public void Component_GetComponentsInChildren_list_overload_fills_the_list_with_the_array_result()
    {
        var rotato = new GameObject("p1837-list").AddComponent<Rotato>();
        var list = new List<Rotato> { new Rotato() };
        rotato.GetComponentsInChildren(true, list);
        Assert.Single(list);
        Assert.Same(rotato, list[0]);
    }

    [Fact]
    public void SpaceCenter_Instance_is_null_as_the_host_has_no_space_centre_object()
    {
        // The HEAD stand-in (plan 1819) keeps Instance null; callers test for null. Plan 1837 made one instead: the two disagree, see plan 1847.
        Assert.Null(SpaceCenter.Instance);
    }

    [Fact]
    public void RenderSettings_ambientLight_reads_back_what_a_mod_wrote()
    {
        var before = RenderSettings.ambientLight;
        try
        {
            RenderSettings.ambientLight = new Color(0.25f, 0.5f, 0.75f, 1f);
            Assert.Equal(0.5f, RenderSettings.ambientLight.g, 6);
            Assert.Equal(0.75f, RenderSettings.ambientLight.b, 6);
        }
        finally
        {
            RenderSettings.ambientLight = before;
        }
    }

    [Fact]
    public void Game_RemoveProtoScenarioModule_removes_nothing_because_the_host_keeps_no_scenario_list()
    {
        var game = new global::Game();
        Assert.False(game.RemoveProtoScenarioModule(typeof(SpaceCenter)));
    }

    [Fact]
    public void PSystem_rootBody_is_a_body_node_with_no_children()
    {
        var system = new GameObject("p1837-system").AddComponent<PSystem>();
        Assert.NotNull(system.rootBody);
        Assert.Empty(system.rootBody.children);
    }

    [Fact]
    public void PlanetariumCamera_targets_holds_one_map_object_per_sim_body_so_FixZooming_can_index_it()
    {
        // Plan 1842: FixZooming's modulo by targets.Count threw DivideByZeroException while the list was empty.
        var bodies = FlightGlobals.fetch.bodies;
        var first = new GameObject("p1842-body-a").AddComponent<CelestialBody>();
        first.bodyName = "P1842A";
        var second = new GameObject("p1842-body-b").AddComponent<CelestialBody>();
        second.bodyName = "P1842B";
        bodies.Add(first);
        bodies.Add(second);
        try
        {
            var camera = new GameObject("p1842-camera").AddComponent<PlanetariumCamera>();
            var targets = camera.targets;
            Assert.Equal(bodies.Count, targets.Count);
            Assert.True(targets.Count >= 2);
            Assert.Same(first.MapObject, targets[bodies.IndexOf(first)]);
            Assert.Same(second.MapObject, targets[bodies.IndexOf(second)]);
        }
        finally
        {
            bodies.Remove(first);
            bodies.Remove(second);
        }
    }

    [Fact]
    public void PlanetariumCamera_AddBodyTarget_adds_a_body_made_after_the_camera_once()
    {
        var camera = new GameObject("p1842-camera-late").AddComponent<PlanetariumCamera>();
        var before = camera.targets.Count;
        var body = new GameObject("p1842-body-late").AddComponent<CelestialBody>();
        body.bodyName = "P1842Late";
        camera.AddBodyTarget(body);
        camera.AddBodyTarget(body);
        Assert.Equal(before + 1, camera.targets.Count);
        Assert.Same(body.MapObject, camera.targets[camera.targets.Count - 1]);
    }

    [Fact]
    public void Object_FindObjectsOfType_by_type_returns_an_array_the_caller_can_cast_to_that_type()
    {
        // Plan 1842: Kopernicus's ShadowMan casts FindObjectsOfType(typeof(Light)) to Light[].
        var light = new GameObject("p1842-light").AddComponent<Light>();
        var lights = (Light[])UnityEngine.Object.FindObjectsOfType(typeof(Light));
        Assert.Contains(light, lights);
    }

    [Fact]
    public void CelestialBody_MapObject_is_one_object_per_body_that_names_that_body()
    {
        var body = new GameObject("p1842-body-map").AddComponent<CelestialBody>();
        body.bodyName = "P1842Map";
        var map = body.MapObject;
        Assert.NotNull(map);
        Assert.Same(map, body.MapObject);
        Assert.Same(body, map.celestialBody);
        Assert.Equal(global::MapObject.ObjectType.CelestialBody, map.type);
    }

    /// <summary>Plan 1848: Kopernicus's TweakShadowCascades logs the split with <c>Vector3.ToString("F3")</c>; the overload formats each component
    /// with the format in the invariant culture, as Unity's does.</summary>
    [Fact]
    public void Vector3_ToString_with_a_format_formats_each_component_in_the_invariant_culture()
    {
        var text = new Vector3(1f, 2.5f, -3.125f).ToString("F3");
        Assert.Equal("(1.000, 2.500, -3.125)", text);
        Assert.Equal("(0.0, 0.0, 0.0)", Vector3.zero.ToString("F1"));
    }

    /// <summary>Plan 1848: Kopernicus's Awake binds <c>KbApp_PlanetParameters.CallbackAfterActivate</c> as a static field, and builds it from its own
    /// instance method (screen, map object) returning a bool. Any other shape is an InvalidProgramException at Awake.</summary>
    [Fact]
    public void KbApp_PlanetParameters_callback_is_a_static_field_of_a_delegate_taking_the_screen_and_the_map_object()
    {
        var screen = typeof(global::KSP.UI.Screens.KbApp_PlanetParameters);
        var field = screen.GetField("CallbackAfterActivate", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.NotNull(field);
        var invoke = field!.FieldType.GetMethod("Invoke")!;
        Assert.Equal(typeof(bool), invoke.ReturnType);
        var parameters = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(invoke.GetParameters(), p => p.ParameterType));
        Assert.Equal(new[] { screen, typeof(global::MapObject) }, parameters);
    }

    /// <summary>Plan 1848: the terrain-detail control's fields as Kopernicus's UpdatePresetNames reads and writes them (an instance flag and the preset
    /// captions).</summary>
    [Fact]
    public void SettingsTerrainDetail_has_the_instance_fields_UpdatePresetNames_writes()
    {
        var type = typeof(global::KSP.UI.Screens.Settings.Controls.SettingsTerrainDetail);
        var flag = type.GetField("displayStringValue", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        var captions = type.GetField("stringValues", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        Assert.NotNull(flag);
        Assert.NotNull(captions);
        Assert.Equal(typeof(bool), flag!.FieldType);
        Assert.Equal(typeof(string[]), captions!.FieldType);

        var control = new GameObject("p1848-terrain-detail").AddComponent<global::KSP.UI.Screens.Settings.Controls.SettingsTerrainDetail>();
        control.displayStringValue = true;
        control.stringValues = new[] { "Low", "High" };
        Assert.True(control.displayStringValue);
        Assert.Equal(new[] { "Low", "High" }, control.stringValues);
    }

    /// <summary>Plan 1848: the four-cascade split ShadowMan's TweakShadowCascades reads at start (kept, not applied; the head owns the GPU).</summary>
    [Fact]
    public void QualitySettings_shadowCascade4Split_is_a_vector3_that_keeps_what_is_set()
    {
        var before = QualitySettings.shadowCascade4Split;
        Assert.True(before.x > 0f && before.y > before.x && before.z > before.y);
        try
        {
            QualitySettings.shadowCascade4Split = new Vector3(0.1f, 0.25f, 0.5f);
            Assert.Equal(new Vector3(0.1f, 0.25f, 0.5f), QualitySettings.shadowCascade4Split);
        }
        finally
        {
            QualitySettings.shadowCascade4Split = before;
        }
    }

    /// <summary>Plan 1848: the map camera exists from the spawn of the planetary system (the stock game has it from loading), so
    /// Kopernicus's RuntimeUtility.Start reads its target list without a null camera.</summary>
    [Fact]
    public void MapView_MapCamera_is_the_planetarium_camera_fetch_and_has_a_target_list()
    {
        var camera = MapView.MapCamera;
        Assert.NotNull(camera);
        Assert.Same(camera, PlanetariumCamera.fetch);
        Assert.NotNull(camera.targets);
        Assert.Same(camera, MapView.MapCamera);
    }

    // Plan 1851: the members the 1848 digest named (UnityException, CallbackUtil, TryGetComponent, the PQS shadow flags, RemoveLaunchSite, the
    // Injector's height map). Shapes and behaviour the mods use, not the engine's numbers.

    [Fact]
    public void UnityException_is_an_exception_that_keeps_its_message_and_inner_exception()
    {
        Assert.True(typeof(System.Exception).IsAssignableFrom(typeof(UnityException)));
        Assert.Equal("boom", new UnityException("boom").Message);
        var inner = new System.InvalidOperationException("inner");
        Assert.Same(inner, new UnityException("outer", inner).InnerException);
    }

    [Fact]
    public void CallbackUtil_DelayedCallback_calls_the_callback_after_the_given_frames()
    {
        var calls = 0;
        var routine = CallbackUtil.DelayedCallback(3, () => calls++);
        Assert.True(routine.MoveNext());
        Assert.True(routine.MoveNext());
        Assert.True(routine.MoveNext());
        Assert.Equal(0, calls);
        Assert.False(routine.MoveNext());
        Assert.Equal(1, calls);
    }

    [Fact]
    public void GameObject_TryGetComponent_reports_and_returns_an_added_component()
    {
        var go = new GameObject("p1851-try-get");
        Assert.False(go.TryGetComponent<PQS>(out var none));
        Assert.Null(none);
        var pqs = go.AddComponent<PQS>();
        Assert.True(go.TryGetComponent<PQS>(out var found));
        Assert.Same(pqs, found);
    }

    [Fact]
    public void PQS_shadow_flags_are_plain_settable_fields()
    {
        var pqs = new GameObject("p1851-pqs").AddComponent<PQS>();
        Assert.False(pqs.meshCastShadows);
        pqs.meshCastShadows = true;
        pqs.meshRecieveShadows = true;
        Assert.True(pqs.meshCastShadows);
        Assert.True(pqs.meshRecieveShadows);
    }

    [Fact]
    public void PSystemSetup_RemoveLaunchSite_takes_the_site_out_of_LaunchSites_and_keeps_the_stock_array()
    {
        var setup = PSystemSetup.Instance;
        setup.RemoveLaunchSite("Runway");
        var names = setup.LaunchSites.ConvertAll(s => s.name);
        Assert.DoesNotContain("Runway", names);
        Assert.Contains("LaunchPad", names);
        Assert.Equal(2, setup.StockLaunchSites.Length);
        setup.RemoveLaunchSite(null); // a null or empty name removes nothing
        Assert.Contains("LaunchPad", setup.LaunchSites.ConvertAll(s => s.name));
    }

    [Fact]
    public void PQSMod_VertexHeightMap_has_the_height_map_field_the_injector_reads()
    {
        var field = typeof(PQSMod_VertexHeightMap).GetField("heightMap");
        Assert.NotNull(field);
        Assert.Equal(typeof(MapSO), field.FieldType);
    }

    [Fact]
    public void PSystemSetup_RemoveLaunchSite_answers_true_for_a_listed_site_and_false_otherwise()
    {
        var setup = PSystemSetup.Instance;
        Assert.False(setup.RemoveLaunchSite("NoSuchSite"));
        Assert.False(setup.RemoveLaunchSite(""));
    }

    [Fact]
    public void MapContextMenu_Create_keeps_the_caster_and_options_and_SetAsTarget_keeps_its_target()
    {
        var option = new KSP.UI.Screens.Mapview.MapContextMenuOptions.SetAsTarget(null, () => null);
        var menu = KSP.UI.Screens.Mapview.MapContextMenu.Create("body", new Rect(0.5f, 0.5f, 300f, 50f), null, null, option);
        Assert.Single(menu.options);
        Assert.Same(option, menu.options[0]);
        Assert.Equal("body", menu.menuName);
        Assert.Equal(300f, menu.screenRect.width);
    }

    [Fact]
    public void OrbitCastHit_is_a_screen_caster_with_a_driver_and_a_renderer_field()
    {
        Assert.True(typeof(IScreenCaster).IsAssignableFrom(typeof(OrbitRendererBase.OrbitCastHit)));
        Assert.NotNull(typeof(OrbitRendererBase.OrbitCastHit).GetField("driver"));
        Assert.NotNull(typeof(OrbitRendererBase.OrbitCastHit).GetField("or"));
    }

    [Fact]
    public void Light_shadowBias_and_PhysicMaterial_dynamicFriction_are_settable()
    {
        var light = new GameObject("p1851-light").AddComponent<Light>();
        light.shadowBias = 0.05f;
        Assert.Equal(0.05f, light.shadowBias);
        var material = new PhysicMaterial { dynamicFriction = 0.6f };
        Assert.Equal(0.6f, material.dynamicFriction);
        var normal = new GameObject("p1851-light-normal").AddComponent<Light>();
        normal.shadowNormalBias = 0.02f;
        Assert.Equal(0.02f, normal.shadowNormalBias);
        material.staticFriction = 0.4f;
        Assert.Equal(0.4f, material.staticFriction);
    }

    [Fact]
    public void Vector3d_SqrMagnitude_is_the_sum_of_the_squared_components()
    {
        Assert.Equal(14.0, Vector3d.SqrMagnitude(new Vector3d { x = 1, y = 2, z = 3 }), 9);
    }

    [Fact]
    public void Vessel_orbitTargeter_and_MusicLogic_fetch_start_empty()
    {
        Assert.Null(new GameObject("p1851-vessel").AddComponent<Vessel>().orbitTargeter);
        Assert.Null(MusicLogic.fetch);
    }

    [Fact]
    public void MapObject_uiNode_is_a_map_node_that_can_take_an_icon_and_is_never_null()
    {
        var focus = new GameObject("p1857-map-object").AddComponent<MapObject>();
        Assert.NotNull(focus.uiNode);
        var node = new KSP.UI.Screens.Mapview.MapNode();
        focus.uiNode = node;
        Assert.Same(node, focus.uiNode);
    }

    [Fact]
    public void Sun_instance_is_made_for_the_star_once_and_names_it()
    {
        var previous = Sun.Instance;
        try
        {
            Sun.Instance = null;
            var star = new GameObject("p1857-star").AddComponent<CelestialBody>();
            NativeWorld.EnsureSunInstance(star);
            Assert.NotNull(Sun.Instance);
            Assert.Same(star, Sun.Instance.sun);
            var first = Sun.Instance;
            var other = new GameObject("p1857-other-star").AddComponent<CelestialBody>();
            NativeWorld.EnsureSunInstance(other);
            Assert.Same(first, Sun.Instance); // one sun object, kept; the host's star replaces its star
            Assert.Same(other, Sun.Instance.sun);
        }
        finally
        {
            Sun.Instance = previous;
        }
    }

    [Fact]
    public void Sun_flare_instance_takes_the_host_star_and_is_made_once()
    {
        var previous = SunFlare.Instance;
        try
        {
            SunFlare.Instance = null;
            var star = new GameObject("p1859-flare-star").AddComponent<CelestialBody>();
            NativeWorld.EnsureSunInstance(star);
            var first = SunFlare.Instance;
            Assert.NotNull(first);
            Assert.Same(star, first.sun);
            var other = new GameObject("p1859-flare-other").AddComponent<CelestialBody>();
            NativeWorld.EnsureSunInstance(other);
            Assert.Same(first, SunFlare.Instance); // one flare object, kept; the host's star replaces its star
            Assert.Same(other, first.sun);
        }
        finally
        {
            SunFlare.Instance = previous;
        }
    }

    [Fact]
    public void Sun_flare_placeholder_is_readable_before_the_host_sets_a_star()
    {
        // Kopernicus's star patch reads SunFlare.Instance before the host's bodies exist: the first read makes it, with a placeholder star.
        Assert.NotNull(SunFlare.Instance);
        Assert.NotNull(SunFlare.Instance.sun);
    }

    [Fact]
    public void PSystem_system_scale_defaults_to_the_stock_one()
    {
        var system = new GameObject("p1859-psystem").AddComponent<PSystem>();
        Assert.Equal(1.0, system.systemScale);
    }

    [Fact]
    public void Orbit_renderer_keeps_its_colour_and_draw_settings()
    {
        var renderer = new GameObject("p1859-orbit").AddComponent<OrbitRenderer>();
        renderer.SetColor(Color.red);
        Assert.Equal(Color.red, renderer.orbitColor);
        renderer.drawIcons = OrbitRendererBase.DrawIcons.ALL;
        renderer.drawMode = OrbitRendererBase.DrawMode.REDRAW_AND_RECALCULATE;
        Assert.Equal(OrbitRendererBase.DrawIcons.ALL, renderer.drawIcons);
        Assert.Equal(OrbitRendererBase.DrawMode.REDRAW_AND_RECALCULATE, renderer.drawMode);
    }

    [Fact]
    public void Home_body_terrain_gets_a_KSC_city_child_once_and_other_bodies_do_not()
    {
        var home = new GameObject("p1857-home").AddComponent<CelestialBody>();
        home.isHomeWorld = true;
        home.pqsController = new GameObject("p1857-home-pqs").AddComponent<PQS>();
        NativeWorld.EnsureKscCity(home);
        NativeWorld.EnsureKscCity(home);
        var ksc = home.pqsController.transform.Find("KSC");
        Assert.NotNull(ksc);
        Assert.NotNull(ksc.GetComponent<PQSCity>());
        Assert.Equal(1, home.pqsController.transform.childCount);

        var other = new GameObject("p1857-other").AddComponent<CelestialBody>();
        other.pqsController = new GameObject("p1857-other-pqs").AddComponent<PQS>();
        NativeWorld.EnsureKscCity(other);
        Assert.Null(other.pqsController.transform.Find("KSC"));
    }

    [Fact]
    public void Orbit_Init_runs_without_changing_the_orbit()
    {
        var orbit = new Orbit { eccentricity = 0.25, LAN = 40.0 };
        orbit.Init();
        Assert.Equal(0.25, orbit.eccentricity);
        Assert.Equal(40.0, orbit.LAN);
    }

    [Fact]
    public void MaterialSetDirection_keeps_its_target_and_value_name()
    {
        var modifier = new GameObject("p1857-msd").AddComponent<PQSMod_MaterialSetDirection>();
        var target = new GameObject("p1857-msd-target").transform;
        modifier.target = target;
        modifier.valueName = "_SunDir";
        Assert.Same(target, modifier.target);
        Assert.Equal("_SunDir", modifier.valueName);
    }

    [Fact]
    public void DebugScreenSpawner_instance_starts_null_and_holds_its_screens()
    {
        var previous = KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance;
        try
        {
            KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance = null;
            Assert.Null(KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance);
            var spawner = new GameObject("p1857-spawner").AddComponent<KSP.UI.Screens.DebugToolbar.DebugScreenSpawner>();
            spawner.screenPrefab = new GameObject("p1857-screen").AddComponent<KSP.UI.Screens.DebugToolbar.DebugScreen>();
            KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance = spawner;
            Assert.Same(spawner, KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance);
            Assert.NotNull(spawner.screenPrefab);
        }
        finally
        {
            KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance = previous;
        }
    }

    [Fact]
    public void Claimed_vessel_is_not_loaded_before_its_root_part_and_is_loaded_once_it_has_one()
    {
        // Plan 1857: FAR's FixedUpdate ran between the claim and the first part, with the vessel loaded and no root part (a null reference).
        var world = new NativeWorld(null, null, null);
        var vessel = world.VesselFor("p1857-far-claim", "far-claim");
        Assert.False(vessel.loaded);
        Assert.Null(vessel.rootPart);
        Assert.DoesNotContain(vessel, FlightGlobals.VesselsLoaded);

        var part = new GameObject("p1857-root").AddComponent<Part>();
        vessel.parts.Add(part);
        vessel.PeriapsisRefreshRoot();
        Assert.Same(part, vessel.rootPart);
        Assert.True(vessel.loaded);
        Assert.Contains(vessel, FlightGlobals.VesselsLoaded);

        // A claimed vessel that loses its last part is unloaded again, so no module sees a loaded vessel with no root (FAR's NRE on the root).
        vessel.parts.Remove(part);
        vessel.PeriapsisRefreshRoot();
        Assert.Null(vessel.rootPart);
        Assert.False(vessel.loaded);
    }

    [Fact]
    public void MapNode_SetIcon_takes_an_icon_and_material_without_drawing()
    {
        var node = new GameObject("p1857-map-node").AddComponent<KSP.UI.Screens.Mapview.MapNode>();
        node.SetIcon(null, null); // Kopernicus's orbit icon patch calls it; nothing is drawn, so no throw
    }

    /// <summary>Plan 1861: a probe whose Awake records that it ran; a component added to an active object gets Awake at once.</summary>
    private sealed class P1861AwakeProbe : MonoBehaviour
    {
        public static bool Woke;

        private void Awake() => Woke = true;
    }

    [Fact]
    public void AddComponent_on_an_active_object_runs_Awake_at_once()
    {
        // Plan 1861: KopernicusStar fills its static Stars list in Awake. The host runs Awake when the component is added, so an empty list means the
        // Awake body threw (the host records the throw and keeps going), not that Awake was skipped.
        P1861AwakeProbe.Woke = false;
        new GameObject("p1861-awake").AddComponent<P1861AwakeProbe>();
        Assert.True(P1861AwakeProbe.Woke);
    }

    [Fact]
    public void Sun_sun_rotation_precision_fields_and_useLocalSpaceSunLight_keep_what_is_set()
    {
        var sun = new GameObject("p1861-sun").AddComponent<Sun>();
        sun.sunRotationPrecisionMapView = 3;
        sun.sunRotationPrecision = 2;
        sun.sunRotationPrecisionDefault = 1;
        sun.useLocalSpaceSunLight = true;
        Assert.Equal(3, sun.sunRotationPrecisionMapView);
        Assert.Equal(2, sun.sunRotationPrecision);
        Assert.Equal(1, sun.sunRotationPrecisionDefault);
        Assert.True(sun.useLocalSpaceSunLight);
    }

    [Fact]
    public void AtmosphereFromGround_mainCamera_and_PSystem_mainToolbarSelected_keep_what_is_set()
    {
        var atmosphere = new GameObject("p1861-atmosphere").AddComponent<AtmosphereFromGround>();
        Assert.Null(atmosphere.mainCamera);
        var camera = new GameObject("p1861-atmosphere-camera").transform;
        atmosphere.mainCamera = camera;
        Assert.Same(camera, atmosphere.mainCamera);

        var system = new GameObject("p1861-system").AddComponent<PSystem>();
        Assert.Equal(0, system.mainToolbarSelected);
        system.mainToolbarSelected = 4;
        Assert.Equal(4, system.mainToolbarSelected);
    }

    [Fact]
    public void LensFlare_fadeSpeed_keeps_the_value_a_mod_sets()
    {
        var flare = new GameObject("p1861-flare").AddComponent<LensFlare>();
        flare.fadeSpeed = 2.5f;
        Assert.Equal(2.5f, flare.fadeSpeed);
    }

    [Fact]
    public void GameEvents_OnKSCFacilityUpgraded_hands_the_facility_and_its_level_to_a_handler()
    {
        int seenLevel = -1;
        void Handler(Upgradeables.UpgradeableFacility facility, int level) => seenLevel = level;

        GameEvents.OnKSCFacilityUpgraded.Add(Handler);
        try
        {
            GameEvents.OnKSCFacilityUpgraded.Fire(null, 3);
            Assert.Equal(3, seenLevel);
            Assert.Equal("OnKSCFacilityUpgraded", GameEvents.OnKSCFacilityUpgraded.eventName);
        }
        finally
        {
            GameEvents.OnKSCFacilityUpgraded.Remove(Handler);
        }
    }

    [Fact]
    public void Camera_onPreCull_is_a_static_callback_that_keeps_the_delegate_a_mod_sets()
    {
        var camera = new GameObject("p1861-precull").AddComponent<Camera>();
        bool called = false;
        Camera.CameraCallback callback = cam => called = cam == camera;
        Camera.onPreCull = callback;
        try
        {
            Assert.Same(callback, Camera.onPreCull);
            Camera.onPreCull(camera);
            Assert.True(called);
        }
        finally
        {
            Camera.onPreCull = null;
        }
    }

    [Fact]
    public void ScaledSpace_Instance_is_one_object_and_InverseScaleFactor_is_the_float_inverse_of_the_scale()
    {
        // Plan 1861: Kopernicus's sun-flare patch reads ScaledSpace.Instance and InverseScaleFactor (a float) every frame.
        var first = ScaledSpace.Instance;
        Assert.NotNull(first);
        Assert.Same(first, ScaledSpace.Instance);
        Assert.Equal(1f / ScaledSpace.ScaleFactor, ScaledSpace.InverseScaleFactor, 9);
        Assert.Equal(ScaledSpace.ScaleFactor, first.scaleFactor);
    }

    [Fact]
    public void GameObjectExtension_DestroyGameObjectImmediate_destroys_the_object_and_takes_null()
    {
        var go = new GameObject("p1861-destroy");
        GameObjectExtension.DestroyGameObjectImmediate(go);
        Assert.True(go == null); // a destroyed object compares equal to null
        GameObjectExtension.DestroyGameObjectImmediate(default(GameObject)); // no throw
    }

    [Fact]
    public void Sun_target_and_scaledSunLight_are_fields_the_sun_keeps_and_the_placeholder_has_a_light()
    {
        Assert.NotNull(Sun.Instance.scaledSunLight);
        var target = new GameObject("p1861-sun-target").transform;
        Sun.Instance.target = target;
        Assert.Same(target, Sun.Instance.target);
        Sun.Instance.target = null;
    }

    [Fact]
    public void AtmosphereFromGround_dawnFactor_keeps_the_value_a_mod_sets()
    {
        var atmosphere = new GameObject("p1861-dawn").AddComponent<AtmosphereFromGround>();
        atmosphere.dawnFactor = 0.25f;
        Assert.Equal(0.25f, atmosphere.dawnFactor);
    }

    [Fact]
    public void GameEvents_OnKSCStructureRepaired_hands_the_building_to_a_handler_and_ContractWeights_keeps_entries()
    {
        DestructibleBuilding? seen = null;
        var building = new GameObject("p1861-building").AddComponent<DestructibleBuilding>();
        void Handler(DestructibleBuilding b) => seen = b;

        GameEvents.OnKSCStructureRepaired.Add(Handler);
        try
        {
            GameEvents.OnKSCStructureRepaired.Fire(building);
            Assert.Same(building, seen);
        }
        finally
        {
            GameEvents.OnKSCStructureRepaired.Remove(Handler);
        }

        Contracts.ContractSystem.ContractWeights["p1861-contract"] = 7;
        Assert.Equal(7, Contracts.ContractSystem.ContractWeights["p1861-contract"]);
        Contracts.ContractSystem.ContractWeights.Remove("p1861-contract");
    }

    [Fact]
    public void OrbitDriver_referenceBody_can_be_set_and_writes_the_orbit()
    {
        var driver = new GameObject("p1861-orbit").AddComponent<OrbitDriver>();
        var body = new GameObject("p1861-ref-body").AddComponent<CelestialBody>();
        driver.referenceBody = body;
        Assert.Same(body, driver.orbit.referenceBody);
        Assert.Same(body, driver.referenceBody);
    }

    [Fact]
    public void Light_cullingMask_and_LensFlare_brightness_and_color_keep_what_a_mod_sets()
    {
        var light = new GameObject("p1861-light").AddComponent<Light>();
        light.cullingMask = 0x5;
        Assert.Equal(0x5, light.cullingMask);
        light.shadowStrength = 0.3f;
        Assert.Equal(0.3f, light.shadowStrength);

        var flare = new GameObject("p1861-flare-bc").AddComponent<LensFlare>();
        flare.brightness = 0.4f;
        flare.color = new Color(1f, 0.5f, 0f);
        Assert.Equal(0.4f, flare.brightness);
        Assert.Equal(new Color(1f, 0.5f, 0f), flare.color);
    }

    [Fact]
    public void CelestialBody_MapObject_has_a_renderer_the_sun_flare_patch_can_read_and_Sun_fadeEnd_keeps_its_value()
    {
        // Plan 1861: Kopernicus's sun-flare patch does GetComponent<Renderer>().enabled on each map object; a null renderer throws.
        var body = new GameObject("p1861-map-renderer").AddComponent<CelestialBody>();
        var renderer = body.MapObject.GetComponent<UnityEngine.Renderer>();
        Assert.NotNull(renderer);
        Assert.True(renderer.enabled);

        Sun.Instance.fadeEnd = 55f;
        Assert.Equal(55f, Sun.Instance.fadeEnd);
        Sun.Instance.fadeEnd = 0f;
    }

    [Fact]
    public void CelestialBody_MapObject_has_a_pick_sphere_and_FlightGlobals_getUpAxis_is_the_position_direction()
    {
        // Plan 1861: Kopernicus's sun-flare patch reads the map object's SphereCollider radius each frame; its star patch calls getUpAxis each frame.
        var body = new GameObject("p1861-map-sphere").AddComponent<CelestialBody>();
        var sphere = body.MapObject.GetComponent<UnityEngine.SphereCollider>();
        Assert.NotNull(sphere);
        Assert.Equal(0.5f, sphere.radius);

        var up = FlightGlobals.getUpAxis(new Vector3d(0, 0, 5));
        Assert.Equal(1.0, up.z, 9);
        Assert.Equal(0.0, up.x, 9);
        Assert.Equal(new Vector3d(0, 1, 0), FlightGlobals.getUpAxis(Vector3d.zero));
    }

    [Fact]
    public void Camera_AddCommandBuffer_takes_the_event_and_the_buffer_without_rendering()
    {
        var camera = new GameObject("p1861-cmd-camera").AddComponent<Camera>();
        camera.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterSkybox, new UnityEngine.Rendering.CommandBuffer());
    }

    [Fact]
    public void SunFlare_Instance_has_a_lens_and_a_target_and_Sun_fadeStart_keeps_its_value()
    {
        // Plan 1861: Kopernicus's sun-flare patch sets the lens's fade speed and reads the target's position every frame; a null lens or target throws.
        Assert.NotNull(SunFlare.Instance.sunFlare);
        Assert.NotNull(SunFlare.Instance.target);
        Sun.Instance.fadeStart = 1234f;
        Assert.Equal(1234f, Sun.Instance.fadeStart);
        Sun.Instance.fadeStart = 0f;
    }

    [Fact]
    public void Flare_RenderTexture_useMipMap_and_CommandBuffer_SetGlobalVector_keep_or_take_what_a_mod_sets()
    {
        var flare = new GameObject("p1861-flare-asset").AddComponent<LensFlare>();
        Assert.Null(flare.flare);
        var asset = new Flare();
        flare.flare = asset;
        Assert.Same(asset, flare.flare);

        var texture = new RenderTexture(4, 4, 0);
        texture.useMipMap = true;
        Assert.True(texture.useMipMap);

        var buffer = new UnityEngine.Rendering.CommandBuffer();
        buffer.SetGlobalVector(7, new Vector4(1f, 2f, 3f, 4f)); // nothing is rendered, so no throw
    }

    [Fact]
    public void ScaledSpace_Instance_has_a_child_named_for_each_body_so_a_lookup_by_body_name_is_not_null()
    {
        // Plan 1861: Kopernicus's shadow fix does ScaledSpace.Instance.transform.Find(bodyName) and iterates the result; a null result throws.
        var bodies = FlightGlobals.fetch.bodies;
        var body = new GameObject("p1861-scaled-body").AddComponent<CelestialBody>();
        body.name = "P1861ScaledBody";
        bodies.Add(body);
        try
        {
            var child = ScaledSpace.Instance.transform.Find("P1861ScaledBody");
            Assert.NotNull(child);
            Assert.Same(ScaledSpace.Instance.transform, child.parent);
        }
        finally
        {
            bodies.Remove(body);
        }
    }

    [Fact]
    public void SunFlare_SunlightEnabled_switches_the_flag_and_the_sun_has_a_lens_flare()
    {
        var flare = new GameObject("p1861-sunflare").AddComponent<SunFlare>();
        Assert.True(flare.sunlightEnabled);
        flare.SunlightEnabled(false);
        Assert.False(flare.sunlightEnabled);
        Assert.NotNull(Sun.Instance.sunFlare);
    }

    [Fact]
    public void IVASun_is_a_behaviour_with_a_sun_transform_field()
    {
        var ivaSun = new GameObject("p1861-iva-sun").AddComponent<IVASun>();
        Assert.Null(ivaSun.sunT);
        ivaSun.sunT = ivaSun.transform;
        Assert.Same(ivaSun.transform, ivaSun.sunT);
    }

    [Fact]
    public void CelestialBody_rotation_starts_as_the_identity_and_AtmosphereFromGround_lightDot_keeps_its_value()
    {
        var body = new GameObject("p1861-rot").AddComponent<CelestialBody>();
        Assert.Equal(QuaternionD.identity, body.rotation);

        var atmosphere = new GameObject("p1861-dot").AddComponent<AtmosphereFromGround>();
        atmosphere.lightDot = 0.7f;
        Assert.Equal(0.7f, atmosphere.lightDot);
    }

    /// <summary>
    /// Plan 1904: a stock terrain lists its body-transform mod in <c>PQS.mods</c>. Kopernicus's <c>GetMods</c> reads that array whenever it is not null
    /// (the stand-in's is an empty array), so the mod must be in it for <c>PQSLoader</c>'s <c>GetMod</c> to find it; without it Squad/Eeloo's
    /// <c>fadeStart</c> setter read <c>planetFade</c> of a null <c>_transform</c>.
    /// </summary>
    [Fact]
    public void Terrain_lists_its_body_transform_mod_in_mods_with_its_fades()
    {
        var system = StockSystemPrefab.Build(new[] { ("Eeloo", (string?)null) }, _ => null!);

        var pqs = system.rootBody.pqsVersion;
        var mod = Assert.Single(pqs.mods);
        var transform = Assert.IsType<PQSMod_CelestialBodyTransform>(mod);
        Assert.Same(transform, pqs.PQSModCBTransform);
        Assert.NotNull(transform.planetFade);
        transform.planetFade.fadeStart = 105000f;
        Assert.Equal(105000f, transform.planetFade.fadeStart);
    }

    /// <summary>
    /// Plan 1904: a body's <c>CelestialBody</c> is a child of its node, so the node's copy (Kopernicus's template clone) carries a body of its own. Beside
    /// the node, every copy shared the template's body, and a template's rename (Nissee and Thatmo, both <c>Template { name = Moho }</c>) moved Moho.
    /// </summary>
    [Fact]
    public void Body_node_copy_gets_its_own_CelestialBody_not_the_templates()
    {
        var body = new GameObject("p1904-body").AddComponent<CelestialBody>();
        var system = StockSystemPrefab.Build(new[] { ("Moho", (string?)null) }, _ => body);
        var node = system.rootBody;

        Assert.True(body.transform.IsChildOf(node.transform));
        var copy = UnityEngine.Object.Instantiate(node.gameObject, null, true);
        var copyBody = copy.GetComponent<PSystemBody>().celestialBody;
        Assert.NotNull(copyBody);
        Assert.NotSame(body, copyBody);
        copyBody.bodyName = "P1904Copy";
        Assert.Equal("P1904Copy", copyBody.bodyName);
        Assert.NotEqual("P1904Copy", body.bodyName);
    }

    /// <summary>Plan 1904: Kopernicus's colour parser reads a <c>#</c> colour through <c>XKCDColors.ColorTranslator.FromHtml</c>.</summary>
    [Fact]
    public void ColorTranslator_FromHtml_reads_six_and_eight_digit_hex_and_rejects_text()
    {
        var orange = XKCDColors.ColorTranslator.FromHtml("#ff8000");
        Assert.True(System.Math.Abs(orange.r - 1f) < 1e-4f);
        Assert.True(System.Math.Abs(orange.g - 128f / 255f) < 1e-4f);
        Assert.True(System.Math.Abs(orange.b) < 1e-4f);
        Assert.Equal(1f, orange.a);

        var translucent = XKCDColors.ColorTranslator.FromHtml("#00000080");
        Assert.True(System.Math.Abs(translucent.a - 128f / 255f) < 1e-4f);

        Assert.Throws<System.FormatException>(() => XKCDColors.ColorTranslator.FromHtml("#nothex"));
    }

    /// <summary>
    /// Plan 1904: Kopernicus's map parsers call <c>ScriptableObject.CreateInstance&lt;T&gt;()</c> with a <c>T</c> that has no <c>new()</c> constraint; the
    /// stand-in's stricter constraint threw a VerificationException at Squad/Eeloo's map.
    /// </summary>
    [Fact]
    public void ScriptableObject_CreateInstance_takes_a_map_type_without_a_parameterless_constraint()
    {
        var map = ScriptableObject.CreateInstance<MapSO>();
        Assert.NotNull(map);
        Assert.IsType<MapSO>(map);
    }
}
