// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1887: the generic engine members the Kopernicus body path calls (GetComponent-family, Instantiate, the job runner and the raw texture data
// of the biome map). The census lists each generic definition by its arity; the bodies are neutral (nothing is loaded through the stand-ins).

namespace Unity.Jobs
{
    public partial class IJobParallelForExtensions
    {
        public static void Run<T>(T p0, int p1) { }
    }
}

namespace UnityEngine
{
    public partial class GameObject
    {
        public T GetComponentInChildren<T>(bool p0) { return default; }
    }

    public partial class Component
    {
        public bool TryGetComponent<T>(out T p0) { p0 = default; return false; }
    }

    public partial class Object
    {
        public static T Instantiate<T>(T p0, Vector3 p1, Quaternion p2, Transform p3) { return default; }
    }

    public partial class Texture2D
    {
        /// <summary>
        /// Plan 1919: the bytes a bundle texture holds as the file stores them (compressed for a DXT format), or null for a texture made from code.
        /// </summary>
        public byte[] PeriapsisStoredBytes { get; set; }

        /// <summary>
        /// Plan 1919: the texture's raw data viewed as <typeparamref name="T"/>. A bundle texture gives the bytes its file stores (the engine's raw data,
        /// in the format's size, which is what KSPTextureLoader's CPU path checks); any other gives its pixels (Color32: RGBA bytes, the same memory).
        /// A texture with neither (a load by name) gives an empty array. Before this, the call returned nothing and every map failed its size check.
        /// </summary>
        public Unity.Collections.NativeArray<T> GetRawTextureData<T>() where T : struct
        {
            ReadOnlySpan<byte> bytes = PeriapsisStoredBytes is { } stored
                ? stored
                : System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<Color32>(_pixels));
            var items = new T[bytes.Length / System.Runtime.CompilerServices.Unsafe.SizeOf<T>()];
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, T>(bytes).Slice(0, items.Length).CopyTo(items);
            return new Unity.Collections.NativeArray<T>(items, Unity.Collections.Allocator.Persistent);
        }
        public void LoadRawTextureData<T>(Unity.Collections.NativeArray<T> p0) where T : struct { }
    }
}
