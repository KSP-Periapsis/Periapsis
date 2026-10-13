// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Shaders;

/// <summary>
/// Decoder for a raw LZMA stream: the 5 property bytes followed by the range-coded data, with the output size known
/// from outside (docs/27 §3.1: a UnityFS LZMA block has no 8-byte size field; the block table gives the size).
/// Written from the public LZMA format (range coder, literal coder, match/rep states, distance slots); plan 216.
/// </summary>
public static class LzmaDecoder
{
    private const int NumStates = 12;
    private const int PosStatesMax = 16;
    private const int LenLowSymbols = 8;
    private const int LenMidSymbols = 8;
    private const int LenHighSymbols = 256;
    private const int EndPosModelIndex = 14;
    private const int NumFullDistances = 128;
    private const int NumAlignBits = 4;
    private const int MatchMinLen = 2;
    private const ushort ProbInit = 1024;

    /// <summary>Decode <paramref name="length"/> bytes at <paramref name="offset"/> into exactly <paramref name="outputSize"/> bytes.</summary>
    public static byte[] Decode(byte[] src, int offset, int length, int outputSize)
    {
        if (length < 5) throw new InvalidDataException("LZMA stream shorter than its properties");
        int d = src[offset];
        if (d >= 9 * 5 * 5) throw new InvalidDataException("LZMA properties byte out of range");
        var lc = d % 9; d /= 9;
        var lp = d % 5;
        var pb = d / 5;
        var dictSize = (uint)(src[offset + 1] | src[offset + 2] << 8 | src[offset + 3] << 16 | src[offset + 4] << 24);
        if (dictSize < 4096) dictSize = 4096;

        var outBuf = new byte[outputSize];
        var rc = new RangeDecoder(src, offset + 5, offset + length);

        var literalProbs = Probs(0x300 << (lc + lp));
        var isMatch = Probs(NumStates << 4);
        var isRep = Probs(NumStates);
        var isRepG0 = Probs(NumStates);
        var isRepG1 = Probs(NumStates);
        var isRepG2 = Probs(NumStates);
        var isRep0Long = Probs(NumStates << 4);
        var posSlot = Probs(4 << 6);
        var posDecoders = Probs(1 + NumFullDistances - EndPosModelIndex);
        var align = Probs(1 << NumAlignBits);
        var lenDec = new LenDecoder();
        var repLenDec = new LenDecoder();

        uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
        var state = 0;
        var pos = 0;
        var pbMask = (1 << pb) - 1;
        var lpMask = (1 << lp) - 1;

        while (pos < outputSize)
        {
            var posState = pos & pbMask;
            if (rc.Bit(isMatch, (state << 4) + posState) == 0)
            {
                // Literal.
                var prev = pos > 0 ? outBuf[pos - 1] : 0;
                var litState = ((pos & lpMask) << lc) + (prev >> (8 - lc));
                var baseIdx = 0x300 * litState;
                uint symbol = 1;
                if (state >= 7)
                {
                    if (rep0 >= pos) throw new InvalidDataException("LZMA match distance before stream start");
                    int matchByte = outBuf[pos - (int)rep0 - 1];
                    do
                    {
                        var matchBit = (matchByte >> 7) & 1;
                        matchByte <<= 1;
                        var bit = rc.Bit(literalProbs, baseIdx + ((1 + matchBit) << 8) + (int)symbol);
                        symbol = (symbol << 1) | bit;
                        if (matchBit != bit) break;
                    } while (symbol < 0x100);
                }
                while (symbol < 0x100)
                    symbol = (symbol << 1) | rc.Bit(literalProbs, baseIdx + (int)symbol);
                outBuf[pos++] = (byte)symbol;
                state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                continue;
            }

            int len;
            if (rc.Bit(isRep, state) != 0)
            {
                if (pos == 0) throw new InvalidDataException("LZMA rep match at stream start");
                if (rc.Bit(isRepG0, state) == 0)
                {
                    if (rc.Bit(isRep0Long, (state << 4) + posState) == 0)
                    {
                        // Short rep: one byte at rep0.
                        state = state < 7 ? 9 : 11;
                        outBuf[pos] = outBuf[pos - (int)rep0 - 1];
                        pos++;
                        continue;
                    }
                }
                else
                {
                    uint dist;
                    if (rc.Bit(isRepG1, state) == 0)
                    {
                        dist = rep1;
                    }
                    else
                    {
                        if (rc.Bit(isRepG2, state) == 0)
                        {
                            dist = rep2;
                        }
                        else
                        {
                            dist = rep3;
                            rep3 = rep2;
                        }
                        rep2 = rep1;
                    }
                    rep1 = rep0;
                    rep0 = dist;
                }
                len = repLenDec.Decode(rc, posState);
                state = state < 7 ? 8 : 11;
            }
            else
            {
                rep3 = rep2;
                rep2 = rep1;
                rep1 = rep0;
                len = lenDec.Decode(rc, posState);
                state = state < 7 ? 7 : 10;

                // Distance.
                var lenState = len > 3 ? 3 : len;
                var slot = (int)rc.BitTree(posSlot, lenState << 6, 6);
                if (slot < 4)
                {
                    rep0 = (uint)slot;
                }
                else
                {
                    var numDirectBits = (slot >> 1) - 1;
                    var dist = (uint)((2 | (slot & 1)) << numDirectBits);
                    if (slot < EndPosModelIndex)
                    {
                        dist += rc.ReverseBitTree(posDecoders, (int)dist - slot, numDirectBits);
                    }
                    else
                    {
                        dist += rc.DirectBits(numDirectBits - NumAlignBits) << NumAlignBits;
                        dist += rc.ReverseBitTree(align, 0, NumAlignBits);
                    }
                    rep0 = dist;
                }
                if (rep0 == 0xFFFFFFFF)
                    break; // end marker
                if (rep0 >= pos || rep0 >= dictSize)
                    throw new InvalidDataException("LZMA match distance out of range");
            }

            len += MatchMinLen;
            if (pos + len > outputSize) throw new InvalidDataException("LZMA match runs past the declared size");
            var from = pos - (int)rep0 - 1;
            for (var k = 0; k < len; k++)
                outBuf[pos + k] = outBuf[from + k];
            pos += len;
        }

        if (pos != outputSize) throw new InvalidDataException($"LZMA produced {pos} bytes, expected {outputSize}");
        return outBuf;
    }

