// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1835: the range marker the collections library puts on its index arithmetic (modsigs: AssumeRangeAttribute::.ctor(Int64, Int64)). A marker only.
namespace Unity.Burst.CompilerServices
{
    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.ReturnValue | AttributeTargets.Field)]
    public sealed class AssumeRangeAttribute : Attribute
    {
        public AssumeRangeAttribute(long min, long max) { }
    }
}
