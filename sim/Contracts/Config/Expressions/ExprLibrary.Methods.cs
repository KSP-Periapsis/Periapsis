// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config.Expressions;

public static partial class ExprLibrary
{
    private static bool IsPlanet(ExprContext c, ContractBodyInfo b) => b.ParentName is not null && c.World.Body(b.ParentName)?.IsSun == true;

    private static bool IsMoon(ExprContext c, ContractBodyInfo b) => b.ParentName is not null && c.World.Body(b.ParentName) is { IsSun: false };

    private static double Progress(ExprContext c, ContractBodyInfo b, string kind) => c.World.BodyProgress?.Invoke(b.Name, kind) == true ? 1 : 0;

    /// <summary>The scan-type bits a name stands for (<c>AltimetryHiRes</c>, <c>Biome</c>, ...); an unknown name is an error, never a silent 0.</summary>
    public static int ScanBitsOf(string name) =>
        Periapsis.Data.Parts.Modules.ScanTypes.Parse(name) is var bits and not 0 ? bits : throw new ExprException($"unknown scan type '{name}'");

    private static object? Pick(ExprContext c, List<object?> l) => l.Count == 0 ? null : l[c.World.Random.Next(l.Count)];

    private static List<object?> RandomSubset(ExprContext c, List<object?> input, int count)
    {
        var copy = input.ToList();
        for (var i = copy.Count - 1; i > 0; i--)
        {
            var j = c.World.Random.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }
        return copy.Take(System.Math.Max(0, count)).ToList();
    }

    private static string ExperimentSituation(Periapsis.Sim.Science.ScienceSituation s) => s switch
    {
        Periapsis.Sim.Science.ScienceSituation.Landed => "SrfLanded",
        Periapsis.Sim.Science.ScienceSituation.Splashed => "SrfSplashed",
        _ => s.ToString(),
    };

    private static PartValue PartOf(ExprContext c, string name) =>
        c.World.Parts.FirstOrDefault(p => p.Name == name) ?? new PartValue(name, name, 0, 0, 0, true);

    private static KerbalValue KerbalOf(ExprContext c, string name) =>
        c.World.Kerbals.FirstOrDefault(k => k.Name == name) ?? new KerbalValue(name, "Pilot", 0, "Male", "Crew");

    private static double Remaining(ExprContext c, BiomeValue b) =>
        c.World.Subjects.Where(s => s.Body == b.Body && (s.BiomeKey ?? "") == b.Name).Sum(s => s.Remaining);

