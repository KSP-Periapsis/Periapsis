// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// An event list keeps one event for a name: a mod that makes the same button again each time a part's window opens (KAS's "Attach connector" on a
/// part near a carried connector) replaced the old one in the game, and listed it 35 times in the window here.
/// </summary>
public sealed class BaseEventListTests
{
    private static Part MakePart(string name) => new UnityEngine.GameObject(name).AddComponent<Part>();

    [Fact]
    public void An_event_made_again_under_the_same_name_replaces_the_old_one()
    {
        var list = MakePart("bel-a").Events;
        var calls = 0;
        for (var i = 0; i < 30; i++)
        {
            var n = i;
            _ = new BaseEvent(list, "Attach", () => calls = n, new KSPEvent { guiName = "Attach connector" });
        }
        Assert.Single(list);
        list["Attach"].Invoke();
        Assert.Equal(29, calls);
    }

    [Fact]
    public void Events_of_other_names_are_kept_in_order()
    {
        var list = MakePart("bel-b").Events;
        _ = new BaseEvent(list, "A", () => { }, new KSPEvent());
        _ = new BaseEvent(list, "B", () => { }, new KSPEvent());
        _ = new BaseEvent(list, "A", () => { }, new KSPEvent());
        Assert.Equal(2, list.Count);
        Assert.Equal("A", list[0].name);
        Assert.Equal("B", list[1].name);
    }
}
