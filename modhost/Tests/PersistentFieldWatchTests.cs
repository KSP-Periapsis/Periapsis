// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1952: the persistent-field change check the save state uses every step. It must answer what comparing the saved config nodes answered: a changed
/// persistent value (by its written text) is a change once, a transient field is not one, a module that throws on every read is the same every step.
/// </summary>
[Collection("NativeWorld")]
public sealed class PersistentFieldWatchTests
{
    private sealed class WatchProbe : PartModule
    {
        [KSPField(isPersistant = true)] public int count;
        [KSPField(isPersistant = true)] public float level;
        [KSPField(isPersistant = true)] public string label = "a";
        [KSPField] public int transient;
    }

    private sealed class ThrowingProbe : PartModule
    {
        [KSPField(isPersistant = true)] public int Broken => throw new InvalidOperationException("probe");
    }

    private enum WatchMode : byte
    {
        Off,
        On,
        Broken,
    }

    /// <summary>Plan 1963: value-typed persistent fields of every kind the bit reader reads.</summary>
    private sealed class TypedProbe : PartModule
    {
        [KSPField(isPersistant = true)] public bool flag;
        [KSPField(isPersistant = true)] public double ratio;
        [KSPField(isPersistant = true)] public ulong big;
        [KSPField(isPersistant = true)] public WatchMode mode;
        [KSPField(isPersistant = true)] public char letter = 'a';
        [KSPField(isPersistant = true)] public short small;
    }

