// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Science;

namespace Periapsis.Sim.Science;

/// <summary>
/// Who may run an experiment module and from where (plan 405). The install states two masks per module (<c>usageReqMaskInternal</c>, <c>usageReqMaskExternal</c>)
/// and never says what their bits mean, so the reading below is <c>[H]</c> and lives here and nowhere else (<see cref="ScienceTuning.Sources"/>): a pod's crew
/// report has 5 and -1, the probe-class experiments 1 and 8, the person's own modules none.
/// </summary>
public static class ScienceUsage
{
    /// <summary>[H] Internal bit: the experiment may be run from the controlled vessel (the window, an action group).</summary>
    public const int InternalAllowed = 1;

    /// <summary>[H] Internal bit: it needs a crew member aboard the vessel (the crew report: 5 = 1 + 4).</summary>
    public const int InternalNeedsCrew = 4;

    /// <summary>[H] External bit: a person outside within reach may run it (-1 has every bit).</summary>
    public const int ExternalAllowed = 8;

    /// <summary>Null when the controlled vessel can run the module, else why not. A module with no masks is unrestricted.</summary>
    public static string? InternalRefusal(ScienceExperimentModule module, int crewAboard)
    {
        if (!module.HasUsageMasks)
            return null;
        if ((module.UsageReqMaskInternal & InternalAllowed) == 0)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_sci_no_inside");
        if ((module.UsageReqMaskInternal & InternalNeedsCrew) != 0 && crewAboard <= 0)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_sci_need_crew");
        return null;
    }

    /// <summary>Null when a person outside could run the module, else why not.</summary>
    public static string? ExternalRefusal(ScienceExperimentModule module) =>
        !module.HasUsageMasks || (module.UsageReqMaskExternal & ExternalAllowed) != 0 ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_sci_no_outside");
}

/// <summary>
/// Which result text a subject gets (plan 405, <c>docs/33</c> section 8). The <c>RESULTS</c> block keys are <c>Body + situation token + biome</c> and coarser forms; the
/// pick is the first key present, from the most specific to <c>default</c>, compared without case (the pad is <c>Launchpad</c> in the file and <c>LaunchPad</c> in the biome
/// map). Among repeated keys (alternative texts) the pick is stable per subject id.
/// </summary>
public static class ScienceResultText
{
    /// <summary>The stored text key for a subject, or null when the definition has no result for it and no <c>default</c>.</summary>
    public static string? Pick(ExperimentDefinition experiment, ScienceSubject subject)
    {
        var body = subject.BodyName;
        var token = subject.Situation.Token();
        var coarse = Coarse(subject.Situation);
        var candidates = new List<string>(5);
        if (!string.IsNullOrEmpty(subject.BiomeKey))
        {
            candidates.Add(body + token + subject.BiomeKey);
            candidates.Add(body + coarse + subject.BiomeKey);
        }
        candidates.Add(body + token);
        candidates.Add(body + coarse);
        candidates.Add("default");
        foreach (var candidate in candidates)
        {
            foreach (var (key, texts) in experiment.ResultTexts)
            {
                if (texts.Count == 0 || !string.Equals(key, candidate, StringComparison.OrdinalIgnoreCase))
                    continue;
                return texts[(int)(Hash(subject.Id) % (uint)texts.Count)];
            }
        }
        return null;
    }

    /// <summary>The short situation token some result keys use: <c>Srf</c>, <c>Flying</c>, <c>InSpace</c>.</summary>
    public static string Coarse(ScienceSituation situation) => situation switch
    {
        ScienceSituation.Landed or ScienceSituation.Splashed => "Srf",
        ScienceSituation.FlyingLow or ScienceSituation.FlyingHigh => "Flying",
        _ => "InSpace",
    };

    private static uint Hash(string s)
    {
        var h = 2166136261u;
        foreach (var c in s)
            h = (h ^ c) * 16777619u;
        return h;
    }
}

