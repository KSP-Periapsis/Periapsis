// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1610 (ADR-020): the engine's value types a compiled mod binds to. Fields stay fields (x, y, z, w; r, g, b, a) because a mod's
// field reference to them must resolve. Formulas are the ordinary vector and quaternion algebra the script reference describes.
namespace UnityEngine
{
    /// <summary>
    /// Plan 1851: the engine's exception type for a failed engine call. Kopernicus and the Earth-Visual mod name it (their catch and log paths load it,
    /// and a missing type threw TypeLoadException on the mod's first use). Same constructors as the engine's.
    /// </summary>
    public class UnityException : Exception
    {
        public UnityException() { }

        public UnityException(string message) : base(message) { }

        public UnityException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// Plan 1615: a key (Near Future Electrical names it in a legacy input query). The layer never reports a key down, so only the type must exist;
    /// the one member is the script reference's "no key" [P]. A mod's compiled constant passes through as its number.
    /// </summary>
    public enum KeyCode
    {
        None = 0,
        // Plan 1631: letter keys the game's default bindings name (script reference values: the lower-case character codes [P]).
        B = 98,
        A = 97,
        C = 99,
        D = 100,
        E = 101,
        F = 102,
        G = 103,
        H = 104,
        J = 106,
        L = 108,
        M = 109,
        N = 110,
        O = 111,
        P = 112,
        Q = 113,
        R = 114,
        S = 115,
        T = 116,
        U = 117,
        V = 118,
        W = 119,
        X = 120,
        Y = 121,
        Z = 122,
        I = 105,
        K = 107,
        // Plan 2109: the digits and backslash (character codes [P]); a key named in a formatter prints its name, not its number.
        Backslash = 92,
        Alpha0 = 48, Alpha1 = 49, Alpha2 = 50, Alpha3 = 51, Alpha4 = 52, Alpha5 = 53, Alpha6 = 54, Alpha7 = 55, Alpha8 = 56, Alpha9 = 57,
        // Plan 1625: the modifier keys (script reference values [P]).
        RightShift = 303,
        LeftShift = 304,
        RightControl = 305,
        LeftControl = 306,
        RightAlt = 307,
        LeftAlt = 308,
        // Plan 2119 (slice 2): the rest of the script reference's keys. KIS reads its keys from its settings file by name (Enum.Parse over this type: "Tab", "Alpha1")
        // and the head forwards the player's keyboard, so every key a player can press has its name and value here (script reference values [P]).
        Backspace = 8, Tab = 9, Clear = 12, Return = 13, Pause = 19, Escape = 27, Space = 32,
        Exclaim = 33, DoubleQuote = 34, Hash = 35, Dollar = 36, Percent = 37, Ampersand = 38, Quote = 39, LeftParen = 40, RightParen = 41,
        Asterisk = 42, Plus = 43, Comma = 44, Minus = 45, Period = 46, Slash = 47,
        Colon = 58, Semicolon = 59, Less = 60, Equals = 61, Greater = 62, Question = 63, At = 64,
        LeftBracket = 91, RightBracket = 93, Caret = 94, Underscore = 95, BackQuote = 96,
        LeftCurlyBracket = 123, Pipe = 124, RightCurlyBracket = 125, Tilde = 126, Delete = 127,
        Keypad0 = 256, Keypad1 = 257, Keypad2 = 258, Keypad3 = 259, Keypad4 = 260, Keypad5 = 261, Keypad6 = 262, Keypad7 = 263, Keypad8 = 264, Keypad9 = 265,
        KeypadPeriod = 266, KeypadDivide = 267, KeypadMultiply = 268, KeypadMinus = 269, KeypadPlus = 270, KeypadEnter = 271, KeypadEquals = 272,
        UpArrow = 273, DownArrow = 274, RightArrow = 275, LeftArrow = 276, Insert = 277, Home = 278, End = 279, PageUp = 280, PageDown = 281,
        F1 = 282, F2 = 283, F3 = 284, F4 = 285, F5 = 286, F6 = 287, F7 = 288, F8 = 289, F9 = 290, F10 = 291, F11 = 292, F12 = 293, F13 = 294, F14 = 295, F15 = 296,
        Numlock = 300, CapsLock = 301, ScrollLock = 302,
        RightApple = 309, RightCommand = 309, LeftApple = 310, LeftCommand = 310, LeftWindows = 311, RightWindows = 312, AltGr = 313,
        Help = 315, Print = 316, SysReq = 317, Break = 318, Menu = 319,
        Mouse0 = 323, Mouse1 = 324, Mouse2 = 325, Mouse3 = 326, Mouse4 = 327, Mouse5 = 328, Mouse6 = 329,
    }

