// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;

// Plan 1887: the stand-in members and types the Kopernicus body path (Configuration, Components and the callees in Kopernicus.dll) names. Generated from
// the census (ModLoadCensusTests, PERIAPSIS_BODY_GAPS_OUT): one partial declaration per owner, neutral bodies, names and signatures as the census reads them.

public partial class AtmosphereFromGround
{
    public bool DEBUG_alwaysUpdateAll;
    public float ESun;
    public float Km;
    public float Km4PI;
    public float KmESun;
    public float Kr;
    public float Kr4PI;
    public float KrESun;
    public void SetMaterial(bool p0) { }
    public bool doScale;
    public float g;
    public float g2;
    public float innerRadius;
    public float innerRadius2;
    public UnityEngine.Color invWaveLength;
    public float outerRadius;
    public float outerRadius2;
    public float samples;
    public float scale;
    public float scaleDepth;
    public float scaleOverScaleDepth;
    public UnityEngine.Color waveLength;
}

public partial class CelestialBody
{
    public void CBUpdate() { }
    public void GetAtmoThermalStats(bool p0, CelestialBody p1, Vector3d p2, double p3, Vector3d p4, double p5, ref double p6, ref double p7, ref double p8) { }
    public FloatCurve axialTemperatureSunBiasCurve;
    public FloatCurve eccentricityTemperatureBiasCurve;
    public UnityEngine.Texture2D get_ResourceMap() { return default; }
    public bool inverseRotation;
    public float oceanAFGAltMult;
    public float oceanAFGBase;
    public bool oceanAFGLerp;
    public float oceanAFGMin;
    public UnityEngine.Color oceanFogColorEnd;
    public UnityEngine.Color oceanFogColorStart;
    public float oceanFogDensityAltScalar;
    public float oceanFogDensityEnd;
    public float oceanFogDensityExponent;
    public float oceanFogDensityPQSMult;
    public float oceanFogDensityStart;
    public float oceanSkyColorMult;
    public float oceanSkyColorOpacityAltMult;
    public float oceanSkyColorOpacityBase;
    public float oceanSunAltMult;
    public float oceanSunBase;
    public float oceanSunMin;
    public bool oceanUseFog;
}

public partial class ConfigNode
{
    public void AddData(ConfigNode p0) { }
    public ConfigNode AddNode(string p0, string p1) { return default; }
}

public partial class DiscoverableObjectsUtil
{
    public static string GenerateAsteroidName() { return default; }
}

public partial class DiscoveryInfo
{
    public double GetSignalLife(double p0) { return default; }
}

public partial class DynamicAmbientLight : MonoBehaviour
{
    public UnityEngine.Color vacuumAmbientColor;
}

public partial class FlightCamera
{
    public bool updateActive;
}

public partial class FlightDriver
{
    public static int FocusVesselAfterLoad;
}

public partial class FlightGlobals
{
    public static Vector3d getUpAxis(CelestialBody p0, Vector3d p1) { return default; }
}

public partial class FlightIntegrator
{
    public double atmosphereTemperatureOffset;
    public double bodyAlbedoFlux;
    public double bodyEmissiveFlux;
    public double solarFlux;
    public static CelestialBody sunBody;
}

public partial class FloatingOrigin
{
    public static void SetOffset(Vector3d p0) { }
}

public partial class GalaxyCubeControl : MonoBehaviour
{
    public static GalaxyCubeControl Instance;
    public Sun sunRef;
}

public partial class GameDatabase
{
    public bool ExistsModel(string p0) { return default; }
}

public enum KFSMUpdateMode { }
public partial class KSPParticleEmitter
{
    public void SetDirty() { }
    public UnityEngine.Material material;
    public UnityEngine.ParticleSystemRenderMode particleRenderMode;
    public UnityEngine.ParticleSystem ps;
    public bool useWorldSpace;
}

public partial class KSPUtil
{
    public static string LocalizeNumber(double p0, string p1) { return default; }
}

public partial class LaunchSite
{
    public string pqsName;
}

public partial class MapSO
{
    public partial class HeightAlpha
    {
        public HeightAlpha() { }
        public HeightAlpha(float p0, float p1) { }
    }
}

public partial class MapView
{
}

public partial class ModuleAsteroid
{
    public void SetAsteroidMass(float p0) { }
    public float maxRadiusMultiplier;
    public float minRadiusMultiplier;
}

public partial class ModuleAsteroidInfo : PartModule
{
    public void SetupAsteroidResources() { }
    public ModuleAsteroid baseMod;
}

public partial class ModuleComet
{
    public void SetCometMass(float p0) { }
}

public partial class ModuleCometInfo : PartModule
{
    public void SetupCometResources() { }
    public ModuleComet baseMod;
}

public partial class ModuleDeployablePart
{
    public void GetTrackingBodyTransforms() { }
    public string pivotName;
    public string secondaryTransformName;
    public UnityEngine.Transform trackingTransformLocal;
    public UnityEngine.Transform trackingTransformScaled;
}

public partial class ModuleDeployableSolarPanel
{
    public float raycastOffset;
    public FloatCurve timeEfficCurve;
    public UnityEngine.Transform trackingDotTransform;
}

public partial class ModuleSpaceObjectInfo
{
    public double get_currentMassVal() { return default; }
    public double get_massThresholdVal() { return default; }
    public void set_currentMassVal(double p0) { }
}

