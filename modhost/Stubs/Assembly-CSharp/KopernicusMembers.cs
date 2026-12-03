// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;

// Plan 1851: members and types the Kopernicus runtime's patches name, found by the digest of a launch run (the missing member's text) and checked
// against Kopernicus.dll's member references (modsigs). Shapes only: each is kept, none is simulated.

public partial class Vessel
{
    /// <summary>The vessel's orbit targeter (Kopernicus's map-target patch reads it; the stand-in has none until the map opens).</summary>
    public OrbitTargeter orbitTargeter;
}

public partial struct Vector3d
{
    /// <summary>The squared length, as the engine's static helper (Kopernicus's star code takes the distance to each star this way).</summary>
    public static double SqrMagnitude(Vector3d v) => v.x * v.x + v.y * v.y + v.z * v.z;
}

public partial class OrbitDriver
{
    /// <summary>Plan 1857: the orbit line's renderer (Kopernicus's visibility patch reads it on each orbit; none is drawn in the stand-in).</summary>
    public OrbitRendererBase Renderer;

    /// <summary>The target an orbit line stands for (Kopernicus's map-target patch reads it on each orbit cast); none in the stand-in until set.</summary>
    public ITargetable Targetable { get; set; }
}

public partial class PlanetariumCamera
{
    /// <summary>The map's first target (Kopernicus's initial-target patch reads and sets it); the stand-in keeps the object.</summary>
    public MapObject initialTarget;
}

public partial class CelestialBody
{
    /// <summary>The body's atmosphere-from-ground object (Kopernicus's star-reference patch reads it); none in the stand-in.</summary>
    public AtmosphereFromGround afg;
}

/// <summary>The flight music's logic (Kopernicus's music patch reads its altitude). No instance is made: the stand-in plays no music.</summary>
public class MusicLogic : MonoBehaviour
{
    public static MusicLogic fetch;

    public double flightMusicSpaceAltitude;
}

namespace SentinelMission
{
    /// <summary>The Sentinel contract type (Kopernicus removes it from the contract types). It is never offered.</summary>
    public class SentinelContract
    {
    }
}
