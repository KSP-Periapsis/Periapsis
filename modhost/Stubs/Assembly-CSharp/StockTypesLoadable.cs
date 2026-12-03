// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;

// Plan 1803: stock types of the game's own Assembly-CSharp that planet-pack and visual mods (Kopernicus, KSPTextureLoader) name as a base class, an
// interface, a nested type or a value type. A type that derives from or implements a missing type does not load, and then GetTypes() on its DLL throws
// (KSPe's Type.Find calls GetTypes on every loaded assembly). Each stand-in is empty: it lets the type load, and its members are not modelled.

/// <summary>
/// The stock atmosphere component (its members are not modelled, except the body it belongs to). <see cref="planet"/> is the body whose air it
/// draws; the stand-in world builds none, so it is null, as an unassigned reference is.
/// </summary>
public partial class AtmosphereFromGround : MonoBehaviour
{
    public CelestialBody planet;

    /// <summary>Plan 1857: the sun light the atmosphere reads (Kopernicus's star patch names it); null in the stand-in, as the stock one is when unassigned.</summary>
    public GameObject sunLight;

    /// <summary>Plan 1861: the camera the atmosphere draws through (Kopernicus's atmosphere patch names it); null in the stand-in, as an unassigned reference is.</summary>
    public Transform mainCamera;

    /// <summary>Plan 1861: the atmosphere's dawn blend factor (Kopernicus's atmosphere patch reads it; kept, not applied).</summary>
    public float dawnFactor;

    /// <summary>Plan 1861: the light's dot term the atmosphere reads (Kopernicus's atmosphere patch; kept, not applied).</summary>
    public float lightDot;
}
/// <summary>
/// The stock space centre object (its members the callers read). <see cref="Instance"/> is null: the host's hub is not the stock scene's object, and
/// the callers test for null before they read the transform [H].
/// </summary>
public partial class SpaceCenter : MonoBehaviour
{
    public static SpaceCenter Instance;

    public Transform SpaceCenterTransform => null;
}

/// <summary>The stock scenario that hides the discoverable objects (its type only: the host keeps no scenario list, see RemoveProtoScenarioModule).</summary>
public class ScenarioDiscoverableObjects : ScenarioModule { }
public partial class SunCoronas : MonoBehaviour { }
/// <summary>
/// The stock sun flare (a lens flare over the sun's direction). Plan 1859: its static <see cref="Instance"/> is made with the first read, as <c>Sun.Instance</c>
/// is (Kopernicus's star patch reads it before the host's bodies exist, and the host sets its sun). The fields are the corpus's member names; none draws [H].
/// </summary>
public partial class SunFlare : MonoBehaviour
{
    /// <summary>Plan 1859: the sun flare object (a placeholder until the host sets its sun).</summary>
    public static SunFlare Instance = PeriapsisMakeInstance();

    public double AU;
    public float brightnessMultiplier;
    public CelestialBody sun;
    /// <summary>
    /// Plan 1875: the brightness curve Kopernicus's sun-flare patch evaluates every frame (a null here threw in its LateUpdate on each flare). The stock
    /// curve's keys are not in the corpus we read, so a flat unit curve is kept [H]; nothing is drawn through it.
    /// </summary>
    public AnimationCurve brightnessCurve = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(1f, 1f, 0f, 0f));
    public LensFlare sunFlare;
    public Transform target;
    public Vector3d sunDirection;

    /// <summary>Plan 1861: whether the sunlight is on (Kopernicus's sun-flare patch switches it; kept, nothing is lit here).</summary>
    public bool sunlightEnabled = true;

    /// <summary>Plan 1861: switches the sunlight on or off (kept on the object; nothing is lit or drawn here).</summary>
    public void SunlightEnabled(bool enabled) => sunlightEnabled = enabled;

    /// <summary>Plan 2003: the whole flare object (its lens and target); the host makes it again through this when a world's flare is gone.</summary>
    public static SunFlare PeriapsisMakeInstance()
    {
        // Plan 1861: the flare's lens and its target are made here; Kopernicus's sun-flare patch reads both every frame.
        var flare = new GameObject("Sun flare").AddComponent<SunFlare>();
        flare.sunFlare = flare.gameObject.AddComponent<LensFlare>();
        flare.target = new GameObject("Sun flare target").transform;
        flare.sun = new GameObject("Sun flare star").AddComponent<CelestialBody>();
        return flare;
    }
}
/// <summary>Plan 1861: the in-flight-view sun object (its type only, so Kopernicus's star patch loads; <see cref="sunT"/> is the transform it names).</summary>
public class IVASun : MonoBehaviour
{
    public Transform sunT;
}
public partial class SunShaderController : MonoBehaviour { }
public partial class ScaledCamera : MonoBehaviour { }
public partial class LandClass { }
public partial class LandClassScatter { }
public partial class LandClassScatterAmount { }