public partial class Orbit
{
    public static Orbit CreateRandomOrbitFlyBy(CelestialBody p0, double p1) { return default; }
    public Vector3d getPositionFromEccAnomaly(double p0) { return default; }
    public double orbitPercent;
}

public partial class OrbitDriver
{
    public UnityEngine.Transform driverTransform;
    public OrbitDriver.UpdateMode updateMode;
    public enum UpdateMode { }
}

public partial class OrbitPhysicsManager : MonoBehaviour
{
    public CelestialBody dominantBody;
}

public partial class OrbitRendererData
{
    public OrbitRendererData(CelestialBody p0) { }
    public CelestialBody cb;
    public float lowerCamVsSmaRatio;
    public UnityEngine.Color nodeColor;
    public UnityEngine.Color orbitColor;
    public float upperCamVsSmaRatio;
}

public partial class Part
{
    public void explode() { }
}

public partial class PhysicsGlobals
{
    public static double get_SolarLuminosity() { return default; }
    public double solarLuminosity;
}

public partial class PlanetariumCamera
{
    public float maxDistance;
}

public partial class PQ
{
    public void SetMasterInvisible() { }
    public PQ.QuadDelegate onUpdate;
    public Vector3d positionPlanet;
    public UnityEngine.QuaternionD quadRotation;
    public UnityEngine.Transform quadTransform;
    public PQS sphereRoot;
    public UnityEngine.Vector3[] verts;
    public partial class QuadDelegate
    {
        public QuadDelegate(object p0, System.IntPtr p1) { }
    }
}

public partial class PQS
{
    public void CloseExternalRender() { }
    public void DeactivateSphere() { }
    public void RebuildSphere() { }
    public System.Collections.IEnumerator ResetAndWaitCoroutine() { return default; }
    public void SetupExternalRender() { }
    public void StartUpSphere() { }
    public UnityEngine.Material fallbackMaterial;

    /// <summary>
    /// Plan 2154: the point the terrain builds its quads around, relative to the sphere (the visual mod's terrain wrapper, a PQS subclass, zeroes it in
    /// <c>Apply</c> and sets it each frame; a missing field threw MissingFieldException in that wrapper's Update every frame). Kept; the host builds no quads.
    /// </summary>
    public Vector3d relativeTargetPosition;

    /// <summary>Plan 2154: the transform the terrain follows (the visual mod's wrapper sets it to the flight camera's target; kept, not read by the host).</summary>
    public UnityEngine.Transform target;

    public PQS[] get_ChildSpheres() { return System.Array.Empty<PQS>(); }
    public UnityEngine.Color mapOceanColor;
    public static int vi(int p0, int p1) { return default; }
    public partial class VertexBuildData
    {
        public VertexBuildData() { }
        public Vector3d directionFromCenter;
        public double u;
        public double v;
        public UnityEngine.Color vertColor;
        public double vertHeight;
    }
}

public partial class PQSCity
{
    public void OnUpdateFinished() { }
    public bool debugOrientated;
    public float frameDelta;
    public Vector3d planetRelativePosition;
    public bool randomizeOnSphere;
    public float reorientFinalAngle;
    public UnityEngine.Vector3 reorientInitialUp;
    public bool reorientToSphere;
    public UnityEngine.Vector3 repositionRadial;
    public double repositionRadiusOffset;
    public bool repositionToSphere;
    public bool repositionToSphereSurface;
    public bool repositionToSphereSurfaceAddHeight;
    public partial class LODRange
    {
        public float visibleRange;
    }
}

public partial class PQSCity2
{
    public new void OnUpdateFinished() { }
    public double alt;
    public double lat;
    public double lon;
    public string objectName;
    public double rotation;
    public double snapHeightOffset;
    public bool snapToSurface;
    public UnityEngine.Vector3 up;
    public partial class LodObject
    {
        public bool KeepActive;
        public float visibleRange;
    }
}

