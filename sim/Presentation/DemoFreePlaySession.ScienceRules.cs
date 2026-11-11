// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Science;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Science;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1596: the experiment rules that read the world around the vessel (<see cref="ScienceModuleRules"/>): the anomaly in range, the seismic pods and hammers on the ground, and the rock a craft holds.
/// A plugin module names a rule; nothing here names a mod.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private const double DegreesPerRadian = 180.0 / System.Math.PI;

    private bool TryBodyFixedOf(int index, out BodyRecord body, out Vec3 bodyFixed)
    {
        body = default;
        bodyFixed = Vec3.Zero;
        if (index < 0 || index >= World.Vessels.Count || !TryVesselInertialPosition(index, out var inertial))
            return false;
        body = FindBody(World, World.Vessels[index].Vessel.DominantBodyId);
        World.BodyPositions.TryGetValue(body.Id, out var centre);
        bodyFixed = BodyFixedFrame.FromInertial(inertial - centre, body.RotationAngleAt(World.UniversalTime));
        return true;
    }

    /// <summary>The nearest anomaly (or named place) of the body within the rule's range of the controlled vessel: its biome key and its distance, or null.</summary>
    private (string Key, double Distance)? NearestAnomalyFor(string? rule)
    {
        if (!ScienceModuleRules.TryNearAnomaly(rule, out var range, out var aliases) || !TryBodyFixedOf(PrimaryVesselIndex, out var body, out var here))
            return null;
        var radius = body.EquatorialRadius ?? 0.0;
        (string Key, double Distance)? best = null;
        foreach (var a in NamedPlaces.OfBody(body.Name ?? ""))
        {
            var at = BodyFixedFrame.ToCartesian(a.LatitudeDegrees / DegreesPerRadian, a.GeodeticLongitudeDegrees / DegreesPerRadian, radius + a.AltitudeMetres);
            var d = (at - here).Magnitude;
            if (d < range && (best is null || d < best.Value.Distance))
                best = (ScienceModuleRules.AnomalyKey(a.Name, aliases), d);
        }
        return best;
    }

    private static ScienceSubject SubjectFor(ExperimentDefinition def, ScienceExperimentModule m, string bodyName, ScienceSituation situation, string? biomeKey) =>
        ScienceModuleRules.TryNearAnomaly(m.Rule, out _, out _) && !string.IsNullOrEmpty(biomeKey)
            ? new ScienceSubject(def.Id, bodyName, situation, biomeKey!.Replace(" ", ""))
            : ScienceSubjects.Build(def, bodyName, situation, biomeKey);

    /// <summary>Why a rule that sets its own situation refuses the module on vessel <paramref name="vesselIndex"/>, or null.</summary>
    private string? OwnSituationRefusal(ScienceExperimentModule m, int vesselIndex)
    {
        if (ScienceModuleRules.TryNearAnomaly(m.Rule, out _, out _))
            return NearestAnomalyFor(m.Rule) is null ? (m.CustomFailMessage is { Length: > 0 } custom ? custom : Txt.Get("#PERI_sr_no_signal")) : null;
        return ChordScanOf(vesselIndex, m.Rule!).Refusal;
    }

    /// <summary>The scan of an asteroid through the module: the share of a full result (the largest distance between two units on the craft against the rock's width) or why not.</summary>
    private (double Share, string? Refusal) ChordScanOf(int vesselIndex, string rule)
    {
        var widths = ScienceModuleRules.ChordWidths(rule);
        if (widths is null || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return (1.0, null);
        var rocks = HeldAsteroidsOf(vesselIndex);
        if (rocks.Count == 0)
            return (0.0, Txt.Get("#PERI_sr_no_asteroid"));
        var spots = new List<Vec3>();
        foreach (var part in World.Vessels[vesselIndex].AssemblyParts ?? Array.Empty<Periapsis.Sim.Craft.CraftAssemblyPart>())
            foreach (var other in ExperimentModulesOf(part.PartName))
                if (string.Equals(other.Rule, rule, StringComparison.Ordinal))
                {
                    spots.Add(part.LocalPose.Position);
                    break;
                }
        if (spots.Count < 2)
            return (0.0, Txt.Get("#PERI_sr_second_scanner"));
        var chord = 0.0;
        for (var i = 0; i < spots.Count; i++)
            for (var j = i + 1; j < spots.Count; j++)
                chord = System.Math.Max(chord, (spots[i] - spots[j]).Magnitude);
        return chord < 2.0 ? (0.0, Txt.Get("#PERI_sr_too_close")) : (ScienceModuleRules.ChordShare(chord, rocks[0].Rock.SizeClass, widths), null);
    }

    /// <summary>The vessels (other than <paramref name="except"/>) on the ground of the same body that carry a seismic unit of the given kind, each with the distance and bearing from <paramref name="from"/>.</summary>
    private List<(int Vessel, double Distance, double Bearing, double BaseScore)> SeismicUnitsAround(int from, bool hammers)
    {
        var list = new List<(int, double, double, double)>();
        if (!TryBodyFixedOf(from, out var body, out var here))
            return list;
        var hereSph = BodyFixedFrame.ToSpherical(here);
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == from || World.Vessels[i].AssemblyParts is not { } parts || !IsVesselLanded(i) || !TryBodyFixedOf(i, out var otherBody, out var there) || otherBody.Id != body.Id)
                continue;
            var carries = false;
            var unitBase = 0.0;
            foreach (var part in parts)
            {
                foreach (var m in ExperimentModulesOf(part.PartName))
                    if (ScienceModuleRules.TrySeismic(m.Rule, out var isHammer, out var b) && isHammer == hammers)
                    {
                        carries = true;
                        unitBase = b;
                    }
                if (carries)
                    break;
            }
            var distance = (there - here).Magnitude;
            if (!carries || distance >= ScienceModuleRules.FarPodMax)
                continue;
            var s = BodyFixedFrame.ToSpherical(there);
            var dl = s.LongitudeRadians - hereSph.LongitudeRadians;
            var y = System.Math.Sin(dl) * System.Math.Cos(s.LatitudeRadians);
            var x = System.Math.Cos(hereSph.LatitudeRadians) * System.Math.Sin(s.LatitudeRadians) - System.Math.Sin(hereSph.LatitudeRadians) * System.Math.Cos(s.LatitudeRadians) * System.Math.Cos(dl);
            list.Add((i, distance, System.Math.Atan2(y, x) * DegreesPerRadian, unitBase));
        }
        return list;
    }

    private double HammerScoreOf(int vesselIndex, double baseScore)
    {
        var pods = new List<(double, double)>();
        foreach (var (_, distance, bearing, _) in SeismicUnitsAround(vesselIndex, hammers: false))
            pods.Add((distance, bearing));
        return ScienceModuleRules.SeismicScore(baseScore, pods);
    }

    /// <summary>
    /// The share (0 to 1) of a full result that experiment module <paramref name="m"/> of vessel <paramref name="vesselIndex"/> files now: 1 for an ordinary module, the seismic score of its hammer or pod
    /// (a pod takes the best of the hammers around it), the chord share of a scan through a rock.
    /// </summary>
    private double ScienceShareOf(int vesselIndex, ScienceExperimentModule m)
    {
        if (ScienceModuleRules.TrySeismic(m.Rule, out var hammer, out var baseScore))
        {
            if (hammer)
                return HammerScoreOf(vesselIndex, baseScore);
            var best = baseScore;
            foreach (var (other, _, _, otherBase) in SeismicUnitsAround(vesselIndex, hammers: true))
                best = System.Math.Max(best, HammerScoreOf(other, otherBase));
            return best;
        }
        return m.ResultScale * (ScienceModuleRules.ChordWidths(m.Rule) is not null ? ChordScanOf(vesselIndex, m.Rule!).Share : 1.0);
    }
}