    public partial struct Vector3 : IEquatable<Vector3>
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public Vector3(float x, float y) : this(x, y, 0f)
        {
        }

        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);

        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);

        public Vector3 normalized
        {
            get
            {
                var m = magnitude;
                return m > 1e-5f ? this / m : zero;
            }
        }

        public void Normalize() => this = normalized;

        public static Vector3 Normalize(Vector3 value) => value.normalized;

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => a * d;
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);

        /// <summary>Equal within 1e-5 per the script reference ("returns true for vectors that are approximately equal").</summary>
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-10f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);

        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        /// <summary>Plan 1625: the vector less its part along the plane's normal (script reference).</summary>
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            var n2 = planeNormal.x * planeNormal.x + planeNormal.y * planeNormal.y + planeNormal.z * planeNormal.z;
            if (n2 < 1e-30f)
                return vector;
            var d = (vector.x * planeNormal.x + vector.y * planeNormal.y + vector.z * planeNormal.z) / n2;
            return new Vector3(vector.x - planeNormal.x * d, vector.y - planeNormal.y * d, vector.z - planeNormal.z * d);
        }

        /// <summary>Plan 1634 (SystemHeat): x, y or z by index.</summary>
        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException("Invalid Vector3 index") };
            set
            {
                if (index == 0) x = value;
                else if (index == 1) y = value;
                else if (index == 2) z = value;
                else throw new IndexOutOfRangeException("Invalid Vector3 index");
            }
        }

        /// <summary>Plan 1634 (Firespitter): <paramref name="v"/> less its part along <paramref name="excludeThis"/> (the old name of a plane projection).</summary>
        public static Vector3 Exclude(Vector3 excludeThis, Vector3 v) => v - Project(v, excludeThis);

        /// <summary>Plan 1634: the projection of <paramref name="v"/> on <paramref name="onNormal"/> (zero for a zero normal).</summary>
        public static Vector3 Project(Vector3 v, Vector3 onNormal)
        {
            var sq = Dot(onNormal, onNormal);
            return sq < 1e-15f ? zero : onNormal * (Dot(v, onNormal) / sq);
        }

        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static float Magnitude(Vector3 v) => v.magnitude; // plan 1630 (SmokeScreen)
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);

        /// <summary>Plan 1629: scales this vector by another, component by component.</summary>
        public void Scale(Vector3 scale)
        {
            x *= scale.x;
            y *= scale.y;
            z *= scale.z;
        }

        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);

        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta)
        {
            var d = target - current;
            var m = d.magnitude;
            return m <= maxDistanceDelta || m < 1e-12f ? target : current + d / m * maxDistanceDelta;
        }

        public static float Angle(Vector3 from, Vector3 to)
        {
            var den = (float)Math.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
            return den < 1e-15f ? 0f : (float)(Math.Acos(Mathf.Clamp(Dot(from, to) / den, -1f, 1f)) * 180.0 / Math.PI);
        }

        public bool Equals(Vector3 other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z);
        public override bool Equals(object obj) => obj is Vector3 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public override string ToString() => "(" + x.ToString("F1") + ", " + y.ToString("F1") + ", " + z.ToString("F1") + ")";

        /// <summary>Plan 1848: the formatted overload Kopernicus's TweakShadowCascades logs with (<c>"F3"</c>). Each component is formatted with the
        /// format string in the invariant culture, as Unity's is [H].</summary>
        public string ToString(string format) =>
            "(" + x.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + ", " + y.ToString(format, System.Globalization.CultureInfo.InvariantCulture)
            + ", " + z.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + ")";
    }

    public partial struct Vector2 : IEquatable<Vector2>
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        /// <summary>Plan 1627: x (0) or y (1) by index (SCANsat's UI, ReStock).</summary>
        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, _ => throw new IndexOutOfRangeException("Invalid Vector2 index") };
            set
            {
                if (index == 0) x = value;
                else if (index == 1) y = value;
                else throw new IndexOutOfRangeException("Invalid Vector2 index");
            }
        }

        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);

        /// <summary>Plan 1628: the unit vector (zero for a vector shorter than 1e-5, as the script reference says).</summary>
        public Vector2 normalized
        {
            get
            {
                var m = magnitude;
                return m > 1e-5f ? new Vector2(x / m, y / m) : zero;
            }
        }

        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);

        // Plan 1634 (RasterPropMonitor): the scalar first, division, and clamped interpolation.
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);

        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);

        public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
        }
        public static bool operator ==(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 1e-10f;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public bool Equals(Vector2 other) => x.Equals(other.x) && y.Equals(other.y);
        public override bool Equals(object obj) => obj is Vector2 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);

        /// <summary>Plan 1620: declared on Vector2 (8 corpus DLLs bind it there; on Vector3 it was a MissingMethodException at their first use).</summary>
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0f);
    }

    /// <summary>Plan 1620: a colour in bytes (9 corpus DLLs name it).</summary>
    public struct Color32
    {
        public byte r;
        public byte g;
        public byte b;
        public byte a;

        public Color32(byte r, byte g, byte b, byte a)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        private static byte ToByte(float f) => (byte)Math.Round(Math.Clamp(f, 0f, 1f) * 255f);

        public static implicit operator Color32(Color c) => new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));

        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

        public static Color32 Lerp(Color32 a, Color32 b, float t) => Color.Lerp(a, b, t);
    }

    /// <summary>Plan 1620: a 4-vector (6 corpus DLLs name it).</summary>
    public partial struct Vector4
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public Vector4(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Vector4 zero => new Vector4(0f, 0f, 0f, 0f);

        /// <summary>Plan 1634 (Firespitter): componentwise sum and clamped interpolation.</summary>
        public static Vector4 operator +(Vector4 a, Vector4 b) => new Vector4(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);

        public static Vector4 Lerp(Vector4 a, Vector4 b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Vector4(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t);
        }
    }

    /// <summary>Plan 1620: random numbers (6 corpus DLLs). Seeded with a fixed number so a run repeats [H: the engine seeds from the clock].</summary>
    public static class Random
    {
        private static System.Random Source = new System.Random(1620);

        /// <summary>Plan 1628: reseeds the sequence (SCANsat seeds its map noise) [H: a different generator than the engine's, so other numbers].</summary>
        public static void InitState(int seed)
        {
            lock (Source)
                Source = new System.Random(seed);
        }

        /// <summary>Plan 1628: a random point on the unit sphere.</summary>
        public static Vector3 onUnitSphere
        {
            get
            {
                var z = value * 2f - 1f;
                var a = value * 2f * (float)Math.PI;
                var r = (float)Math.Sqrt(Math.Max(0f, 1f - z * z));
                return new Vector3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), z);
            }
        }

        /// <summary>Plan 1630: a random point inside the unit ball (SmokeScreen).</summary>
        public static Vector3 insideUnitSphere => onUnitSphere * (float)Math.Pow(value, 1.0 / 3.0);

        public static float value
        {
            get
            {
                lock (Source)
                    return (float)Source.NextDouble();
            }
        }

        /// <summary>Min inclusive, max inclusive (script reference).</summary>
        public static float Range(float min, float max) => min + (max - min) * value;

        /// <summary>Min inclusive, max exclusive; equal bounds give min (script reference).</summary>
        public static int Range(int min, int max)
        {
            if (max <= min)
                return min;
            lock (Source)
                return Source.Next(min, max);
        }

        public static Vector2 insideUnitCircle
        {
            get
            {
                var a = value * 2f * (float)Math.PI;
                var r = (float)Math.Sqrt(value);
                return new Vector2(r * (float)Math.Cos(a), r * (float)Math.Sin(a));
            }
        }
    }

    /// <summary>Plan 1620: the screen the mods lay out against: 1920 x 1080 [H] (the toolbar anchor assumes the same).</summary>
    public static class Screen
    {
        /// <summary>Plan 1622 (not a loader literal): the head's screen size, set by the host; 1920 x 1080 without one.</summary>
        public static Func<(int Width, int Height)> PeriapsisSize { get; set; }

        public static int width => PeriapsisSize?.Invoke().Width ?? 1920;
        public static int height => PeriapsisSize?.Invoke().Height ?? 1080;
    }

    public partial struct Quaternion : IEquatable<Quaternion>
    {
        /// <summary>Plan 1634 (Firespitter): the four-component dot product.</summary>
        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

        public float x;
        public float y;
        public float z;
        public float w;

        public Quaternion(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);

        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            var u = new Vector3(q.x, q.y, q.z);
            var t = 2f * Vector3.Cross(u, v);
            return v + q.w * t + Vector3.Cross(u, t);
        }

        public static Quaternion Inverse(Quaternion q)
        {
            var n = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            return n < 1e-20f ? identity : new Quaternion(-q.x / n, -q.y / n, -q.z / n, q.w / n);
        }

        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            var a = axis.normalized;
            var h = angle * Mathf.Deg2Rad * 0.5f;
            var s = (float)Math.Sin(h);
            return new Quaternion(a.x * s, a.y * s, a.z * s, (float)Math.Cos(h));
        }

        /// <summary>The angle between two rotations in degrees (script reference: Quaternion.Angle).</summary>
        public static float Angle(Quaternion a, Quaternion b)
        {
            var d = Math.Min(Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w), 1f);
            return (float)(2.0 * Math.Acos(d) * 180.0 / Math.PI);
        }

        /// <summary>Plan 1629: interpolation, t clamped to 0..1 (the spherical one here [H: the engine's is a normalised linear blend; close for small turns]).</summary>
        public static Quaternion Lerp(Quaternion a, Quaternion b, float t) => Slerp(a, b, t);

        /// <summary>Spherical interpolation, t clamped to 0..1 (plan 1615, script reference: Quaternion.Slerp).</summary>
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));

        private static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            double dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            if (dot < 0)
            {
                b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
                dot = -dot;
            }
            double wa, wb;
            if (dot > 0.9995)
            {
                wa = 1 - t;
                wb = t;
            }
            else
            {
                var th = Math.Acos(dot);
                var s = Math.Sin(th);
                wa = Math.Sin((1 - t) * th) / s;
                wb = Math.Sin(t * th) / s;
            }
            var q = new Quaternion((float)(wa * a.x + wb * b.x), (float)(wa * a.y + wb * b.y), (float)(wa * a.z + wb * b.z), (float)(wa * a.w + wb * b.w));
            var n = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return n < 1e-20f ? identity : new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        /// <summary>Turns <paramref name="from"/> towards <paramref name="to"/> by at most <paramref name="maxDegreesDelta"/> (script reference).</summary>
        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta)
        {
            var angle = Angle(from, to);
            return angle < 1e-6f ? to : SlerpUnclamped(from, to, Math.Min(1f, maxDegreesDelta / angle));
        }

        /// <summary>A rotation whose forward (+Z) is <paramref name="forward"/> and whose up is as near world up as it can be (script reference).</summary>
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);

        public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
        {
            var f = forward.normalized;
            if (f.sqrMagnitude < 1e-12f)
                return identity;
            var r = Vector3.Cross(upwards, f).normalized;
            if (r.sqrMagnitude < 1e-12f)
            {
                // Plan 2140: forward parallel to upwards (a node pointing straight up or down). Unity keeps the X axis here:
                // LookRotation(down) is Euler(90, 0, 0) and LookRotation(up) is Euler(-90, 0, 0). The old fallback (cross with the X axis)
                // turned the result a quarter turn about its own forward, and KIS's pointer then tilted the part a quarter turn off the surface.
                r = Vector3.right - f * Vector3.Dot(Vector3.right, f);
                if (r.sqrMagnitude < 1e-12f) // forward along X: keep the Y axis instead
                    r = Vector3.Cross(Vector3.up, f);
                r = r.normalized;
            }
            var u = Vector3.Cross(f, r);
            float m00 = r.x, m01 = u.x, m02 = f.x, m10 = r.y, m11 = u.y, m12 = f.y, m20 = r.z, m21 = u.z, m22 = f.z;
            var tr = m00 + m11 + m22;
            if (tr > 0f)
            {
                var s = (float)Math.Sqrt(tr + 1f) * 2f;
                return new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
            }
            if (m00 > m11 && m00 > m22)
            {
                var s = (float)Math.Sqrt(1f + m00 - m11 - m22) * 2f;
                return new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            if (m11 > m22)
            {
                var s = (float)Math.Sqrt(1f + m11 - m00 - m22) * 2f;
                return new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            var s2 = (float)Math.Sqrt(1f + m22 - m00 - m11) * 2f;
            return new Quaternion((m02 + m20) / s2, (m12 + m21) / s2, 0.25f * s2, (m10 - m01) / s2);
        }

        /// <summary>Rotation by z, then x, then y degrees (script reference: Quaternion.Euler).</summary>
        public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);

        public static Quaternion Euler(Vector3 e) => Euler(e.x, e.y, e.z);

        /// <summary>Plan 1625: the shortest rotation that turns <paramref name="from"/> onto <paramref name="to"/> (script reference: Quaternion.FromToRotation).</summary>
        public static Quaternion FromToRotation(Vector3 from, Vector3 to)
        {
            var a = from.normalized;
            var b = to.normalized;
            var d = a.x * b.x + a.y * b.y + a.z * b.z;
            if (d < -0.999999f)
            {
                var axis = Vector3.Cross(Vector3.right, a);
                if (axis.sqrMagnitude < 1e-12f)
                    axis = Vector3.Cross(Vector3.up, a);
                return AngleAxis(180f, axis);
            }
            var c = Vector3.Cross(a, b);
            var q = new Quaternion(c.x, c.y, c.z, 1f + d);
            var n = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return n < 1e-20f ? identity : new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        /// <summary>The inverse of <see cref="Euler(float, float, float)"/>, angles in 0 to 360.</summary>
        public Vector3 eulerAngles
        {
            get
            {
                var sinX = 2f * (w * x - y * z);
                var ex = Math.Abs(sinX) >= 1f ? Math.Sign(sinX) * Math.PI / 2 : Math.Asin(sinX);
                var ey = Math.Atan2(2f * (w * y + x * z), 1f - 2f * (x * x + y * y));
                var ez = Math.Atan2(2f * (w * z + x * y), 1f - 2f * (x * x + z * z));
                return new Vector3(Wrap(ex), Wrap(ey), Wrap(ez));
            }
        }

        private static float Wrap(double radians)
        {
            var d = (float)(radians * 180.0 / Math.PI) % 360f;
            return d < 0f ? d + 360f : d;
        }

        public bool Equals(Quaternion o) => x.Equals(o.x) && y.Equals(o.y) && z.Equals(o.z) && w.Equals(o.w);
        public override bool Equals(object obj) => obj is Quaternion q && Equals(q);
        public override int GetHashCode() => HashCode.Combine(x, y, z, w);
    }

    public partial struct Color
    {
        public float r;
        public float g;
        public float b;
        public float a;

        public Color(float r, float g, float b, float a)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        public Color(float r, float g, float b) : this(r, g, b, 1f)
        {
        }

        /// <summary>Plan 1627 (SCANsat.Unity): equal when every channel is (the script reference compares within a small tolerance; 1e-5 per channel [P]).</summary>
        public static bool operator ==(Color lhs, Color rhs) =>
            Math.Abs(lhs.r - rhs.r) < 1e-5f && Math.Abs(lhs.g - rhs.g) < 1e-5f && Math.Abs(lhs.b - rhs.b) < 1e-5f && Math.Abs(lhs.a - rhs.a) < 1e-5f;

        public static bool operator !=(Color lhs, Color rhs) => !(lhs == rhs);

        public override bool Equals(object other) => other is Color c && r.Equals(c.r) && g.Equals(c.g) && b.Equals(c.b) && a.Equals(c.a);

        public override int GetHashCode() => HashCode.Combine(r, g, b, a);

        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color red => new Color(1f, 0f, 0f, 1f);
        public static Color green => new Color(0f, 1f, 0f, 1f);
        public static Color blue => new Color(0f, 0f, 1f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public static Color yellow => new Color(1f, 0.921568632f, 0.0156862754f, 1f);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1f); // plan 1625 (script reference)
        public static Color grey => gray;
        public static Color cyan => new Color(0f, 1f, 1f, 1f);
        public static Color magenta => new Color(1f, 0f, 1f, 1f);

        /// <summary>Plan 1630: hue, saturation and value (each 0..1) of a colour (SmokeScreen; the standard conversion).</summary>
        public static void RGBToHSV(Color rgb, out float H, out float S, out float V)
        {
            var max = Math.Max(rgb.r, Math.Max(rgb.g, rgb.b));
            var min = Math.Min(rgb.r, Math.Min(rgb.g, rgb.b));
            var d = max - min;
            V = max;
            S = max > 0f ? d / max : 0f;
            if (d <= 0f)
                H = 0f;
            else if (max == rgb.r)
                H = ((rgb.g - rgb.b) / d + 6f) % 6f / 6f;
            else if (max == rgb.g)
                H = ((rgb.b - rgb.r) / d + 2f) / 6f;
            else
                H = ((rgb.r - rgb.g) / d + 4f) / 6f;
        }

        /// <summary>Plan 1630: the opaque colour of a hue, saturation and value (each 0..1).</summary>
        public static Color HSVToRGB(float H, float S, float V)
        {
            var h = (H - (float)Math.Floor(H)) * 6f;
            var i = (int)Math.Floor(h) % 6;
            var f = h - (float)Math.Floor(h);
            float p = V * (1f - S), q = V * (1f - S * f), t = V * (1f - S * (1f - f));
            return i switch
            {
                0 => new Color(V, t, p, 1f),
                1 => new Color(q, V, p, 1f),
                2 => new Color(p, V, t, 1f),
                3 => new Color(p, q, V, 1f),
                4 => new Color(t, p, V, 1f),
                _ => new Color(V, p, q, 1f),
            };
        }

        /// <summary>Linear blend, t clamped to 0..1 (plan 1615, script reference: Color.Lerp).</summary>
        public static Color Lerp(Color a, Color b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }

        public static Color operator *(Color a, float b) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);

        /// <summary>Plan 2020: the scalar on the left (a mod's material setup writes <c>0.5f * colour</c>; the call was missing).</summary>
        public static Color operator *(float b, Color a) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);

        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);

        /// <summary>Plan 1626: component-wise product (script reference).</summary>
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);

        /// <summary>Plan 1626: a colour as a 4-vector and back (r, g, b, a as x, y, z, w; script reference).</summary>
        public static implicit operator Vector4(Color c) => new Vector4(c.r, c.g, c.b, c.a);

        public static implicit operator Color(Vector4 v) => new Color(v.x, v.y, v.z, v.w);
    }

    /// <summary>Single-precision maths (script reference: Mathf). <c>Lerp</c> clamps t to 0..1.</summary>
    public static partial class Mathf
    {
        public const float PI = 3.14159274f;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 57.29578f;
        public const float Infinity = float.PositiveInfinity;
        /// <summary>Plan 1635: a static field, not a constant (Restock loads it as a field: a constant has no field to load).</summary>
        public static readonly float Epsilon = float.Epsilon;

        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int v) => Math.Abs(v);
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Max(float a, float b) => a > b ? a : b;

        /// <summary>Plan 1865 (KIS's context menu takes the largest of a list of sizes): the largest value; 0 for an empty list [H].</summary>
        public static float Max(float[] values)
        {
            if (values is null || values.Length == 0)
                return 0f;
            var largest = values[0];
            for (var i = 1; i < values.Length; i++)
                largest = Math.Max(largest, values[i]);
            return largest;
        }
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
        public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        public static float Clamp01(float value) => Clamp(value, 0f, 1f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float MoveTowards(float current, float target, float maxDelta) =>
            Math.Abs(target - current) <= maxDelta ? target : current + Math.Sign(target - current) * maxDelta;
        public static int RoundToInt(float f) => (int)Math.Round(f, MidpointRounding.ToEven);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static float Round(float f) => (float)Math.Round(f, MidpointRounding.ToEven);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        // Plan 1625: more of the script reference's Mathf (2 corpus DLLs each).
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Acos(float f) => (float)Math.Acos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Log(float f) => (float)Math.Log(f);
        public static float Log(float f, float p) => (float)Math.Log(f, p);
        public static float Log10(float f) => (float)Math.Log10(f);
        public static float Exp(float f) => (float)Math.Exp(f);
        public static float InverseLerp(float a, float b, float value) => Math.Abs(b - a) < 1e-30f ? 0f : Clamp01((value - a) / (b - a));
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        /// <summary>Plan 1634 (RasterPropMonitor): the shortest turn from one angle to another, degrees, in (-180, 180].</summary>
        public static float DeltaAngle(float current, float target)
        {
            var d = Repeat(target - current, 360f);
            return d > 180f ? d - 360f : d;
        }

        /// <summary>Plan 1634 (SystemHeat): <paramref name="t"/> bounced between 0 and <paramref name="length"/>.</summary>
        public static float PingPong(float t, float length)
        {
            t = Repeat(t, length * 2f);
            return length - Math.Abs(t - length);
        }

        public static float Repeat(float t, float length) => Clamp(t - (float)Math.Floor(t / length) * length, 0f, length);

        public static bool Approximately(float a, float b) => Math.Abs(b - a) < Math.Max(1e-6f * Math.Max(Math.Abs(a), Math.Abs(b)), Epsilon * 8f);
    }

    /// <summary>Plan 1625: an axis-aligned box (4 corpus DLLs; script reference: Bounds).</summary>
    public partial struct Bounds
    {
        public Bounds(Vector3 center, Vector3 size)
        {
            this.center = center;
            extents = size * 0.5f;
        }

        public Vector3 center { get; set; }

        public Vector3 extents { get; set; }

        public Vector3 size
        {
            get => extents * 2f;
            set => extents = value * 0.5f;
        }

        public Vector3 min => center - extents;

        public Vector3 max => center + extents;

        public bool Contains(Vector3 p) =>
            p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y && p.z >= min.z && p.z <= max.z;

        public void Encapsulate(Vector3 p)
        {
            var lo = new Vector3(Math.Min(min.x, p.x), Math.Min(min.y, p.y), Math.Min(min.z, p.z));
            var hi = new Vector3(Math.Max(max.x, p.x), Math.Max(max.y, p.y), Math.Max(max.z, p.z));
            center = (lo + hi) * 0.5f;
            extents = (hi - lo) * 0.5f;
        }

        public void Encapsulate(Bounds b)
        {
            Encapsulate(b.min);
            Encapsulate(b.max);
        }
    }
}