public partial class PQSLandControl
{
    public float altitudeBlend;
    public float altitudeFrequency;
    public int altitudeOctaves;
    public float altitudePersistance;
    public int altitudeSeed;
    public Simplex altitudeSimplex;
    public bool createColors;
    public bool createScatter;
    public MapSO heightMap;
    public PQSLandControl.LandClass[] landClasses;
    public float latitudeBlend;
    public float latitudeFrequency;
    public int latitudeOctaves;
    public float latitudePersistance;
    public int latitudeSeed;
    public Simplex latitudeSimplex;
    public float longitudeBlend;
    public float longitudeFrequency;
    public int longitudeOctaves;
    public float longitudePersistance;
    public int longitudeSeed;
    public Simplex longitudeSimplex;
    public PQSLandControl.LandClassScatter[] scatters;
    public bool useHeightMap;
    public float vHeightMax;
    public partial class LandClass
    {
        public double altDelta;
        public float alterApparentHeight;
        public double alterRealHeight;
        public PQSLandControl.LerpRange altitudeRange;
        public UnityEngine.Color color;
        public float coverageBlend;
        public float coverageFrequency;
        public int coverageOctaves;
        public float coveragePersistance;
        public int coverageSeed;
        public Simplex coverageSimplex;
        public string landClassName;
        public double latDelta;
        public bool latitudeDouble;
        public PQSLandControl.LerpRange latitudeDoubleRange;
        public PQSLandControl.LerpRange latitudeRange;
        public double lonDelta;
        public PQSLandControl.LerpRange longitudeRange;
        public double minimumRealHeight;
        public float noiseBlend;
        public UnityEngine.Color noiseColor;
        public float noiseFrequency;
        public int noiseOctaves;
        public float noisePersistance;
        public int noiseSeed;
        public Simplex noiseSimplex;
        public PQSLandControl.LandClassScatterAmount[] scatter;
    }
    public partial class LandClassScatter
    {
        public UnityEngine.Mesh baseMesh;
        public int cacheAssignedCount;
        public bool cacheCreated;
        public int cacheTotalCount;
        public int cacheUnassignedCount;
        public bool castShadows;
        public double densityFactor;
        public UnityEngine.Material material;
        public int maxCache;
        public int maxCacheDelta;
        public int maxLevelOffset;
        public float maxScale;
        public int maxScatter;
        public double maxSpeed;
        public float minScale;
        public bool recieveShadows;
        public string scatterName;
        public UnityEngine.GameObject scatterParent;
        public int seed;
        public void set_minLevel(int p0) { }
        public PQS sphere;
        public float verticalOffset;
    }
    public partial class LandClassScatterAmount
    {
        public double density;
        public PQSLandControl.LandClassScatter scatter;
        public int scatterIndex;
        public string scatterName;
    }
    public partial class LerpRange
    {
        public double endEnd;
        public double endStart;
        public double startEnd;
        public double startStart;
    }
}

public partial class PQSMod
{
    public void OnVertexBuildHeight(PQS.VertexBuildData p0) { }
}

public partial class PQSMod_AerialPerspectiveMaterial : PQSMod
{
    public bool DEBUG_SetEveryFrame;
    public float atmosphereDepth;
    public float globalDensity;
    public float heightFalloff;
    public float oceanDepth;
}

public partial class PQSMod_AltitudeAlpha : PQSMod
{
    public double atmosphereDepth;
    public bool invert;
}

public partial class PQSMod_CreateSphereCollider : PQSMod
{
    public float radiusOffset;
}

public partial class PQSMod_FlattenArea : PQSMod
{
    public bool DEBUG_showColors;
    public double flattenTo;
    public double innerRadius;
    public double outerRadius;
    public UnityEngine.Vector3 position;
    public double smoothEnd;
    public double smoothStart;
}

public partial class PQSMod_FlattenAreaTangential : PQSMod
{
    public bool DEBUG_showColors;
    public double flattenTo;
    public double innerRadius;
    public double outerRadius;
    public UnityEngine.Vector3 position;
    public double smoothEnd;
    public double smoothStart;
}

public partial class PQSMod_FlattenOcean : PQSMod
{
    public double oceanRadius;
}

public partial class PQSMod_HeightColorMap : PQSMod
{
    public float blend;
    public PQSMod_HeightColorMap.LandClass[] landClasses;
    public int lcCount;
    public partial class LandClass
    {
        public LandClass(string p0, double p1, double p2, UnityEngine.Color p3, UnityEngine.Color p4, double p5) { }
        public double altEnd;
        public double altStart;
        public UnityEngine.Color color;
        public bool lerpToNext;
        public string name;
    }
}

public partial class PQSMod_HeightColorMap2 : PQSMod
{
    public float blend;
    public PQSMod_HeightColorMap2.LandClass[] landClasses;
    public int lcCount;
    public double maxHeight;
    public double minHeight;
    public partial class LandClass
    {
        public LandClass(string p0, double p1, double p2, UnityEngine.Color p3, UnityEngine.Color p4, double p5) { }
        public double altEnd;
        public double altStart;
        public UnityEngine.Color color;
        public bool lerpToNext;
        public string name;
    }
}

public partial class PQSMod_HeightColorMapNoise : PQSMod
{
    public float blend;
    public PQSMod_HeightColorMapNoise.LandClass[] landClasses;
    public int lcCount;
    public partial class LandClass
    {
        public LandClass(string p0, double p1, double p2, UnityEngine.Color p3, UnityEngine.Color p4, double p5) { }
        public double altEnd;
        public double altStart;
        public UnityEngine.Color color;
        public bool lerpToNext;
        public string name;
    }
}

public partial class PQSMod_LandClassScatterQuad : PQSMod
{
    public void OnQuadUpdate(PQ p0) { }
    public int count;
    public bool isBuilt;
    public bool isVisible;
    public UnityEngine.Mesh mesh;
    public UnityEngine.MeshFilter mf;
    public UnityEngine.MeshRenderer mr;
    public UnityEngine.GameObject obj;
    public PQ quad;
    public PQSLandControl.LandClassScatter scatter;
    public int seed;
}

public partial class PQSMod_MapDecal : PQSMod
{
    public bool DEBUG_HighlightInclusion;
    public bool absolute;
    public float absoluteOffset;
    public float angle;
    public MapSO colorMap;
    public bool cullBlack;
    public MapSO heightMap;
    public double heightMapDeformity;
    public UnityEngine.Vector3 position;
    public double radius;
    public bool removeScatter;
    public float smoothColor;
    public float smoothHeight;
    public bool useAlphaHeightSmoothing;
}