public partial class OrbitRendererBase
{
    /// <summary>
    /// Plan 1859: the orbit line's draw mode and icon mode (nested in the stock type, as Kopernicus's config parsers name them). Only the members the corpus
    /// names are modelled; the numeric values of the stock enum are not read [H].
    /// </summary>
    public enum DrawMode
    {
        REDRAW_AND_RECALCULATE,
    }

    /// <summary>Plan 1859: which icons the orbit line draws (see <see cref="DrawMode"/> for what is modelled).</summary>
    public enum DrawIcons
    {
        ALL,
    }

    /// <summary>Plan 1859: the renderer's settings the corpus reads and writes (none is drawn in the stand-in).</summary>
    public DrawMode drawMode;
    public DrawIcons drawIcons;
    public float lowerCamVsSmaRatio;
    public float upperCamVsSmaRatio;
    public DiscoveryInfo discoveryInfo;
    public Color nodeColor;
    public Color orbitColor;

    /// <summary>Plan 1859: sets the line's colour (the stand-in draws nothing; the colour is kept on the object).</summary>
    public void SetColor(Color color) => orbitColor = color;

    /// <summary>
    /// The orbit line's cast hit. Plan 1851: the driver and the renderer it names (Kopernicus's map-target patch reads both) and the screen-caster
    /// shape a map context menu takes it as.
    /// </summary>
    public struct OrbitCastHit : IScreenCaster
    {
        public OrbitDriver driver;
        public OrbitRendererBase @or;
    }
}
public partial class OrbitRendererData { }
public class CBTextureAtlasSO : ScriptableObject { }
/// <summary>Plan 1845: the terrain modifier that holds a collider's physics material (Kopernicus's Injector names its type; no collider is built here) [H].</summary>
public partial class PQSMod_QuadMeshColliders : PQSMod
{
    public PhysicMaterial physicsMaterial;
}

/// <summary>Plan 1845: the terrain-detail settings control (Kopernicus's preset-name list reads it every frame). Plan 1848: its two fields, as the
/// corpus reads and writes them (<c>displayStringValue</c> a flag, <c>stringValues</c> the preset captions) [H].</summary>
namespace KSP.UI.Screens.Settings.Controls
{
    public class SettingsTerrainDetail : MonoBehaviour
    {
        public bool displayStringValue;
        public string[] stringValues;
    }
}

/// <summary>Plan 1837: the stock planetary system. Kopernicus reads <see cref="rootBody"/> every frame; the root's children are empty here, since our bodies are
/// listed by FlightGlobals instead [H].</summary>
public class PSystem : MonoBehaviour
{
    /// <summary>Plan 1879: a body node is a component on its own object, as in the original (Kopernicus's template loader reads its gameObject).</summary>
    public PSystemBody rootBody = new GameObject("PSystemBody").AddComponent<PSystemBody>();

    /// <summary>Plan 1857: the system's name (Kopernicus's star patch reads it; the stand-in has one system, named by the host).</summary>
    public string systemName = "";

    /// <summary>Plan 1857: the system's time scale (Kopernicus's star patch reads it; the stand-in keeps the stock value of 1).</summary>
    public double systemTimeScale = 1.0;

