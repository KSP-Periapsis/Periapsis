// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Unity.Burst
{
    // Plan 1803: the burst-compiled static container the collections library names as a field type; a plain value holder so the type loads.
    // Plan 1835: the members the collections library (KSPBurst's Unity.Collections.dll) calls: Data (a reference to the value) and GetOrCreateUnsafe.
    // Nothing is shared between processes here: each container holds its own value.
    public struct SharedStatic<T> where T : struct
    {
        // A struct cannot return a reference to its own field, so the value sits in a one-element array made on first use.
        private T[] _cell;

        public ref T Data
        {
            get
            {
                if (_cell == null)
                    _cell = new T[1];
                return ref _cell[0];
            }
        }

        public T Value
        {
            get => Data;
            set => Data = value;
        }

        public static SharedStatic<T> GetOrCreateUnsafe(uint alignment, long size, long sizeBytes) => new SharedStatic<T>();
    }

    // Plan 1803: the attribute the collections library puts on its static fields (a marker only). The library names it as
    // Unity.Burst.BurstCompiler/StaticTypeReinitAttribute (a nested type, see BurstCompiler.cs); this top-level copy stays for the earlier reference.
    [System.AttributeUsage(System.AttributeTargets.All)]
    public class StaticTypeReinitAttribute : System.Attribute
    {
        public StaticTypeReinitAttribute() { }

        public StaticTypeReinitAttribute(string method) { }
    }
}