public partial class PQSMod_MapDecalTangent : PQSMod
{
    public bool DEBUG_HighlightInclusion;
    public bool absolute;
    public double absoluteOffset;
    public float angle;
    public MapSO colorMap;
    public bool cullBlack;
    public MapSO heightMap;
    public double heightMapDeformity;
    public UnityEngine.Vector3 position;
    public double radius;
    public bool removeScatter;
    public float smoothColor;
    public float smoothHeight;
    public bool useAlphaHeightSmoothing;
}

public partial class PQSMod_MaterialFadeAltitude : PQSMod
{
    public float fadeEnd;
    public float fadeStart;
    public float valueEnd;
    public float valueStart;
}

public partial class PQSMod_MaterialFadeAltitudeDouble : PQSMod
{
    public float inFadeEnd;
    public float inFadeStart;
    public float outFadeEnd;
    public float outFadeStart;
    public float valueEnd;
    public float valueMid;
    public float valueStart;
}

public partial class PQSMod_OceanFX : PQSMod
{
    public float angle;
    public float blendA;
    public float blendB;
    public UnityEngine.Texture2D bump;
    public float framesPerSecond;
    public UnityEngine.Texture2D fresnel;
    public float oceanOpacity;
    public UnityEngine.Cubemap reflection;
    public UnityEngine.Texture2D refraction;
    public double spaceAltitude;
    public float spaceSurfaceBlend;
    public UnityEngine.Color specColor;
    public float texBlend;
    public int txIndex;
    public float waterMainLength;
    public UnityEngine.Texture2D[] watermain;
}

public partial class PQSMod_QuadEnhanceCoast : PQSMod
{
    public double coastFactor;
    public double coastLessThan;
    public double oceanFactor;
}

public partial class PQSMod_QuadMeshColliders : PQSMod
{
    public int maxLevelOffset;
}

public partial class PQSMod_RemoveQuadMap : PQSMod
{
    public MapSO map;
    public float mapDeformity;
    public float maxHeight;
    public float minHeight;
}

public partial class PQSMod_SmoothLatitudeRange : PQSMod
{
    public PQSLandControl.LerpRange latitudeRange;
    public double smoothToAltitude;
}

public partial class PQSMod_TangentTextureRanges : PQSMod
{
    public double highEnd;
    public double highStart;
    public double lowEnd;
    public double lowStart;
    public double modulo;
}

public partial class PQSMod_TextureAtlas : PQSMod
{
    public UnityEngine.Material material1Blend;
    public UnityEngine.Material material2Blend;
    public UnityEngine.Material material3Blend;
    public UnityEngine.Material material4Blend;
    public CBTextureAtlasSO textureAtlasMap;
}

public partial class PQSMod_UVPlanetRelativePosition : PQSMod
{
}

public partial class PQSMod_VertexColorMap : PQSMod
{
    public MapSO vertexColorMap;
}

public partial class PQSMod_VertexColorMapBlend : PQSMod
{
    public float blend;
    public MapSO vertexColorMap;
}

public partial class PQSMod_VertexColorNoise : PQSMod
{
    public float blend;
    public float frequency;
    public float lacunarity;
    public LibNoise.NoiseQuality mode;
    public PQSMod_VertexColorNoise.NoiseType noiseType;
    public int octaves;
    public float persistance;
    public int seed;
    public enum NoiseType { }
}

public partial class PQSMod_VertexColorNoiseRGB : PQSMod
{
    public float bBlend;
    public float blend;
    public float frequency;
    public float gBlend;
    public float lacunarity;
    public LibNoise.NoiseQuality mode;
    public PQSMod_VertexColorNoiseRGB.NoiseType noiseType;
    public int octaves;
    public float persistance;
    public float rBlend;
    public int seed;
    public enum NoiseType { }
}

public partial class PQSMod_VertexColorSolid : PQSMod
{
    public float blend;
    public UnityEngine.Color color;
}

public partial class PQSMod_VertexColorSolidBlend : PQSMod
{
    public UnityEngine.Color color;
}

public partial class PQSMod_VertexDefineCoastLine : PQSMod
{
    public double depthOffset;
    public double oceanRadiusOffset;
}

public partial class PQSMod_VertexHeightMapStep : PQSMod
{
    public double coastHeight;
    public UnityEngine.Texture2D heightMap;
    public double heightMapDeformity;
    public double heightMapOffset;
    public bool scaleDeformityByRadius;
}

public partial class PQSMod_VertexHeightNoise : PQSMod
{
    public float deformity;
    public float frequency;
    public float lacunarity;
    public LibNoise.NoiseQuality mode;
    public PQSMod_VertexHeightNoise.NoiseType noiseType;
    public int octaves;
    public float persistance;
    public int seed;
    public enum NoiseType { }
}

public partial class PQSMod_VertexHeightNoiseHeightMap : PQSMod
{
    public float deformity;
    public float frequency;
    public float heightEnd;
    public UnityEngine.Texture2D heightMap;
    public float heightStart;
    public float lacunarity;
    public int octaves;
    public float persistance;
    public int seed;
}

public partial class PQSMod_VertexHeightNoiseVertHeight : PQSMod
{
    public float deformity;
    public float frequency;
    public float heightEnd;
    public float heightStart;
    public float lacunarity;
    public LibNoise.NoiseQuality mode;
    public PQSMod_VertexHeightNoiseVertHeight.NoiseType noiseType;
    public int octaves;
    public float persistance;
    public int seed;
    public enum NoiseType { }
}

