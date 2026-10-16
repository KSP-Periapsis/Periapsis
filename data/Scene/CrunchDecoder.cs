// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Transcodes a "crunched" texture (the install's <c>DXT1Crunched</c> and <c>DXT5Crunched</c> formats, a <c>.crn</c> stream) to plain DXT1 or DXT5 blocks
/// (plan 280). The crunched formats are a public format (Rich Geldreich's <c>crunch</c> library, with the engine vendor's variant of its header); an
/// engine without a loader for them (the Godot head) cannot read the space centre's ground blend masks otherwise.
/// </summary>
/// <remarks>
/// <para><b>Provenance.</b> A port to C# of the DXT1 and DXT5 paths of the zlib-licensed <c>crn_decomp.h</c> (Copyright (c) 2010-2016 Richard Geldreich, Jr.
/// and Binomial LLC), as published in the open-source texture decoder libraries; this is an altered source version, not the original. The zlib licence
/// notice is in <c>NOTICE</c>. It is the one piece of this repository that follows another project's code, and it is a codec for a public format, not
/// game code. The format is a canonical Huffman symbol stream: a table block (the reference-encoding model and the endpoint and selector delta models),
/// the colour endpoint and selector palettes (delta coded), and per level a stream of 2x2-block chunks that pick palette entries by reference or delta.
/// Confidence [C]: the decoded masks of the install are checked against a reference decoder in the tests (the install-backed test), and every stock
/// crunched texture decodes.</para>
/// <para>Not supported (the install has none): cube maps (six faces), the ETC and DXN variants. The call returns false for them.</para>
/// </remarks>
public static class CrunchDecoder
{
    private const int FormatDxt1 = 0;
    private const int FormatDxt5 = 2;
    private const int HeaderSize = 74;
    private const uint MaxSupportedSyms = 8192;
    private const int MaxExpectedCodeSize = 16;
    private const int MaxTableBits = 11;

    /// <summary>The decoded texture: all mip levels, one after another, largest first, as DXT block bytes.</summary>
    public sealed class Result
    {
        internal Result(int width, int height, int levels, bool isDxt5, byte[] blocks)
        {
            Width = width;
            Height = height;
            Levels = levels;
            IsDxt5 = isDxt5;
            Blocks = blocks;
        }

        /// <summary>Pixels across the base level.</summary>
        public int Width { get; }

        /// <summary>Pixels down the base level.</summary>
        public int Height { get; }

        /// <summary>Mip levels in <see cref="Blocks"/>.</summary>
        public int Levels { get; }

        /// <summary>True for DXT5 (16-byte blocks), false for DXT1 (8-byte blocks).</summary>
        public bool IsDxt5 { get; }

        /// <summary>The level data, base level first, each level a row-major block array with no padding.</summary>
        public byte[] Blocks { get; }
    }

