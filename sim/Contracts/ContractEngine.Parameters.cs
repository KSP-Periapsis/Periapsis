// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Contracts;

public sealed partial class ContractEngine
{
    // ---- observations -----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Feeds what the game sees of every vessel at <paramref name="ut"/>: first-time milestones are reached, then every active contract's parameters are checked. The session calls this once a second, and only
    /// while there is anything to check.
    /// </summary>
    public void Observe(double ut, IReadOnlyList<VesselObservation> vessels)
    {
        ObserveMilestones(ut, vessels);
        var changed = false;
        foreach (var c in _book.ActiveContracts.ToList())
        {
            changed |= PruneExclusions(c, vessels);
            changed |= EvaluateVessels(c, ut, vessels);
        }
        if (changed)
            _save?.Invoke();
    }

    private static bool PruneExclusions(Contract c, IReadOnlyList<VesselObservation> vessels)
    {
        var changed = false;
        foreach (var p in c.Parameters)
        {
            if (p.Excluded.Count == 0)
                continue;
            var names = p.Kind == ParameterKind.TestPart
                ? vessels.SelectMany(v => v.ActivatedParts.Select(a => v.Name + "|" + a.Id)).ToHashSet(StringComparer.Ordinal)
                : vessels.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            changed |= p.Excluded.RemoveAll(e => !names.Contains(e)) > 0;
        }
        return changed;
    }

    private bool EvaluateVessels(Contract c, double ut, IReadOnlyList<VesselObservation> vessels)
    {
        var changed = false;
        var orbit = c.Parameters.FirstOrDefault(p => p.Kind == ParameterKind.ReachOrbit && p.State == ParameterState.Incomplete);
        var part = c.Parameters.FirstOrDefault(p => p.Kind == ParameterKind.HasPart && p.State == ParameterState.Incomplete);
        if (orbit is not null)
        {
            // A satellite is one vessel that is both in the orbit and carrying the part.
            VesselObservation? winner = null;
            string? detail = null;
            foreach (var v in vessels.Where(v => !orbit.Excluded.Contains(v.Name)))
            {
                var inOrbit = OrbitMet(orbit, v, out var note);
                detail = note ?? detail;
                var hasPart = part is null || v.Parts.Any(r => r.Name == part.PartName);
                if (inOrbit && hasPart)
                {
                    winner = v;
                    break;
                }
                if (inOrbit && part is not null)
                    part.Detail = "the vessel in orbit lacks it";
            }
            if (orbit.Detail != detail)
            {
                orbit.Detail = detail;
                changed = true;
            }
            if (winner is not null)
            {
                MarkComplete(c, orbit, winner.Name, ut);
                if (part is not null)
                    MarkComplete(c, part, winner.Name, ut);
                changed = true;
            }
        }
        else if (part is not null)
        {
            if (vessels.FirstOrDefault(v => !part.Excluded.Contains(v.Name) && v.Parts.Any(r => r.Name == part.PartName)) is { } holder)
            {
                MarkComplete(c, part, holder.Name, ut);
                changed = true;
            }
        }
        foreach (var p in c.Parameters.Where(p => p.State == ParameterState.Incomplete && c.State == ContractState.Active).ToList())
        {
            switch (p.Kind)
            {
                case ParameterKind.ReachSituation:
                    if (vessels.FirstOrDefault(v => !p.Excluded.Contains(v.Name) && GoalMet(p, v)) is { } reached)
                    {
                        MarkComplete(c, p, reached.Name, ut);
                        changed = true;
                    }
                    break;
                case ParameterKind.TestPart:
                    changed |= EvaluateTest(c, p, ut, vessels);
                    break;
            }
        }
        return changed;
    }

    /// <summary>True when the vessel meets the situation goal of a reach-situation parameter.</summary>
    public static bool GoalMet(ContractParameter p, VesselObservation v)
    {
        if (p.Body is not null && !string.Equals(p.Body, v.Body, StringComparison.Ordinal))
            return false;
        return p.Goal switch
        {
            SituationGoal.Flyby => true,
            SituationGoal.Landed => v.Situation is ContractSituation.Landed or ContractSituation.PreLaunch,
            SituationGoal.Splashed => v.Situation == ContractSituation.Splashed,
            SituationGoal.Orbit => v.Situation == ContractSituation.Orbiting,
            SituationGoal.Space => v.Situation is ContractSituation.SubOrbital or ContractSituation.Orbiting or ContractSituation.Escaping,
            SituationGoal.Flying => v.Situation == ContractSituation.Flying,
            _ => false,
        };
    }

    private bool OrbitMet(ContractParameter p, VesselObservation v, out string? note)
    {
        note = null;
        if (!string.Equals(p.Body, v.Body, StringComparison.Ordinal) || v.Situation != ContractSituation.Orbiting || v.PeriapsisAltitude is not double pe || v.ApoapsisAltitude is not double ap)
            return false;
        var window = _tuning.Catalogue.Find(ContractTypes.Satellite)?.Number("MinimumDeviationWindow", 750.0) ?? 750.0;
        var percent = (p.AltitudeTolerance ?? 5.0) / 100.0;
        var peTolerance = System.Math.Max(window, (p.PeriapsisAltitude ?? 0.0) * percent);
        var apTolerance = System.Math.Max(window, (p.ApoapsisAltitude ?? 0.0) * percent);
        var peOk = System.Math.Abs(pe - (p.PeriapsisAltitude ?? pe)) <= peTolerance;
        var apOk = System.Math.Abs(ap - (p.ApoapsisAltitude ?? ap)) <= apTolerance;
        var incOk = p.InclinationDegrees is not double wantInc || (v.InclinationDegrees is double inc && System.Math.Abs(inc - wantInc) <= (p.AngleTolerance ?? 10.0));
        note = v.Name + ": periapsis " + (peOk ? "ok" : "off") + ", apoapsis " + (apOk ? "ok" : "off") + ", inclination " + (incOk ? "ok" : "off");
        return peOk && apOk && incOk;
    }