public partial class PQSMod_VertexHeightNoiseVertHeightCurve : PQSMod
{
    public UnityEngine.AnimationCurve curve;
    public float deformity;
    public float frequency;
    public float heightEnd;
    public float heightStart;
    public float lacunarity;
    public LibNoise.NoiseQuality mode;
    public PQSMod_VertexHeightNoiseVertHeightCurve.NoiseType noiseType;
    public int octaves;
    public float persistance;
    public int seed;
    public enum NoiseType { }
}

public partial class PQSMod_VertexHeightNoiseVertHeightCurve2 : PQSMod
{
    public float deformity;
    public float ridgedAddFrequency;
    public float ridgedAddLacunarity;
    public int ridgedAddOctaves;
    public int ridgedAddSeed;
    public LibNoise.NoiseQuality ridgedMode;
    public float ridgedSubFrequency;
    public float ridgedSubLacunarity;
    public int ridgedSubOctaves;
    public int ridgedSubSeed;
    public UnityEngine.AnimationCurve simplexCurve;
    public double simplexFrequency;
    public double simplexHeightEnd;
    public double simplexHeightStart;
    public double simplexOctaves;
    public double simplexPersistence;
    public int simplexSeed;
}

public partial class PQSMod_VertexHeightNoiseVertHeightCurve3 : PQSMod
{
    public PQSMod_VertexHeightNoiseVertHeightCurve3.SimplexNoise curveMultiplier;
    public PQSMod_VertexHeightNoiseVertHeightCurve3.SimplexNoise deformity;
    public double deformityMax;
    public double deformityMin;
    public UnityEngine.AnimationCurve inputHeightCurve;
    public double inputHeightEnd;
    public double inputHeightStart;
    public PQSMod_VertexHeightNoiseVertHeightCurve3.RidgedNoise ridgedAdd;
    public PQSMod_VertexHeightNoiseVertHeightCurve3.RidgedNoise ridgedSub;
    public partial class RidgedNoise
    {
        public RidgedNoise() { }
        public double frequency;
        public double lacunarity;
        public int octaves;
        public LibNoise.NoiseQuality quality;
        public int seed;
    }
    public partial class SimplexNoise
    {
        public SimplexNoise() { }
        public double frequency;
        public int octaves;
        public double persistence;
        public int seed;
    }
}

public partial class PQSMod_VertexHeightOblate : PQSMod
{
    public double height;
    public double pow;
}

public partial class PQSMod_VertexHeightOffset : PQSMod
{
    public double offset;
}

public partial class PQSMod_VertexNoise : PQSMod
{
    public float falloff;
    public float mesaVsPlainsBias;
    public float noiseDeformity;
    public int noisePasses;
    public float plainSmoothness;
    public float plainsVsMountainSmoothness;
    public float plainsVsMountainThreshold;
    public int seed;
    public float smoothness;
}

public partial class PQSMod_VertexPlanet : PQSMod
{
    public bool buildHeightColors;
    public double colorDeformity;
    public PQSMod_VertexPlanet.SimplexWrapper continental;
    public PQSMod_VertexPlanet.SimplexWrapper continentalRuggedness;
    public PQSMod_VertexPlanet.NoiseModWrapper continentalSharpness;
    public PQSMod_VertexPlanet.SimplexWrapper continentalSharpnessMap;
    public double deformity;
    public PQSMod_VertexPlanet.LandClass[] landClasses;
    public double oceanDepth;
    public double oceanLevel;
    public bool oceanSnap;
    public double oceanStep;
    public int seed;
    public double terrainRidgeBalance;
    public double terrainRidgesMax;
    public double terrainRidgesMin;
    public double terrainShapeEnd;
    public double terrainShapeStart;
    public double terrainSmoothing;
    public PQSMod_VertexPlanet.SimplexWrapper terrainType;
    public partial class LandClass
    {
        public LandClass(string p0, double p1, double p2, UnityEngine.Color p3, UnityEngine.Color p4, double p5) { }
        public UnityEngine.Color baseColor;
        public UnityEngine.Color colorNoise;
        public double colorNoiseAmount;
        public PQSMod_VertexPlanet.SimplexWrapper colorNoiseMap;
        public double fractalEnd;
        public double fractalStart;
        public double get_endHeight() { return default; }
        public double get_fractalDelta() { return default; }
        public double get_startHeight() { return default; }
        public bool lerpToNext;
        public string name;
        public void set_endHeight(double p0) { }
        public void set_fractalDelta(double p0) { }
        public void set_startHeight(double p0) { }
    }
    public partial class NoiseModWrapper
    {
        public NoiseModWrapper(double p0, int p1, double p2, double p3) { }
        public double deformity;
        public double frequency;
        public int get_seed() { return default; }
        public int octaves;
        public double persistance;
        public void set_seed(int p0) { }
    }
    public partial class SimplexWrapper
    {
        public SimplexWrapper(PQSMod_VertexPlanet.SimplexWrapper p0) { }
        public SimplexWrapper(double p0, double p1, double p2, double p3) { }
        public void Setup(int p0) { }
        public double deformity;
        public double frequency;
        public Simplex get_simplex() { return default; }
        public double octaves;
        public double persistance;
    }
}