    /// <summary>Transcodes the stream; null when it is not a supported, well-formed stream.</summary>
    public static Result? TryDecode(byte[] data)
    {
        try
        {
            return Decode(data);
        }
        catch (IndexOutOfRangeException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static uint BE(byte[] d, int offset, int bytes)
    {
        uint v = 0;
        for (var i = 0; i < bytes; i++)
            v = (v << 8) | d[offset + i];
        return v;
    }

    private static Result? Decode(byte[] data)
    {
        if (data.Length < HeaderSize || BE(data, 0, 2) != (('H' << 8) | 'x'))
            return null;
        var headerSize = BE(data, 2, 2);
        if (headerSize < HeaderSize || headerSize > data.Length || BE(data, 6, 4) > data.Length)
            return null;

        var width = (int)BE(data, 12, 2);
        var height = (int)BE(data, 14, 2);
        var levels = (int)BE(data, 16, 1);
        var faces = (int)BE(data, 17, 1);
        var format = (int)BE(data, 18, 1);
        if (faces != 1 || width < 1 || height < 1 || levels < 1 || (format != FormatDxt1 && format != FormatDxt5))
            return null;

        var colourEndpoints = ReadPalette(data, 33);
        var colourSelectors = ReadPalette(data, 41);
        var alphaEndpoints = ReadPalette(data, 49);
        var alphaSelectors = ReadPalette(data, 57);
        var tablesSize = (int)BE(data, 65, 2);
        var tablesOffset = (int)BE(data, 67, 3);
        if (headerSize < 70 + 4 * levels)
            return null;

        var unpacker = new Unpacker(data, format);
        if (!unpacker.Init(tablesOffset, tablesSize, colourEndpoints, colourSelectors, alphaEndpoints, alphaSelectors))
            return null;

        var blockBytes = format == FormatDxt1 ? 8 : 16;
        var total = 0;
        for (var level = 0; level < levels; level++)
            total += BlocksAcross(width, level) * BlocksAcross(height, level) * blockBytes;
        var output = new byte[total];
        var cursor = 0;
        for (var level = 0; level < levels; level++)
        {
            var bx = BlocksAcross(width, level);
            var by = BlocksAcross(height, level);
            var start = (int)BE(data, 70 + 4 * level, 4);
            var end = level + 1 < levels ? (int)BE(data, 70 + 4 * (level + 1), 4) : data.Length;
            if (start < 0 || end > data.Length || end <= start)
                return null;
            if (!unpacker.UnpackLevel(start, end - start, bx, by, output, cursor))
                return null;
            cursor += bx * by * blockBytes;
        }
        return new Result(width, height, levels, format == FormatDxt5, output);
    }

    private static int BlocksAcross(int size, int level) => Math.Max(1, (Math.Max(1, size >> level) + 3) >> 2);

    private readonly struct Palette
    {
        public Palette(int offset, int size, int count)
        {
            Offset = offset;
            Size = size;
            Count = count;
        }

        public int Offset { get; }
        public int Size { get; }
        public int Count { get; }
    }

    private static Palette ReadPalette(byte[] d, int at) => new((int)BE(d, at, 3), (int)BE(d, at + 3, 3), (int)BE(d, at + 6, 2));

    // ---- prefix coding -------------------------------------------------------------------------------------------------------------------

    private sealed class DecoderTables
    {
        public uint TotalUsedSyms;
        public uint TableBits;
        public uint TableMaxCode;
        public uint DecodeStartCodeSize;
        public uint MinCodeSize;
        public uint MaxCodeSize;
        public readonly uint[] MaxCodes = new uint[MaxExpectedCodeSize + 1];
        public readonly int[] ValPtrs = new int[MaxExpectedCodeSize + 1];
        public uint[] Lookup = Array.Empty<uint>();
        public ushort[] SortedSymbolOrder = Array.Empty<ushort>();

        private uint UnshiftedMaxCode(uint len)
        {
            var k = MaxCodes[len - 1];
            return k == 0 ? uint.MaxValue : (k - 1) >> (int)(16 - len);
        }

        public bool Init(uint numSyms, byte[] codeSizes, uint tableBits)
        {
            if (numSyms == 0 || tableBits > MaxTableBits)
                return false;

            var minCodes = new uint[MaxExpectedCodeSize];
            var numCodes = new uint[MaxExpectedCodeSize + 1];
            for (var i = 0; i < numSyms; i++)
            {
                uint c = codeSizes[i];
                if (c != 0)
                    numCodes[c]++;
            }

            var sortedPositions = new uint[MaxExpectedCodeSize + 1];
            uint curCode = 0;
            uint totalUsed = 0;
            uint maxCodeSize = 0;
            uint minCodeSize = uint.MaxValue;
            for (var i = 1; i <= MaxExpectedCodeSize; i++)
            {
                var n = numCodes[i];
                if (n == 0)
                {
                    MaxCodes[i - 1] = 0;
                }
                else
                {
                    minCodeSize = Math.Min(minCodeSize, (uint)i);
                    maxCodeSize = Math.Max(maxCodeSize, (uint)i);
                    minCodes[i - 1] = curCode;
                    var max = curCode + n - 1;
                    MaxCodes[i - 1] = 1 + ((max << (16 - i)) | ((1u << (16 - i)) - 1));
                    ValPtrs[i - 1] = (int)totalUsed;
                    sortedPositions[i] = totalUsed;
                    curCode += n;
                    totalUsed += n;
                }
                curCode <<= 1;
            }

            TotalUsedSyms = totalUsed;
            SortedSymbolOrder = new ushort[Math.Max(1, totalUsed)];
            MinCodeSize = minCodeSize;
            MaxCodeSize = maxCodeSize;

            for (var i = 0; i < numSyms; i++)
            {
                uint c = codeSizes[i];
                if (c != 0)
                    SortedSymbolOrder[sortedPositions[c]++] = (ushort)i;
            }

            if (tableBits <= MinCodeSize)
                tableBits = 0;
            TableBits = tableBits;

            if (tableBits != 0)
            {
                Lookup = new uint[1 << (int)tableBits];
                Array.Fill(Lookup, uint.MaxValue);
                for (uint codeSize = 1; codeSize <= tableBits; codeSize++)
                {
                    if (numCodes[codeSize] == 0)
                        continue;
                    var fillSize = tableBits - codeSize;
                    var fillNum = 1u << (int)fillSize;
                    var minCode = minCodes[codeSize - 1];
                    var maxCode = UnshiftedMaxCode(codeSize);
                    var valPtr = ValPtrs[codeSize - 1];
                    for (var code = minCode; code <= maxCode; code++)
                    {
                        var symIndex = SortedSymbolOrder[valPtr + (int)(code - minCode)];
                        for (uint j = 0; j < fillNum; j++)
                        {
                            var t = j + (code << (int)fillSize);
                            Lookup[t] = symIndex | (codeSize << 16);
                        }
                    }
                }
            }

            unchecked
            {
                for (var i = 0; i < MaxExpectedCodeSize; i++)
                    ValPtrs[i] -= (int)minCodes[i];
            }

            TableMaxCode = 0;
            DecodeStartCodeSize = MinCodeSize;
            if (tableBits != 0)
            {
                uint i;
                for (i = tableBits; i >= 1; i--)
                {
                    if (numCodes[i] != 0)
                    {
                        TableMaxCode = MaxCodes[i - 1];
                        break;
                    }
                }
                if (i >= 1)
                {
                    DecodeStartCodeSize = tableBits + 1;
                    for (var j = tableBits + 1; j <= maxCodeSize; j++)
                    {
                        if (numCodes[j] != 0)
                        {
                            DecodeStartCodeSize = j;
                            break;
                        }
                    }
                }
            }

            MaxCodes[MaxExpectedCodeSize] = uint.MaxValue;
            ValPtrs[MaxExpectedCodeSize] = 0xFFFFF;
            return true;
        }
    }

    private sealed class Model
    {
        public byte[] CodeSizes = Array.Empty<byte>();
        public uint TotalSyms;
        public DecoderTables? Tables;

        public bool Prepare()
        {
            TotalSyms = (uint)CodeSizes.Length;
            Tables = new DecoderTables();
            uint bits = 0;
            if (TotalSyms > 16)
                bits = Math.Min(1 + CeilLog2(TotalSyms), MaxTableBits);
            return Tables.Init(TotalSyms, CodeSizes, bits);
        }

        private static uint CeilLog2(uint v)
        {
            uint l = 0;
            var x = v;
            while (x > 1)
            {
                x >>= 1;
                l++;
            }
            if (v > (1u << (int)l))
                l++;
            return l;
        }
    }

    private static readonly byte[] MostProbableCodeLengthCodes =
    {
        17, 18, 19, 20,
        0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16,
    };

    private sealed class SymbolCodec
    {
        private byte[] _buf = Array.Empty<byte>();
        private int _next;
        private int _end;
        private uint _bitBuf;
        private int _bitCount;

        public bool Start(byte[] data, int offset, int size)
        {
            if (size <= 0 || offset < 0 || offset + size > data.Length)
                return false;
            _buf = data;
            _next = offset;
            _end = offset + size;
            _bitBuf = 0;
            _bitCount = 0;
            return true;
        }

        private uint GetBits(int numBits)
        {
            while (_bitCount < numBits)
            {
                uint c = 0;
                if (_next != _end)
                    c = _buf[_next++];
                _bitCount += 8;
                _bitBuf |= c << (32 - _bitCount);
            }
            var result = _bitBuf >> (32 - numBits);
            _bitBuf <<= numBits;
            _bitCount -= numBits;
            return result;
        }

        public uint DecodeBits(int numBits)
        {
            if (numBits == 0)
                return 0;
            if (numBits > 16)
            {
                var a = GetBits(numBits - 16);
                var b = GetBits(16);
                return (a << 16) | b;
            }
            return GetBits(numBits);
        }

        public uint Decode(Model model)
        {
            var tables = model.Tables!;
            if (_bitCount < 24)
            {
                if (_bitCount < 16)
                {
                    uint c0 = 0, c1 = 0;
                    var p = _next;
                    if (p < _end) c0 = _buf[p++];
                    if (p < _end) c1 = _buf[p++];
                    _next = p;
                    _bitCount += 16;
                    var c = (c0 << 8) | c1;
                    _bitBuf |= c << (32 - _bitCount);
                }
                else
                {
                    uint c = _next < _end ? _buf[_next++] : 0u;
                    _bitCount += 8;
                    _bitBuf |= c << (32 - _bitCount);
                }
            }

            var k = (_bitBuf >> 16) + 1;
            uint sym;
            uint len;
            if (k <= tables.TableMaxCode)
            {
                var t = tables.Lookup[_bitBuf >> (int)(32 - tables.TableBits)];
                sym = t & 0xFFFF;
                len = t >> 16;
            }
            else
            {
                len = tables.DecodeStartCodeSize;
                while (k > tables.MaxCodes[len - 1])
                    len++;
                var valPtr = unchecked(tables.ValPtrs[len - 1] + (int)(_bitBuf >> (int)(32 - len)));
                if ((uint)valPtr >= model.TotalSyms)
                    return 0;
                sym = tables.SortedSymbolOrder[valPtr];
            }
            _bitBuf <<= (int)len;
            _bitCount -= (int)len;
            return sym;
        }

        /// <summary>Reads a static Huffman model (code lengths, themselves Huffman coded) into <paramref name="model"/>; false for a malformed one.</summary>
        public bool ReceiveModel(Model model)
        {
            var totalUsedSyms = DecodeBits(14); // total_bits(8192)
            if (totalUsedSyms == 0)
            {
                model.CodeSizes = Array.Empty<byte>();
                model.TotalSyms = 0;
                model.Tables = null;
                return true;
            }
            if (totalUsedSyms > MaxSupportedSyms)
                return false;

            model.CodeSizes = new byte[totalUsedSyms];
            var toSend = DecodeBits(5);
            if (toSend < 1 || toSend > 21)
                return false;

            var dm = new Model { CodeSizes = new byte[21] };
            for (var i = 0; i < toSend; i++)
                dm.CodeSizes[MostProbableCodeLengthCodes[i]] = (byte)DecodeBits(3);
            if (!dm.Prepare())
                return false;

            uint ofs = 0;
            while (ofs < totalUsedSyms)
            {
                var remaining = totalUsedSyms - ofs;
                var code = Decode(dm);
                if (code <= 16)
                {
                    model.CodeSizes[ofs++] = (byte)code;
                }
                else if (code == 17)
                {
                    var len = DecodeBits(3) + 3;
                    if (len > remaining) return false;
                    ofs += len;
                }
                else if (code == 18)
                {
                    var len = DecodeBits(7) + 11;
                    if (len > remaining) return false;
                    ofs += len;
                }
                else if (code == 19 || code == 20)
                {
                    var len = code == 19 ? DecodeBits(2) + 3 : DecodeBits(6) + 7;
                    if (ofs == 0 || len > remaining) return false;
                    var prev = model.CodeSizes[ofs - 1];
                    if (prev == 0) return false;
                    var end = ofs + len;
                    while (ofs < end)
                        model.CodeSizes[ofs++] = prev;
                }
                else
                {
                    return false;
                }
            }
            return model.Prepare();
        }
    }

    // ---- the unpacker --------------------------------------------------------------------------------------------------------------------

    private sealed class Unpacker
    {
        private readonly byte[] _data;
        private readonly int _format;
        private readonly SymbolCodec _codec = new();
        private readonly Model _referenceModel = new();
        private readonly Model[] _endpointDelta = { new(), new() };
        private readonly Model[] _selectorDelta = { new(), new() };
        private uint[] _colourEndpoints = Array.Empty<uint>();
        private uint[] _colourSelectors = Array.Empty<uint>();
        private ushort[] _alphaEndpoints = Array.Empty<ushort>();
        private ushort[] _alphaSelectors = Array.Empty<ushort>();
        private ushort[] _bufferReference = Array.Empty<ushort>();
        private ushort[] _bufferColour = Array.Empty<ushort>();
        private ushort[] _bufferAlpha = Array.Empty<ushort>();

        public Unpacker(byte[] data, int format)
        {
            _data = data;
            _format = format;
        }

        public bool Init(int tablesOffset, int tablesSize, Palette colourEndpoints, Palette colourSelectors, Palette alphaEndpoints, Palette alphaSelectors)
        {
            if (!_codec.Start(_data, tablesOffset, tablesSize))
                return false;
            if (!_codec.ReceiveModel(_referenceModel))
                return false;
            if (colourEndpoints.Count == 0 && alphaEndpoints.Count == 0)
                return false;
            if (colourEndpoints.Count != 0)
            {
                if (!_codec.ReceiveModel(_endpointDelta[0]) || !_codec.ReceiveModel(_selectorDelta[0]))
                    return false;
            }
            if (alphaEndpoints.Count != 0)
            {
                if (!_codec.ReceiveModel(_endpointDelta[1]) || !_codec.ReceiveModel(_selectorDelta[1]))
                    return false;
            }

            if (colourEndpoints.Count != 0)
            {
                if (!DecodeColourEndpoints(colourEndpoints) || !DecodeColourSelectors(colourSelectors))
                    return false;
            }
            if (alphaEndpoints.Count != 0)
            {
                if (!DecodeAlphaEndpoints(alphaEndpoints) || !DecodeAlphaSelectors(alphaSelectors))
                    return false;
            }
            return _format == FormatDxt1 ? _colourEndpoints.Length > 0 : _colourEndpoints.Length > 0 && _alphaEndpoints.Length > 0;
        }

        private bool DecodeColourEndpoints(Palette palette)
        {
            _colourEndpoints = new uint[palette.Count];
            if (!_codec.Start(_data, palette.Offset, palette.Size))
                return false;
            var dm = new[] { new Model(), new Model() };
            for (var i = 0; i < 2; i++)
            {
                if (!_codec.ReceiveModel(dm[i]))
                    return false;
            }
            uint a = 0, b = 0, c = 0, d = 0, e = 0, f = 0;
            for (var i = 0; i < palette.Count; i++)
            {
                a = (a + _codec.Decode(dm[0])) & 31;
                b = (b + _codec.Decode(dm[1])) & 63;
                c = (c + _codec.Decode(dm[0])) & 31;
                d = (d + _codec.Decode(dm[0])) & 31;
                e = (e + _codec.Decode(dm[1])) & 63;
                f = (f + _codec.Decode(dm[0])) & 31;
                _colourEndpoints[i] = c | (b << 5) | (a << 11) | (f << 16) | (e << 21) | (d << 27);
            }
            return true;
        }

        private bool DecodeColourSelectors(Palette palette)
        {
            if (!_codec.Start(_data, palette.Offset, palette.Size))
                return false;
            var dm = new Model();
            if (!_codec.ReceiveModel(dm))
                return false;
            _colourSelectors = new uint[palette.Count];
            uint s = 0;
            for (var i = 0; i < palette.Count; i++)
            {
                for (var j = 0; j < 32; j += 4)
                    s ^= _codec.Decode(dm) << j;
                _colourSelectors[i] = ((s ^ (s << 1)) & 0xAAAAAAAA) | ((s >> 1) & 0x55555555);
            }
            return true;
        }

        private bool DecodeAlphaEndpoints(Palette palette)
        {
            if (!_codec.Start(_data, palette.Offset, palette.Size))
                return false;
            var dm = new Model();
            if (!_codec.ReceiveModel(dm))
                return false;
            _alphaEndpoints = new ushort[palette.Count];
            uint a = 0, b = 0;
            for (var i = 0; i < palette.Count; i++)
            {
                a = (a + _codec.Decode(dm)) & 255;
                b = (b + _codec.Decode(dm)) & 255;
                _alphaEndpoints[i] = (ushort)(a | (b << 8));
            }
            return true;
        }

        private static readonly byte[] Dxt5FromLinear = { 0, 2, 3, 4, 5, 6, 7, 1 };

        private bool DecodeAlphaSelectors(Palette palette)
        {
            if (!_codec.Start(_data, palette.Offset, palette.Size))
                return false;
            var dm = new Model();
            if (!_codec.ReceiveModel(dm))
                return false;
            _alphaSelectors = new ushort[palette.Count * 3];
            var table = new byte[64];
            for (var i = 0; i < 64; i++)
                table[i] = (byte)(Dxt5FromLinear[i & 7] | (Dxt5FromLinear[i >> 3] << 3));
            uint s0Linear = 0, s1Linear = 0;
            for (var i = 0; i < _alphaSelectors.Length;)
            {
                uint s0 = 0, s1 = 0;
                for (var j = 0; j < 24; j += 6)
                {
                    s0Linear ^= _codec.Decode(dm) << j;
                    s0 |= (uint)table[(s0Linear >> j) & 0x3F] << j;
                }
                for (var j = 0; j < 24; j += 6)
                {
                    s1Linear ^= _codec.Decode(dm) << j;
                    s1 |= (uint)table[(s1Linear >> j) & 0x3F] << j;
                }
                _alphaSelectors[i++] = (ushort)s0;
                _alphaSelectors[i++] = (ushort)((s0 >> 16) | (s1 << 8));
                _alphaSelectors[i++] = (ushort)(s1 >> 8);
            }
            return true;
        }

        private static void Put(byte[] output, int offset, uint value)
        {
            output[offset] = (byte)value;
            output[offset + 1] = (byte)(value >> 8);
            output[offset + 2] = (byte)(value >> 16);
            output[offset + 3] = (byte)(value >> 24);
        }

        public bool UnpackLevel(int start, int size, int blocksX, int blocksY, byte[] output, int outputOffset)
        {
            if (!_codec.Start(_data, start, size))
                return false;
            var dxt5 = _format == FormatDxt5;
            var blockBytes = dxt5 ? 16 : 8;
            var width = (blocksX + 1) & ~1;
            var height = (blocksY + 1) & ~1;
            if (_bufferReference.Length < width)
            {
                _bufferReference = new ushort[width];
                _bufferColour = new ushort[width];
                _bufferAlpha = new ushort[width];
            }

            var numColour = (uint)_colourEndpoints.Length;
            var numAlpha = (uint)_alphaEndpoints.Length;
            uint colourIndex = 0;
            uint alphaIndex = 0;
            byte referenceGroup = 0;
            for (var y = 0; y < height; y++)
            {
                var visible = y < blocksY;
                for (var x = 0; x < width; x++)
                {
                    visible = visible && x < blocksX;
                    if ((y & 1) == 0 && (x & 1) == 0)
                        referenceGroup = (byte)_codec.Decode(_referenceModel);
                    int endpointReference;
                    if ((y & 1) != 0)
                    {
                        endpointReference = _bufferReference[x];
                    }
                    else
                    {
                        endpointReference = referenceGroup & 3;
                        referenceGroup >>= 2;
                        _bufferReference[x] = (ushort)(referenceGroup & 3);
                        referenceGroup >>= 2;
                    }

                    if (endpointReference == 0)
                    {
                        colourIndex += _codec.Decode(_endpointDelta[0]);
                        if (colourIndex >= numColour)
                            colourIndex -= numColour;
                        _bufferColour[x] = (ushort)colourIndex;
                        if (dxt5)
                        {
                            alphaIndex += _codec.Decode(_endpointDelta[1]);
                            if (alphaIndex >= numAlpha)
                                alphaIndex -= numAlpha;
                            _bufferAlpha[x] = (ushort)alphaIndex;
                        }
                    }
                    else if (endpointReference == 1)
                    {
                        _bufferColour[x] = (ushort)colourIndex;
                        if (dxt5)
                            _bufferAlpha[x] = (ushort)alphaIndex;
                    }
                    else
                    {
                        colourIndex = _bufferColour[x];
                        if (dxt5)
                            alphaIndex = _bufferAlpha[x];
                    }

                    var colourSelector = _codec.Decode(_selectorDelta[0]);
                    var alphaSelector = dxt5 ? _codec.Decode(_selectorDelta[1]) : 0u;
                    if (!visible)
                        continue;

                    var at = outputOffset + (y * blocksX + x) * blockBytes;
                    if (colourIndex >= numColour || colourSelector >= _colourSelectors.Length)
                        return false;
                    if (dxt5)
                    {
                        if (alphaIndex >= numAlpha || alphaSelector * 3 + 2 >= _alphaSelectors.Length)
                            return false;
                        var s = (int)alphaSelector * 3;
                        Put(output, at, _alphaEndpoints[alphaIndex] | ((uint)_alphaSelectors[s] << 16));
                        Put(output, at + 4, _alphaSelectors[s + 1] | ((uint)_alphaSelectors[s + 2] << 16));
                        Put(output, at + 8, _colourEndpoints[colourIndex]);
                        Put(output, at + 12, _colourSelectors[colourSelector]);
                    }
                    else
                    {
                        Put(output, at, _colourEndpoints[colourIndex]);
                        Put(output, at + 4, _colourSelectors[colourSelector]);
                    }
                }
            }
            return true;
        }
    }
}
