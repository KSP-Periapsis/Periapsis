// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1648 (ADR-020): the engine vendor's maths package, as the aerodynamics mod binds to it (modsigs over its two DLLs: the types bool2, float2, float3,
// float4x4, int2, uint3, quaternion and math, and the members listed below). The game ships no copy (the reference install's managed folder has none [C]);
// the mod expects one from elsewhere. Semantics are the package's documented ones (column vectors, column-major matrices) [P].
namespace Unity.Mathematics
{
    public struct bool2
    {
        public bool x;
        public bool y;

        public bool2(bool x, bool y)
        {
            this.x = x;
            this.y = y;
        }
    }

    public struct float2
    {
        public float x;
        public float y;

        public float2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }
    }

    public struct float3
    {
        public float x;
        public float y;
        public float z;

        public float3(float v)
        {
            x = v;
            y = v;
            z = v;
        }

        public float3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static float3 operator +(float3 a, float b) => new float3(a.x + b, a.y + b, a.z + b);

        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);

        public static float3 operator -(float3 a, float b) => new float3(a.x - b, a.y - b, a.z - b);

        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);

        public static float3 operator *(float a, float3 b) => new float3(a * b.x, a * b.y, a * b.z);

        public static float3 operator *(float3 a, float b) => new float3(a.x * b, a.y * b, a.z * b);

        public static float3 operator /(float3 a, float3 b) => new float3(a.x / b.x, a.y / b.y, a.z / b.z);

        public static implicit operator float3(UnityEngine.Vector3 v) => new float3(v.x, v.y, v.z);

        public static implicit operator UnityEngine.Vector3(float3 v) => new UnityEngine.Vector3(v.x, v.y, v.z);
    }

    public struct float4
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public float4(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }
    }

    public struct int2
    {
        public int x;
        public int y;

        public int2(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public static implicit operator int2(int v) => new int2(v, v);

        public static bool2 operator ==(int2 a, int2 b) => new bool2(a.x == b.x, a.y == b.y);

        public static bool2 operator !=(int2 a, int2 b) => new bool2(a.x != b.x, a.y != b.y);

        public override bool Equals(object obj) => obj is int2 o && o.x == x && o.y == y;

        public override int GetHashCode() => x * 397 ^ y;
    }

    public struct uint3
    {
        public uint x;
        public uint y;
        public uint z;

        public uint3(uint x, uint y, uint z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }
    }

    /// <summary>A unit quaternion (x, y, z, w in <see cref="value"/>).</summary>
    public struct quaternion
    {
        public float4 value;

        public quaternion(float x, float y, float z, float w) => value = new float4(x, y, z, w);

        public static quaternion LookRotation(float3 forward, float3 up)
        {
            var q = UnityEngine.Quaternion.LookRotation(forward, up);
            return new quaternion(q.x, q.y, q.z, q.w);
        }
    }

    /// <summary>A 4 x 4 matrix, kept as an engine matrix (the same column-vector convention).</summary>
    public struct float4x4
    {
        internal UnityEngine.Matrix4x4 M;

        public static float4x4 TRS(float3 translation, quaternion rotation, float3 scale) => new float4x4
        {
            M = UnityEngine.Matrix4x4.Translate(translation)
                * UnityEngine.Matrix4x4.Rotate(new UnityEngine.Quaternion(rotation.value.x, rotation.value.y, rotation.value.z, rotation.value.w))
                * UnityEngine.Matrix4x4.Scale(scale),
        };

        public static implicit operator float4x4(UnityEngine.Matrix4x4 m) => new float4x4 { M = m };

        public static implicit operator UnityEngine.Matrix4x4(float4x4 m) => m.M;
    }

    public static class math
    {
        public static bool all(bool2 b) => b.x && b.y;

        public static bool any(bool2 b) => b.x || b.y;

        public static int max(int a, int b) => Math.Max(a, b);

        public static int min(int a, int b) => Math.Min(a, b);

        public static float max(float a, float b) => Math.Max(a, b);

        public static float min(float a, float b) => Math.Min(a, b);

        public static float3 max(float3 a, float3 b) => new float3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));

        public static float3 min(float3 a, float3 b) => new float3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));

        public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        public static float3 normalize(float3 v) => v * (1f / (float)Math.Sqrt(dot(v, v)));

        /// <summary>The matrix's rotation and scale applied to a direction (no translation).</summary>
        public static float3 rotate(float4x4 m, float3 v) => m.M.MultiplyVector(v);

        /// <summary>The matrix applied to a point.</summary>
        public static float3 transform(float4x4 m, float3 v) => m.M.MultiplyPoint3x4(v);

        public static float4x4 inverse(float4x4 m) => new float4x4 { M = m.M.inverse };

        public static float4x4 mul(float4x4 a, float4x4 b) => new float4x4 { M = a.M * b.M };
    }
}