public partial class PQSMod_VertexRidgedAltitudeCurve : PQSMod
{
    public float deformity;
    public float ridgedAddFrequency;
    public float ridgedAddLacunarity;
    public int ridgedAddOctaves;
    public int ridgedAddSeed;
    public float ridgedMinimum;
    public LibNoise.NoiseQuality ridgedMode;
    public UnityEngine.AnimationCurve simplexCurve;
    public double simplexFrequency;
    public double simplexHeightEnd;
    public double simplexHeightStart;
    public double simplexOctaves;
    public double simplexPersistence;
    public int simplexSeed;
}

public partial class PQSMod_VertexSimplexColorRGB : PQSMod
{
    public float bBlend;
    public float blend;
    public double frequency;
    public float gBlend;
    public double octaves;
    public double persistence;
    public float rBlend;
    public int seed;
}

public partial class PQSMod_VertexSimplexHeight : PQSMod
{
    public double deformity;
    public double frequency;
    public double octaves;
    public double persistence;
    public int seed;
}

public partial class PQSMod_VertexSimplexHeightAbsolute : PQSMod
{
    public double deformity;
    public double frequency;
    public double octaves;
    public double persistence;
    public int seed;
}

public partial class PQSMod_VertexSimplexHeightFlatten : PQSMod
{
    public double cutoff;
    public double deformity;
    public double frequency;
    public double octaves;
    public double persistence;
    public int seed;
}

public partial class PQSMod_VertexSimplexHeightMap : PQSMod
{
    public double deformity;
    public double frequency;
    public float heightEnd;
    public MapSO heightMap;
    public float heightStart;
    public double octaves;
    public double persistence;
    public int seed;
}

public partial class PQSMod_VertexSimplexMultiChromatic : PQSMod
{
    public double alphaFrequency;
    public double alphaOctaves;
    public double alphaPersistence;
    public int alphaSeed;
    public float blend;
    public double blueFrequency;
    public double blueOctaves;
    public double bluePersistence;
    public int blueSeed;
    public double greenFrequency;
    public double greenOctaves;
    public double greenPersistence;
    public int greenSeed;
    public double redFrequency;
    public double redOctaves;
    public double redPersistence;
    public int redSeed;
}

public partial class PQSMod_VertexSimplexNoiseColor : PQSMod
{
    public float blend;
    public UnityEngine.Color colorEnd;
    public UnityEngine.Color colorStart;
    public double frequency;
    public double octaves;
    public double persistence;
    public int seed;
}

public partial class PQSMod_VertexVoronoi : PQSMod
{
    public double deformation;
    public double voronoiDisplacement;
    public bool voronoiEnableDistance;
    public double voronoiFrequency;
    public int voronoiSeed;
}

public partial class PQSMod_VoronoiCraters : PQSMod
{
    public bool DebugColorMapping;
    public float colorOpacity;
    public UnityEngine.Gradient craterColourRamp;
    public UnityEngine.AnimationCurve craterCurve;
    public double deformation;
    public float jitter;
    public UnityEngine.AnimationCurve jitterCurve;
    public float jitterHeight;
    public float rFactor;
    public float rOffset;
    public double simplexFrequency;
    public double simplexOctaves;
    public double simplexPersistence;
    public int simplexSeed;
    public double voronoiDisplacement;
    public double voronoiFrequency;
    public int voronoiSeed;
}

public partial class PQSROCControl : PQSMod
{
    public string currentCBName;
}

public partial class ProceduralAsteroid : MonoBehaviour
{
}

public partial class ProceduralComet : MonoBehaviour
{
}

public partial class ProceduralSpaceObject
{
    public float radius;
}

public partial class ProtoVessel
{
    public bool landed;
    public string launchedFrom;
    public bool splashed;
}

public partial class PSpaceObject : MonoBehaviour
{
    public UnityEngine.Mesh colliderMesh;
    public UnityEngine.Mesh visualMesh;
}

public partial class PSystemSetup
{
    public PSystemSetup.SpaceCenterFacility[] get_SpaceCenterFacilities() { return System.Array.Empty<PSystemSetup.SpaceCenterFacility>(); }
    public string pqsToActivate;
    public partial class SpaceCenterFacility
    {
        public CelestialBody hostBody;
        public string pqsName;
    }
}

public partial class ScaledCamera
{
    public UnityEngine.Camera cam;
    public UnityEngine.Camera galaxyCamera;
    public static ScaledCamera get_Instance() { return default; }
}

public partial class ScaledSpaceFader
{
}

public partial class ScreenMessage
{
    public ScreenMessagesText textInstance;
}

public partial class ScreenMessagesText
{
    public TMPro.TextMeshProUGUI text;
}

public partial class Simplex
{
    public Simplex(int p0, double p1, double p2, double p3) { }
}

public partial class SkySphereControl : MonoBehaviour
{
    public Sun sunRef;
}

public partial class SpaceCenter
{
    public void Start() { }
}

public partial class SpaceCenterCamera2 : MonoBehaviour
{
    public void OnSceneSwitch(GameScenes p0) { }
    public void ResetCamera() { }
    public float altitudeInitial;
    public UnityEngine.Transform cameraTransform;
    public UnityEngine.Transform initialPosition;
    public string initialPositionTransformName;
    public PQS pqs;
    public string pqsName;
    public SurfaceObject srfPivot;
    public UnityEngine.Transform t;
}

