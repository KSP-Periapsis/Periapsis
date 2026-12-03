// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

// Plan 1884: test stand-ins carrying the mod's full type names, so the host's pre-Start hook (KopernicusStarLight.BeforeStart) finds them by name.
// The mod's own types are not in the tests.
namespace Kopernicus.Components
{
    /// <summary>The test's stand-in for Kopernicus's star component: a sun, as the mod's is.</summary>
    public sealed class KopernicusStar : Sun
    {
    }

    /// <summary>The test's stand-in for the light shifter a star's Start reads: the prefab getter returns the component on a new object.</summary>
    public sealed class LightShifter : MonoBehaviour
    {
        public static LightShifter Prefab => new GameObject("p1884-light-shifter").AddComponent<LightShifter>();
    }
}

// Plan 1926: the loader's star component (its full name is the one the host looks for when it adopts the loader's Sun).
namespace Kopernicus.RuntimeUtility
{
    /// <summary>The test's stand-in for the star component Kopernicus's loader adds to a star's scaled body.</summary>
    public sealed class StarComponent : MonoBehaviour
    {
        /// <summary>The body the star component is bound to (its Start binds it; the host re-binds it after a swap).</summary>
        public CelestialBody? CelestialBody { get; private set; }
    }
}
