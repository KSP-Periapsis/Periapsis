// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1952: whether a part's persistent module fields differ from the ones its last full save was taken with. The save state asks this every step for
/// every hosted part; it used to build the saved config nodes (one per module, a pair per field, the text of every value) and compare those. This walks the
/// same fields in the same order and compares the sequence it would have written: a field whose value is the same bits as last time keeps its text
/// without formatting it, so the common step builds nothing. The answer is the one the node comparison gives: a kind, a name and a text per entry, in the
/// order <c>BaseFieldList.Save</c> writes them, with a field whose read or format throws ending its module's entries as the guarded save did.
/// Plan 1963: a value-typed field (a boolean, an integer, a float, a double, an enum) is read through a getter compiled once per field, which returns the
/// value's bits, so the step does not box it (<c>FieldInfo.GetValue</c> boxed each one). The text is formatted from a boxed value only when the bits differ.
/// Plan 1964: a struct of up to four number fields (a vector, a quaternion, a colour) is read the same way, one bit pattern per component; a string is
/// compared by reference first, then by value; and an object whose text is its type's name (no override of <c>ToString</c>, not formattable) keeps its text
/// while its type stays the same. Each of these is a text the formatter gives for the same bits, the same string, or the same type, so the text kept is the
/// text that would be formatted.
/// Plan 1980: a module whose <c>OnSave</c> is its own (a mod's override) also watches its non-persistent instance fields (see <see cref="WatchedFieldsOf"/>),
/// because its save is computed from more than its persistent fields.
/// </summary>
internal sealed class PersistentFieldWatch
{
    private const byte ModuleStart = 0;
    private const byte FieldEntry = 1;
    private const byte ModuleNameEntry = 2;
    private const string ModuleNode = "MODULE";
    private const string ModuleNameKey = "name";

    /// <summary>
    /// The bits of a value read without boxing: <see cref="A"/> to <see cref="D"/> hold the bits of its number parts (one for a number, one per field for a
    /// struct of up to four number fields, in the order the fields are declared); <see cref="Count"/> is how many parts there are.
    /// </summary>
    private readonly struct Bits4
    {
        public Bits4(long a, long b, long c, long d, int count)
        {
            A = a;
            B = b;
            C = c;
            D = d;
            Count = count;
        }

        public readonly long A;
        public readonly long B;
        public readonly long C;
        public readonly long D;
        public readonly int Count;

        public bool SameAs(Bits4 other) => Count == other.Count && A == other.A && B == other.B && C == other.C && D == other.D;
    }

    private static readonly ConstructorInfo Bits4Constructor = typeof(Bits4).GetConstructor(new[] { typeof(long), typeof(long), typeof(long), typeof(long), typeof(int) })!;

    /// <summary>
    /// How one field is read without boxing: <see cref="Bits"/> is the value's bits from a compiled getter; null when the field is read as an object (a
    /// reference, a property, a struct that is not a number, or a field whose getter could not be compiled). <see cref="Type"/> is the field's type, so equal
    /// bits of two types never match.
    /// </summary>
    private sealed class FieldReader
    {
        public FieldReader(Type? type, Func<object, Bits4>? bits, Func<object, string?>? text)
        {
            Type = type;
            Bits = bits;
            Text = text;
        }

        public Type? Type { get; }

        public Func<object, Bits4>? Bits { get; }

        /// <summary>Plan 1982: a string field read through a compiled getter (no reflection call per step); null for any other field.</summary>
        public Func<object, string?>? Text { get; }
    }

    private static readonly FieldReader ObjectRead = new(null, null, null);

    /// <summary>The bit readers by field, built on the first step that reads the field. Keyed by the field's identity, so a dead field is released.</summary>
    private static readonly ConditionalWeakTable<FieldInfo, FieldReader> Readers = new();

    /// <summary>One entry of the sequence: what the node comparison compared (kind, name, text), and for a field the value it was read as.</summary>
    private struct Entry
    {
        public byte Kind;
        public string Name;
        /// <summary>The value of a field read as an object (null for a bit-read field and for a module entry).</summary>
        public object? Value;
        /// <summary>The type of a field read as bits (null otherwise), and its bits.</summary>
        public Type? BitType;
        public Bits4 Bits;
        public string Text;
    }

    private readonly Func<Action, bool> _guard;
    private readonly Action _walkCurrent;
    private PartModule? _current;
    private Entry[] _saved = new Entry[0];
    private Entry[] _scratch = new Entry[0];
    private int _savedCount;
    private int _count;
    private bool _changed;
    private bool _hasSaved;

