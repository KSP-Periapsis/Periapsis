// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Hand-written IEEE 754 half-precision (Float16) → float decode.
/// <c>System.Half</c> does not exist on netstandard2.1, so this is needed for the 325 channel entries
/// that use format 1 (Float16) in the corpus (docs/20 §5).
///
/// Layout: 1 sign bit, 5 exponent bits (bias 15), 10 mantissa bits.
/// Special cases: ±0, subnormals (exponent=0, mantissa≠0), ±inf (exponent=31, mantissa=0),
/// NaN (exponent=31, mantissa≠0).
/// </summary>
public static class HalfFloat
{
    /// <summary>
    /// Decode a 16-bit IEEE 754 half-precision float to a 32-bit float.
    /// </summary>
    public static float ToSingle(ushort half)
    {
        uint sign = (uint)(half & 0x8000) << 16;
        int exponent = (half >> 10) & 0x1F;
        uint mantissa = (uint)(half & 0x03FF);

        if (exponent == 0)
        {
            if (mantissa == 0)
            {
                // ±0
                return BitConverter.Int32BitsToSingle((int)sign);
            }

            // Subnormal: value = 2^(-14) × mantissa / 1024
            // Normalize by finding the leading 1 bit (bit 10 = 0x400).
            uint m = mantissa;
            int shift = 0;
            while ((m & 0x0400) == 0)
            {
                m <<= 1;
                shift++;
            }
            // m now has bit 10 set. Remove it (implicit 1).
            m &= 0x03FF;

            // Exponent: half subnormals have effective exponent -14.
            // After shifting left by `shift`, stored float exponent = -14 - shift + 127 = 113 - shift.
            uint subExp = (uint)(113 - shift) << 23;
            uint subMan = m << 13;

            return BitConverter.Int32BitsToSingle((int)(sign | subExp | subMan));
        }

        if (exponent == 31)
        {
            if (mantissa == 0)
            {
                // ±inf
                return BitConverter.Int32BitsToSingle((int)(sign | 0x7F800000));
            }

            // NaN — preserve the payload bits
            return BitConverter.Int32BitsToSingle((int)(sign | 0x7FC00000 | (mantissa << 13)));
        }

        // Normal number: re-bias exponent from half (bias 15) to float (bias 127)
        // float_exponent = half_exponent - 15 + 127 = half_exponent + 112
        uint floatExponent = (uint)(exponent + 112) << 23;
        uint floatMantissa = mantissa << 13;

        return BitConverter.Int32BitsToSingle((int)(sign | floatExponent | floatMantissa));
    }

    /// <summary>
    /// Decode a Float16 from two bytes at the given position in a byte array (little-endian).
    /// </summary>
    public static float ToSingle(byte[] data, int offset)
    {
        ushort half = (ushort)(data[offset] | (data[offset + 1] << 8));
        return ToSingle(half);
    }
}
