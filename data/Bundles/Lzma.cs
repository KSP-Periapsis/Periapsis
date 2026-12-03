// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Bundles;

/// <summary>
/// Plan 1625: an LZMA decoder for a UnityFS block compressed with kind 1 (five property bytes, then the raw stream; the output size is the block's
/// uncompressed size). Written from the public LZMA specification (Igor Pavlov's LZMA SDK documentation, <c>lzma-specification.txt</c>, public domain):
/// the range decoder, the literal coder with match byte, the length coders, the distance slots with aligned bits, and the twelve-state machine.
/// </summary>
internal static class Lzma
{
    public static byte[] Decode(byte[] src, int off, int len, int outSize)
    {
        if (len < 5)
            throw new InvalidDataException("LZMA block shorter than its properties");
        int d = src[off];
        if (d >= 9 * 5 * 5)
            throw new InvalidDataException("bad LZMA properties");
        var lc = d % 9;
        d /= 9;
        var lp = d % 5;
        var pb = d / 5;
        var dictSize = BitConverter.ToUInt32(src, off + 1);
        var dec = new Decoder(src, off + 5, off + len, lc, lp, pb, outSize, Math.Max(dictSize, 4096u));
        return dec.Run();
    }

    private sealed class Decoder
    {
        private const int NumStates = 12;
        private const int PosBitsMax = 4;
        private const int EndPosModelIndex = 14;
        private const int NumFullDistances = 1 << (EndPosModelIndex >> 1);
        private const int NumAlignBits = 4;
        private const int MatchMinLen = 2;

        private readonly byte[] _src;
        private int _p;
        private readonly int _end;
        private uint _range = 0xFFFFFFFF;
        private uint _code;
        private readonly int _lc, _lp, _pb;
        private readonly byte[] _out;
        private int _o;

        private readonly ushort[] _literal;
        private readonly ushort[] _isMatch = new ushort[NumStates << PosBitsMax];
        private readonly ushort[] _isRep = new ushort[NumStates];
        private readonly ushort[] _isRepG0 = new ushort[NumStates];
        private readonly ushort[] _isRepG1 = new ushort[NumStates];
        private readonly ushort[] _isRepG2 = new ushort[NumStates];
        private readonly ushort[] _isRep0Long = new ushort[NumStates << PosBitsMax];
        private readonly ushort[][] _posSlot = new ushort[4][];
        private readonly ushort[] _posDecoders = new ushort[1 + NumFullDistances - EndPosModelIndex];
        private readonly ushort[] _align = new ushort[1 << NumAlignBits];
        private readonly LenDecoder _len = new();
        private readonly LenDecoder _repLen = new();

        public Decoder(byte[] src, int start, int end, int lc, int lp, int pb, int outSize, uint dictSize)
        {
            _src = src;
            _p = start;
            _end = end;
            _lc = lc;
            _lp = lp;
            _pb = pb;
            _out = new byte[outSize];
            _literal = new ushort[0x300 << (lc + lp)];
            Init(_literal);
            Init(_isMatch);
            Init(_isRep);
            Init(_isRepG0);
            Init(_isRepG1);
            Init(_isRepG2);
            Init(_isRep0Long);
            for (var i = 0; i < 4; i++)
                Init(_posSlot[i] = new ushort[1 << 6]);
            Init(_posDecoders);
            Init(_align);
            if (Byte() != 0)
                throw new InvalidDataException("LZMA stream does not start with 0");
            for (var i = 0; i < 4; i++)
                _code = _code << 8 | Byte();
        }

        private static void Init(ushort[] probs) => Array.Fill(probs, (ushort)1024);

        private byte Byte() => _p < _end ? _src[_p++] : throw new InvalidDataException("LZMA stream ran past its block");

        private void Normalize()
        {
            if (_range < 1u << 24)
            {
                _range <<= 8;
                _code = _code << 8 | Byte();
            }
        }

        private int Bit(ushort[] probs, int i)
        {
            var bound = (_range >> 11) * probs[i];
            int bit;
            if (_code < bound)
            {
                probs[i] += (ushort)((2048 - probs[i]) >> 5);
                _range = bound;
                bit = 0;
            }
            else
            {
                probs[i] -= (ushort)(probs[i] >> 5);
                _code -= bound;
                _range -= bound;
                bit = 1;
            }
            Normalize();
            return bit;
        }

        private uint Direct(int bits)
        {
            uint res = 0;
            for (; bits > 0; bits--)
            {
                _range >>= 1;
                _code -= _range;
                var t = 0u - (_code >> 31);
                _code += _range & t;
                Normalize();
                res = (res << 1) + (t + 1);
            }
            return res;
        }