    /// <summary>Plan 1859: the system's scale (Kopernicus's star patch reads it on the system prefab; the stand-in keeps the stock value of 1).</summary>
    public double systemScale = 1.0;

    /// <summary>Plan 1861: the toolbar's selected index (Kopernicus's flag fixes read it; the stand-in keeps the stock default of 0).</summary>
    public int mainToolbarSelected;
}

/// <summary>
/// Plan 1837: one node of the stock body tree. The fields are the corpus's member names. Plan 1879: a component (MonoBehaviour) on its own object,
/// as in the original: Kopernicus's template loader does <c>GetComponent&lt;PSystemBody&gt;()</c> on a cloned body object and reads the body's
/// <c>gameObject</c>. As a plain class the copy had no body and the sun's <c>PostApply</c> threw a null reference (<c>Failed to load Body: Squad/Sun</c>).
/// </summary>
public class PSystemBody : MonoBehaviour
{
    public int flightGlobalsIndex;
    public CelestialBody celestialBody;
    public OrbitDriver orbitDriver;
    public OrbitRenderer orbitRenderer;
    public PQS pqsVersion;
    public GameObject scaledVersion;
    public System.Collections.Generic.List<PSystemBody> children = new System.Collections.Generic.List<PSystemBody>();
}

/// <summary>Plan 1837: the stock scenery-and-UI types Kopernicus's RnD patch and planet-parameters screen name (their types only; no member is modelled yet) [H].</summary>
public class MaterialSetDirection : MonoBehaviour
{
    public string valueName;
    public Transform target;
}

namespace KSP.UI
{
    public partial class GenericCascadingList : MonoBehaviour { }
}

namespace KSP.UI.Screens
{
    public class RDArchivesController : MonoBehaviour
    {
        public struct Filter { }
    }

    public partial class KbApp_PlanetParameters : MonoBehaviour
    {
        /// <summary>The screen's activation callback. Plan 1848: its signature is the one Kopernicus's Awake binds (a method on its own instance
        /// taking the screen and the map object, returning a bool; the delegate is built from it with <c>ldftn</c>, so a different Invoke signature is an
        /// InvalidProgramException at Awake).</summary>
        public delegate bool boolDelegate_KbApp_PlanetParameters(KbApp_PlanetParameters screen, MapObject mapObject);

        public KSP.UI.GenericCascadingList cascadingList;
        public KSP.UI.GenericCascadingList cascadingListPrefab;

        /// <summary>Plan 1848: static, as the corpus reads it (<c>ldsfld</c>/<c>stsfld</c>); an instance field is a missing-member failure at Awake.</summary>
        public static boolDelegate_KbApp_PlanetParameters CallbackAfterActivate;
    }
}

/// <summary>Plan 1837: a stock spinning helper (a component with one field, read by Kopernicus's scenery code).</summary>
public class Rotato : MonoBehaviour
{
    public float speed;
}

/// <summary>Plan 1837: the main menu (Kopernicus's MainMenuFixer names it). Our flight host has no main menu, so the type loads and nothing is found.</summary>
public class MainMenu : MonoBehaviour
{
    public MainMenuEnvLogic envLogic;
}

/// <summary>Plan 1837: the main menu's environment switcher; its scene areas (none here).</summary>
public class MainMenuEnvLogic : MonoBehaviour
{
    public GameObject[] areas = new GameObject[0];
}

public partial class MapSO : ScriptableObject
{
    /// <summary>
    /// Plan 1879: the biome map's surface as Kopernicus's loaders and the properties loader call it (the corpus's names and signatures). The stand-in
    /// has no pixels: an empty map, every lookup answers zero or the defaults, and <see cref="CreateMap"/> keeps nothing.
    /// </summary>
    public string MapName { get; set; } = "";

    public bool _isCompiled;
    public byte[] _data = new byte[0];
    public double centerXD;
    public double centerYD;
    public int _bpp;
    public int _height;
    public int _rowWidth;
    public int _width;
    public int maxX;
    public int maxY;
    public int minX;
    public int minY;
    public float centerX;
    public float centerY;
    public float midX;
    public float midY;
    public string _name = "";