    private static void RegisterMethods()
    {
        // lists (ListExpressionParser)
        M<List<object?>>("Random", 0, 0, (c, l, a) => Pick(c, l));
        M<List<object?>>("Random", 1, 1, (c, l, a) => RandomSubset(c, l, (int)D(a, 0)));
        M<List<object?>>("Random", 2, 2, (c, l, a) => RandomSubset(c, l, (int)System.Math.Round(c.World.Random.NextDouble() * (D(a, 1) - D(a, 0)) + D(a, 0))));
        M<List<object?>>("First", 0, 0, (c, l, a) => l.FirstOrDefault());
        M<List<object?>>("Last", 0, 0, (c, l, a) => l.LastOrDefault());
        M<List<object?>>("ElementAt", 1, 1, (c, l, a) => (int)D(a, 0) is var i && i >= 0 && i < l.Count ? l[i] : null);
        M<List<object?>>("Contains", 1, 1, (c, l, a) => l.Any(x => ExprValues.Equal(x, a[0])));
        M<List<object?>>("Count", 0, 0, (c, l, a) => (double)l.Count);
        M<List<object?>>("Concat", 1, 1, (c, l, a) => l.Concat(ExprValues.ToList(a[0])).ToList());
        M<List<object?>>("Add", 1, 1, (c, l, a) => l.Append(a[0]).ToList());
        M<List<object?>>("Exclude", 1, 1, (c, l, a) =>
        {
            var copy = l.ToList();
            var i = copy.FindIndex(x => ExprValues.Equal(x, a[0]));
            if (i >= 0)
                copy.RemoveAt(i);
            return copy;
        });
        M<List<object?>>("ExcludeAll", 1, 1, (c, l, a) =>
        {
            var other = ExprValues.ToList(a[0]);
            return l.Where(x => !other.Any(y => ExprValues.Equal(x, y))).ToList();
        });
        // [P] the original picks one the player has not had in the contract type's uniqueness scope (DATA uniquenessCheck); here the pick is random until follow-up B wires the contract book in
        M<List<object?>>("SelectUnique", 0, 0, (c, l, a) => Pick(c, l));
        M<List<object?>>("Where", 1, 1, (c, l, a) => l.Where(x => Pred(a[0], x)).ToList());

        // text and numbers
        M<string>("ToLower", 0, 0, (c, s, a) => s.ToLowerInvariant());
        M<string>("ToUpper", 0, 0, (c, s, a) => s.ToUpperInvariant());
        M<string>("FirstCap", 0, 0, (c, s, a) => s.Length > 2 ? char.ToUpperInvariant(s[0]) + s[1..] : s.ToUpperInvariant());
        M<string>("FirstWord", 0, 0, (c, s, a) => s.Split(' ').FirstOrDefault() ?? "");
        M<string>("Contains", 1, 1, (c, s, a) => s.Contains(S(a, 0), StringComparison.Ordinal));
        M<string>("StartsWith", 1, 1, (c, s, a) => s.StartsWith(S(a, 0), StringComparison.Ordinal));
        M<string>("EndsWith", 1, 1, (c, s, a) => s.EndsWith(S(a, 0), StringComparison.Ordinal));
        M<double>("Print", 0, 0, (c, d, a) => ExprValues.Text(d));
        M<double>("ToString", 0, 1, (c, d, a) => a.Length == 0 ? ExprValues.Text(d) : d.ToString(S(a, 0), System.Globalization.CultureInfo.InvariantCulture));
        M<EnumValue>("ToString", 0, 0, (c, e, a) => e.Name);
        MUnsupported<EnumValue>("Multiplier", "the prestige factor is a game variable that ConfigWorld does not carry");

        // bodies (CelestialBodyParser)
        M<ContractBodyInfo>("HasAtmosphere", 0, 0, (c, b, a) => b.HasAtmosphere);
        M<ContractBodyInfo>("HasSurface", 0, 0, (c, b, a) => b.HasSurface);
        M<ContractBodyInfo>("IsHomeWorld", 0, 0, (c, b, a) => b.IsHome);
        M<ContractBodyInfo>("IsSun", 0, 0, (c, b, a) => b.IsSun);
        M<ContractBodyInfo>("IsPlanet", 0, 0, (c, b, a) => IsPlanet(c, b));
        M<ContractBodyInfo>("IsMoon", 0, 0, (c, b, a) => IsMoon(c, b));
        M<ContractBodyInfo>("IsOrbitalSurveyComplete", 0, 0, (c, b, a) => c.World.OrbitalSurveyComplete?.Invoke(b.Name) ?? false);
        M<ContractBodyInfo>("HaveReached", 0, 0, (c, b, a) => Progress(c, b, "REACHED") > 0);
        M<ContractBodyInfo>("HaveOrbited", 0, 0, (c, b, a) => Progress(c, b, "ORBITED") > 0);
        M<ContractBodyInfo>("HaveLandedOn", 0, 0, (c, b, a) => Progress(c, b, "LANDED") > 0);
        M<ContractBodyInfo>("HaveEscaped", 0, 0, (c, b, a) => Progress(c, b, "ESCAPED") > 0);
        M<ContractBodyInfo>("HaveReturnedFrom", 0, 0, (c, b, a) => Progress(c, b, "RETURNED_FROM") > 0);
        M<ContractBodyInfo>("CanHaveKolniyaOrbit", 0, 0, (c, b, a) => c.World.CanHaveOrbit?.Invoke(b.Name, "Kolniya", 0) ?? false);
        M<ContractBodyInfo>("CanHaveTundraOrbit", 0, 0, (c, b, a) => c.World.CanHaveOrbit?.Invoke(b.Name, "Tundra", 0) ?? false);
        M<ContractBodyInfo>("CanHaveSynchronousOrbit", 1, 1, (c, b, a) => c.World.CanHaveOrbit?.Invoke(b.Name, "Synchronous", D(a, 0)) ?? false);
        M<ContractBodyInfo>("Radius", 0, 0, (c, b, a) => b.Radius);
        M<ContractBodyInfo>("Mass", 0, 0, (c, b, a) => c.World.MassOf?.Invoke(b.Name) ?? 0.0);
        M<ContractBodyInfo>("RotationalPeriod", 0, 0, (c, b, a) => c.World.RotationPeriodOf?.Invoke(b.Name) ?? 0.0);
        M<ContractBodyInfo>("AtmosphereAltitude", 0, 0, (c, b, a) => b.AtmosphereTop);
        M<ContractBodyInfo>("FlyingAltitudeThreshold", 0, 0, (c, b, a) => c.World.FlyingThresholdOf?.Invoke(b.Name) ?? 0.0);
        M<ContractBodyInfo>("SpaceAltitudeThreshold", 0, 0, (c, b, a) => c.World.SpaceThresholdOf?.Invoke(b.Name) ?? 0.0);
        M<ContractBodyInfo>("SphereOfInfluence", 0, 0, (c, b, a) => b.SphereOfInfluence);
        M<ContractBodyInfo>("SemiMajorAxis", 0, 0, (c, b, a) => c.World.SemiMajorAxisOf?.Invoke(b.Name) ?? 0.0);
        M<ContractBodyInfo>("Parent", 0, 0, (c, b, a) => b.ParentName is null ? null : c.World.Body(b.ParentName));
        M<ContractBodyInfo>("Children", 0, 0, (c, b, a) => L(c.World.Bodies.Where(x => x.ParentName == b.Name)));
        M<ContractBodyInfo>("Index", 0, 0, (c, b, a) => (double)c.World.Bodies.ToList().IndexOf(b));
        M<ContractBodyInfo>("Biomes", 0, 0, (c, b, a) => L(c.World.BiomesOf?.Invoke(b.Name) ?? System.Array.Empty<BiomeValue>()));
        M<ContractBodyInfo>("Name", 0, 0, (c, b, a) => b.Name);
        M<ContractBodyInfo>("Multiplier", 0, 0, (c, b, a) => b.RewardFactor);
        // plan 1405: SCANsatCoverage("AltimetryHiRes") is the percent (0 to 100) of the body scanned for that scan type, from the session's scan coverage (plan 1402); the name is one of the mod's scan types [P, SCANsat contract pages]
        M<ContractBodyInfo>("SCANsatCoverage", 1, 1, (c, b, a) => c.World.ScanCoverage?.Invoke(b.Name, ScanBitsOf(ExprValues.Text(a[0]))) ?? 0.0);
        MUnsupported<ContractBodyInfo>("RemoteTechCoverage", "RemoteTech is another mod");
        MUnsupported<ContractBodyInfo>("PQSCities", "a PQS city (a named ground site) has no model here");
        MUnsupported<ContractBodyInfo>("HasOcean", "the body info does not say whether there is an ocean");

        // vessels (VesselParser)
        M<VesselObservation>("IsLanded", 0, 0, (c, v, a) => v.Situation == ContractSituation.Landed);
        M<VesselObservation>("IsSplashed", 0, 0, (c, v, a) => v.Situation == ContractSituation.Splashed);
        M<VesselObservation>("IsOrbiting", 0, 0, (c, v, a) => v.Situation is not (ContractSituation.Landed or ContractSituation.Splashed or ContractSituation.PreLaunch));
        M<VesselObservation>("Crew", 0, 0, (c, v, a) => L(v.Crew.Select(n => KerbalOf(c, n))));
        M<VesselObservation>("Parts", 0, 0, (c, v, a) => L(v.Parts.Select(p => PartOf(c, p.Name))));
        M<VesselObservation>("CelestialBody", 0, 0, (c, v, a) => c.World.Body(v.Body));
        M<VesselObservation>("VesselType", 0, 0, (c, v, a) => new EnumValue("VesselType", v.VesselType));
        M<VesselObservation>("VesselName", 0, 0, (c, v, a) => v.Name);
        M<VesselObservation>("Altitude", 0, 0, (c, v, a) => v.AltitudeMetres);
        M<VesselObservation>("CrewCount", 0, 0, (c, v, a) => (double)v.Crew.Count);
        M<VesselObservation>("CrewCapacity", 0, 0, (c, v, a) => (double)v.CrewCapacity);
        M<VesselObservation>("EmptyCrewSpace", 0, 0, (c, v, a) => (double)(v.CrewCapacity - v.Crew.Count));
        M<VesselObservation>("FreeDockingPorts", 0, 0, (c, v, a) => (double)v.Parts.Count(p => p.Name.StartsWith("dockingPort", StringComparison.Ordinal)));
        M<VesselObservation>("ResourceQuantity", 1, 1, (c, v, a) => v.ResourceAmount(S(a, 0)));
        M<VesselObservation>("Location", 0, 0, (c, v, a) => c.World.VesselLocation?.Invoke(v));
        M<VesselObservation>("Orbit", 0, 0, (c, v, a) => new OrbitValue(v.ApoapsisAltitude ?? 0, v.PeriapsisAltitude ?? 0, v.InclinationDegrees ?? 0, 0));
        M<VesselObservation>("OrbitApoapsis", 0, 0, (c, v, a) => v.ApoapsisAltitude ?? 0.0);
        M<VesselObservation>("OrbitPeriapsis", 0, 0, (c, v, a) => v.PeriapsisAltitude ?? 0.0);
        M<VesselObservation>("OrbitInclination", 0, 0, (c, v, a) => v.InclinationDegrees ?? 0.0);
        M<VesselObservation>("AntennaTransmitPower", 0, 0, (c, v, a) => c.World.AntennaPower?.Invoke(v, "transmit") ?? 0.0);
        M<VesselObservation>("AntennaRelayPower", 0, 0, (c, v, a) => c.World.AntennaPower?.Invoke(v, "relay") ?? 0.0);
        MUnsupported<VesselObservation>("ResourceCapacity", "the vessel observation carries amounts, not tank capacities");
        MUnsupported<VesselObservation>("OrbitEccentricity", "the vessel observation carries no eccentricity");
        MUnsupported<VesselObservation>("Mass", "the vessel observation carries no mass");
        MUnsupported<VesselObservation>("MET", "the vessel observation carries no mission time");
        foreach (var dim in new[] { "XDimension", "YDimension", "ZDimension", "SmallestDimension", "LargestDimension" })
            MUnsupported<VesselObservation>(dim, "the vessel observation carries no bounding box");

        // kerbals (KerbalParser)
        M<KerbalValue>("Experience", 0, 0, (c, k, a) => k.Experience);
        M<KerbalValue>("ExperienceLevel", 0, 0, (c, k, a) => (double)k.ExperienceLevel);
        M<KerbalValue>("ExperienceTrait", 0, 0, (c, k, a) => k.Trait);
        M<KerbalValue>("Type", 0, 0, (c, k, a) => new EnumValue("KerbalType", k.Type));
        M<KerbalValue>("Gender", 0, 0, (c, k, a) => new EnumValue("Gender", k.Gender));
        M<KerbalValue>("FirstName", 0, 0, (c, k, a) => k.Name.Split(' ')[0]);
        M<KerbalValue>("LastName", 0, 0, (c, k, a) => k.Name.Contains(' ') ? k.Name[(k.Name.IndexOf(' ') + 1)..] : "");
        MUnsupported<KerbalValue>("RosterStatus", "the roster status (available, assigned, dead, missing) is not part of KerbalValue yet");

        // parts (PartParser)
        M<PartValue>("Category", 0, 0, (c, p, a) => new EnumValue("PartCategories", p.Category));
        M<PartValue>("Cost", 0, 0, (c, p, a) => p.Cost);
        M<PartValue>("Description", 0, 0, (c, p, a) => p.Title);
        M<PartValue>("Mass", 0, 0, (c, p, a) => p.MassTonnes);
        M<PartValue>("IsUnlocked", 0, 0, (c, p, a) => p.Unlocked);
        M<PartValue>("CrewCapacity", 0, 0, (c, p, a) => (double)p.CrewCapacity);
        foreach (var name in new[] { "Manufacturer", "Size", "MassWet", "TechRequired", "UnlockCost", "Resources", "ResourceCapacity", "EngineAtmosphereThrust", "EngineVacuumThrust", "EngineAtmosphereISP", "EngineVacuumISP" })
            MUnsupported<PartValue>(name, "PartValue carries name, title, cost, mass, crew capacity, unlock state and category only");

        // places (LocationParser, WaypointParser, BiomeParser)
        M<LocationValue>("Latitude", 0, 0, (c, l, a) => l.Latitude);
        M<LocationValue>("Longitude", 0, 0, (c, l, a) => l.Longitude);
        M<LocationValue>("Biome", 0, 0, (c, l, a) => c.World.BiomeAt?.Invoke(l));
        M<WaypointValue>("Name", 0, 0, (c, w, a) => w.Name);
        M<WaypointValue>("Latitude", 0, 0, (c, w, a) => w.Latitude);
        M<WaypointValue>("Longitude", 0, 0, (c, w, a) => w.Longitude);
        M<WaypointValue>("Altitude", 0, 0, (c, w, a) => w.Altitude);
        M<WaypointValue>("Location", 0, 0, (c, w, a) => new LocationValue(w.Body, w.Latitude, w.Longitude));
        M<BiomeValue>("Name", 0, 0, (c, b, a) => b.DisplayName);
        M<BiomeValue>("FullName", 0, 0, (c, b, a) => b.Body + " " + b.DisplayName);
        M<BiomeValue>("CelestialBody", 0, 0, (c, b, a) => c.World.Body(b.Body));
        M<BiomeValue>("IsKSC", 0, 0, (c, b, a) => b.IsKsc);
        M<BiomeValue>("RemainingScience", 0, 0, (c, b, a) => Remaining(c, b));
        MUnsupported<BiomeValue>("PrimarySituation", "which situation a biome is mostly studied in needs the biome map");
        M<BiomeValue>("DifficultLocations", 0, 0, (c, b, a) => L(c.World.DifficultLocationsOf?.Invoke(b) ?? System.Array.Empty<LocationValue>()));

        // science (SubjectParser, ExperimentParser)
        M<ResearchSubjectOption>("Experiment", 0, 0, (c, s, a) => c.World.Experiments.FirstOrDefault(e => e.Id == s.ExperimentId) ?? new ExperimentValue(s.ExperimentId, s.ExperimentTitle));
        M<ResearchSubjectOption>("Situation", 0, 0, (c, s, a) => new EnumValue("ExperimentSituations", ExperimentSituation(s.Situation)));
        M<ResearchSubjectOption>("CelestialBody", 0, 0, (c, s, a) => c.World.Body(s.Body));
        M<ResearchSubjectOption>("Biome", 0, 0, (c, s, a) => s.BiomeKey is null ? null : new BiomeValue(s.Body, s.BiomeKey, s.BiomeName ?? s.BiomeKey, s.BiomeKey.Contains("KSC", StringComparison.Ordinal)));
        M<ResearchSubjectOption>("RemainingScience", 0, 0, (c, s, a) => s.Remaining);
        M<ResearchSubjectOption>("NextScienceReportValue", 0, 0, (c, s, a) => s.Remaining);
        M<ResearchSubjectOption>("SituationString", 0, 0, (c, s, a) => ExperimentSituation(s.Situation));
        M<ResearchSubjectOption>("CollectedScience", 0, 0, (c, s, a) => c.World.SubjectCollected?.Invoke(s) ?? 0.0);
        M<ResearchSubjectOption>("TotalScience", 0, 0, (c, s, a) => (c.World.SubjectCollected?.Invoke(s) ?? 0.0) + s.Remaining);
        M<ExperimentValue>("Name", 0, 0, (c, e, a) => e.Title);
        M<ExperimentValue>("ID", 0, 0, (c, e, a) => e.Id);

        // orbits (OrbitParser)
        M<OrbitValue>("Apoapsis", 0, 0, (c, o, a) => o.Apoapsis);
        M<OrbitValue>("Periapsis", 0, 0, (c, o, a) => o.Periapsis);
        M<OrbitValue>("Inclination", 0, 0, (c, o, a) => o.Inclination);
        M<OrbitValue>("Eccentricity", 0, 0, (c, o, a) => o.Eccentricity);
        MUnsupported<OrbitValue>("LAN", "the longitude of the ascending node is not in the vessel observation");
        MUnsupported<OrbitValue>("Period", "the orbital period is not in the vessel observation");

        // nodes of the contract named in a reference (BehaviourParser: SpawnKerbal.Kerbals(), WaypointGenerator.Waypoints())
        M<NodeRefValue>("Waypoints", 0, 0, (c, n, a) => L(c.Refs is ConfigContractEvaluator evaluator ? evaluator.WaypointsOf(n.Name) : System.Array.Empty<object>()));
        M<NodeRefValue>("Kerbals", 0, 0, (c, n, a) => L(c.World.NodeOutputs?.Invoke(n.Name, "Kerbals") ?? System.Array.Empty<object>()));
    }
}