    /// <summary>
    /// Plan 1982: the steps between two forced full saves while a watched field is noisy (its change does not change the module's saved text). About
    /// 10 s at 30 frames a second. A noisy field's value reaches the saved text at the next forced save, not at its change.
    /// </summary>
    public const int RecheckSteps = 300;

    /// <summary>Plan 1982: the steps called so far (one per <see cref="Unchanged"/>), and the step of the next forced full save while any field is noisy.</summary>
    private long _step;
    private long _recheckAt;
    private bool _recheckDue;

    /// <summary>Plan 1982: the module the walk is in (its index in the list the last call was given).</summary>
    private int _currentModule;

    /// <summary>Plan 1982: the watched fields that changed (and so triggered) in the last call, by module and name.</summary>
    private readonly List<(int Module, string Name)> _triggered = new();

    /// <summary>
    /// Plan 1982: the watched fields a full save found not to change their module's saved text. They are not read or compared until the next forced save
    /// (<see cref="RecheckSteps"/>), or until the module's text changes at a full save (then the module's fields are trigger again).
    /// </summary>
    private readonly List<(int Module, string Name)> _noisy = new();

    /// <summary>Plan 1982: the texts of each module in the last full save (null until one ran).</summary>
    private string[]? _moduleTexts;

    /// <param name="guard">The runtime's guard: runs an action, logs and swallows what a mod throws, and returns false when it threw.</param>
    public PersistentFieldWatch(Func<Action, bool> guard)
    {
        _guard = guard;
        _walkCurrent = WalkCurrent;
    }

    /// <summary>
    /// True when the modules' persistent fields write the same sequence as at the last call that returned false (or the last capture). Either way the
    /// sequence read now becomes the one the next call compares with, as the saved nodes did.
    /// </summary>
    public bool Unchanged(List<(PartModule Module, int ConfigIndex)> modules)
    {
        _count = 0;
        _step++;
        _recheckDue = _noisy.Count > 0 && _step >= _recheckAt;
        _changed = !_hasSaved || _recheckDue;
        _triggered.Clear();
        if (WatchStats)
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("sw.steps", 0, 1);
        for (var i = 0; i < modules.Count; i++)
        {
            var m = modules[i].Module;
            _currentModule = i;
            Emit(ModuleStart, ModuleNode, null, "");
            _current = m;
            _guard(_walkCurrent);
            _current = null;
            Emit(ModuleNameEntry, ModuleNameKey, null, m.moduleName ?? "");
        }
        var same = !_changed && _count == _savedCount;
        (_saved, _scratch) = (_scratch, _saved);
        _savedCount = _count;
        _hasSaved = true;
        return same;
    }

    /// <summary>
    /// The texts of the sequence the last call compared, in order (a module start is "", a module name its name), for the tests: they check these against
    /// the texts the saved config nodes held.
    /// </summary>
    internal string[] SequenceTexts()
    {
        var texts = new string[_savedCount];
        for (var i = 0; i < _savedCount; i++)
            texts[i] = _saved[i].Text;
        return texts;
    }

    /// <summary>
    /// Plan 1980: the non-persistent instance fields a module's save can depend on. A module whose <c>OnSave</c> is not overridden by its mod (the stand-in's
    /// own) saves its persistent fields only, so it watches nothing extra. A module whose <c>OnSave</c> is a mod's override is computed from more than its
    /// persistent fields, and a B9 part switch's subtype is saved through a reflective walk of the switch (<c>SaveFields</c>), which no scan of the
    /// <c>OnSave</c> code sees by name. So every instance field of the module's own type hierarchy (the types outside the stand-in assembly) that is a
    /// number, a boolean, an enum, a number struct or a string is watched: a change in one of them is a full save. Persistent fields are already walked and
    /// are not listed again. Static fields are not watched (their state is shared by every instance). A save that reads state outside the module (its part,
    /// its vessel, another object) is not covered: that is the cost of the rule, and the last full save stands for it.
    /// </summary>
    private static readonly Dictionary<Type, FieldInfo[]> WatchedByType = new();

