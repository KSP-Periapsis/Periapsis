// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;

// Plan 1887: the stand-in members and types the Kopernicus body path (Configuration, Components and the callees in Kopernicus.dll) names. Generated from
// the census (ModLoadCensusTests, PERIAPSIS_BODY_GAPS_OUT): one partial declaration per owner, neutral bodies, names and signatures as the census reads them.

namespace UnityEngine
{
    public partial class ParticleSystem
    {
        public UnityEngine.ParticleSystem.CollisionModule get_collision() { return default; }
        public UnityEngine.ParticleSystem.ShapeModule get_shape() { return default; }
        public class CollisionModule
        {
            public void set_bounce(UnityEngine.ParticleSystem.MinMaxCurve p0) { }
            public void set_enableDynamicColliders(bool p0) { }
            public void set_enabled(bool p0) { }
            public void set_type(UnityEngine.ParticleSystemCollisionType p0) { }
        }
        public partial struct MinMaxCurve
        {
            public static UnityEngine.ParticleSystem.MinMaxCurve op_Implicit(float p0) { return default; }
        }
        public partial struct MinMaxGradient
        {
            public MinMaxGradient(UnityEngine.Color p0, UnityEngine.Color p1) { }
        }
        public class ShapeModule
        {
            public void set_enabled(bool p0) { }
            public void set_mesh(UnityEngine.Mesh p0) { }
            public void set_shapeType(UnityEngine.ParticleSystemShapeType p0) { }
        }
    }

    public enum ParticleSystemCollisionType { }
    public enum ParticleSystemRenderMode { }
    public enum ParticleSystemShapeType { }
}