/// <summary>
/// What a datum is worth in science points, as an estimate (plan 405). <c>[P]</c>: the composition follows the step doc (<c>baseValue x situation multiplier</c>, capped at
/// <c>scienceCap</c>, times the body's recovery multiplier when recovered or <c>xmitDataScalar</c> when transmitted); it has no diminishing returns and no archive, which
/// are step 06's. The estimate is for the dialog's status line and the stub ledger.
/// </summary>
public static class ScienceValueEstimate
{
    /// <summary><c>min(scienceCap, baseValue x situationMultiplier)</c> at a body and situation.</summary>
    public static double Base(ExperimentDefinition experiment, BodyScienceTable? bodies, string bodyName, ScienceSituation situation)
    {
        var multiplier = bodies?.Multiplier(bodyName, situation) ?? 1.0;
        return System.Math.Min(experiment.ScienceCap, experiment.BaseValue * multiplier);
    }

    /// <summary>The value when the data is recovered with the vessel.</summary>
    public static double Recovered(ExperimentDefinition experiment, BodyScienceTable? bodies, string bodyName, ScienceSituation situation)
    {
        var recovery = bodies?.Find(bodyName)?.Recovery ?? 1.0;
        return System.Math.Min(experiment.ScienceCap, Base(experiment, bodies, bodyName, situation) * recovery);
    }

    /// <summary>The value when the data is transmitted: the situation value times the module's transmit scalar, plus the lab boost, to at most the full value.</summary>
    public static double Transmitted(ExperimentDefinition experiment, BodyScienceTable? bodies, string bodyName, ScienceSituation situation, double transmitScalar, double labBoost = 0.0) =>
        Base(experiment, bodies, bodyName, situation) * System.Math.Min(1.0, System.Math.Max(0.0, transmitScalar) + System.Math.Max(0.0, labBoost));
}

/// <summary>What sending data through one antenna costs (plan 405): the packets, the charge and the time (the install's packet size, interval and per-packet charge).</summary>
public readonly record struct ScienceTransmission(double Mits, int Packets, double ChargeUnits, double Seconds)
{
    /// <summary>The cost of sending <paramref name="mits"/> through <paramref name="antenna"/>. A zero-size packet sends nothing (the transmission is impossible).</summary>
    public static ScienceTransmission Cost(double mits, DataTransmitterModule antenna)
    {
        if (antenna.PacketSizeMits <= 0 || mits <= 0)
            return new ScienceTransmission(mits, 0, 0.0, 0.0);
        var packets = (int)System.Math.Ceiling(mits / antenna.PacketSizeMits - 1e-9);
        return new ScienceTransmission(mits, packets, packets * antenna.PacketResourceCost, packets * antenna.PacketIntervalSeconds);
    }

    /// <summary>True when the antenna can send at all.</summary>
    public bool IsPossible => Packets > 0;
}

/// <summary>
/// The lab's rules (plan 405, rewritten by plan 791). Source for every number below: the community wiki page
/// <c>https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2</c>, read by the owner 2026-10-31 (<c>[P]</c>, secondary source, owner-approved).
/// </summary>
public static class ScienceLabRules
{
    /// <summary>Charge per second a researching, loaded lab draws, whatever the crew (<c>[P]</c>, the wiki URL above). Research draws nothing while the vessel is unloaded; processing itself is free.</summary>
    public const double ResearchChargePerSecond = 5.0;

    /// <summary>The surface bonus of data filed in a lab that is landed or splashed (<c>[P]</c>, the wiki URL above).</summary>
    public const double SurfaceBonus = 0.1;

    /// <summary>The context bonus of data filed in the sphere of influence it was taken in (<c>[P]</c>, the wiki URL above).</summary>
    public const double ContextBonus = 0.25;

    /// <summary>The factor on data filed in a lab landed or splashed at the home body (<c>[P]</c>, the wiki URL above).</summary>
    public const double HomeworldMultiplier = 0.1;

    /// <summary>Seconds in the day the wiki's per-day research rates count in <c>[H]</c> (the page says "day"; the game's own day, six hours, is taken).</summary>
    public const double DaySeconds = 21600.0;