    public int get_BitsPerPixel() => _bpp;

    public int get_Height() => _height;

    public int get_RowWidth() => _rowWidth;

    public int get_Width() => _width;

    // Plan 1884: virtual, as the corpus's maps are: a mod's map class (Kopernicus's biome and height maps) overrides these, and a call through
    // the base type must reach the override (the census lists each one as "not virtual in the stand-in").
    public virtual byte GetPixelByte(int x, int y) => 0;

    public virtual float GetPixelFloat(double x, double y) => 0f;

    public virtual float GetPixelFloat(float x, float y) => 0f;

    public virtual UnityEngine.Color GetPixelColor(double x, double y) => default;

    public virtual UnityEngine.Color GetPixelColor(float x, float y) => default;

    public virtual UnityEngine.Color32 GetPixelColor32(double x, double y) => default;

    public virtual UnityEngine.Color32 GetPixelColor32(float x, float y) => default;

    public virtual UnityEngine.Color32 GetPixelColor32(int x, int y) => default;

    public virtual HeightAlpha GetPixelHeightAlpha(double x, double y) => new HeightAlpha();

    public virtual HeightAlpha GetPixelHeightAlpha(float x, float y) => new HeightAlpha();

    public virtual void CreateMap(MapDepth depth, UnityEngine.Texture2D texture)
    {
    }

    public virtual UnityEngine.Texture2D CompileRGB() => null;

    public virtual UnityEngine.Texture2D CompileRGBA() => null;

    public enum MapDepth
    {
        Default = 0,
    }

    public partial class HeightAlpha
    {
    }
}

public partial class PQSLandControl : PQSMod
{
    public partial class LandClass { }
    public partial class LandClassScatter { }
    public partial class LandClassScatterAmount { }
    public partial class LerpRange { }
}

/// <summary>Plan 1884: the scaled-space sun component the sun's body adds to its scaled version (Kopernicus's template loader adds it with AddOrGetComponent; no members are read here [H]).</summary>
public class ScaledSun : MonoBehaviour
{
}

/// <summary>Plan 1879: the city's level-of-detail ranges and their objects (Kopernicus's template loader reads them on a planet's cities; names and types are the corpus's).</summary>
public partial class PQSCity
{
    public LODRange[] lod = new LODRange[0];

    public partial class LODRange
    {
        public GameObject[] objects = new GameObject[0];
        public GameObject[] renderers = new GameObject[0];
    }
}

public partial class PQSCity2 : PQSCity
{
    public LodObject[] objects = new LodObject[0];

    public partial class LodObject : MonoBehaviour
    {
        public GameObject[] objects = new GameObject[0];
    }
}

public partial class PQSMod_VertexPlanet : PQSMod
{
    public partial class LandClass { }
    public partial class NoiseModWrapper { }
    public partial class SimplexWrapper { }
}

/// <summary>Plan 1879: the body members Kopernicus's template loader and body loader write (the corpus's names and types; the host fills none of them).</summary>
public partial class CelestialBody
{
    public string bodyAdjectiveDisplayName = "";
    public KSPAchievements.CelestialBodySubtree progressTree;
    public string bodyDescription = "";
    public bool tidallyLocked;
    public float inverseRotThresholdAltitude;
    public double albedo;
    public double emissivity;
    public double coreTemperatureOffset;
    public double navballSwitchRadiusMult;
    public double navballSwitchRadiusMultLow;
}

/// <summary>
/// Plan 1879: the stock body-transform mod of a planet's terrain. Kopernicus's template loader names it in its PostApply (fades, the body, <c>GetComponentsInChildren</c>);
/// a missing type made the whole method fail to compile, so the sun's template failed with "Could not load type 'PQSMod_CelestialBodyTransform'".
/// Member names and types are the corpus's (<c>modsigs</c> of Kopernicus.dll).
/// </summary>
public class PQSMod_CelestialBodyTransform : PQSMod
{
    public bool forceActivate;
    public bool forceRebuildOnTargetChange;
    public double deactivateAltitude;
    public double highQualityShaderDeactivateAltitude;
    public CelestialBody body;
    public AltitudeFade planetFade = new AltitudeFade();
    public AltitudeFade[] secondaryFades = new AltitudeFade[0];