    private static bool Guard(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static PartModule Add(Type type)
    {
        var part = new UnityEngine.GameObject("watch-probe").AddComponent<Part>();
        return part.AddModule(type, type.Name)!;
    }

    private static List<(PartModule Module, int ConfigIndex)> Listed(params PartModule[] modules)
    {
        var list = new List<(PartModule Module, int ConfigIndex)>();
        for (var i = 0; i < modules.Length; i++)
            list.Add((modules[i], i));
        return list;
    }

    [Fact]
    public void The_first_read_is_a_change_and_a_repeat_of_the_same_values_is_not()
    {
        var module = (WatchProbe)Add(typeof(WatchProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);

        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_changed_persistent_value_is_a_change_once_and_the_new_value_is_then_kept()
    {
        var module = (WatchProbe)Add(typeof(WatchProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));

        module.count = 2;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.label = "b";
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_transient_field_does_not_count_as_a_change()
    {
        var module = (WatchProbe)Add(typeof(WatchProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));

        module.transient = 5;

        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void Floats_count_by_their_written_text_so_negative_zero_is_a_change()
    {
        var module = (WatchProbe)Add(typeof(WatchProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));

        module.level = BitConverter.Int32BitsToSingle(unchecked((int)0x80000000));
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.level = 0f;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_module_added_to_or_removed_from_the_part_is_a_change()
    {
        var first = (WatchProbe)Add(typeof(WatchProbe));
        var second = (WatchProbe)Add(typeof(WatchProbe));
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(Listed(first)));
        Assert.True(watch.Unchanged(Listed(first)));

        Assert.False(watch.Unchanged(Listed(first, second)));
        Assert.True(watch.Unchanged(Listed(first, second)));
        Assert.False(watch.Unchanged(Listed(first)));
    }

    [Fact]
    public void A_field_that_throws_on_every_read_gives_the_same_sequence_every_step()
    {
        var module = Add(typeof(ThrowingProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);

        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void Value_typed_fields_are_a_change_once_each_time_their_value_changes()
    {
        var module = (TypedProbe)Add(typeof(TypedProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.flag = true;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.ratio = 2.5;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.big = ulong.MaxValue;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.mode = WatchMode.Broken;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.letter = 'z';
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        module.small = -3;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_value_typed_field_that_goes_back_to_an_earlier_value_is_a_change_each_step_it_differs()
    {
        var module = (TypedProbe)Add(typeof(TypedProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));

        module.mode = WatchMode.On;
        Assert.False(watch.Unchanged(modules));
        module.mode = WatchMode.Off;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
        module.mode = WatchMode.Off;
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_step_over_value_typed_fields_that_did_not_change_allocates_nothing()
    {
        var module = (TypedProbe)Add(typeof(TypedProbe));
        module.ratio = 1.5;
        module.mode = WatchMode.On;
        module.big = 7;
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        for (var i = 0; i < 20; i++)
            watch.Unchanged(modules);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var allSame = true;
        for (var i = 0; i < 200; i++)
            allSame &= watch.Unchanged(modules);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allSame);
        Assert.True(allocated < 2048, $"200 unchanged steps allocated {allocated} bytes");
    }

    /// <summary>Plan 1964: a struct of number fields, a string, a collection and a formattable value, each persistent.</summary>
    private sealed class StructProbe : PartModule
    {
        [KSPField(isPersistant = true)] public UnityEngine.Vector3 offset;
        [KSPField(isPersistant = true)] public UnityEngine.Quaternion turn;
        [KSPField(isPersistant = true)] public UnityEngine.Color tint;
        [KSPField(isPersistant = true)] public string note = "first";
        [KSPField(isPersistant = true)] public List<int> history = new();
        [KSPField(isPersistant = true)] public float? maybe;
        [KSPField(isPersistant = true)] public decimal money;
    }

    /// <summary>Plan 1964: an object whose text is its own (a <c>ToString</c> override), so its text changes with its content.</summary>
    private sealed class LabelledProbe
    {
        public int n;

        public override string ToString() => "label " + n;
    }

    private sealed class LabelledStructProbe : PartModule
    {
        [KSPField(isPersistant = true)] public LabelledProbe label = new();
    }

    /// <summary>The texts the saved config nodes held for one module: a module start, each persistent field's formatted value, then the module's name.</summary>
    /// <summary>
    /// The texts the saved config nodes held for one module, formatted in the invariant culture the mods save in: a module start, each persistent field's
    /// formatted value, then the module's name.
    /// </summary>
    private static string[] SavedTexts(PartModule module)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var texts = new List<string> { "" };
            foreach (var field in module.Fields)
                if (field.isPersistant)
                    texts.Add(ConfigNode.Format(field.GetValue(module)));
            texts.Add(module.moduleName ?? "");
            return texts.ToArray();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Struct_string_collection_and_nullable_fields_write_the_text_the_formatter_gives()
    {
        // A culture whose decimal separator is a comma: a vector's text must still be the invariant one the save writes.
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nb-NO");
        try
        {
            var module = (StructProbe)Add(typeof(StructProbe));
            module.offset = new UnityEngine.Vector3(1.5f, -2f, 3f);
            module.turn = new UnityEngine.Quaternion(0.1f, 0.2f, 0.3f, 0.9f);
            module.tint = new UnityEngine.Color(0.25f, 0.5f, 0.75f, 1f);
            module.money = 12.5m;
            var modules = Listed(module);
            var watch = new PersistentFieldWatch(Guard);

            Assert.False(Step(watch, modules, module));
            Assert.True(Step(watch, modules, module));

            // A sign of zero changes the vector's text ("-0.0"): a change.
            module.offset.x = -0f;
            Assert.False(Step(watch, modules, module));
            Assert.True(Step(watch, modules, module));

            // The stand-in's quaternion and colour have no text of their own (the type name), so these steps keep the text; the walk still must match the formatter.
            module.turn = new UnityEngine.Quaternion(0f, 0f, 0f, 1f);
            Step(watch, modules, module);
            module.tint.a = 0.5f;
            Step(watch, modules, module);

            // The same string by value (a new reference) is not a change; a new value is.
            module.note = new string(new[] { 'f', 'i', 'r', 's', 't' });
            Assert.True(Step(watch, modules, module));
            module.note = "second";
            Assert.False(Step(watch, modules, module));

            // A collection's text is its type's name, so its content is not a change (the formatter gives the same text).
            module.history.Add(4);
            Assert.True(Step(watch, modules, module));

            Step(watch, modules, module);
            module.maybe = 2.5f;
            Step(watch, modules, module);
            module.maybe = null;
            Step(watch, modules, module);

            module.money = 0.5m;
            Step(watch, modules, module);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Plan 1964: one step, checked against the saved texts: the texts the watch holds are the formatter's, and the step is unchanged exactly when they are the
    /// texts the previous step held.
    /// </summary>
    private static bool Step(PersistentFieldWatch watch, List<(PartModule Module, int ConfigIndex)> modules, PartModule module)
    {
        var previous = watch.SequenceTexts();
        var unchanged = watch.Unchanged(modules);
        var texts = SavedTexts(module);
        Assert.Equal(texts, watch.SequenceTexts());
        Assert.Equal(previous.SequenceEqual(texts), unchanged);
        return unchanged;
    }

    [Fact]
    public void An_object_with_its_own_text_is_a_change_each_time_its_text_changes()
    {
        var module = (LabelledStructProbe)Add(typeof(LabelledStructProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        Assert.Equal(SavedTexts(module), watch.SequenceTexts());
        Assert.True(watch.Unchanged(modules));

        module.label.n = 7;
        Assert.False(watch.Unchanged(modules));
        Assert.Equal(SavedTexts(module), watch.SequenceTexts());
        Assert.True(watch.Unchanged(modules));

        module.label = new LabelledProbe { n = 7 };
        Assert.True(watch.Unchanged(modules));
        Assert.Equal(SavedTexts(module), watch.SequenceTexts());
    }

    /// <summary>
    /// Plan 1980: a module whose <c>OnSave</c> writes its persistent field from fields that are not persistent (a direct read, and one through a helper
    /// method of the module). Its non-persistent fields are watched, so a change in any of them is a change.
    /// </summary>
    private sealed class SavedFromTransientProbe : PartModule
    {
        [KSPField] public int choice;
        [KSPField] public int unread;
        [KSPField] public string text = "";
        [KSPField(isPersistant = true)] public string written = "";

        public override void OnSave(ConfigNode node)
        {
            written = "choice " + choice + " " + Describe();
        }

        private string Describe() => text;
    }

    [Fact]
    public void A_non_persistent_field_of_a_module_with_its_own_OnSave_is_a_change_each_time_it_changes()
    {
        var module = (SavedFromTransientProbe)Add(typeof(SavedFromTransientProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        // Not read by OnSave, but a non-persistent field of a module with its own save: watched too (the rule does not trace the save's reads).
        module.unread = 9;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        // Read by OnSave directly.
        module.choice = 1;
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));

        // Read by OnSave through its helper method.
        module.text = "helper";
        Assert.False(watch.Unchanged(modules));
        Assert.True(watch.Unchanged(modules));
    }

    /// <summary>Plan 1964: the unchanged step over struct, string and collection fields (no formatting: those texts are kept).</summary>
    private sealed class NamedProbe : PartModule
    {
        [KSPField(isPersistant = true)] public UnityEngine.Vector3 offset;
        [KSPField(isPersistant = true)] public UnityEngine.Quaternion turn;
        [KSPField(isPersistant = true)] public UnityEngine.Color tint;
        [KSPField(isPersistant = true)] public string note = "steady";
        [KSPField(isPersistant = true)] public List<int> history = new() { 1, 2 };
    }

    [Fact]
    public void A_step_over_unchanged_struct_string_and_collection_fields_allocates_little()
    {
        var module = (NamedProbe)Add(typeof(NamedProbe));
        module.offset = new UnityEngine.Vector3(1f, 2f, 3f);
        module.turn = new UnityEngine.Quaternion(0f, 0.7f, 0f, 0.7f);
        module.tint = new UnityEngine.Color(1f, 0f, 0f, 1f);
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        for (var i = 0; i < 20; i++)
            watch.Unchanged(modules);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var allSame = true;
        for (var i = 0; i < 200; i++)
            allSame &= watch.Unchanged(modules);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allSame);
        Assert.True(allocated < 2048, $"200 unchanged steps allocated {allocated} bytes");
    }

    /// <summary>Plan 1982: a module whose save writes one non-persistent field (<c>choice</c>) and not another (<c>timer</c>, which changes every step).</summary>
    private sealed class NoisyProbe : PartModule
    {
        [KSPField] public int choice;
        [KSPField] public int timer;

        public override void OnSave(ConfigNode node) => node.AddValue("choice", choice.ToString());
    }

    /// <summary>Plan 1982: a module whose save writes the field that changes every step, so the field is never noise.</summary>
    private sealed class TimedProbe : PartModule
    {
        [KSPField] public int timer;

        public override void OnSave(ConfigNode node) => node.AddValue("timer", timer.ToString());
    }

    /// <summary>Plan 1982: a full save of every module, and the watch told each module's text (as the save state does after <c>OnSave</c>).</summary>
    private static void FullSave(PersistentFieldWatch watch, List<(PartModule Module, int ConfigIndex)> modules)
    {
        var texts = new string[modules.Count];
        for (var i = 0; i < modules.Count; i++)
        {
            var node = new ConfigNode("MODULE");
            modules[i].Module.Save(node);
            texts[i] = node.ToString();
        }
        watch.FullSaved(texts);
    }

    [Fact]
    public void A_watched_field_the_save_does_not_write_is_noise_after_a_full_save_until_the_forced_save()
    {
        var module = (NoisyProbe)Add(typeof(NoisyProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);

        // The first change of the timer is a change; the full save writes the same text, so the timer is noise from here on.
        module.timer = 1;
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);
        for (var i = 2; i <= 50; i++)
        {
            module.timer = i;
            Assert.True(watch.Unchanged(modules));
        }

        // A field the save writes is a change at once, and its text changes: the module's noise is cleared.
        module.choice = 1;
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);

        // So the timer is a change again until the next full save shows its text unchanged once more.
        module.timer = 99;
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);
        module.timer = 100;
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_noisy_field_is_checked_again_by_a_forced_full_save_within_the_recheck_interval()
    {
        var module = (NoisyProbe)Add(typeof(NoisyProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);
        module.timer = 1;
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);

        var forced = 0;
        for (var s = 1; s <= PersistentFieldWatch.RecheckSteps + 5; s++)
        {
            module.timer = 1000 + s;
            if (!watch.Unchanged(modules))
            {
                forced = s;
                FullSave(watch, modules);
                break;
            }
        }
        Assert.True(forced > 1 && forced <= PersistentFieldWatch.RecheckSteps + 1, $"forced save at step {forced}");

        // After the forced save the field is noise again.
        module.timer = 5000;
        Assert.True(watch.Unchanged(modules));
    }

    [Fact]
    public void A_field_the_save_writes_is_a_change_at_every_step_it_changes()
    {
        var module = (TimedProbe)Add(typeof(TimedProbe));
        var modules = Listed(module);
        var watch = new PersistentFieldWatch(Guard);
        Assert.False(watch.Unchanged(modules));
        FullSave(watch, modules);
        for (var i = 1; i <= 20; i++)
        {
            module.timer = i;
            Assert.False(watch.Unchanged(modules));
            FullSave(watch, modules);
        }
    }
}
