// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 315: the shared sound rules and the director that turns flight state into loops and one-shots, with hand-computed values.</summary>
public sealed class SoundRulesTests
{
    [Fact]
    public void ListenerCutoff_is_dull_in_vacuum_open_in_air_and_lower_in_a_cockpit()
    {
        Assert.InRange(SoundRules.ListenerCutoffHz(0.0, false), SoundRules.VacuumCutoffHz - 1e-6, SoundRules.VacuumCutoffHz + 1e-6);
        Assert.InRange(SoundRules.ListenerCutoffHz(1.0, false), SoundRules.OpenAirCutoffHz - 1e-6, SoundRules.OpenAirCutoffHz + 1e-6);
        Assert.InRange(SoundRules.ListenerCutoffHz(5.0, false), SoundRules.OpenAirCutoffHz - 1e-6, SoundRules.OpenAirCutoffHz + 1e-6);
        Assert.True(SoundRules.ListenerCutoffHz(0.25, false) > SoundRules.ListenerCutoffHz(0.05, false));
        Assert.InRange(SoundRules.ListenerCutoffHz(0.5, true), SoundRules.ListenerCutoffHz(0.5, false) * 0.4 - 1e-6, SoundRules.ListenerCutoffHz(0.5, false) * 0.4 + 1e-6);
        Assert.Equal(0.0, SoundRules.ListenerGainDb(false));
        Assert.True(SoundRules.ListenerGainDb(true) < 0.0);
        Assert.InRange(SoundRules.ListenerCutoffHz(double.NaN, false), SoundRules.VacuumCutoffHz - 1e-6, SoundRules.VacuumCutoffHz + 1e-6);
    }

    private const double Eps = 1e-9;

    // The legacy declaration the stock Mainsail and the 45 kN engine use (sound_<clip> = <group>), plus an EFFECTS jet group bound by powerEffectName.
    private const string LegacyEngine = @"PART
{
    name = soundTestEngine
    sound_vent_medium = engage
    sound_rocket_hard = running
    sound_vent_soft = disengage
    sound_explosion_low = flameout
    MODULE
    {
        name = ModuleEngines
    }
}";

    private const string JetEngine = @"PART
{
    name = soundTestJet
    EFFECTS
    {
        running_thrust
        {
            AUDIO
            {
                clip = sound_jet_deep
                volume = 0.0 0.0
                volume = 0.05 0.4
                volume = 1.0 1.5
                pitch = 0.0 0.3
                pitch = 1.0 0.5
                loop = true
            }
        }
    }
    MODULE
    {
        name = ModuleEnginesFX
        powerEffectName = running_thrust
    }
}";

    private static SoundVoice Jet() => PartSoundData.TryParse(PartDefinition.Parse(JetEngine))!.Voices[0];

    [Fact]
    public void CurveFollowsTheConfigKeysLinearly()
    {
        var jet = Jet();
        // Between (0.05, 0.4) and (1.0, 1.5): at 0.525 the volume is 0.4 + 1.1 * 0.475 / 0.95 = 0.95; the pitch runs 0.3 to 0.5, so 0.4 at 0.5.
        Assert.Equal(0.95, SoundRules.CurveValue(jet.Volume, 0.525, 1.0), Eps);
        Assert.Equal(0.4, SoundRules.CurveValue(jet.Pitch, 0.5, 1.0), Eps);
        // Before the first key and after the last the curve holds its end values; the first segment rises 0 to 0.4 over 0 to 0.05.
        Assert.Equal(0.0, SoundRules.CurveValue(jet.Volume, -1.0, 1.0), Eps);
        Assert.Equal(0.2, SoundRules.CurveValue(jet.Volume, 0.025, 1.0), Eps);
        Assert.Equal(1.5, SoundRules.CurveValue(jet.Volume, 3.0, 1.0), Eps);
        // No keys: the fallback; one key: a constant.
        Assert.Equal(0.7, SoundRules.CurveValue(Array.Empty<SoundCurvePoint>(), 0.3, 0.7), Eps);
        Assert.Equal(0.5, SoundRules.CurveValue(new[] { new SoundCurvePoint(0, 0.5) }, 0.9, 1.0), Eps);
    }