    public class AltitudeFade
    {
        public float fadeStart;
        public float fadeEnd;
        public float valueStart;
        public float valueEnd;
        public string fadeFloatName = "";
        public System.Collections.Generic.List<GameObject> secondaryRenderers = new System.Collections.Generic.List<GameObject>();
    }
}

public partial class PQSMod_LandClassScatterQuad : PQSMod { }
public partial class PQSMod_VertexSimplexHeight : PQSMod { }
public partial class PQSMod_VertexSimplexHeightAbsolute : PQSMod { }
public partial class PQSMod_VertexSimplexHeightFlatten : PQSMod { }
public partial class PQSMod_VertexSimplexHeightMap : PQSMod { }
public partial class PQSMod_VertexSimplexMultiChromatic : PQSMod { }
public partial class PQSMod_VertexSimplexNoiseColor : PQSMod { }
public partial class PQSMod_VertexVoronoi : PQSMod { }
public partial class PQSMod_VoronoiCraters : PQSMod { }
public partial class PQSMod_AerialPerspectiveMaterial : PQSMod { }
public partial class PQSMod_AltitudeAlpha : PQSMod { }
public class PQSMod_BillboardObject : PQSMod { }
public partial class PQSMod_CreateSphereCollider : PQSMod { }
public partial class PQSMod_FlattenArea : PQSMod { }
public partial class PQSMod_FlattenAreaTangential : PQSMod { }
public partial class PQSMod_FlattenOcean : PQSMod { }
public class PQSMod_GnomonicTest : PQSMod { }
public partial class PQSMod_HeightColorMap : PQSMod
{
    public partial class LandClass { }
}
public partial class PQSMod_HeightColorMap2 : PQSMod
{
    public partial class LandClass { }
}
public partial class PQSMod_HeightColorMapNoise : PQSMod
{
    public partial class LandClass { }
}
public partial class PQSMod_MapDecal : PQSMod { }
public partial class PQSMod_MapDecalTangent : PQSMod { }
public partial class PQSMod_MaterialFadeAltitude : PQSMod { }
public partial class PQSMod_MaterialFadeAltitudeDouble : PQSMod { }
public class PQSMod_MaterialQuadRelative : PQSMod { }
public partial class PQSMod_OceanFX : PQSMod { }
public partial class PQSMod_QuadEnhanceCoast : PQSMod { }
public partial class PQSMod_RemoveQuadMap : PQSMod { }
public partial class PQSMod_SmoothLatitudeRange : PQSMod { }
public partial class PQSMod_TangentTextureRanges : PQSMod { }
public partial class PQSMod_TextureAtlas : PQSMod { }
public partial class PQSMod_VertexColorMap : PQSMod { }
public partial class PQSMod_VertexColorMapBlend : PQSMod { }
public partial class PQSMod_VertexColorNoise : PQSMod { }
public partial class PQSMod_VertexColorNoiseRGB : PQSMod { }
public partial class PQSMod_VertexColorSolid : PQSMod { }
public partial class PQSMod_VertexColorSolidBlend : PQSMod { }
public partial class PQSMod_VertexDefineCoastLine : PQSMod { }
/// <summary>
/// Plan 1851: the fields Kopernicus's Injector reads (<c>heightMap</c>, the Moho template's height map, in its Awake) and the mod's own height-map
/// setup writes. Before them the Injector's Awake threw a MissingFieldException and never set <c>Injector.StockSystemPrefab</c>, so the Templates
/// constructor (the menu's Force3DRendering) read null: ten exceptions a launch. Values are kept; the stand-in does not evaluate the map.
/// </summary>
public class PQSMod_VertexHeightMap : PQSMod
{
    public bool scaleDeformityByRadius;
    public double heightMapDeformity;
    public double heightMapOffset;
    public MapSO heightMap;
}
public partial class PQSMod_VertexHeightMapStep : PQSMod { }
public partial class PQSMod_VertexHeightNoise : PQSMod { }
public partial class PQSMod_VertexHeightNoiseHeightMap : PQSMod { }
public partial class PQSMod_VertexHeightNoiseVertHeight : PQSMod { }
public partial class PQSMod_VertexHeightNoiseVertHeightCurve : PQSMod { }
public partial class PQSMod_VertexHeightNoiseVertHeightCurve2 : PQSMod { }
public partial class PQSMod_VertexHeightNoiseVertHeightCurve3 : PQSMod { }
public partial class PQSMod_VertexHeightOblate : PQSMod { }
public partial class PQSMod_VertexHeightOffset : PQSMod { }
public partial class PQSMod_VertexNoise : PQSMod { }
public partial class PQSMod_VertexRidgedAltitudeCurve : PQSMod { }
public partial class PQSMod_VertexSimplexColorRGB : PQSMod { }