    private static ushort[] Probs(int n)
    {
        var p = new ushort[n];
        for (var i = 0; i < n; i++) p[i] = ProbInit;
        return p;
    }

    private sealed class LenDecoder
    {
        private readonly ushort[] _choice = Probs(2);
        private readonly ushort[] _low = Probs(PosStatesMax << 3);
        private readonly ushort[] _mid = Probs(PosStatesMax << 3);
        private readonly ushort[] _high = Probs(LenHighSymbols);

        public int Decode(RangeDecoder rc, int posState)
        {
            if (rc.Bit(_choice, 0) == 0)
                return (int)rc.BitTree(_low, posState << 3, 3);
            if (rc.Bit(_choice, 1) == 0)
                return LenLowSymbols + (int)rc.BitTree(_mid, posState << 3, 3);
            return LenLowSymbols + LenMidSymbols + (int)rc.BitTree(_high, 0, 8);
        }
    }

    private sealed class RangeDecoder
    {
        private const uint TopValue = 1u << 24;
        private readonly byte[] _b;
        private int _p;
        private readonly int _end;
        private uint _range = 0xFFFFFFFF;
        private uint _code;

        public RangeDecoder(byte[] b, int start, int end)
        {
            _b = b;
            _p = start;
            _end = end;
            if (Next() != 0) throw new InvalidDataException("LZMA range coder: first byte not zero");
            for (var i = 0; i < 4; i++) _code = (_code << 8) | Next();
            if (_code == _range) throw new InvalidDataException("LZMA range coder: corrupt start");
        }

        private uint Next()
        {
            if (_p >= _end) throw new InvalidDataException("LZMA stream truncated");
            return _b[_p++];
        }

        private void Normalize()
        {
            if (_range < TopValue)
            {
                _range <<= 8;
                _code = (_code << 8) | Next();
            }
        }

        public uint Bit(ushort[] probs, int i)
        {
            uint p = probs[i];
            var bound = (_range >> 11) * p;
            uint bit;
            if (_code < bound)
            {
                p += ((1u << 11) - p) >> 5;
                _range = bound;
                bit = 0;
            }
            else
            {
                p -= p >> 5;
                _code -= bound;
                _range -= bound;
                bit = 1;
            }
            probs[i] = (ushort)p;
            Normalize();
            return bit;
        }

        public uint BitTree(ushort[] probs, int baseIdx, int numBits)
        {
            uint m = 1;
            for (var i = 0; i < numBits; i++)
                m = (m << 1) + Bit(probs, baseIdx + (int)m);
            return m - (1u << numBits);
        }

        public uint ReverseBitTree(ushort[] probs, int baseIdx, int numBits)
        {
            uint m = 1, symbol = 0;
            for (var i = 0; i < numBits; i++)
            {
                var bit = Bit(probs, baseIdx + (int)m);
                m = (m << 1) + bit;
                symbol |= bit << i;
            }
            return symbol;
        }

        public uint DirectBits(int numBits)
        {
            uint res = 0;
            for (var i = 0; i < numBits; i++)
            {
                _range >>= 1;
                _code -= _range;
                var t = 0u - (_code >> 31);
                _code += _range & t;
                if (_code == _range) throw new InvalidDataException("LZMA range coder: corrupt direct bits");
                Normalize();
                res = (res << 1) + (t + 1);
            }
            return res;
        }
    }
}