        private int BitTree(ushort[] probs, int offset, int bits)
        {
            var m = 1;
            for (var i = 0; i < bits; i++)
                m = (m << 1) + Bit(probs, offset + m);
            return m - (1 << bits);
        }

        private int BitTreeReverse(ushort[] probs, int offset, int bits)
        {
            int m = 1, sym = 0;
            for (var i = 0; i < bits; i++)
            {
                var bit = Bit(probs, offset + m);
                m = (m << 1) + bit;
                sym |= bit << i;
            }
            return sym;
        }

        private sealed class LenDecoder
        {
            public readonly ushort[] Choice = { 1024, 1024 };
            public readonly ushort[] Low = Fill(16 << 3);
            public readonly ushort[] Mid = Fill(16 << 3);
            public readonly ushort[] High = Fill(256);

            private static ushort[] Fill(int n)
            {
                var a = new ushort[n];
                Array.Fill(a, (ushort)1024);
                return a;
            }
        }

        private int Len(LenDecoder l, int posState)
        {
            if (Bit(l.Choice, 0) == 0)
                return BitTree(l.Low, posState << 3, 3);
            if (Bit(l.Choice, 1) == 0)
                return 8 + BitTree(l.Mid, posState << 3, 3);
            return 16 + BitTree(l.High, 0, 8);
        }

        public byte[] Run()
        {
            int state = 0;
            uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
            var pbMask = (1 << _pb) - 1;
            var lpMask = (1 << _lp) - 1;
            while (_o < _out.Length)
            {
                var posState = _o & pbMask;
                if (Bit(_isMatch, (state << PosBitsMax) + posState) == 0)
                {
                    var prev = _o > 0 ? _out[_o - 1] : 0;
                    var lit = 0x300 * (((_o & lpMask) << _lc) + (prev >> (8 - _lc)));
                    int symbol = 1;
                    if (state >= 7)
                    {
                        int match = _out[_o - (int)rep0 - 1];
                        do
                        {
                            var matchBit = (match >> 7) & 1;
                            match <<= 1;
                            var bit = Bit(_literal, lit + ((1 + matchBit) << 8) + symbol);
                            symbol = (symbol << 1) | bit;
                            if (matchBit != bit)
                                break;
                        }
                        while (symbol < 0x100);
                    }
                    while (symbol < 0x100)
                        symbol = (symbol << 1) | Bit(_literal, lit + symbol);
                    _out[_o++] = (byte)symbol;
                    state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                    continue;
                }
                int length;
                if (Bit(_isRep, state) != 0)
                {
                    if (_o == 0)
                        throw new InvalidDataException("LZMA repeat before any output");
                    if (Bit(_isRepG0, state) == 0)
                    {
                        if (Bit(_isRep0Long, (state << PosBitsMax) + posState) == 0)
                        {
                            state = state < 7 ? 9 : 11;
                            _out[_o] = _out[_o - (int)rep0 - 1];
                            _o++;
                            continue;
                        }
                    }
                    else
                    {
                        uint dist;
                        if (Bit(_isRepG1, state) == 0)
                            dist = rep1;
                        else
                        {
                            if (Bit(_isRepG2, state) == 0)
                                dist = rep2;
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
                    length = Len(_repLen, posState);
                    state = state < 7 ? 8 : 11;
                }
                else
                {
                    rep3 = rep2;
                    rep2 = rep1;
                    rep1 = rep0;
                    length = Len(_len, posState);
                    state = state < 7 ? 7 : 10;
                    var lenState = Math.Min(length, 3);
                    var slot = BitTree(_posSlot[lenState], 0, 6);
                    if (slot < 4)
                        rep0 = (uint)slot;
                    else
                    {
                        var direct = (slot >> 1) - 1;
                        var dist = (uint)((2 | (slot & 1)) << direct);
                        if (slot < EndPosModelIndex)
                            dist += (uint)BitTreeReverse(_posDecoders, (int)dist - slot, direct);
                        else
                        {
                            dist += Direct(direct - NumAlignBits) << NumAlignBits;
                            dist += (uint)BitTreeReverse(_align, 0, NumAlignBits);
                        }
                        rep0 = dist;
                    }
                    if (rep0 == 0xFFFFFFFF)
                        break; // end marker
                }
                length += MatchMinLen;
                if (rep0 >= _o)
                    throw new InvalidDataException("LZMA distance beyond the output");
                for (var k = 0; k < length && _o < _out.Length; k++, _o++)
                    _out[_o] = _out[_o - (int)rep0 - 1];
            }
            if (_o != _out.Length)
                throw new InvalidDataException($"LZMA produced {_o} bytes, expected {_out.Length}");
            return _out;
        }
    }
}
