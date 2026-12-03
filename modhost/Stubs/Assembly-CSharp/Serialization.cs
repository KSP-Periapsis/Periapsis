// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Text;

// Plan 1631 (owner decision a): a mod that saves through the .NET binary formatter (SCANsat's coverage) gets this restricted stand-in instead. The .NET
// formatter stays disabled. The mod's reference to the formatter type is pointed at this assembly when its DLL is loaded (NativeModLoadContext,
// ModAssemblyRewriter); member names and signatures are the mod's member references (modsigs). The stream format is the publicly documented one
// ([MS-NRBF], .NET Remoting: Binary Format Data Structure), so a save written by the original game reads here and one written here reads there [P].

namespace Periapsis.ModHost.Native.Game
{
    /// <summary>
    /// Plan 1631: a reader and writer of the binary-formatter stream format that knows only primitive values and arrays of primitives (one-dimensional
    /// or rectangular). Every record that names a class (and so a type to make) is refused with <see cref="NotSupportedException"/>: a crafted save
    /// cannot make this create any object other than a primitive array. Accepted: the header, <c>ArraySinglePrimitive</c>, <c>BinaryArray</c> of
    /// primitives (single, rectangular, jagged-free), <c>MemberPrimitiveTyped</c> and the end record. What SCANsat writes was measured (plan 1631 Outcome).
    /// </summary>
    public static class RestrictedBinaryFormat
    {
        // Record types ([MS-NRBF] 2.1.2.1).
        private const byte SerializedStreamHeader = 0;
        private const byte MemberPrimitiveTyped = 8;
        private const byte MessageEnd = 11;
        private const byte BinaryArray = 7;
        private const byte ArraySinglePrimitive = 15;

        // Binary type of an array's items ([MS-NRBF] 2.1.2.2): Primitive.
        private const byte BinaryTypePrimitive = 0;

        // Binary array kinds ([MS-NRBF] 2.4.1.1): Single, Rectangular.
        private const byte ArraySingle = 0;
        private const byte ArrayRectangular = 2;

        /// <summary>The primitive codes ([MS-NRBF] 2.1.2.3) this reader accepts, and their CLR types. Char, Decimal, TimeSpan, DateTime and String are not.</summary>
        private static Type PrimitiveType(byte code) => code switch
        {
            1 => typeof(bool),
            2 => typeof(byte),
            6 => typeof(double),
            7 => typeof(short),
            8 => typeof(int),
            9 => typeof(long),
            10 => typeof(sbyte),
            11 => typeof(float),
            14 => typeof(ushort),
            15 => typeof(uint),
            16 => typeof(ulong),
            _ => null,
        };

        private static byte PrimitiveCode(Type t) =>
            t == typeof(bool) ? (byte)1 : t == typeof(byte) ? (byte)2 : t == typeof(double) ? (byte)6 : t == typeof(short) ? (byte)7 : t == typeof(int) ? (byte)8
            : t == typeof(long) ? (byte)9 : t == typeof(sbyte) ? (byte)10 : t == typeof(float) ? (byte)11 : t == typeof(ushort) ? (byte)14 : t == typeof(uint) ? (byte)15
            : t == typeof(ulong) ? (byte)16 : (byte)0;

