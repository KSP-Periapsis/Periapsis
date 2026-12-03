// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// KIS's inventory window for a person has a "Remove Helmet" button. Its click calls <c>KerbalEVA.ToggleHelmetAndNeckRing</c>, and the button's label reads the
/// helmet's model back (<c>helmetTransform.gameObject.activeSelf</c>). The stand-in used to do nothing, so the label never changed and the flight never heard of it.
/// </summary>
[Collection("NativeWorld")]
public sealed class KerbalHelmetStandInTests
{
    [Fact]
    public void A_mods_toggle_hides_the_helmet_model_raises_the_event_and_tells_the_host()
    {
        var previous = KerbalEVA.PeriapsisHelmetToggled;
        var told = new List<bool>();
        var events = new List<bool>();
        EventData<KerbalEVA, bool, bool>.OnEvent listener = (_, helmet, _) => events.Add(helmet);
        GameEvents.OnHelmetChanged.Add(listener);
        try
        {
            KerbalEVA.PeriapsisHelmetToggled = (_, on) => told.Add(on);
            var module = new KerbalEVA { helmetTransform = new GameObject("helmetTransform").transform };
            Assert.True(module.PeriapsisHelmetOn);

            module.ToggleHelmetAndNeckRing(false, false, true, false);

            Assert.False(module.helmetTransform.gameObject.activeSelf); // the label's test: the button now reads "Put On Helmet"
            Assert.False(module.PeriapsisHelmetOn);
            Assert.Equal(new[] { false }, told);
            Assert.Equal(new[] { false }, events);

            module.ToggleHelmetAndNeckRing(true, true, true, false);
            Assert.True(module.helmetTransform.gameObject.activeSelf);
            Assert.Equal(new[] { false, true }, told);
        }
        finally
        {
            GameEvents.OnHelmetChanged.Remove(listener);
            KerbalEVA.PeriapsisHelmetToggled = previous;
        }
    }

    [Fact]
    public void The_hosts_own_sync_changes_the_model_without_telling_the_host()
    {
        var previous = KerbalEVA.PeriapsisHelmetToggled;
        var told = 0;
        try
        {
            KerbalEVA.PeriapsisHelmetToggled = (_, _) => told++;
            var module = new KerbalEVA { helmetTransform = new GameObject("helmetTransform").transform };
            module.PeriapsisSetHelmet(false, false);
            Assert.False(module.PeriapsisHelmetOn);
            Assert.Equal(0, told);
        }
        finally
        {
            KerbalEVA.PeriapsisHelmetToggled = previous;
        }
    }

    /// <summary>
    /// The host's sync raises <c>OnHelmetChanged</c> for the mods to read (KIS keeps its button's state from it). A mod that answers the event with a toggle of its
    /// own is not the player: its call would be reported as the player's click and put the helmet back the sim had just taken off (the part window's "Helmet off"
    /// did nothing), and the next step's sync would raise the event again. A toggle made while the sync's event is being handled changes nothing and tells no one.
    /// </summary>
    [Fact]
    public void A_toggle_made_by_a_listener_of_the_hosts_own_sync_changes_nothing_and_is_not_reported()
    {
        var previous = KerbalEVA.PeriapsisHelmetToggled;
        var told = new List<bool>();
        KerbalEVA? module = null;
        EventData<KerbalEVA, bool, bool>.OnEvent listener = (_, helmet, _) => module!.ToggleHelmetAndNeckRing(!helmet, !helmet, true, false);
        GameEvents.OnHelmetChanged.Add(listener);
        try
        {
            KerbalEVA.PeriapsisHelmetToggled = (_, on) => told.Add(on);
            module = new KerbalEVA { helmetTransform = new GameObject("helmetTransform").transform };

            module.PeriapsisSetHelmet(false, false); // the sim took the helmet off (the part window's action)
            Assert.False(module.PeriapsisHelmetOn); // the listener's answer did not put it back
            Assert.Empty(told);

            module.PeriapsisSetHelmet(true, true);
            Assert.True(module.PeriapsisHelmetOn);
            Assert.Empty(told);

            // Outside the sync a toggle is still the mod's own, the player's click on its button: reported.
            GameEvents.OnHelmetChanged.Remove(listener);
            module.ToggleHelmetAndNeckRing(false, false, true, false);
            Assert.False(module.PeriapsisHelmetOn);
            Assert.Equal(new[] { false }, told);
        }
        finally
        {
            GameEvents.OnHelmetChanged.Remove(listener);
            KerbalEVA.PeriapsisHelmetToggled = previous;
        }
    }
}
