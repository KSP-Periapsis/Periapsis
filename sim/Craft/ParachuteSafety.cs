// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>How safe it is to open a chute in the current conditions (the install's three states, docs/09 section 1.4.4c).</summary>
public enum ChuteSafety
{
    /// <summary>The canopy will take the load comfortably.</summary>
    Safe = 0,

    /// <summary>Close to the limit: it will probably hold.</summary>
    Risky = 1,

    /// <summary>Past the limit: a canopy opened now is destroyed.</summary>
    Unsafe = 2,
}

/// <summary>
/// The per-chute Deploy Mode (docs/09 section 1.4.4c): how bad the conditions may be before a staged chute opens by itself.
/// The numbers are the saved <c>automateSafeDeploy</c> value; 0 (the value every stock block carries) is read as the first
/// option, <see cref="WhenSafe"/> <c>[P]</c>. 1 and 2 follow the localised order <c>When Safe / When Risky / Immediate</c> <c>[H]</c>.
/// </summary>
public enum ChuteDeployMode
{
    /// <summary>Open only when <see cref="ChuteSafety.Safe"/>.</summary>
    WhenSafe = 0,

    /// <summary>Open when <see cref="ChuteSafety.Safe"/> or <see cref="ChuteSafety.Risky"/>.</summary>
    WhenRisky = 1,

    /// <summary>Open as soon as the pressure allows, whatever the safety.</summary>
    Immediate = 2,
}

/// <summary>
/// Parachute deploy safety (plan 693). <b>Every rule here is [H]</b>: the data names the three states, the three modes
/// and the failure message but stores no safe speed and no failure rule (docs/09 section 1.4.4c, "what is not in the data").
/// They are designed in this one place and are to be replaced by the <c>Q-chute</c> readings.
/// </summary>
public static class ParachuteSafety
{
    /// <summary>[H] The dynamic pressure a canopy takes, in Pa, per kelvin of its <c>chuteMaxTemp</c>: a hotter-rated canopy is a stronger one. 34.5 gives the Mk16 (650 K) 22 kPa, the Mk25 drogue (1600 K) 55 kPa.</summary>
    public const double LimitPascalsPerKelvin = 34.5;

    /// <summary>[H] A load ratio under this is <see cref="ChuteSafety.Safe"/>; the ratio is the larger of the dynamic pressure over its limit and the flow's recovery temperature over <c>chuteMaxTemp</c>.</summary>
    public const double SafeRatio = 0.75;

    /// <summary>[H] A load ratio at or over this is <see cref="ChuteSafety.Unsafe"/>.</summary>
    public const double UnsafeRatio = 1.0;

    /// <summary>The home body's sea-level air density, kg/m^3, for the editor's "Max Safe Deploy Speed at Home" line.</summary>
    public const double HomeSeaLevelDensity = 1.225;

    /// <summary>The dynamic pressure at which the canopy fails, Pa.</summary>
    public static double MaxDynamicPressure(ParachuteEntry module) => LimitPascalsPerKelvin * module.CanopyMaxTempKelvin;

    /// <summary>The load ratio of a flow: <paramref name="dynamicPressurePa"/> over the limit, or the recovery temperature over the canopy's maximum, whichever is larger.</summary>
    public static double LoadRatio(double dynamicPressurePa, double recoveryKelvin, ParachuteEntry module)
    {
        var q = MaxDynamicPressure(module) > 0 ? System.Math.Max(0.0, dynamicPressurePa) / MaxDynamicPressure(module) : 0.0;
        var heat = module.CanopyMaxTempKelvin > 0 ? System.Math.Max(0.0, recoveryKelvin) / module.CanopyMaxTempKelvin : 0.0;
        return System.Math.Max(q, heat);
    }

    /// <summary>The state a load ratio falls in.</summary>
    public static ChuteSafety Classify(double loadRatio) =>
        loadRatio >= UnsafeRatio ? ChuteSafety.Unsafe : loadRatio >= SafeRatio ? ChuteSafety.Risky : ChuteSafety.Safe;

    /// <summary>The state of a chute in a flow.</summary>
    public static ChuteSafety Classify(double dynamicPressurePa, double recoveryKelvin, ParachuteEntry module) =>
        Classify(LoadRatio(dynamicPressurePa, recoveryKelvin, module));

    /// <summary>Whether a staged chute in <paramref name="mode"/> may open when conditions are <paramref name="safety"/>.</summary>
    public static bool Allows(ChuteDeployMode mode, ChuteSafety safety) =>
        mode == ChuteDeployMode.Immediate || (mode == ChuteDeployMode.WhenRisky ? safety != ChuteSafety.Unsafe : safety == ChuteSafety.Safe);

    /// <summary>The speed, m/s, at which a chute is still <see cref="ChuteSafety.Safe"/> in sea-level home air (the editor's "Max Safe Deploy Speed at Home", from the same rule).</summary>
    public static double MaxSafeSpeedAtHome(ParachuteEntry module) =>
        System.Math.Sqrt(2.0 * SafeRatio * MaxDynamicPressure(module) / HomeSeaLevelDensity);

    /// <summary>The next mode when the player clicks the mode button: When Safe, When Risky, Immediate, and round again.</summary>
    public static ChuteDeployMode NextMode(ChuteDeployMode mode) => (ChuteDeployMode)(((int)mode + 1) % 3);

    /// <summary>The install's text of a mode (<c>#autoLOC_6001344</c> to <c>6001346</c>).</summary>
    public static string ModeText(ChuteDeployMode mode) => mode switch
    {
        ChuteDeployMode.WhenRisky => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_when_risky"),
        ChuteDeployMode.Immediate => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_immediate"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_when_safe"),
    };

    /// <summary>The word for a parachute's phase in the player's language.</summary>
    public static string PhaseWord(ParachutePhase phase) => phase switch
    {
        ParachutePhase.Stowed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_stowed"),
        ParachutePhase.Armed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_armed"),
        ParachutePhase.SemiDeploying => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_semi_deploying"),
        ParachutePhase.SemiDeployed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_semi_deployed"),
        ParachutePhase.Deploying => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_deploying"),
        ParachutePhase.Deployed => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_deployed"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cph_cut"),
    };

    /// <summary>The install's text of a state (<c>#autoLOC_7003409</c> to <c>7003411</c>).</summary>
    public static string SafetyText(ChuteSafety safety) => safety switch
    {
        ChuteSafety.Risky => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_risky"),
        ChuteSafety.Unsafe => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_unsafe"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_safe"),
    };

    /// <summary>The install's message when a chute fails (<c>#autoLOC_215326</c>).</summary>
    public static string DestroyedMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_chute_destroyed");

    /// <summary>The editor's part-info line, "Max Safe Deploy Speed at Home: Approx 165 m/s" (<c>#autoLOC_214899</c>).</summary>
    public static string MaxSafeSpeedText(ParachuteEntry module) =>
        "Max Safe Deploy Speed at Home: Approx " + System.Math.Round(MaxSafeSpeedAtHome(module)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " m/s";
}