        /// <summary>Writes <paramref name="graph"/> (a primitive or an array of primitives) as one binary-formatter message.</summary>
        public static void Write(Stream stream, object graph)
        {
            if (graph is null)
                throw new ArgumentNullException(nameof(graph));
            var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            w.Write(SerializedStreamHeader);
            w.Write(1); // root id
            w.Write(-1); // header id
            w.Write(1); // major version
            w.Write(0); // minor version
            if (graph is Array array)
            {
                var element = array.GetType().GetElementType();
                var code = PrimitiveCode(element);
                if (code == 0)
                    throw new NotSupportedException("Only arrays of primitive values are written (not " + element + ").");
                if (array.Rank == 1)
                {
                    w.Write(ArraySinglePrimitive);
                    w.Write(1); // object id
                    w.Write(array.Length);
                    w.Write(code);
                }
                else
                {
                    w.Write(BinaryArray);
                    w.Write(1);
                    w.Write(ArrayRectangular);
                    w.Write(array.Rank);
                    for (var d = 0; d < array.Rank; d++)
                        w.Write(array.GetLength(d));
                    w.Write(BinaryTypePrimitive);
                    w.Write(code);
                }
                // Items in row-major order (the last index fastest), as the CLR enumerates a rectangular array.
                foreach (var item in array)
                    WritePrimitive(w, code, item);
            }
            else
            {
                var code = PrimitiveCode(graph.GetType());
                if (code == 0)
                    throw new NotSupportedException("Only primitive values and arrays of them are written (not " + graph.GetType() + ").");
                w.Write(MemberPrimitiveTyped);
                w.Write(code);
                WritePrimitive(w, code, graph);
            }
            w.Write(MessageEnd);
            w.Flush();
        }

        /// <summary>Reads one message written by <see cref="Write"/> (or by the original's formatter for the same shapes). Anything else is refused.</summary>
        public static object Read(Stream stream)
        {
            var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            if (r.ReadByte() != SerializedStreamHeader)
                throw new NotSupportedException("Not a binary-formatter stream (no header record).");
            r.ReadInt32(); // root id
            r.ReadInt32(); // header id
            if (r.ReadInt32() != 1 || r.ReadInt32() != 0)
                throw new NotSupportedException("Unknown binary-formatter version.");
            object result = null;
            while (true)
            {
                var record = r.ReadByte();
                switch (record)
                {
                    case MessageEnd:
                        return result ?? throw new NotSupportedException("The stream holds no value.");
                    case ArraySinglePrimitive:
                    {
                        if (result is not null)
                            throw new NotSupportedException("More than one value in the stream.");
                        r.ReadInt32(); // object id
                        var length = r.ReadInt32();
                        var type = Primitive(r.ReadByte());
                        var a = NewArray(type, new[] { length }, stream);
                        for (var i = 0; i < length; i++)
                            a.SetValue(ReadPrimitive(r, type), i);
                        result = a;
                        break;
                    }
                    case BinaryArray:
                    {
                        if (result is not null)
                            throw new NotSupportedException("More than one value in the stream.");
                        r.ReadInt32(); // object id
                        var kind = r.ReadByte();
                        if (kind != ArraySingle && kind != ArrayRectangular)
                            throw new NotSupportedException("Only single and rectangular arrays are read (array kind " + kind + ").");
                        var rank = r.ReadInt32();
                        if (rank < 1 || rank > 8)
                            throw new NotSupportedException("Array rank " + rank + " is not read.");
                        var lengths = new int[rank];
                        for (var d = 0; d < rank; d++)
                            lengths[d] = r.ReadInt32();
                        if (r.ReadByte() != BinaryTypePrimitive)
                            throw new NotSupportedException("Only arrays of primitive values are read (the array names another item type).");
                        var type = Primitive(r.ReadByte());
                        var a = NewArray(type, lengths, stream);
                        var index = new int[rank];
                        for (long n = 0, total = a.LongLength; n < total; n++)
                        {
                            a.SetValue(ReadPrimitive(r, type), index);
                            for (var d = rank - 1; d >= 0; d--)
                            {
                                if (++index[d] < lengths[d])
                                    break;
                                index[d] = 0;
                            }
                        }
                        result = a;
                        break;
                    }
                    case MemberPrimitiveTyped:
                        if (result is not null)
                            throw new NotSupportedException("More than one value in the stream.");
                        result = ReadPrimitive(r, Primitive(r.ReadByte()));
                        break;
                    default:
                        // Every class record (ClassWithId, SystemClassWithMembers..., ClassWithMembersAndTypes), BinaryLibrary, strings, object arrays and
                        // references: refused. These are what would name a type to create.
                        throw new NotSupportedException("Binary-formatter record type " + record + " is not accepted (only primitive values and arrays of them).");
                }
            }
        }