public partial class SpaceObjectCollider : MonoBehaviour
{
    public SpaceObjectCollider.Chunk[] chunks;
    public int colliderGensPerFrame;
    public int marchStepsPerFrame;
    public int meshGensPerFrame;
    public float rangeScale;
    public partial class Chunk
    {
        public bool SetNeighbour(int p0, int p1, SpaceObjectCollider.Chunk p2) { return default; }
        public int i0;
        public int i1;
        public int i2;
        public UnityEngine.Vector3 srfRadial;
    }
    public partial class CompositeSolid
    {
        public UnityEngine.Vector3 GetSrfRadial() { return default; }
        public UnityEngine.Color color;
        public UnityEngine.Mesh mesh;
        public UnityEngine.Vector3[] normals;
        public int[] tris;
        public UnityEngine.Vector3[] verts;
    }
}

public partial class Sun
{
    public float shadowBiasSpaceCentre;
    public Vector3d sunRotation;
}

public partial class SunCoronas
{
    public float Rotation;
    public int Speed;
    public float scaleLimitX;
    public float scaleLimitY;
    public float scaleSpeed;
    public float updateInterval;
}

public partial class SunFlare
{
    public void OnDestroy() { }
}

public partial class SunShaderController
{
    public UnityEngine.AnimationCurve curve0;
    public UnityEngine.AnimationCurve curve1;
    public UnityEngine.AnimationCurve curve2;
    public UnityEngine.AnimationCurve curve3;
    public float frequency0;
    public float frequency1;
    public float frequency2;
    public float frequency3;
    public float speedFactor;
    public bool usePlanetariumTime;
}

public partial class SurfaceObject : MonoBehaviour
{
    public static SurfaceObject Create(UnityEngine.GameObject p0, CelestialBody p1, int p2, KFSMUpdateMode p3) { return default; }
}

public partial class TransformExtension
{
    public static void NestToParent(UnityEngine.Transform p0, UnityEngine.Transform p1) { }
}

public partial class UISkinDef
{
    public UIStyle[] customStyles;
}

public partial class UISkinManager
{
    public static UnityEngine.GameObject GetPrefab(string p0) { return default; }
}

public partial struct Vector3d
{
    public static double AngleBetween(Vector3d p0, Vector3d p1) { return default; }
}

public partial class Vessel
{
    public bool directSunlight;
    public string launchedFrom;
    public UnityEngine.Vector3 localCoM;
    public double solarFlux;
}


namespace CommNet
{
    public partial class CommNetHome : MonoBehaviour
    {
        public bool isKSC;
    }

}

namespace DDSHeaders
{
    public partial class DDSHeader
    {
    }

    public partial class DDSHeaderDX10
    {
    }

    public enum DDSPixelFormatCaps { }
    public partial class DDSValues
    {
        public static uint uintDXT2;
        public static uint uintDXT4;
    }

    public enum DXGI_FORMAT { }
}

namespace KSP.UI
{
    public partial class DialogMouseEnterControlLock : MonoBehaviour
    {
        public string lockName;
    }

    public partial class GenericCascadingList
    {
        public KSP.UI.UIListItem CreateBody(string p0, string p1) { return default; }
        public KSP.UI.UIListItem CreateFooter() { return default; }
        public KSP.UI.UIListItem CreateHeader(string p0, ref UnityEngine.UI.Button p1, bool p2) { return default; }
        public void Setup(KSP.UI.UIList p0) { }
        public KSP.UI.UICascadingList ruiList;
    }

}

namespace KSP.UI.Screens
{
    public partial class KbApp
    {
        public KSP.UI.Screens.KbAppFrame appFrame;
    }

    public partial class KbAppFrame : MonoBehaviour
    {
        public KSP.UI.UIList scrollList;
    }

    public partial class RDPlanetListItemContainer : MonoBehaviour
    {
        public TMPro.TextMeshProUGUI label_planetName;
        public new string name;
        public UnityEngine.GameObject planet;
    }

}

namespace LibNoise
{
    public partial class Billow
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public double get_Persistence() { return default; }
        public int get_Seed() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
        public void set_Persistence(double p0) { }
        public void set_Seed(int p0) { }
    }

    public partial class Cylinders
    {
        public double get_Frequency() { return default; }
        public void set_Frequency(double p0) { }
    }

    public partial class FastBillow
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public double get_Persistence() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
        public void set_Persistence(double p0) { }
    }

    public partial class FastNoise
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public double get_Persistence() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
        public void set_Persistence(double p0) { }
    }


    public partial class FastRidgedMultifractal
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
    }

    public partial class FastTurbulence
    {
        public FastTurbulence(LibNoise.IModule p0) { }
        public double get_Frequency() { return default; }
        public double get_Power() { return default; }
        public int get_Roughness() { return default; }
        public int get_Seed() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Power(double p0) { }
        public void set_Roughness(int p0) { }
        public void set_Seed(int p0) { }
    }

    public partial class Perlin
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public double get_Persistence() { return default; }
        public int get_Seed() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
        public void set_Persistence(double p0) { }
        public void set_Seed(int p0) { }
    }

    public partial class RidgedMultifractal
    {
        public double get_Frequency() { return default; }
        public double get_Lacunarity() { return default; }
        public LibNoise.NoiseQuality get_NoiseQuality() { return default; }
        public int get_OctaveCount() { return default; }
        public int get_Seed() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Lacunarity(double p0) { }
        public void set_NoiseQuality(LibNoise.NoiseQuality p0) { }
        public void set_OctaveCount(int p0) { }
        public void set_Seed(int p0) { }
    }

    public partial class Spheres
    {
        public double get_Frequency() { return default; }
        public void set_Frequency(double p0) { }
    }

    public partial class Turbulence
    {
        public Turbulence(LibNoise.IModule p0) { }
        public double get_Frequency() { return default; }
        public double get_Power() { return default; }
        public int get_Roughness() { return default; }
        public int get_Seed() { return default; }
        public void set_Frequency(double p0) { }
        public void set_Power(double p0) { }
        public void set_Roughness(int p0) { }
        public void set_Seed(int p0) { }
    }

    public partial class Voronoi
    {
        public double get_Displacement() { return default; }
        public bool get_DistanceEnabled() { return default; }
        public double get_Frequency() { return default; }
        public int get_Seed() { return default; }
        public void set_Displacement(double p0) { }
        public void set_DistanceEnabled(bool p0) { }
        public void set_Frequency(double p0) { }
        public void set_Seed(int p0) { }
    }

}