namespace LibNoise
{
    public interface IModule { }
    public partial class Billow : IModule { }
    public class Checkerboard : IModule { }
    public partial class Cylinders : IModule { }
    public partial class FastBillow : IModule { }
    public partial class FastNoise : IModule { }
    public partial class FastRidgedMultifractal : IModule { }
    public partial class FastTurbulence : IModule { }
    public partial class Perlin : IModule { }
    public partial class RidgedMultifractal : IModule { }
    public partial class Spheres : IModule { }
    public partial class Turbulence : IModule { }
    public partial class Voronoi : IModule { }
    public enum NoiseQuality { Fast = 0, Standard = 1, Best = 2 }
    public enum FastNoiseBasis { Default = 0 }

    namespace Modifiers
    {
        public partial class AbsoluteOutput : IModule { }
        public partial class Add : IModule { }
        public partial class BiasOutput : IModule { }
        public partial class Blend : IModule { }
        public partial class ClampOutput : IModule { }
        public partial class Constant : IModule { }
        public partial class DisplaceInput : IModule { }
        public partial class ExponentialOutput : IModule { }
        public partial class InvertInput : IModule { }
        public partial class InvertOutput : IModule { }
        public partial class LargerOutput : IModule { }
        public partial class Multiply : IModule { }
        public partial class Power : IModule { }
        public partial class RotateInput : IModule { }
        public partial class ScaleBiasOutput : IModule { }
        public partial class ScaleInput : IModule { }
        public partial class ScaleOutput : IModule { }
        public partial class Select : IModule { }
        public partial class SmallerOutput : IModule { }
        public partial class Terrace : IModule { }
        public partial class TranslateInput : IModule { }
    }
}

namespace KSP.UI.Screens.DebugToolbar.Screens
{
    public class DebugScreenToggle : MonoBehaviour { }
}

namespace KSP.UI.Screens.DebugToolbar
{
    /// <summary>Plan 1857: one debug screen (KSPTextureLoader's debug menu reads its type; none is drawn here).</summary>
    public class DebugScreen : MonoBehaviour
    {
    }

    /// <summary>Plan 1857: the debug toolbar's spawner and its instance (KSPTextureLoader's debug menu reads both; the stand-in spawns no screens).</summary>
    public class DebugScreenSpawner : MonoBehaviour
    {
        public static DebugScreenSpawner Instance;

        public DebugScreen screen;

        public DebugScreen screenPrefab;

        public AddDebugScreens debugScreens;
    }

    // The debug menu's screen list; its nested wrapper names one screen (fields as the census reads them from the debug-screens mod).
    public class AddDebugScreens : MonoBehaviour
    {
        public class ScreenWrapper
        {
            public string name;
            public string parentName;
            public RectTransform screen;
            public string text;
        }

        public System.Collections.Generic.List<ScreenWrapper> screens;
    }
}
