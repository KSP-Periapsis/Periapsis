// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Crew;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 408 (career step 11): crew experience. Each person on a flight keeps a flight log (the situations their vessel reached, per body); recovery moves it into their career log and their
/// level follows from the log (<see cref="CrewExperienceRules"/>). With experience off (sandbox, science, or the career option off) everybody is top level. Hiring and firing, the stability
/// assist rule and the abilities a level opens (parachute repack, repair gates) are here too.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 408: the install's crew traits (<c>Traits.cfg</c>), set by the bootstrap; null in a session built without an install.</summary>
    public TraitCatalogue? CrewTraitCatalogue { get; set; }

    /// <summary>Hiring state (hired count, applicant round); the head saves it in <c>career.json</c>.</summary>
    public CrewHiring Hiring { get; } = new();

    /// <summary>Where a hire is paid from (career step 02's balance); null hires for free.</summary>
    public ICrewFunds? CrewFunds { get; set; }

    /// <summary>The Astronaut Complex's capacity for people on the roster (career step 03 sets it); null is no limit.</summary>
    public int? CrewCapacity { get; set; }

    /// <summary>The seed applicants are generated from (the game's own, so a reload shows the same people).</summary>
    public int ApplicantSeed { get; set; } = CrewRoster.DefaultSeed;

    /// <summary>True when this game uses experience levels: a career game with the option on. Otherwise every person counts as top level.</summary>
    public bool CrewExperienceEnabled => GameModeRules.HasCrewExperienceOption(_gameMode) && _difficulty.EnableKerbalExperience;

    /// <summary>The name of the home body (the one the launch pad stands on); empty when the world does not name it. Plan 1482: the tracking station's scan map opens on it.</summary>
    public string HomeBodyName => FindBody(World, PadBodyId).Name ?? "";

    // ---- level ------------------------------------------------------------------------------------------------------------------------

    /// <summary>The experience of a member: from their career log (plus the flight in progress when levels come at once), or the top level when this game has no experience.</summary>
    public CrewExperienceSummary ExperienceOf(CrewMember member) => ExperienceOf(member, _difficulty.KerbalsLevelUpImmediately);

    /// <summary>The experience of a member, counting the flight in progress only when <paramref name="includeCurrentFlight"/> (plan 415: the recovery summary compares the career log before and after).</summary>
    private CrewExperienceSummary ExperienceOf(CrewMember member, bool includeCurrentFlight)
    {
        if (!CrewExperienceEnabled)
            return CrewExperienceRules.Maximum;
        var log = new List<FlightLogEntry>(CrewFlightLog.Career(member));
        if (includeCurrentFlight)
            log.AddRange(CrewFlightLog.Current(member));
        var home = HomeBodyName;
        var points = CrewExperienceRules.PointsFor(log, body => string.Equals(body, home, StringComparison.Ordinal),
            body => ScienceBodies?.Find(body)?.Recovery ?? 1.0, member.ExtraPoints);
        return CrewExperienceRules.Summarise(points);
    }

    /// <summary>The level (0 to 5) of the person called <paramref name="name"/>; 0 when the roster does not know them.</summary>
    public int LevelOf(string name) => Roster.Find(name) is { } m ? ExperienceOf(m).Level : 0;

    /// <summary>The line that says a person's level: "Level 3 ***--" (and the points with experience on).</summary>
    public string LevelText(CrewMember member)
    {
        var s = ExperienceOf(member);
        return Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_level", s.Level.ToString(CultureInfo.InvariantCulture), s.Stars);
    }

    /// <summary>Plan 668: "Experience: 12.5 points (next level at 16)" for a crew window; null when this game keeps no experience (everyone is top level).</summary>
    public string? ExperienceLine(CrewMember member)
    {
        if (!CrewExperienceEnabled)
            return null;
        var s = ExperienceOf(member);
        var points = s.Points.ToString("0.#", CultureInfo.InvariantCulture);
        return s.NextLevelPoints is { } next
            ? "Experience: " + points + " points (next level at " + next.ToString("0.#", CultureInfo.InvariantCulture) + ")"
            : "Experience: " + points + " points (top level)";
    }

    /// <summary>Plan 668: the g lines of a crew window (endurance, the g that can be sustained, the state of the load); empty when the game's g limits are off.</summary>
    public IReadOnlyList<string> CrewGLines(CrewMember member)
    {
        if (!CrewGLimitsEnabled)
            return Array.Empty<string>();
        var state = CrewGStateOf(member.Name);
        var settings = KerbalG;
        var lines = new List<string>
        {
            "Endurance: " + CrewEndurance(member).ToString("0.##", CultureInfo.InvariantCulture) + "x (sustains " + CrewMaxSustainableG(member).ToString("0.0", CultureInfo.InvariantCulture) + " g)",
        };
        lines.Add(state.Unconscious ? "G load: UNCONSCIOUS"
            : "G load: " + (state.GExperienced / settings.LossThreshold * 100.0).ToString("0", CultureInfo.InvariantCulture) + " % of blackout");
        return lines;
    }

    // ---- the flight log ---------------------------------------------------------------------------------------------------------------

    private double _crewLogLastUt = double.NaN;

    /// <summary>Seconds of universal time between two passes of the flight-log recorder.</summary>
    public const double CrewLogStepSeconds = 1.0;

    private void RecordCrewEvent(string person, string flightEvent, string? body)
    {
        // Plan 1488: a tourist earns no experience, so nothing is logged for them.
        if (Roster.Find(person) is { Role: CrewRole.Tourist })
            return;
        World.Roster.Update(person, m => CrewFlightLog.Record(m, flightEvent, body));
    }

    /// <summary>The events a vessel's crew have reached in a situation at a body: what the log gains.</summary>
    public static IEnumerable<string> EventsFor(VesselSituation situation)
    {
        switch (situation)
        {
            case VesselSituation.Landed:
            case VesselSituation.Splashed: // a splashdown logs as a Land (one event for both)
                yield return FlightEvents.Land;
                break;
            case VesselSituation.Flying:
                yield return FlightEvents.Flight;
                break;
            case VesselSituation.SubOrbital:
                yield return FlightEvents.Suborbit;
                break;
            case VesselSituation.Orbiting:
                yield return FlightEvents.Suborbit;
                yield return FlightEvents.Orbit;
                break;
            case VesselSituation.Escaping:
                yield return FlightEvents.Escape;
                yield return FlightEvents.Flyby;
                break;
        }
    }

    /// <summary>Records what each vessel with people aboard has reached, about once per <see cref="CrewLogStepSeconds"/> of universal time (the log keeps each event once, so a repeated call adds nothing).</summary>
    private void TickCrewLog()
    {
        var ut = World.UniversalTime;
        if (!double.IsNaN(_crewLogLastUt) && System.Math.Abs(ut - _crewLogLastUt) < CrewLogStepSeconds)
            return;
        _crewLogLastUt = ut;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Crew is not { Count: > 0 } aboard || entry.Kind is VesselKind.Flag or VesselKind.GroundFixture)
                continue;
            var body = FindBody(World, entry.Vessel.DominantBodyId);
            if (body.Name is not { Length: > 0 } bodyName)
                continue;
            var situation = ClassifySituation(IsVesselLanded(i), body, PositionOf(i, body), IsSplashedVessel(i));
            foreach (var person in aboard.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal))
            {
                foreach (var ev in EventsFor(situation))
                    RecordCrewEvent(person, ev, bodyName);
            }
        }
    }

    /// <summary>Metres within which a planted flag credits the other landed crew (the original's physics range). [P]</summary>
    public const double FlagCreditRangeMetres = 2500.0;

    /// <summary>A flag planted at the primary person's feet: the planter and every landed person within range of them get <c>PlantFlag</c> at this body (plan 408).</summary>
    private void CreditFlag(int planterIndex, string bodyName)
    {
        var credited = new HashSet<string>(StringComparer.Ordinal);
        if (World.Vessels[planterIndex].Crew is { } own)
            foreach (var n in own.Values.SelectMany(x => x))
                credited.Add(n);
        if (TryVesselInertialPosition(planterIndex, out var here))
        {
            for (var i = 0; i < World.Vessels.Count; i++)
            {
                if (i == planterIndex || World.Vessels[i].Crew is not { Count: > 0 } crew || World.Vessels[i].Kind is VesselKind.Flag or VesselKind.GroundFixture
                    || World.Vessels[i].Vessel.DominantBodyId != World.Vessels[planterIndex].Vessel.DominantBodyId || !IsVesselLanded(i))
                    continue;
                if (TryVesselInertialPosition(i, out var there) && (there - here).Magnitude <= FlagCreditRangeMetres)
                    foreach (var n in crew.Values.SelectMany(x => x))
                        credited.Add(n);
            }
        }
        foreach (var person in credited)
            RecordCrewEvent(person, FlightEvents.PlantFlag, bodyName);
    }

    /// <summary>Recovery: every person's flight goes into their career log (a flight with a <c>Recover</c> line) and the next one starts.</summary>
    private IReadOnlyList<RecoveredCrewLine> CreditRecoveredCrew(IEnumerable<string> people)
    {
        var lines = new List<RecoveredCrewLine>();
        foreach (var person in people)
        {
            // Plan 415: the summary compares the career log before and after the flight is committed to it.
            var beforeSummary = Roster.Find(person) is { } m ? ExperienceOf(m, includeCurrentFlight: false) : default;
            var before = beforeSummary.Level;
            var levelBeforeAtOnce = Roster.Find(person) is { } m2 ? ExperienceOf(m2).Level : 0;
            World.Roster.Update(person, m => CrewFlightLog.Commit(m));
            if (Roster.Find(person) is not { } after)
                continue;
            var afterSummary = ExperienceOf(after, includeCurrentFlight: false);
            if (after.Role == CrewRole.Tourist)
                continue; // Plan 1488: tourists leave after recovery and get no experience line.
            lines.Add(new RecoveredCrewLine(person, CrewTraits.RoleWord(after.Role), System.Math.Max(0.0, afterSummary.Points - beforeSummary.Points), afterSummary.Points, before, afterSummary.Level));
            if (CrewExperienceEnabled && ExperienceOf(after).Level > levelBeforeAtOnce)
                PostMessage(MessageCategory.Crew, MessageSeverity.Good, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_level_reached", person, ExperienceOf(after).Level.ToString(CultureInfo.InvariantCulture)),
                    Periapsis.Data.Localization.OwnText.Get("#PERI_msg_level_reached_text", person, LevelText(after)));
        }
        return lines;
    }

    // ---- what a level opens -----------------------------------------------------------------------------------------------------------

    /// <summary>The roster entry and level of the person the player controls outside, or null.</summary>
    private (CrewMember Member, int Level)? ActingPerson()
    {
        if (PrimaryKind != VesselKind.Eva || World.Vessels.Count <= PrimaryVesselIndex)
            return null;
        var name = World.Vessels[PrimaryVesselIndex].Crew?.Values.SelectMany(n => n).FirstOrDefault();
        return name is not null && Roster.Find(name) is { } m ? (m, ExperienceOf(m).Level) : null;
    }

    /// <summary>
    /// Why the controlled person cannot open their personal parachute at their level, or null: the install's <c>EVAChuteSkill</c> level of their trait (a pilot 0, an engineer and a scientist 1).
    /// With experience off everybody is top level, so nothing is refused.
    /// </summary>
    public string? EvaChuteLevelRefusal()
    {
        if (ActingPerson() is not { } who)
            return null;
        var need = CrewTraits.EvaChuteLevel(CrewTraitCatalogue, who.Member.Role);
        return who.Level >= need ? null : $"needs level {need.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The action id of repacking a used parachute (a person outside, at a chute whose canopy was cut).</summary>
    public const string ActionRepackChute = "RepackChute";

    private void AddCrewSkillActions(List<PartAction> actions, int vesselIndex, string partInstanceId)
    {
        if (PrimaryKind != VesselKind.Eva || vesselIndex == PrimaryVesselIndex || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return;
        var entry = World.Vessels[vesselIndex];
        AddRepairActions(actions, vesselIndex, partInstanceId); // plan 430
        AddConstructionActions(actions, vesselIndex, partInstanceId); // plan 1460
        if (IsWorldItem(vesselIndex) && !PersonUsesExternalInventory) // inventory step 6; plan 2119 (slice 8): a person with a mod's inventory takes items with the mod's grab, not here
        {
            var takeWhy = TakeItemRefusal(vesselIndex);
            actions.Add(new PartAction(ActionTakeItem, Periapsis.Data.Localization.OwnText.Get("#PERI_act_take_item"), takeWhy is null, takeWhy));
        }
        if (entry.ParachuteStates is not { } chutes || !chutes.TryGetValue(partInstanceId, out var state) || state.Phase != ParachutePhase.Cut)
            return;
        actions.Add(new PartAction(ActionRepackChute, Periapsis.Data.Localization.OwnText.Get("#PERI_act_repack_chute"), RepackRefusal(vesselIndex, partInstanceId) is null, RepackRefusal(vesselIndex, partInstanceId)));
    }

    /// <summary>Why the controlled person cannot repack the parachute <paramref name="partInstanceId"/> of vessel <paramref name="vesselIndex"/>, or null when they can (a used chute, within reach, level 1).</summary>
    public string? RepackRefusal(int vesselIndex, string partInstanceId)
    {
        if (ActingPerson() is not { } who)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_rep_repack_only_outside");
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].ParachuteStates is not { } chutes
            || !chutes.TryGetValue(partInstanceId, out var state) || state.Phase != ParachutePhase.Cut)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_rep_not_used_chute");
        return CrewTraits.RepackRefusal(who.Level) ?? ReachRefusal(vesselIndex, partInstanceId, DefaultScienceReachMetres);
    }

    private string? ExecuteCrewSkillAction(int vesselIndex, string partInstanceId, string actionId)
    {
        if (actionId == ActionRepairPart)
            return ExecuteRepair(vesselIndex, partInstanceId);
        if (actionId == ActionTakeItem)
            return TakeItem(vesselIndex);
        if (actionId != ActionRepackChute)
            return "unknown action";
        if (RepackRefusal(vesselIndex, partInstanceId) is { } refusal)
            return refusal;
        var next = new Dictionary<string, ParachuteState>(World.Vessels[vesselIndex].ParachuteStates!, StringComparer.Ordinal)
        {
            [partInstanceId] = World.Vessels[vesselIndex].ParachuteStates!.TryGetValue(partInstanceId, out var repacked) ? new ParachuteState(Mode: repacked.Mode) : new ParachuteState(),
        };
        World.SetParachuteStates(vesselIndex, next);
        return null;
    }

    // ---- stability assist -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// False switches the pilot-or-SAS-part rule off for a session (a fixture of the physics tests that flies a crewless craft); the game never sets it. Defaults to true.
    /// </summary>
    public bool SasRuleEnforced { get; set; } = true;

    private object? _sasKeyParts;
    private object? _sasKeyCrew;
    private Dictionary<string, int>? _sasCores;

    /// <summary>
    /// True when the controlled craft has stability assist (plan 408, owner observation 2026-10-20): a pilot of any level aboard, or a part with a <c>ModuleSAS</c>. A reaction wheel alone is not
    /// enough, and non-pilot crew do not help. In sandbox and science (experience off) the pilot counts at the top level, but one is still needed. A session built without part data cannot tell and
    /// reports true. Refreshed once per step.
    /// </summary>
    public bool SasAvailable { get; private set; } = true;

    /// <summary>Why assist is unavailable ("no pilot or SAS part"), or null when it is available.</summary>
    public string? SasRefusal { get; private set; }

    /// <summary>The service level the craft's assist reaches: the best of the pilot aboard (their level) and the parts' <c>SASServiceLevel</c> (0 to 3). Which advanced modes it opens is an open owner observation.</summary>
    public int SasServiceLevel { get; private set; }

    /// <summary>Plan 1457: the hold modes are limited by <see cref="SasServiceLevel"/>. False when the SAS rule is off, on an EVA kerbal and in a session without part data (every mode is open then).</summary>
    public bool SasModesLimited { get; private set; }

    /// <summary>Plan 1457: true when the craft's service level opens <paramref name="mode"/> (<see cref="SasModeLevels"/>).</summary>
    public bool HoldModeAllowed(StabilityHoldMode mode) => !SasModesLimited || SasModeLevels.Allows(SasServiceLevel, mode);

    /// <summary>Plan 1457: the active hold mode falls back to stability assist when the craft can no longer use it (the pilot left, a probe core was staged away).</summary>
    private void DropUnusableHoldMode()
    {
        if (!HoldModeAllowed(_holdMode))
            StabilityHoldMode = StabilityHoldMode.Current;
    }

    private void RefreshSasAvailability()
    {
        if (!SasRuleEnforced || World.Vessels.Count <= PrimaryVesselIndex || PrimaryKind == VesselKind.Eva || _partCatalogueByName is null)
        {
            SasAvailable = true;
            SasRefusal = null;
            SasModesLimited = false;
            return;
        }
        SasModesLimited = true;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (ReferenceEquals(entry.AssemblyParts, _sasKeyParts) && ReferenceEquals(entry.Crew, _sasKeyCrew))
            return;
        _sasKeyParts = entry.AssemblyParts;
        _sasKeyCrew = entry.Crew;
        if (_sasCores is null)
        {
            _sasCores = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (name, def) in _partCatalogueByName)
            {
                if (Data.Parts.SasServiceData.TryReadLevel(def, out var l))
                    _sasCores[name] = l;
            }
        }
        var level = -1;
        if (entry.AssemblyParts is { } parts)
        {
            foreach (var part in parts)
            {
                if (part.PartName is not null && _sasCores.TryGetValue(part.PartName, out var l))
                    level = System.Math.Max(level, l);
            }
        }
        if (entry.Crew is { } aboard)
        {
            foreach (var name in aboard.Values.SelectMany(n => n))
            {
                if (Roster.Find(name) is { Role: CrewRole.Pilot } pilot)
                    level = System.Math.Max(level, ExperienceOf(pilot).Level);
            }
        }
        SasAvailable = level >= 0;
        SasServiceLevel = System.Math.Max(0, level);
        SasRefusal = SasAvailable ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_sas_no_pilot");
    }

    /// <summary>Plan 1457: why a hold mode is refused ("needs service level 2 (a pilot of level 2 or a better probe core)"), or null when it is open.</summary>
    public string? HoldModeRefusal(StabilityHoldMode mode) =>
        HoldModeAllowed(mode) ? null : $"{mode} hold needs assist service level {SasModeLevels.RequiredLevel(mode)} (a pilot or probe core of that level); this craft has {SasServiceLevel}";

    // ---- hiring -----------------------------------------------------------------------------------------------------------------------

    /// <summary>True when this game hires and dismisses crew (a career game).</summary>
    public bool CrewHiringAllowed => GameModeRules.CrewHireable(_gameMode);

    /// <summary>The applicants on offer now (none unless this mode hires).</summary>
    public IReadOnlyList<CrewMember> Applicants() =>
        GameModeRules.CrewHireable(_gameMode) ? Hiring.Applicants(ApplicantSeed, Roster) : Array.Empty<CrewMember>();

    /// <summary>Why applicant <paramref name="index"/> cannot be hired now, or null.</summary>
    public string? HireRefusal(int index)
    {
        if (!GameModeRules.CrewHireable(_gameMode))
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_not_hired");
        var applicants = Applicants();
        if (index < 0 || index >= applicants.Count)
            return "no such applicant";
        if (EffectiveCrewCapacity is int cap && Roster.Members.Count(m => m.IsPlayerCrew) >= cap)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_capacity");
        if (CrewFunds is { } funds && funds.Balance + 1e-9 < Hiring.NextCost)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_no_funds");
        return null;
    }

    /// <summary>Hires applicant <paramref name="index"/>: pays, adds them to the roster as crew, renews the list. Returns null, or why not.</summary>
    public string? Hire(int index)
    {
        if (HireRefusal(index) is { } refusal)
            return refusal;
        var applicant = Applicants()[index];
        if (CrewFunds is { } funds && !funds.TrySpend(Hiring.NextCost))
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_no_funds");
        World.Roster.Add(applicant with { SaveType = CrewMember.CrewType });
        Hiring.RecordHire();
        PostMessage(MessageCategory.Crew, MessageSeverity.Good, Periapsis.Data.Localization.OwnText.Get("#PERI_crew_hired", applicant.Name),
            Periapsis.Data.Localization.OwnText.Get("#PERI_crew_joined_as", applicant.Name, applicant.Role.ToString()));
        return null;
    }

    /// <summary>Why <paramref name="name"/> cannot be dismissed, or null: only an available member of a hiring game.</summary>
    public string? FireRefusal(string name)
    {
        if (!GameModeRules.CrewHireable(_gameMode))
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_not_dismissed");
        var member = Roster.Find(name);
        if (member is null || !member.IsPlayerCrew)
            return "no such crew member";
        // A tourist belongs to a contract and leaves with it, never by dismissal (owner, 2026-10-29).
        if (member.Role == CrewRole.Tourist)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_crew_tourist_leaves");
        return member.Status == CrewStatus.Available ? null : Periapsis.Data.Localization.OwnText.Get("#PERI_act_not_available");
    }

    /// <summary>Dismisses an available member (no refund). Returns null, or why not.</summary>
    public string? Fire(string name)
    {
        if (FireRefusal(name) is { } refusal)
            return refusal;
        World.Roster.Remove(name);
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_dismissed", name), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_dismissed_text", name));
        return null;
    }

    // ---- scientists --------------------------------------------------------------------------------------------------------------------

    /// <summary>The factor a recovery of this vessel's science gets from the scientists aboard: the best scientist's <c>VesselScienceReturn</c> modifier at their level (1 with none).</summary>
    private double ScientistReturnFactor(WorldVessel entry)
    {
        var factor = 1.0;
        if (entry.Crew is not { } aboard)
            return factor;
        foreach (var name in aboard.Values.SelectMany(n => n))
        {
            if (Roster.Find(name) is { Role: CrewRole.Scientist } scientist)
                factor = System.Math.Max(factor, CrewTraits.Modifier(CrewTraitCatalogue, CrewRole.Scientist, CrewTraits.VesselScienceReturn, ExperienceOf(scientist).Level));
        }
        return factor;
    }
}