namespace LibNoise.Modifiers
{
    public partial class AbsoluteOutput
    {
        public AbsoluteOutput(LibNoise.IModule p0) { }
    }

    public partial class Add
    {
        public Add(LibNoise.IModule p0, LibNoise.IModule p1) { }
    }

    public partial class BiasOutput
    {
        public BiasOutput(LibNoise.IModule p0, double p1) { }
        public double get_Bias() { return default; }
        public void set_Bias(double p0) { }
    }

    public partial class Blend
    {
        public Blend(LibNoise.IModule p0, LibNoise.IModule p1, LibNoise.IModule p2) { }
    }

    public partial class ClampOutput
    {
        public ClampOutput(LibNoise.IModule p0) { }
        public void SetBounds(double p0, double p1) { }
        public double get_LowerBound() { return default; }
        public double get_UpperBound() { return default; }
    }

    public partial class Constant
    {
        public Constant(double p0) { }
        public double get_Value() { return default; }
        public void set_Value(double p0) { }
    }

    public partial class DisplaceInput
    {
        public DisplaceInput(LibNoise.IModule p0, LibNoise.IModule p1, LibNoise.IModule p2, LibNoise.IModule p3) { }
    }

    public partial class ExponentialOutput
    {
        public ExponentialOutput(LibNoise.IModule p0, double p1) { }
        public double get_Exponent() { return default; }
        public void set_Exponent(double p0) { }
    }

    public partial class InvertInput
    {
        public InvertInput(LibNoise.IModule p0) { }
    }

    public partial class InvertOutput
    {
        public InvertOutput(LibNoise.IModule p0) { }
    }

    public partial class LargerOutput
    {
        public LargerOutput(LibNoise.IModule p0, LibNoise.IModule p1) { }
    }

    public partial class Multiply
    {
        public Multiply(LibNoise.IModule p0, LibNoise.IModule p1) { }
    }

    public partial class Power
    {
        public Power(LibNoise.IModule p0, LibNoise.IModule p1) { }
    }

    public partial class RotateInput
    {
        public RotateInput(LibNoise.IModule p0, double p1, double p2, double p3) { }
        public void SetAngles(double p0, double p1, double p2) { }
    }

    public partial class ScaleBiasOutput
    {
        public ScaleBiasOutput(LibNoise.IModule p0) { }
        public double get_Bias() { return default; }
        public double get_Scale() { return default; }
        public void set_Bias(double p0) { }
        public void set_Scale(double p0) { }
    }

    public partial class ScaleInput
    {
        public ScaleInput(LibNoise.IModule p0, double p1, double p2, double p3) { }
        public double get_X() { return default; }
        public double get_Y() { return default; }
        public double get_Z() { return default; }
        public void set_X(double p0) { }
        public void set_Y(double p0) { }
        public void set_Z(double p0) { }
    }

    public partial class ScaleOutput
    {
        public ScaleOutput(LibNoise.IModule p0, double p1) { }
        public double get_Scale() { return default; }
        public void set_Scale(double p0) { }
    }

    public partial class Select
    {
        public Select(LibNoise.IModule p0, LibNoise.IModule p1, LibNoise.IModule p2) { }
        public void SetBounds(double p0, double p1) { }
        public void set_EdgeFalloff(double p0) { }
    }

    public partial class SmallerOutput
    {
        public SmallerOutput(LibNoise.IModule p0, LibNoise.IModule p1) { }
    }

    public partial class Terrace
    {
        public Terrace(LibNoise.IModule p0) { }
        public bool get_InvertTerraces() { return default; }
        public void set_InvertTerraces(bool p0) { }
    }

    public partial class TranslateInput
    {
        public TranslateInput(LibNoise.IModule p0, double p1, double p2, double p3) { }
        public double get_X() { return default; }
        public double get_Y() { return default; }
        public double get_Z() { return default; }
        public void set_X(double p0) { }
        public void set_Y(double p0) { }
        public void set_Z(double p0) { }
    }

}

namespace UnityEngine
{
    public partial struct QuaternionD
    {
        public static UnityEngine.QuaternionD Euler(double p0, double p1, double p2) { return default; }
    }

}

