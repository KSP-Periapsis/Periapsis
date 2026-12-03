// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1866: a part instance's module is a copy of the prefab's module (the engine's Instantiate). The copy calls the serialization callbacks around
/// it, as the engine does: <c>OnBeforeSerialize</c> on the source before its fields are read, <c>OnAfterDeserialize</c> on the copy after they are written.
/// B9PartSwitch keeps its subtypes in a serialized container written by the first and read back by the second. The copy takes the serialized
/// (<c>[SerializeField]</c> or public) instance fields; a <c>[NonSerialized]</c>, read-only or private unmarked field is not copied.
/// </summary>
[Collection("NativeWorld")]
public sealed class SerializedCopyCallbackTests
{
    [Serializable]
    public class Item
    {
        public int Value;

        [NonSerialized]
        public int Transient;
    }

    private sealed class CallbackProbe : PartModule, ISerializationCallbackReceiver
    {
        [SerializeField]
        private int secret = 3;

        public int publicValue = 5;

        [SerializeField]
        private string label = "";

        [SerializeField]
        private List<Item> items = new();

        [NonSerialized]
        public int transient = 7;

        private int privateUnmarked = 9;

        /// <summary>Plan 1869: reads the unmarked field in code (CS0414 flagged it as assigned and never read; the test reads it by reflection).</summary>
        public int PrivateUnmarkedValue() => privateUnmarked;

        public readonly int readOnly = 11;

        // Records the callbacks' order on the object they ran on (not copied: NonSerialized).
        [NonSerialized]
        public List<string> Calls = new();

        // Set by OnAfterDeserialize from the copied secret, so it shows whether the copy happened before the callback.
        public int derived;

        public void Configure(int s, string l, List<Item> i)
        {
            secret = s;
            label = l;
            items = i;
        }

        public (int Secret, string Label, List<Item> Items) Serialized => (secret, label, items);

        public void OnBeforeSerialize()
        {
            Calls.Add("before");
            label = "written-before";
        }

        public void OnAfterDeserialize()
        {
            Calls.Add("after");
            derived = secret * 10;
        }
    }

    private static (CallbackProbe From, CallbackProbe To) Pair()
    {
        var prefab = new GameObject("copy-probe-prefab").AddComponent<Part>();
        var instance = new GameObject("copy-probe-instance").AddComponent<Part>();
        return ((CallbackProbe)prefab.AddModule(typeof(CallbackProbe), "CallbackProbe"),
            (CallbackProbe)instance.AddModule(typeof(CallbackProbe), "CallbackProbe"));
    }

    [Fact]
    public void Before_serialize_runs_on_the_source_before_its_fields_are_copied()
    {
        var (from, to) = Pair();
        // The source writes a field in OnBeforeSerialize: the copy must carry that write (the callback ran before the read).
        SerializedCopy.CopyModule(from, to);
        Assert.Equal("written-before", to.Serialized.Label);
        Assert.Equal(new[] { "before" }, from.Calls);
    }

    [Fact]
    public void After_deserialize_runs_on_the_copy_after_its_fields_are_written()
    {
        var (from, to) = Pair();
        from.Configure(42, "source", new List<Item>());
        SerializedCopy.CopyModule(from, to);
        // The copy's secret is 42 when its callback runs, so the derived value is 420: the callback ran after the write.
        Assert.Equal(420, to.derived);
        Assert.Equal(new[] { "after" }, to.Calls);
    }

    [Fact]
    public void Serialize_field_and_public_field_are_copied_and_the_rest_are_not()
    {
        var (from, to) = Pair();
        from.Configure(42, "source", new List<Item>());
        from.publicValue = 99;
        from.transient = 99;
        var field = typeof(CallbackProbe).GetField("privateUnmarked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        field.SetValue(from, 99);
        SerializedCopy.CopyModule(from, to);
        Assert.Equal(42, to.Serialized.Secret);
        Assert.Equal(99, to.publicValue);
        Assert.Equal(7, to.transient);
        Assert.Equal(9, (int)field.GetValue(to)!);
        Assert.Equal(11, to.readOnly);
    }

    [Fact]
    public void Serializable_list_items_are_copied_by_value_with_their_serialized_fields_only()
    {
        var (from, to) = Pair();
        var source = new List<Item> { new Item { Value = 1, Transient = 50 }, new Item { Value = 2, Transient = 60 } };
        from.Configure(3, "x", source);
        SerializedCopy.CopyModule(from, to);
        var copied = to.Serialized.Items;
        Assert.Equal(2, copied.Count);
        Assert.Equal(1, copied[0].Value);
        Assert.Equal(2, copied[1].Value);
        Assert.Equal(0, copied[0].Transient);
        Assert.NotSame(source[0], copied[0]);
    }

    [Fact]
    public void A_null_serialized_list_comes_back_empty_not_null()
    {
        var (from, to) = Pair();
        from.Configure(3, "x", null!);
        SerializedCopy.CopyModule(from, to);
        Assert.NotNull(to.Serialized.Items);
        Assert.Empty(to.Serialized.Items);
    }
}