    private bool EvaluateTest(Contract c, ContractParameter p, double ut, IReadOnlyList<VesselObservation> vessels)
    {
        string? detail = "not activated";
        foreach (var v in vessels)
        {
            if (!string.Equals(v.Body, p.Body, StringComparison.Ordinal) || v.Situation != p.TestSituation)
                continue;
            var activated = v.ActivatedParts.Any(a => a.Name == p.PartName && !p.Excluded.Contains(v.Name + "|" + a.Id));
            if (!activated)
                continue;
            if (ConstraintsMet(p.Constraints, v, out var why))
            {
                MarkComplete(c, p, v.Name, ut);
                return true;
            }
            detail = "activated, but " + why;
        }
        if (p.Detail != detail)
        {
            p.Detail = detail;
            return true;
        }
        return false;
    }

    /// <summary>True when every limit holds for the vessel; otherwise <paramref name="why"/> names the first that does not (<c>docs/36</c> section 4.4: the plain and the environment variants are read alike, <c>[H]</c>).</summary>
    public static bool ConstraintsMet(IReadOnlyList<ParamConstraint> constraints, VesselObservation v, out string why)
    {
        why = "";
        foreach (var c in constraints)
        {
            if (c.Number is not double limit)
                continue;
            double value;
            string name;
            switch (c.Type)
            {
                case "ALTITUDE":
                case "ALTITUDEENV":
                    value = v.AltitudeMetres;
                    name = "altitude";
                    break;
                case "SPEED":
                case "SPEEDENV":
                    value = v.SpeedMetresPerSecond;
                    name = "speed";
                    break;
                case "DENSITY":
                    value = v.AirDensity;
                    name = "air density";
                    break;
                default:
                    continue;
            }
            var ok = c.Test == "GT" ? value > limit : c.Test == "LT" ? value < limit : true;
            if (!ok)
            {
                why = name + " " + value.ToString("0.##", Inv) + " is " + (c.Test == "GT" ? "not above " : "not below ") + limit.ToString("0.##", Inv);
                return false;
            }
        }
        return true;
    }

    private void MarkComplete(Contract c, ContractParameter p, string? by, double ut)
    {
        if (p.State != ParameterState.Incomplete)
            return;
        p.State = ParameterState.Complete;
        p.MetBy = by;
        p.Detail = null;
        Raise(ContractNoticeKind.ParameterComplete, c, p);
        if (c.State == ContractState.Active && c.Parameters.All(q => q.State == ParameterState.Complete))
            Complete(c, ut);
    }

    private void MarkFailed(Contract c, ContractParameter p, double ut, string detail)
    {
        if (p.State != ParameterState.Incomplete)
            return;
        p.State = ParameterState.Failed;
        p.Detail = detail;
        Raise(ContractNoticeKind.ParameterFailed, c, p, detail: detail);
        Fail(c, ut, ContractState.Failed, p, detail);
    }

    // ---- discrete events --------------------------------------------------------------------------------------------------------------

    /// <summary>A flag was planted at <paramref name="body"/>.</summary>
    public void OnFlagPlanted(string body, double ut)
    {
        ReachMilestone("Flag:" + body, body, ut);
        foreach (var c in _book.ActiveContracts.ToList())
        {
            foreach (var p in c.Parameters.Where(p => p.Kind == ParameterKind.PlantFlag && p.State == ParameterState.Incomplete && p.Body == body).ToList())
                MarkComplete(c, p, null, ut);
        }
        _save?.Invoke();
    }

    /// <summary>Science from <paramref name="body"/> reached the ledger (transmitted or recovered), taken in <paramref name="scope"/>.</summary>
    public void OnScience(string body, ScienceScope? scope, double ut)
    {
        ReachMilestone("Science:" + body, body, ut);
        if (scope is null)
        {
            _save?.Invoke();
            return;
        }
        foreach (var c in _book.ActiveContracts.ToList())
        {
            foreach (var p in c.Parameters.Where(p => p.Kind == ParameterKind.ReturnScience && p.State == ParameterState.Incomplete && p.Body == body && p.Scope == scope).ToList())
                MarkComplete(c, p, null, ut);
        }
        _save?.Invoke();
    }

    /// <summary>A vessel was recovered with <paramref name="crew"/> aboard: a rescue whose person is among them is complete.</summary>
    public void OnRecovered(IReadOnlyList<string> crew, string vessel, double ut)
    {
        foreach (var c in _book.ActiveContracts.ToList())
        {
            foreach (var p in c.Parameters.Where(p => p.Kind == ParameterKind.RescuePerson && p.State == ParameterState.Incomplete && p.PersonName is { } who && crew.Contains(who)).ToList())
                MarkComplete(c, p, vessel, ut);
        }
        _save?.Invoke();
    }

    /// <summary>People were lost (died with their vessel, or their vessel was terminated): a rescue of one of them fails.</summary>
    public void OnPersonLost(IReadOnlyList<string> names, double ut)
    {
        foreach (var c in _book.ActiveContracts.ToList())
        {
            foreach (var p in c.Parameters.Where(p => p.Kind == ParameterKind.RescuePerson && p.State == ParameterState.Incomplete && p.PersonName is { } who && names.Contains(who)).ToList())
                MarkFailed(c, p, ut, p.PersonName + " was lost");
        }
        _save?.Invoke();
    }
}