    [Fact]
    public void AirGainRunsFromVacuumFloorToFullAtOneAtmosphere()
    {
        // A cut of 0.1 set in the settings file: the old curve.
        Assert.Equal(0.1, SoundRules.AirGain(0.0, 0.1), Eps);
        Assert.Equal(0.55, SoundRules.AirGain(0.25, 0.1), Eps);
        Assert.Equal(1.0, SoundRules.AirGain(1.0, 0.1), Eps);
        Assert.Equal(1.0, SoundRules.AirGain(3.0, 0.1), Eps);
        Assert.Equal(0.1, SoundRules.AirGain(double.NaN, 0.1), Eps);
    }

    [Fact]
    public void AirGainDefaultsToNoCutInVacuumAndIsSmoothInPressure()
    {
        Assert.Equal(1.0, SoundRules.VacuumGain, Eps);
        foreach (var p in new[] { 0.0, 1e-6, 0.01, 0.25, 1.0, double.NaN })
            Assert.Equal(1.0, SoundRules.AirGain(p), Eps);
        // With a cut, the gain never jumps: the largest step between neighbouring pressures stays small once past the first sample (square-root slope near 0).
        var previous = SoundRules.AirGain(0.0, 0.1);
        for (var i = 1; i <= 1000; i++)
        {
            var g = SoundRules.AirGain(i / 1000.0, 0.1);
            Assert.True(g >= previous - 1e-12 && g - previous < 0.03);
            previous = g;
        }
    }