    /// <summary>The science one data unit gives (<c>[P]</c>, the wiki URL above: 5 per data; the part's <c>scienceMultiplier</c> is the same 5).</summary>
    public const double SciencePerData = 5.0;

    /// <summary>
    /// Data from one result: <c>value x (1 + surface) x (1 + context) x homeworld</c>, rounded up (<c>[P]</c>, the wiki URL above; 100 science at the Moon's surface gives 138, in its orbit 125).
    /// <paramref name="value"/> is the result's full original value.
    /// </summary>
    public static double DataFor(double value, bool labLandedOrSplashed, bool inContextSoi, bool landedAtHome)
    {
        var data = System.Math.Max(0.0, value)
            * (1.0 + (labLandedOrSplashed ? SurfaceBonus : 0.0))
            * (1.0 + (inContextSoi ? ContextBonus : 0.0))
            * (landedAtHome ? HomeworldMultiplier : 1.0);
        return System.Math.Ceiling(data - 1e-9);
    }

    /// <summary>The share of the data left that one scientist of <paramref name="level"/> (0 to 5) works through in a day: 0.108 %, 0.135 %, ... 0.243 % (<c>[P]</c>, the wiki URL above).</summary>
    public static double DailyFraction(int level) => (0.108 + 0.027 * System.Math.Clamp(level, 0, 5)) / 100.0;

    /// <summary>
    /// The data used up in <paramref name="seconds"/> by scientists of the given levels from <paramref name="dataLeft"/> (two scientists add their shares; <c>[P]</c>, the wiki URL above).
    /// A share of what is left each moment, so the data decays: <c>left x (1 - exp(-rate x time))</c>.
    /// </summary>
    public static double DataUsed(double dataLeft, IEnumerable<int> scientistLevels, double seconds)
    {
        var rate = 0.0;
        foreach (var level in scientistLevels)
            rate += DailyFraction(level);
        return rate <= 0 || dataLeft <= 0 || seconds <= 0 ? 0.0 : dataLeft * (1.0 - System.Math.Exp(-rate * seconds / DaySeconds));
    }

    /// <summary>Science stored for <paramref name="data"/> used up: <see cref="SciencePerData"/> per unit.</summary>
    public static double ScienceFor(double data) => System.Math.Max(0.0, data) * SciencePerData;

    /// <summary>Science per day the lab makes now from <paramref name="dataLeft"/> (what <see cref="DataUsed"/> gives over one day, times <see cref="SciencePerData"/>).</summary>
    public static double SciencePerDay(double dataLeft, IEnumerable<int> scientistLevels) => ScienceFor(DataUsed(dataLeft, scientistLevels, DaySeconds));

    /// <summary>"held / cap" with whole numbers or one decimal (plan 1408): the lab's data and science limits as the original's lab panel shows them.</summary>
    public static string HeldOfCap(double held, double cap) =>
        held.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " / " + cap.ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The lab's status row (plan 1408): state, data held of its storage, science stored of its cap, the rate, and the reason when it is not researching.</summary>
    public static string StatusText(bool running, int pending, double dataHeld, double dataCap, double science, double scienceCap, double sciencePerDay, string? stopReason)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var text = Periapsis.Data.Localization.OwnText.Get("#PERI_sci_lab_status", Periapsis.Data.Localization.OwnText.Get(running ? "#PERI_sci_lab_researching" : "#PERI_sci_lab_idle"), pending.ToString(inv), HeldOfCap(dataHeld, dataCap), HeldOfCap(science, scienceCap));
        if (running)
            text += ", " + Periapsis.Data.Localization.OwnText.Get("#PERI_sci_lab_rate", sciencePerDay.ToString("0.##", inv));
        else if (stopReason is not null)
            text += ", " + Periapsis.Data.Localization.OwnText.Get("#PERI_sci_lab_stopped", stopReason);
        return text;
    }

    /// <summary>The whole science points a lab can send of <paramref name="stored"/> (<c>[P]</c>, the wiki URL above: whole points only, at least 1).</summary>
    public static double TransmittableScience(double stored) => System.Math.Floor(System.Math.Max(0.0, stored) + 1e-9);
}