    private static FieldInfo[] WatchedFieldsOf(PartModule m)
    {
        var type = m.GetType();
        if (WatchedByType.TryGetValue(type, out var known))
            return known;
        var own = typeof(PartModule).Assembly;
        var result = new List<FieldInfo>();
        var onSave = type.GetMethod("OnSave", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (onSave is not null && onSave.DeclaringType is { } declaring && declaring.Assembly != own)
        {
            var persistent = new HashSet<FieldInfo>();
            foreach (var field in m.Fields)
                if (field.isPersistant && field.FieldInfo is { } info)
                    persistent.Add(info);
            for (var t = type; t is not null && t.Assembly != own; t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (IsWatchable(f.FieldType) && !persistent.Contains(f))
                        result.Add(f);
        }
        known = result.ToArray();
        WatchedByType[type] = known;
        return known;
    }

    /// <summary>The field types the watch reads: a number, a boolean, an enum, a struct of numbers, or a string.</summary>
    private static bool IsWatchable(Type type) => CanReadBits(type) || type == typeof(string);

    /// <summary>Walks the current module's persistent fields in the order <c>BaseFieldList.Save</c> writes them, then the fields its save may depend on.</summary>
    private void WalkCurrent()
    {
        var m = _current!;
        var list = m.Fields;
        for (var i = 0; i < list.Count; i++)
        {
            var field = list[i];
            if (!field.isPersistant)
                continue;
            var lap = TypeLaps ? Periapsis.Sim.Diagnostics.FrameProfiler.Mark() : 0;
            var reader = ReaderFor(field.FieldInfo);
            if (reader.Bits is { } bits)
                EmitBits(field.name, reader.Type!, bits(m), m, field.FieldInfo!);
            else if (reader.Text is { } text)
                Emit(FieldEntry, field.name, text(m), null);
            else
                Emit(FieldEntry, field.name, field.GetValue(m), null);
            if (lap != 0)
                Periapsis.Sim.Diagnostics.FrameProfiler.Add(TypeLapName(field.FieldInfo?.FieldType), Periapsis.Sim.Diagnostics.FrameProfiler.ElapsedSince(lap), 1);
        }
        // Plan 1980: a field the save may read without persisting it. Its entry compares by its value; no saved text is written from it.
        _watching = true;
        foreach (var info in WatchedFieldsOf(m))
        {
            // Plan 1982: a noisy field is carried over from the last call, unread, until the next forced save.
            if (!_recheckDue && IsNoisy(info.Name) && _count < _savedCount && _saved[_count].Kind == FieldEntry && string.Equals(_saved[_count].Name, info.Name, StringComparison.Ordinal))
            {
                var kept = _saved[_count];
                Record(_count, true, kept, kept);
                continue;
            }
            var reader = ReaderFor(info);
            if (reader.Bits is { } bits)
                EmitBits(info.Name, reader.Type!, bits(m), m, info);
            else if (reader.Text is { } text)
                Emit(FieldEntry, info.Name, text(m), null);
            else
                Emit(FieldEntry, info.Name, info.GetValue(m), null);
        }
        _watching = false;
    }

    /// <summary>Plan 1982: whether a watched field of the current module is noisy (not read this call).</summary>
    private bool IsNoisy(string name)
    {
        foreach (var n in _noisy)
            if (n.Module == _currentModule && string.Equals(n.Name, name, StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary>
    /// Plan 1982: called after each full save (<c>OnSave</c> of every module, the texts the part's save wrote per module; null when the save failed). A
    /// watched field that triggered this step is noisy when its module's text is the same as at the last full save: the field did not change what that
    /// module writes. A module whose text changed loses its noisy fields. The first full save only sets the texts.
    /// </summary>
    public void FullSaved(string[]? moduleTexts)
    {
        if (moduleTexts is null)
        {
            _triggered.Clear();
            return;
        }
        if (_moduleTexts is not null)
        {
            for (var i = 0; i < moduleTexts.Length; i++)
            {
                var same = i < _moduleTexts.Length && string.Equals(_moduleTexts[i], moduleTexts[i], StringComparison.Ordinal);
                if (!same)
                {
                    _noisy.RemoveAll(n => n.Module == i);
                    continue;
                }
                foreach (var t in _triggered)
                    if (t.Module == i && !_noisy.Contains(t))
                        _noisy.Add(t);
            }
        }
        _moduleTexts = moduleTexts;
        _triggered.Clear();
        if (_noisy.Count > 0)
            _recheckAt = _step + RecheckSteps;
    }

    /// <summary>Plan 1982 (PERIAPSIS_SAVE_WATCH_STATS=1, with the frame profiler): counts the steps a watched field changed, per module type and field.</summary>
    public static bool WatchStats { get; } = Environment.GetEnvironmentVariable("PERIAPSIS_SAVE_WATCH_STATS") == "1";

    /// <summary>True while the watched (non-persistent) fields of the current module are walked.</summary>
    private bool _watching;

    /// <summary>Plan 1964: PERIAPSIS_PART_LAPS=1 (with the frame profiler) times each persistent field's read and entry under its type (<c>fw.field.&lt;type&gt;</c>), read once.</summary>
    public static bool TypeLaps { get; } = Environment.GetEnvironmentVariable("PERIAPSIS_PART_LAPS") == "1";

    private static readonly Dictionary<Type, string> TypeLapNames = new();

    /// <summary>The profiler's name of a field type, built once per type (the laps are for measuring, so the name is not built per field).</summary>
    private static string TypeLapName(Type? type)
    {
        var t = type ?? typeof(void);
        if (!TypeLapNames.TryGetValue(t, out var name))
            TypeLapNames[t] = name = "fw.field." + t.Name;
        return name;
    }

    /// <summary>Appends one entry of the sequence (a module entry, or a field read as an object) and compares it with the saved entry at the same place.</summary>
    private void Emit(byte kind, string name, object? value, string? text)
    {
        var index = _count;
        var hasPrevious = index < _savedCount;
        var previous = hasPrevious ? _saved[index] : default;
        if (kind == FieldEntry)
        {
            // Same text as the last read: the formatter gives the same text for the same string, the same type of an object that is named by its type, or null.
            text = hasPrevious && previous.Kind == FieldEntry && previous.BitType is null && string.Equals(previous.Name, name, StringComparison.Ordinal) && SameText(previous.Value, value)
                ? previous.Text
                : FormatInvariant(value);
        }
        else
            text ??= "";
        Record(index, hasPrevious, previous, new Entry { Kind = kind, Name = name, Value = value, Text = text! });
    }

    /// <summary>Appends one field entry read as bits, formatting its value only when the bits differ from the last read.</summary>
    private void EmitBits(string name, Type type, Bits4 bits, PartModule m, FieldInfo info)
    {
        var index = _count;
        var hasPrevious = index < _savedCount;
        var previous = hasPrevious ? _saved[index] : default;
        var text = hasPrevious && previous.Kind == FieldEntry && previous.BitType == type && previous.Bits.SameAs(bits) && string.Equals(previous.Name, name, StringComparison.Ordinal)
            ? previous.Text
            : FormatInvariant(info.GetValue(m));
        Record(index, hasPrevious, previous, new Entry { Kind = FieldEntry, Name = name, BitType = type, Bits = bits, Text = text });
    }

    /// <summary>
    /// The text a value is saved as, formatted in the invariant culture the mods run in (a vector's text is culture-formatted). Only a value that is formatted
    /// comes here, so the culture is changed on a change, not on every step (a culture change allocates in the runtime).
    /// </summary>
    private static string FormatInvariant(object? value)
    {
        var culture = CultureInfo.CurrentCulture;
        if (ReferenceEquals(culture, CultureInfo.InvariantCulture))
            return ConfigNode.Format(value);
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return ConfigNode.Format(value);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Stores an entry at its place and notes a change when it differs from the saved entry there.</summary>
    private void Record(int index, bool hasPrevious, Entry previous, Entry entry)
    {
        if (!hasPrevious || previous.Kind != entry.Kind || !string.Equals(previous.Name, entry.Name, StringComparison.Ordinal) || !string.Equals(previous.Text, entry.Text, StringComparison.Ordinal))
        {
            _changed = true;
            if (_watching)
            {
                _triggered.Add((_currentModule, entry.Name));
                if (WatchStats)
                    Periapsis.Sim.Diagnostics.FrameProfiler.Add("sw.change." + _current!.GetType().Name + "." + entry.Name, 0, 1);
            }
        }
        if (_scratch.Length <= index)
            Array.Resize(ref _scratch, Math.Max(16, _scratch.Length * 2));
        _scratch[index] = entry;
        _count++;
    }

    /// <summary>The bit reader of a field: the compiled one, built on first use, or <see cref="ObjectRead"/> when the field is read as an object.</summary>
    private static FieldReader ReaderFor(FieldInfo? info)
    {
        if (info is null)
            return ObjectRead;
        // The cache first: the type test reflects over a struct's fields (an array per call), which a step must not pay for every field.
        if (Readers.TryGetValue(info, out var reader))
            return reader;
        reader = CanReadBits(info.FieldType) ? Build(info) : info.FieldType == typeof(string) ? BuildString(info) : ObjectRead;
        Readers.AddOrUpdate(info, reader);
        return reader;
    }

    /// <summary>True for the types whose value is a number (or a boolean or an enum): their bits say which value they are.</summary>
    private static bool IsBitType(Type type)
    {
        if (type.IsEnum)
            return true;
        return type == typeof(bool) || type == typeof(char) || type == typeof(sbyte) || type == typeof(byte) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double);
    }

    /// <summary>
    /// True for a value type whose every field (public or not, so its whole state) is a bit type, one to four of them: a vector, a quaternion, a colour, a
    /// decimal. Its text is a function of those fields, so their bits say which text it has.
    /// </summary>
    private static bool IsNumberStruct(Type type)
    {
        if (!type.IsValueType || type.IsPrimitive || type.IsEnum)
            return false;
        var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (fields.Length < 1 || fields.Length > 4)
            return false;
        foreach (var field in fields)
            if (!IsBitType(field.FieldType))
                return false;
        return true;
    }

    private static bool CanReadBits(Type type) => IsBitType(type) || IsNumberStruct(type);

    /// <summary>Compiles the getter of a field; a field the compiler cannot read this way is read as an object (the same answers, boxed).</summary>
    private static FieldReader Build(FieldInfo info)
    {
        try
        {
            var target = Expression.Parameter(typeof(object), "target");
            Expression access = info.IsStatic
                ? Expression.Field(null, info)
                : Expression.Field(Expression.Convert(target, info.DeclaringType!), info);
            var bits = Expression.Lambda<Func<object, Bits4>>(BitsOf(access, info.FieldType), target).Compile();
            return new FieldReader(info.FieldType, bits, null);
        }
        catch (Exception)
        {
            return new FieldReader(info.FieldType, null, null);
        }
    }

    /// <summary>Plan 1982: a string field's compiled getter, so its value is read without <c>FieldInfo.GetValue</c>; a field the compiler cannot read is read as an object.</summary>
    private static FieldReader BuildString(FieldInfo info)
    {
        try
        {
            var target = Expression.Parameter(typeof(object), "target");
            Expression access = info.IsStatic
                ? Expression.Field(null, info)
                : Expression.Field(Expression.Convert(target, info.DeclaringType!), info);
            var text = Expression.Lambda<Func<object, string?>>(access, target).Compile();
            return new FieldReader(info.FieldType, null, text);
        }
        catch (Exception)
        {
            return ObjectRead;
        }
    }

    /// <summary>The bits of a value of a bit type, or of a number struct, as a <see cref="Bits4"/> expression (a float or double by its IEEE bits).</summary>
    private static Expression BitsOf(Expression value, Type type)
    {
        if (IsBitType(type))
            return Expression.New(Bits4Constructor, NumberBits(value, type), Expression.Constant(0L), Expression.Constant(0L), Expression.Constant(0L), Expression.Constant(1));
        var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var parts = new Expression[4];
        for (var i = 0; i < parts.Length; i++)
            parts[i] = i < fields.Length ? NumberBits(Expression.Field(value, fields[i]), fields[i].FieldType) : Expression.Constant(0L);
        return Expression.New(Bits4Constructor, parts[0], parts[1], parts[2], parts[3], Expression.Constant(fields.Length));
    }

    /// <summary>The bits of a value of a bit type as a long expression (a float or double by its IEEE bits).</summary>
    private static Expression NumberBits(Expression value, Type type)
    {
        if (type == typeof(bool))
            return Expression.Condition(value, Expression.Constant(1L), Expression.Constant(0L));
        if (type == typeof(float))
            return Expression.Convert(Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.SingleToInt32Bits), new[] { typeof(float) })!, value), typeof(long));
        if (type == typeof(double))
            return Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits), new[] { typeof(double) })!, value);
        if (type.IsEnum)
        {
            var underlying = Enum.GetUnderlyingType(type);
            return NumberBits(Expression.Convert(value, underlying), underlying);
        }
        return Expression.Convert(value, typeof(long));
    }

    /// <summary>
    /// True when the two values write the same text: two strings that are the same reference or equal, two nulls, or two objects of one type whose text is
    /// the type's name (no <c>ToString</c> override, not formattable). Other values are formatted and compared as text.
    /// </summary>
    private static bool SameText(object? a, object? b)
    {
        if (a is null || b is null)
            return a is null && b is null;
        if (a is string sa)
            return b is string sb && (ReferenceEquals(sa, sb) || string.Equals(sa, sb, StringComparison.Ordinal));
        return a.GetType() == b.GetType() && NamedByType(a.GetType());
    }

    /// <summary>The types whose text is the type's name: the text <see cref="ConfigNode.Format"/> gives them depends on nothing but the type.</summary>
    private static readonly Dictionary<Type, bool> NamedByTypeCache = new();

    private static bool NamedByType(Type type)
    {
        if (NamedByTypeCache.TryGetValue(type, out var named))
            return named;
        var method = type.GetMethod("ToString", Type.EmptyTypes);
        named = !typeof(IFormattable).IsAssignableFrom(type) && method is not null && (method.DeclaringType == typeof(object) || method.DeclaringType == typeof(ValueType));
        NamedByTypeCache[type] = named;
        return named;
    }
}
