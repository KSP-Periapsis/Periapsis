// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace UnityEngine
{
    // Plan 1803: the physics material a mod's type names as a field; an empty stand-in so the type loads.
    public class PhysicMaterial : Object
    {
        // Plan 1851: the friction a mod sets on a collider's material (Kopernicus's terrain colliders); kept, not simulated.
        public float dynamicFriction { get; set; }

        /// <summary>Plan 1851: the static friction a mod sets on the same material; kept, not simulated.</summary>
        public float staticFriction { get; set; }

        /// <summary>Plan 1851: the bounciness a mod sets on the same material; kept, not simulated.</summary>
        public float bounciness { get; set; }

        /// <summary>Plan 1851: how the two colliders' frictions and bounciness combine (Kopernicus's collider standardisation sets both).</summary>
        public PhysicMaterialCombine frictionCombine { get; set; }

        public PhysicMaterialCombine bounceCombine { get; set; }
    }

    /// <summary>Plan 1851: the combine rule of a physics material (the engine's four values).</summary>
    public enum PhysicMaterialCombine
    {
        Average = 0,
        Minimum = 1,
        Multiply = 2,
        Maximum = 3,
    }
}
