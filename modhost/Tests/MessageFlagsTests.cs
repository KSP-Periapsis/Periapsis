// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Engine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>Plan 1941: the per-type frame message flags answer what the (type, name) method search answers, once per type.</summary>
public sealed class MessageFlagsTests
{
    private sealed class HasAll
    {
        public void FixedUpdate() { }
        public void Update() { }
        public void LateUpdate() { }
        public void OnGUI() { }
    }

    private sealed class HasNone
    {
        public void Start() { }
    }

    private class Base
    {
        public void Update() { }
    }

    private sealed class Derived : Base
    {
        public void FixedUpdate() { }
    }

    [Fact]
    public void Each_flag_matches_the_method_search_for_its_name()
    {
        foreach (var type in new[] { typeof(HasAll), typeof(HasNone), typeof(Base), typeof(Derived) })
        {
            var flags = MessageCache.FlagsOf(type);
            Assert.Equal(MessageCache.Find(type, "FixedUpdate") != null, flags.FixedUpdate);
            Assert.Equal(MessageCache.Find(type, "Update") != null, flags.Update);
            Assert.Equal(MessageCache.Find(type, "LateUpdate") != null, flags.LateUpdate);
            Assert.Equal(MessageCache.Find(type, "OnGUI") != null, flags.OnGUI);
        }
    }

    [Fact]
    public void A_derived_type_inherits_the_message_of_its_base_and_the_flags_are_the_same_object_on_a_repeat()
    {
        var flags = MessageCache.FlagsOf(typeof(Derived));
        Assert.True(flags.Update);
        Assert.True(flags.FixedUpdate);
        Assert.False(flags.LateUpdate);
        Assert.Same(flags, MessageCache.FlagsOf(typeof(Derived)));
        Assert.False(MessageCache.FlagsOf(typeof(HasNone)).Update);
    }

    [Fact]
    public void A_message_slot_makes_its_profiler_key_once_and_it_names_the_assembly_and_the_message()
    {
        var slot = MessageCache.Slot(typeof(HasAll), "Update");
        Assert.Equal("mod " + slot.Mod + " Update", slot.ScopeKey);
        Assert.Same(slot, MessageCache.Slot(typeof(HasAll), "Update"));
    }
}
