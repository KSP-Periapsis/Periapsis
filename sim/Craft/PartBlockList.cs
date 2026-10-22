// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 476: a part list held as blocks of <see cref="BlockSize"/> parts. A part is about 280 bytes, so one array of 600 is 170 KiB, which lands on the large object heap, and a servo that moves 20 parts copied all of it
/// to make the next list. A list made from this one with <see cref="Builder"/> shares every block it did not change (the same blocks <see cref="Periapsis.Sim.Physics.MassBlocks"/> sums), so the step copies the blocks of the parts that moved,
/// each small enough for the ordinary heap. A list is read-only: it is replaced, never edited, when the craft changes.
/// </summary>
public sealed class PartBlockList : IReadOnlyList<CraftAssemblyPart>
{
    /// <summary>Parts per block (a power of two; the same as <see cref="Periapsis.Sim.Physics.MassBlocks.BlockSize"/>).</summary>
    public const int BlockSize = 32;
    private const int Shift = 5;
    private const int Mask = BlockSize - 1;

    private readonly CraftAssemblyPart[][] _blocks;

    private PartBlockList(CraftAssemblyPart[][] blocks, int count)
    {
        _blocks = blocks;
        Count = count;
    }

    /// <inheritdoc />
    public int Count { get; }

    /// <inheritdoc />
    public CraftAssemblyPart this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _blocks[index >> Shift][index & Mask];
        }
    }

    /// <summary>True when block <paramref name="block"/> of this list and of <paramref name="other"/> (the same count) is the one array, so none of its parts differ.</summary>
    public bool SharesBlock(PartBlockList other, int block) => Count == other.Count && ReferenceEquals(_blocks[block], other._blocks[block]);

    /// <summary>Number of blocks (plan 499: <see cref="BodyFramePartList"/> reads them without copying).</summary>
    internal int BlockCount => _blocks.Length;

    /// <summary>Block <paramref name="block"/>'s array; never written by a reader.</summary>
    internal CraftAssemblyPart[] BlockAt(int block) => _blocks[block];

    /// <summary>The parts of <paramref name="parts"/> in blocks (every block copied).</summary>
    public static PartBlockList From(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var builder = new Builder(parts);
        return builder.Build();
    }

    /// <summary>Blocks of <paramref name="count"/> parts each made by <paramref name="make"/>, called for every index in order.</summary>
    public static PartBlockList Create(int count, Func<int, CraftAssemblyPart> make)
    {
        var blocks = new CraftAssemblyPart[(count + BlockSize - 1) >> Shift][];
        for (var b = 0; b < blocks.Length; b++)
        {
            var start = b << Shift;
            var block = new CraftAssemblyPart[System.Math.Min(BlockSize, count - start)];
            for (var j = 0; j < block.Length; j++)
                block[j] = make(start + j);
            blocks[b] = block;
        }
        return new PartBlockList(blocks, count);
    }

    /// <inheritdoc />
    public IEnumerator<CraftAssemblyPart> GetEnumerator()
    {
        for (var b = 0; b < _blocks.Length; b++)
        {
            var block = _blocks[b];
            for (var j = 0; j < block.Length; j++)
                yield return block[j];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Makes a list from another with some parts replaced. A read gives the part as it stands now (so a part replaced earlier is read as replaced); a write copies the part's block the first time. <see cref="Build"/> hands the result out
    /// and the builder is not used again.
    /// </summary>
    public sealed class Builder
    {
        private readonly CraftAssemblyPart[][] _blocks;
        private readonly bool[] _owned;
        private readonly int _count;

        /// <summary>Starts from <paramref name="source"/>: a <see cref="PartBlockList"/> shares its blocks until one is written, any other list is copied into blocks.</summary>
        public Builder(IReadOnlyList<CraftAssemblyPart> source)
        {
            _count = source.Count;
            _owned = new bool[(_count + BlockSize - 1) >> Shift];
            if (source is PartBlockList blocks)
            {
                _blocks = (CraftAssemblyPart[][])blocks._blocks.Clone();
                return;
            }
            _blocks = new CraftAssemblyPart[_owned.Length][];
            for (var b = 0; b < _blocks.Length; b++)
            {
                var start = b << Shift;
                var block = new CraftAssemblyPart[System.Math.Min(BlockSize, _count - start)];
                for (var j = 0; j < block.Length; j++)
                    block[j] = source[start + j];
                _blocks[b] = block;
                _owned[b] = true;
            }
        }

        /// <summary>The part at <paramref name="index"/> as it stands in the list being built.</summary>
        public CraftAssemblyPart this[int index]
        {
            get => _blocks[index >> Shift][index & Mask];
            set
            {
                var b = index >> Shift;
                if (!_owned[b])
                {
                    _blocks[b] = (CraftAssemblyPart[])_blocks[b].Clone();
                    _owned[b] = true;
                }
                _blocks[b][index & Mask] = value;
            }
        }

        /// <summary>The list.</summary>
        public PartBlockList Build() => new(_blocks, _count);
    }
}
