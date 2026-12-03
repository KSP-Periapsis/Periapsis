// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2125: the stand-in engine members a person's pick-up of a cable connector rests on, each by its own behaviour and without any mod: the key event's equality (a
/// mod compares the pressed key with the key it configured), the registry of trigger colliders the host sends enter and exit messages for, the keys of the person
/// module's settings, and the on-screen message a mod posts every frame (one entry whose time is renewed, shown while it is within its duration).
/// </summary>
[Collection("NativeWorld")]
public sealed class ModHintTriggerTests
{
    private static IReadOnlyList<ConfigPair> Pairs(params (string, string)[] pairs) => pairs.Select(p => new ConfigPair(p.Item1, p.Item2)).ToList();

    [Fact]
    public void Key_events_are_equal_for_the_same_type_key_and_modifiers_only()
    {
        var pressed = new Event { type = EventType.KeyDown, keyCode = KeyCode.Y };
        Assert.True(Event.KeyboardEvent("Y").Equals(pressed));
        Assert.False(Event.KeyboardEvent("U").Equals(pressed));
        Assert.False(Event.KeyboardEvent("^Y").Equals(pressed)); // control held in the configured key, not in the press
        pressed.control = true;
        Assert.True(Event.KeyboardEvent("^Y").Equals(pressed));
        Assert.False(new Event { type = EventType.KeyUp, keyCode = KeyCode.Y }.Equals(new Event { type = EventType.KeyDown, keyCode = KeyCode.Y }));
        Assert.Equal(Event.KeyboardEvent("Y").GetHashCode(), new Event { type = EventType.KeyDown, keyCode = KeyCode.Y }.GetHashCode());
        Assert.False(Event.KeyboardEvent("Y").Equals(null));
    }

    [Fact]
    public void A_collider_marked_a_trigger_is_registered_and_one_unmarked_is_not()
    {
        var go = new GameObject("trigger-registry");
        var sphere = go.AddComponent<SphereCollider>();
        try
        {
            Assert.DoesNotContain(sphere, Collider.PeriapsisTriggers);
            sphere.isTrigger = true;
            Assert.Contains(sphere, Collider.PeriapsisTriggers);
            sphere.isTrigger = true;
            Assert.Single(Collider.PeriapsisTriggers, c => ReferenceEquals(c, sphere));
            sphere.isTrigger = false;
            Assert.DoesNotContain(sphere, Collider.PeriapsisTriggers);
        }
        finally
        {
            lock (Collider.PeriapsisTriggers)
                Collider.PeriapsisTriggers.Remove(sphere);
        }
    }

    [Fact]
    public void The_person_modules_keys_are_the_settings_files_or_the_originals_default()
    {
        var defaults = NativeModuleProvider.KasKeyUses(_ => null);
        Assert.Single(defaults); // pick up and drop are one key
        Assert.Equal("Y", defaults[0].KeyName);
        Assert.Equal("KAS", defaults[0].Owner);
        var moved = NativeModuleProvider.KasKeyUses(node => node == "Winch" ? Pairs(("pickupConnectorKey", "&P"), ("dropConnectorKey", "H")) : null);
        Assert.Equal(new[] { "P", "H" }, moved.Select(u => u.KeyName).ToArray()); // a modifier prefix is not the key
        var settings = NativeModuleProvider.ModSettingsNode(Path.Combine(Path.GetTempPath(), "periapsis-no-such-folder"), "KAS", "Winch");
        Assert.Null(settings);
    }

    [Fact]
    public void A_message_posted_again_is_one_entry_and_shows_for_its_duration()
    {
        var messages = Periapsis.ModHost.Native.Game.GameHooks.Messages;
        var before = messages.ToList();
        try
        {
            messages.Clear();
            var hint = new ScreenMessage("[Y]: Pickup connector", 0.1f, ScreenMessageStyle.UPPER_CENTER);
            for (var frame = 0; frame < 5; frame++)
                ScreenMessages.PostScreenMessage(hint);
            Assert.Single(messages);
            Assert.Equal(new[] { "[Y]: Pickup connector" }, ScreenMessages.PeriapsisLiveTexts(3));
            ScreenMessages.PostScreenMessage("another", 5f);
            ScreenMessages.PostScreenMessage(hint); // renewed: last again
            Assert.Equal(2, messages.Count);
            Assert.Equal(new[] { "another", "[Y]: Pickup connector" }, ScreenMessages.PeriapsisLiveTexts(3));
            Assert.Equal(new[] { "[Y]: Pickup connector" }, ScreenMessages.PeriapsisLiveTexts(1));
            System.Threading.Thread.Sleep(160);
            Assert.Equal(new[] { "another" }, ScreenMessages.PeriapsisLiveTexts(3)); // the hint's 0.1 s are over, the other has 5 s
        }
        finally
        {
            messages.Clear();
            messages.AddRange(before);
        }
    }
}
