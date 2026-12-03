// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1648 (ADR-020): the marker the aerodynamics mod puts on its jobs (modsigs: Unity.Burst.BurstCompileAttribute::.ctor()). Nothing compiles them
// ahead of time here: a marked job runs as ordinary managed code (plan 1634's job rule).
namespace Unity.Burst
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Assembly)]
    public class BurstCompileAttribute : Attribute
    {
        public BurstCompileAttribute()
        {
        }
    }
}
