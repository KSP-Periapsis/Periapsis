// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1642 (ADR-020): the engine members the autopilot mod and the flight engineer bind (modsigs of MechJeb2.dll and KerbalEngineer.dll), as the
// engine vendor's public script reference describes them. Lights and the camera's projection are kept, not used (nothing renders here) [H].
namespace JetBrains.Annotations
{
    /// <summary>Marks a member used by reflection (no effect).</summary>
    [AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = true)]
    public sealed class UsedImplicitlyAttribute : Attribute
    {
    }
}

namespace UnityEngine
{
    public enum LightType
    {
        Spot = 0,
        Directional = 1,
        Point = 2,
        Area = 3,
    }

    public enum LightShadows
    {
        None = 0,
        Hard = 1,
        Soft = 2,
    }

    public enum LightRenderMode
    {
        Auto = 0,
        ForcePixel = 1,
        ForceVertex = 2,
    }

    public sealed partial class Light
    {
        public LightType type { get; set; } = LightType.Point;

        public LightShadows shadows { get; set; }

        public LightRenderMode renderMode { get; set; }
    }

    public partial class Texture2D
    {
        private static Texture2D _black;

        /// <summary>A 4 x 4 black texture.</summary>
        public static Texture2D blackTexture => _black ??= new Texture2D(4, 4);
    }

    public partial struct Vector3
    {
        /// <summary>Makes <paramref name="normal"/> unit length and <paramref name="tangent"/> unit length and at right angles to it.</summary>
        public static void OrthoNormalize(ref Vector3 normal, ref Vector3 tangent)
        {
            normal = normal.normalized;
            tangent = (tangent - normal * Dot(tangent, normal)).normalized;
        }

        /// <summary>The angle between two vectors in degrees, signed by the turn about <paramref name="axis"/>.</summary>
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            var angle = Angle(from, to);
            return Dot(axis, Cross(from, to)) < 0f ? -angle : angle;
        }
    }

    public partial struct Vector4
    {
        public static bool operator ==(Vector4 a, Vector4 b) => Math.Abs(a.x - b.x) < 1e-5f && Math.Abs(a.y - b.y) < 1e-5f && Math.Abs(a.z - b.z) < 1e-5f && Math.Abs(a.w - b.w) < 1e-5f;

        public static bool operator !=(Vector4 a, Vector4 b) => !(a == b);

        public override bool Equals(object obj) => obj is Vector4 v && this == v;

        public override int GetHashCode() => HashCode.Combine(x, y, z, w);
    }

    public partial struct Rect
    {
        public Vector2 min
        {
            get => new Vector2(xMin, yMin);
            set
            {
                xMin = value.x;
                yMin = value.y;
            }
        }

        public Vector2 max
        {
            get => new Vector2(xMax, yMax);
            set
            {
                xMax = value.x;
                yMax = value.y;
            }
        }
    }

    public partial class Camera
    {
        /// <summary>The camera rendering now: the main camera [H].</summary>
        public static Camera current => main;

        public Matrix4x4 projectionMatrix { get; set; } = Matrix4x4.identity;
    }
}