        private static Type Primitive(byte code) => PrimitiveType(code) ?? throw new NotSupportedException("Primitive type code " + code + " is not accepted.");

        /// <summary>A new array, its size checked against what is left in the stream (each item takes at least one byte), so a forged length cannot exhaust memory.</summary>
        private static Array NewArray(Type type, int[] lengths, Stream stream)
        {
            long total = 1;
            foreach (var l in lengths)
            {
                if (l < 0)
                    throw new NotSupportedException("Negative array length.");
                total *= l;
            }
            if (stream.CanSeek && total > stream.Length - stream.Position)
                throw new NotSupportedException("The array is longer than the stream.");
            if (total > 1 << 28)
                throw new NotSupportedException("The array is too long.");
            return Array.CreateInstance(type, lengths);
        }

        private static void WritePrimitive(BinaryWriter w, byte code, object v)
        {
            switch (code)
            {
                case 1: w.Write((bool)v); break;
                case 2: w.Write((byte)v); break;
                case 6: w.Write((double)v); break;
                case 7: w.Write((short)v); break;
                case 8: w.Write((int)v); break;
                case 9: w.Write((long)v); break;
                case 10: w.Write((sbyte)v); break;
                case 11: w.Write((float)v); break;
                case 14: w.Write((ushort)v); break;
                case 15: w.Write((uint)v); break;
                case 16: w.Write((ulong)v); break;
                default: throw new NotSupportedException("Primitive type code " + code + " is not written.");
            }
        }

        // Each branch boxes its own type (a conditional chain here would promote every value to one numeric type).
        private static object ReadPrimitive(BinaryReader r, Type t)
        {
            if (t == typeof(bool))
                return r.ReadBoolean();
            if (t == typeof(byte))
                return r.ReadByte();
            if (t == typeof(double))
                return r.ReadDouble();
            if (t == typeof(short))
                return r.ReadInt16();
            if (t == typeof(int))
                return r.ReadInt32();
            if (t == typeof(long))
                return r.ReadInt64();
            if (t == typeof(sbyte))
                return r.ReadSByte();
            if (t == typeof(float))
                return r.ReadSingle();
            if (t == typeof(ushort))
                return r.ReadUInt16();
            if (t == typeof(uint))
                return r.ReadUInt32();
            if (t == typeof(ulong))
                return r.ReadUInt64();
            throw new NotSupportedException("Primitive type " + t + " is not read.");
        }

        /// <summary>Plan 1631: what the mods asked to write, by CLR type, counted (the measurement of what SCANsat serialises).</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Written = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();

        /// <summary>Plan 1631: what the mods read back, by CLR type, counted.</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> ReadCount = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
    }
}

namespace System.Runtime.Serialization.Formatters.Binary
{
    /// <summary>
    /// Plan 1631: the binary formatter a mod binds to, pointed here at load time (the type's name is a loader literal). It writes and reads only what
    /// <see cref="Periapsis.ModHost.Native.Game.RestrictedBinaryFormat"/> accepts; any other graph or record is refused.
    /// </summary>
    public sealed class BinaryFormatter
    {
        public void Serialize(Stream serializationStream, object graph)
        {
            Periapsis.ModHost.Native.Game.RestrictedBinaryFormat.Written.AddOrUpdate(graph?.GetType().ToString() ?? "null", 1, (_, n) => n + 1);
            Periapsis.ModHost.Native.Game.RestrictedBinaryFormat.Write(serializationStream, graph);
        }

        public object Deserialize(Stream serializationStream)
        {
            object value;
            try
            {
                value = Periapsis.ModHost.Native.Game.RestrictedBinaryFormat.Read(serializationStream);
            }
            catch (Exception e)
            {
                Periapsis.ModHost.Native.Game.RestrictedBinaryFormat.ReadCount.AddOrUpdate("refused: " + e.Message, 1, (_, n) => n + 1);
                throw;
            }
            Periapsis.ModHost.Native.Game.RestrictedBinaryFormat.ReadCount.AddOrUpdate(value.GetType().ToString(), 1, (_, n) => n + 1);
            return value;
        }
    }
}
