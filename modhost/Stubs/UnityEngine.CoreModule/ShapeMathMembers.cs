// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace UnityEngine
{
    /// <summary>Plan 1769 (procedural shapes): vector and quaternion members a shape mod's maths calls. Values as the engine's own, to float precision.</summary>
    public partial struct Vector2
    {
        /// <summary>The two-component dot product.</summary>
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;

        /// <summary>Makes this vector length one in place; a vector shorter than 1e-5 becomes zero (the engine's rule [P]).</summary>
        public void Normalize()
        {
            var m = (float)Math.Sqrt(x * x + y * y);
            if (m > 1e-5f)
            {
                x /= m;
                y /= m;
            }
            else
            {
                x = 0f;
                y = 0f;
            }
        }
    }

    /// <summary>Plan 1769 (procedural shapes): quaternion members a shape mod's maths calls.</summary>
    public partial struct Quaternion
    {
        /// <summary>The unit quaternion of this one (identity when it is zero).</summary>
        public Quaternion normalized
        {
            get
            {
                var m = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
                return m > 1e-6f ? new Quaternion(x / m, y / m, z / m, w / m) : identity;
            }
        }

        /// <summary>Equal rotations: the dot product is within 1e-6 of one (the engine's comparison [P]).</summary>
        public static bool operator ==(Quaternion a, Quaternion b) => Dot(a, b) > 1f - 1e-6f;

        public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);

        /// <summary>The rotation as an angle in degrees about an axis (the axis is x when the angle is zero).</summary>
        public void ToAngleAxis(out float angle, out Vector3 axis)
        {
            var q = normalized;
            var w0 = Math.Max(-1.0, Math.Min(1.0, q.w));
            angle = (float)(2.0 * Math.Acos(w0) * 180.0 / Math.PI);
            var s = Math.Sqrt(1.0 - w0 * w0);
            axis = s < 1e-6 ? new Vector3(1f, 0f, 0f) : new Vector3((float)(q.x / s), (float)(q.y / s), (float)(q.z / s));
        }
    }

    /// <summary>Plan 1769 (procedural shapes): the engine's rounding functions.</summary>
    public static partial class Mathf
    {
        /// <summary>The smallest whole number not below <paramref name="f"/>.</summary>
        public static float Ceil(float f) => (float)Math.Ceiling(f);
    }

    /// <summary>Plan 1769: a mesh's tangents. Nothing here draws from them, so they are not recalculated [H].</summary>
    public partial class Mesh
    {
        public void RecalculateTangents()
        {
        }
    }
}