    [Fact]
    public void DirectorUsesTheVacuumEngineGainSetting()
    {
        var src = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 1.0, Effects = 1.0, VacuumEngineGain = 0.25 } };
        director.Step(new[] { Engine("p1", src, false, 0.0) }, 0.0, 0.0, 0, 0);
        var f = director.Step(new[] { Engine("p1", src, true, 1.0) }, 0.0, 0.0, 0, 0);
        Assert.Equal(0.25 * SoundRules.EngineTrim, Assert.Single(f.Loops).Volume, Eps);
    }

    [Fact]
    public void EnginePowerIsTheThrottleUnlessSolidOrOff()
    {
        Assert.Equal(0.0, SoundRules.EnginePower(false, false, 1.0), Eps);
        Assert.Equal(0.4, SoundRules.EnginePower(true, false, 0.4), Eps);
        Assert.Equal(1.0, SoundRules.EnginePower(true, true, 0.0), Eps);
        Assert.Equal(1.0, SoundRules.EnginePower(true, false, 2.0), Eps);
    }

    [Fact]
    public void EngineLoopLegacyFollowsPowerAndEffectsFollowTheirCurves()
    {
        var legacy = PartSoundData.TryParse(PartDefinition.Parse(LegacyEngine))!.OfRole(SoundRole.Running).Single();
        var l = SoundRules.EngineLoop(legacy, 0.6);
        Assert.Equal(0.6, l.Volume, Eps);
        Assert.Equal(1.0, l.Pitch, Eps);
        var j = SoundRules.EngineLoop(Jet(), 0.525);
        Assert.Equal(0.95, j.Volume, Eps);
        Assert.Equal(0.3 + 0.2 * 0.525, j.Pitch, Eps);
    }

    [Fact]
    public void WindGrowsWithDynamicPressureAndIsSilentInVacuum()
    {
        Assert.Equal(0.0, SoundRules.Wind(0.0, 1.0).Volume, Eps);
        Assert.Equal(0.0, SoundRules.Wind(2000.0, 0.0).Volume, Eps);
        // Half the full dynamic pressure (10 kPa) at one atmosphere is v = sqrt(2 * 10000 / 1.225); the volume is sqrt(0.5).
        var half = SoundRules.Wind(System.Math.Sqrt(2 * 10000.0 / 1.225), 1.0);
        Assert.Equal(System.Math.Sqrt(0.5), half.Volume, 1e-9);
        Assert.Equal(0.8 + 0.4 * System.Math.Sqrt(0.5), half.Pitch, 1e-9);
        // Above the full pressure it stays at 1 and pitch 1.2.
        var full = SoundRules.Wind(400.0, 1.0);
        Assert.Equal(1.0, full.Volume, Eps);
        Assert.Equal(1.2, full.Pitch, Eps);
        // The same speed in thin air (0.25 atm) is a quarter of the dynamic pressure, so half the volume of the same speed at 1 atm below the clamp.
        Assert.Equal(SoundRules.Wind(100.0, 1.0).Volume / 2.0, SoundRules.Wind(100.0, 0.25).Volume, 1e-9);
    }

    [Fact]
    public void GainIsMasterTimesCategory()
    {
        var a = new SoundSettings { Master = 0.5, Effects = 0.5, Ui = 0.8 };
        Assert.Equal(0.25, SoundRules.Gain(a, SoundCategory.Effects), Eps);
        Assert.Equal(0.4, SoundRules.Gain(a, SoundCategory.Ui), Eps);
    }

    private static EngineSoundInput Engine(string key, EngineSoundSource src, bool running, double throttle) => new(key, src, running, throttle);

    [Fact]
    public void DirectorFollowsThrottleAndAirAndFindsTheEngineEvents()
    {
        var src = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        Assert.False(src.IsSolid);
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 1.0, Effects = 1.0 } };

        // Frame 1 only records state: an idle engine on the pad, nothing plays, no wind at rest.
        var f1 = director.Step(new[] { Engine("p1", src, false, 0.0) }, 1.0, 0.0, 0, 0);
        Assert.Empty(f1.Loops);
        Assert.Empty(f1.Shots);

        // Ignition at half throttle at sea level: the loop at volume 0.5, and the engage voice once.
        var f2 = director.Step(new[] { Engine("p1", src, true, 0.5) }, 1.0, 0.0, 0, 0);
        var loop = Assert.Single(f2.Loops);
        Assert.Equal("p1/1", loop.Key);
        Assert.Equal("sound_rocket_hard", loop.Clip);
        Assert.Equal(0.5 * SoundRules.EngineTrim, loop.Volume, Eps);
        Assert.Equal(1.0, loop.Pitch, Eps);
        var engage = Assert.Single(f2.Shots);
        Assert.Equal("sound_vent_medium", engage.Clip);

        // Full throttle in vacuum (plan 1555: no cut by default): as loud as in air; no new shot while the engine stays on.
        var f3 = director.Step(new[] { Engine("p1", src, true, 1.0) }, 0.0, 0.0, 0, 0);
        Assert.Equal(1.0 * SoundRules.EngineTrim, Assert.Single(f3.Loops).Volume, Eps);
        Assert.Empty(f3.Shots);

        // Stops with the throttle still up: a flameout. Starts again then stops at throttle zero: a disengage.
        var f4 = director.Step(new[] { Engine("p1", src, false, 0.7) }, 1.0, 0.0, 0, 0);
        Assert.Empty(f4.Loops);
        Assert.Equal("sound_explosion_low", Assert.Single(f4.Shots).Clip);
        director.Step(new[] { Engine("p1", src, true, 0.7) }, 1.0, 0.0, 0, 0);
        var f6 = director.Step(new[] { Engine("p1", src, false, 0.0) }, 1.0, 0.0, 0, 0);
        Assert.Equal("sound_vent_soft", Assert.Single(f6.Shots).Clip);
    }

    [Fact]
    public void DirectorVolumeSettingsScaleEverythingAndMasterZeroSilencesIt()
    {
        var src = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 0.5, Effects = 0.5 } };
        director.Step(new[] { Engine("p1", src, true, 1.0) }, 1.0, 0.0, 0, 0);
        var f = director.Step(new[] { Engine("p1", src, true, 1.0) }, 1.0, 0.0, 0, 0);
        Assert.Equal(0.25 * SoundRules.EngineTrim, Assert.Single(f.Loops).Volume, Eps);
        director.Mix = new SoundSettings { Master = 0.0 };
        Assert.Empty(director.Step(new[] { Engine("p1", src, true, 1.0) }, 1.0, 300.0, 0, 0).Loops);
        Assert.Equal(0.8 * 0.8, new FlightSoundDirector().UiClick().Volume, Eps);
    }

    [Fact]
    public void DirectorWindFollowsSpeedAndPressure()
    {
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 1.0, Effects = 1.0 } };
        var frame = director.Step(Array.Empty<EngineSoundInput>(), 1.0, System.Math.Sqrt(2 * 5000.0 / 1.225), 0, 0);
        var air = Assert.Single(frame.Loops);
        Assert.Equal("air", air.Key);
        Assert.Equal(SoundRules.WindClip, air.Clip);
        Assert.Equal(0.5, air.Volume, 1e-9);
        Assert.Equal(1.0, air.Pitch, 1e-9);
    }

    [Fact]
    public void DirectorPlaysTheStagingSoundOncePerStagingThatCutADecoupler()
    {
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 1.0, Effects = 1.0 } };
        var none = Array.Empty<EngineSoundInput>();
        director.Step(none, 1.0, 0.0, 3, 1);                       // first frame: state only, even with a staging count already
        Assert.Empty(director.Step(none, 1.0, 0.0, 3, 1).Shots);   // no new staging
        var f = director.Step(none, 1.0, 0.0, 4, 2);               // one new staging that cut two decouplers
        Assert.Equal(SoundRules.StagingClip, Assert.Single(f.Shots).Clip);
        Assert.Empty(director.Step(none, 1.0, 0.0, 4, 2).Shots);   // the same serial plays nothing again
        Assert.Empty(director.Step(none, 1.0, 0.0, 5, 0).Shots);   // a staging that only lit an engine is not a decoupler sound
    }

    [Fact]
    public void ApartThatIsStagedAwayPlaysNothingAndAReturningKeyIsNew()
    {
        var src = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 1.0, Effects = 1.0 } };
        director.Step(new[] { Engine("p1", src, true, 1.0) }, 1.0, 0.0, 0, 0);
        // The part is gone from the list: no flameout or disengage shot.
        var gone = director.Step(Array.Empty<EngineSoundInput>(), 1.0, 0.0, 0, 0);
        Assert.Empty(gone.Shots);
        // Back and idle: read as new, no event.
        Assert.Empty(director.Step(new[] { Engine("p1", src, false, 0.0) }, 1.0, 0.0, 0, 0).Shots);
    }

    // ---- plan 399: other vessels, RCS, parachutes, a crash, music ----

    private const string RcsPart = @"PART
{
    name = rcsTest
    EFFECTS
    {
        running
        {
            AUDIO
            {
                clip = sound_vent_soft
                volume = 0.0 0.0
                volume = 1.0 0.5
                pitch = 1.0 1.0
                loop = true
            }
        }
    }
    MODULE
    {
        name = ModuleRCSFX
        runningEffectName = running
    }
}";

    private const string ChutePart = @"PART
{
    name = chuteTest
    sound_parachute_single = deploy
    sound_parachute_open = activate
    MODULE
    {
        name = ModuleParachute
    }
}";

    [Fact]
    public void EnsembleGainSharesTheLoudnessAndNeverBoostsAndTheDistanceNeverExceedsOne()
    {
        Assert.Equal(1.0, SoundRules.EnsembleGain(0), Eps);
        Assert.Equal(1.0, SoundRules.EnsembleGain(1), Eps);
        Assert.Equal(0.5, SoundRules.EnsembleGain(4), Eps);
        Assert.Equal(1.0 / System.Math.Sqrt(14.0), SoundRules.EnsembleGain(14), Eps);
        Assert.Equal(0.501187, SoundRules.EngineTrim, 1e-6);
        Assert.Equal(1.0, SoundRules.DistanceGain(5.0, 150.0), Eps);
        Assert.Equal(1.0, SoundRules.DistanceGain(150.0, 150.0), Eps);
        Assert.Equal(0.75, SoundRules.DistanceGain(200.0, 150.0), Eps);
    }

    [Fact]
    public void SevenEnginesTogetherAreNotLouderThanTwiceOneEnginesPower()
    {
        var src = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        var engines = new List<EngineSoundInput>();
        for (var i = 0; i < 7; i++)
            engines.Add(new EngineSoundInput("p" + i, src, true, 1.0));
        var frame = new FlightSoundDirector().Step(engines, 1.0, 0.0, 0, 0);
        var loops = frame.Loops.Where(l => l.Key != "air").ToList();
        Assert.Equal(7, loops.Count);
        var power = loops.Sum(l => l.Volume * l.Volume);
        var one = SoundRules.EngineTrim * SoundRules.Gain(SoundSettings.CreateDefault(), SoundCategory.Effects);
        Assert.Equal(one * one, power, 1e-9); // seven loops of 1/sqrt(7) carry the power of one
    }

    [Fact]
    public void DistanceGainIsFullInsideTheUnitThenInverseThenSilent()
    {
        Assert.Equal(1.0, SoundRules.DistanceGain(0.0), Eps);
        Assert.Equal(1.0, SoundRules.DistanceGain(40.0), Eps);
        Assert.Equal(0.4, SoundRules.DistanceGain(100.0), Eps);
        Assert.Equal(0.01, SoundRules.DistanceGain(4000.0), Eps);
        Assert.Equal(0.0, SoundRules.DistanceGain(5000.1), Eps);
        Assert.Equal(1.0, SoundRules.DistanceGain(double.NaN), Eps);
    }

    [Fact]
    public void DopplerPitchRisesWhenApproachingFallsWhenReceedingAndIsAbsentInVacuum()
    {
        Assert.Equal(1.0, SoundRules.DopplerPitch(0.0, 1.0), Eps);
        Assert.Equal(340.0 / 240.0, SoundRules.DopplerPitch(-100.0, 1.0), Eps);
        Assert.Equal(340.0 / 440.0, SoundRules.DopplerPitch(100.0, 1.0), Eps);
        // limited to +-0.5 c: an origin jump never gives more than a factor 2 up or 1/1.5 down
        Assert.Equal(2.0, SoundRules.DopplerPitch(-5000.0, 1.0), Eps);
        Assert.Equal(1.0 / 1.5, SoundRules.DopplerPitch(5000.0, 1.0), Eps);
        Assert.Equal(1.0, SoundRules.DopplerPitch(-100.0, 0.0), Eps);
        Assert.Equal(1.0, SoundRules.DopplerPitch(double.NaN, 1.0), Eps);
    }

    [Fact]
    public void AmbienceClipsAreTheInstallsAndFollowThePlace()
    {
        Assert.Equal("KSP_SpaceCenterAmbienceDay", SoundRules.AmbienceClip(SoundRules.AmbienceContext.Hub));
        Assert.Equal("KSP_SpaceCenterAmbienceNight", SoundRules.AmbienceClip(SoundRules.AmbienceContext.Hub, night: true));
        Assert.Equal("KSP_VABAmbience", SoundRules.AmbienceClip(SoundRules.AmbienceContext.Vab));
        Assert.Equal("KSP_SPHAmbience", SoundRules.AmbienceClip(SoundRules.AmbienceContext.Sph));
        Assert.Equal("KSP_SpaceAmbience01", SoundRules.AmbienceClip(SoundRules.FlightAmbience(0.0)));
        Assert.Null(SoundRules.AmbienceClip(SoundRules.FlightAmbience(1.0)));
        Assert.Null(SoundRules.AmbienceClip(SoundRules.AmbienceContext.None));
    }

    [Fact]
    public void MenuNightAndSpaceVariantBedsFollowTheirRules()
    {
        Assert.Equal("KSP_MenuAmbience", SoundRules.AmbienceClip(SoundRules.AmbienceContext.Menu));
        Assert.True(SoundRules.IsNightAtHub(-0.1));
        Assert.False(SoundRules.IsNightAtHub(0.1));
        Assert.False(SoundRules.IsNightAtHub(double.NaN));
        var expected = new[] { "KSP_SpaceAmbience01", "KSP_SpaceAmbience02", "KSP_SpaceAmbience03", "KSP_SpaceAmbience04", "KSP_SpaceAmbience01", "KSP_SpaceAmbience04" };
        var variants = new[] { 0, 1, 2, 3, 4, -1 };
        for (var i = 0; i < variants.Length; i++)
            Assert.Equal(expected[i], SoundRules.AmbienceClip(SoundRules.AmbienceContext.Space, spaceVariant: variants[i]));
    }

    [Fact]
    public void AnotherVesselsEngineIsHeardByDistanceAndNotBeyondRange()
    {
        var source = EngineSoundSource.From(PartDefinition.Parse(LegacyEngine))!;
        var d = new FlightSoundDirector();
        // 100 m away at full throttle in one atmosphere: 1 (loop level) * 1 (air) * 1 (effects) * 0.4 (distance) * 0.8 (master).
        var frame = d.Step(new[] { new EngineSoundInput("v1:e", source, true, 1.0, 100.0, Remote: true) }, 1.0, 0.0, 0, 0);
        var loop = Assert.Single(frame.Loops, l => l.Key.StartsWith("v1:e", StringComparison.Ordinal));
        Assert.Equal(0.4 * 0.8 * SoundRules.EngineTrim, loop.Volume, Eps);
        Assert.True(loop.Remote);
        // 6 km away: not listed at all.
        frame = d.Step(new[] { new EngineSoundInput("v1:e", source, true, 1.0, 6000.0, Remote: true) }, 1.0, 0.0, 0, 0);
        Assert.DoesNotContain(frame.Loops, l => l.Key.StartsWith("v1:e", StringComparison.Ordinal));
        // The controlled vessel's own part is not scaled by the rule (the head's player attenuates it).
        frame = d.Step(new[] { new EngineSoundInput("e", source, true, 1.0, 100.0) }, 1.0, 0.0, 0, 0);
        Assert.Equal(0.8 * SoundRules.EngineTrim, Assert.Single(frame.Loops, l => l.Key.StartsWith("e/", StringComparison.Ordinal)).Volume, Eps);
    }

    [Fact]
    public void RcsLoopFollowsTheThrusterDuty()
    {
        var source = RcsSoundSource.From(PartDefinition.Parse(RcsPart));
        Assert.NotNull(source);
        Assert.Null(RcsSoundSource.From(PartDefinition.Parse(LegacyEngine)));
        var d = new FlightSoundDirector();
        // Duty 0.5: the EFFECTS volume curve 0..1 -> 0..0.5 gives 0.25; air 1; effects 1; master 0.8.
        var frame = d.Step(new[] { new EngineSoundInput("p/rcs", source!, true, 0.5) }, 1.0, 0.0, 0, 0);
        Assert.Equal(0.25 * 0.8 * SoundRules.EngineTrim, Assert.Single(frame.Loops, l => l.Key.StartsWith("p/rcs", StringComparison.Ordinal)).Volume, Eps);
        // Not firing: no loop.
        frame = d.Step(new[] { new EngineSoundInput("p/rcs", source!, false, 0.0) }, 1.0, 0.0, 0, 0);
        Assert.DoesNotContain(frame.Loops, l => l.Key.StartsWith("p/rcs", StringComparison.Ordinal));
    }

    [Fact]
    public void ParachuteOpeningsAndACrashPlayOnceAndTheFirstFrameOnlyRecords()
    {
        var spec = PartSoundData.TryParse(PartDefinition.Parse(ChutePart))!;
        Assert.Contains(spec.Voices, v => v.Role == SoundRole.Deploy && v.Clip == "sound_parachute_single");
        Assert.Contains(spec.Voices, v => v.Role == SoundRole.Activate && v.Clip == "sound_parachute_open");
        var d = new FlightSoundDirector();
        var none = Array.Empty<EngineSoundInput>();
        ChuteSoundInput[] At(Periapsis.Sim.Craft.ParachutePhase p) => new[] { new ChuteSoundInput("c", spec, p) };
        Assert.Empty(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.Stowed), crashed: false).Shots);
        Assert.Empty(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.Armed), crashed: false).Shots);
        var opening = d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.SemiDeploying), crashed: false);
        Assert.Equal("sound_parachute_single", Assert.Single(opening.Shots).Clip);
        Assert.Empty(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.SemiDeployed), crashed: false).Shots);
        Assert.Equal("sound_parachute_open", Assert.Single(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.Deploying), crashed: false).Shots).Clip);
        Assert.Equal(SoundRules.CrashClip, Assert.Single(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.Deployed), crashed: true).Shots).Clip);
        Assert.Empty(d.Step(none, 1.0, 0.0, 0, 0, At(Periapsis.Sim.Craft.ParachutePhase.Deployed), crashed: true).Shots);
    }

    // The repair kit's cfg shape: named EFFECTS groups no module binds (plan 452).
    private const string KitPart = @"PART
{
    name = soundTestKit
    EFFECTS
    {
        repair1
        {
            AUDIO
            {
                channel = Ship
                clip = Squad/Sounds/repairKit_repair1.wav
                maxVolumeDistance = 150
            }
        }
        repair2
        {
            AUDIO
            {
                clip = Squad/Sounds/repairKit_repair2.wav
            }
        }
    }
}";

    [Fact]
    public void ANamedEffectIsReadFromTheEffectsGroupAndPlaysAtTheEffectsLevelWithNoEngineTrim()
    {
        var def = PartDefinition.Parse(KitPart);
        var one = PartSoundData.TryEffectVoice(def, "repair1")!;
        var two = PartSoundData.TryEffectVoice(def, "repair2")!;
        Assert.Equal("Squad/Sounds/repairKit_repair1.wav", one.Clip);
        Assert.Equal("Squad/Sounds/repairKit_repair2.wav", two.Clip);
        Assert.Equal(150.0, one.MaxVolumeDistance);
        Assert.Null(PartSoundData.TryEffectVoice(def, "repair3"));
        var director = new FlightSoundDirector { Mix = new SoundSettings { Master = 0.5, Effects = 0.5 } };
        var shot = director.EffectShot(one)!;
        Assert.Equal(0.25, shot.Volume, Eps); // master times effects, like the staging clip: the engine trim is not applied
        Assert.Equal(1.0, shot.Pitch, Eps);
        Assert.Equal(SoundCategory.Effects, shot.Category);
        Assert.Null(new FlightSoundDirector { Mix = new SoundSettings { Master = 0.0, Effects = 1.0 } }.EffectShot(one)); // silent at master 0
    }

    [Fact]
    public void MusicGainIsMasterTimesTheMusicSlider()
    {
        var mix = new SoundSettings { Master = 0.5, Music = 0.4 };
        Assert.Equal(0.2, SoundRules.Gain(mix, SoundCategory.Music), Eps);
        Assert.Equal(SoundSettings.DefaultMusic, SoundSettings.CreateDefault().Music, Eps);
    }
}
