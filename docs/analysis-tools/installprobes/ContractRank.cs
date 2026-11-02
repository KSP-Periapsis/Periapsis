// Instrument only (plan 1394). Reads the TSV that contract-census writes and assigns every feature of every contract to a slice (the table below is the plan's
// proposal; the number is the order the slices would be built in). Prints the contracts playable after each slice and the blockers left.
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> contract-rank <census.tsv>
static class ContractRank
{
    static readonly string[] SliceNames =
    {
        "1 core: tree, expression language, base params, body/vessel queries",
        "2 requirements on progress, iterators, data store, expression behaviour",
        "3 waypoints and generated orbits",
        "4 kerbals, passengers, spawned vessels",
        "5 science subjects and field research",
        "6 dialogs and message behaviours, data expand, validate",
        "7 other mods (SCANsat), Monolith (AnomalySurveyor.dll)",
    };

    static int Slice(string f)
    {
        string n = f[(f.IndexOf(':') + 1)..];
        switch (f[..f.IndexOf(':')])
        {
            case "PARAM":
                return n switch
                {
                    "All" or "Any" or "Sequence" or "VesselParameterGroup" or "ReachState" or "ReturnHome" or "HasCrew" or "VesselIsType" or "Orbit" or "NewVessel" or "Duration"
                        or "PlantFlag" or "HasCrewCapacity" or "HasResource" or "PartValidation" or "VesselDestroyed" or "HasAntenna" or "Docking" or "Rendezvous" => 1,
                    "VisitWaypoint" or "ReachSpecificOrbit" => 3,
                    "RecoverKerbal" or "HasPassengers" => 4,
                    "CollectScience" or "PerformOrbitalSurvey" => 5,
                    _ => 7,
                };
            case "REQ": return 2;
            case "BEH":
                return n switch
                {
                    "Expression" => 2,
                    "WaypointGenerator" or "OrbitGenerator" => 3,
                    "SpawnPassengers" or "SpawnKerbal" or "RemoveKerbal" or "ChangeKerbalType" or "AwardExperience" or "SpawnVessel" or "ChangeVesselOwnership" => 4,
                    "DialogBox" => 6,
                    _ => 7,
                };
            case "ITER": return n is "ScienceSubject" or "ExperimentSituations" ? 5 : 2;
            case "DATA":
                if (n.Contains("Science") || n.Contains("Biome") || n.Contains("Experiment")) return 5;
                if (n.Contains("Kerbal") || n.Contains("Vessel") && n.Contains("Identifier")) return 4;
                if (n.Contains("Waypoint") || n.Contains("Location")) return 3;
                return 1;
            case "NODE":
                if (n.StartsWith("CONTRACT_COMPLETED") || n.StartsWith("PARAMETER_COMPLETED")) return 2;
                if (n.StartsWith("WAYPOINT") || n.StartsWith("RANDOM_") || n.StartsWith("PQS_CITY")) return 3;
                if (n.StartsWith("KERBAL") || n.StartsWith("VESSEL") || n.StartsWith("ORBIT in VESSEL")) return 4;
                return 6;
            case "FN":
                if (n.Contains("Science") || n.Contains("Experiment") || n.Contains("Biomes")) return 5;
                if (n.Contains("Kerbal")) return 4;
                return 1;
            case "METH":
                if (n == "SCANsatCoverage") return 7;
                if (n is "Biome" or "Biomes" or "CollectedScience" or "RemainingScience" or "NextScienceReportValue" or "Experiment" or "Situation" or "SituationString" or "IsOrbitalSurveyComplete" or "DifficultLocations") return 5;
                if (n is "Waypoints" or "Location" or "Latitude" or "Longitude" or "IsKSC") return 3;
                if (n is "Crew" or "Kerbals" or "ExperienceTrait") return 4;
                return 1;
            default: return 1; // OP, REF
        }
    }

    public static void Run(string tsv)
    {
        var rows = File.ReadAllLines(tsv).Select(l => l.Split('\t')).ToList();
        void P(string s = "") => Console.WriteLine(s);
        P($"contracts {rows.Count}");
        var need = rows.Select(r => (r, slices: r.Skip(3).Select(Slice).Distinct().OrderBy(x => x).ToList())).ToList();
        for (int k = 1; k <= 7; k++)
        {
            var ok = need.Where(t => t.slices.All(s => s <= k)).ToList();
            P($"after slice {k} ({SliceNames[k - 1]}): playable {ok.Count} of {rows.Count}");
        }
        P("== by exact set of slices needed (beyond 1)");
        foreach (var g in need.GroupBy(t => string.Join("+", t.slices.Where(s => s != 1))).OrderByDescending(g => g.Count()))
            P($"  [{(g.Key == "" ? "core only" : g.Key)}] {g.Count()}");
        P("== per slice alone on top of 1+2: contracts that need exactly that one extra slice");
        for (int k = 3; k <= 7; k++)
            P($"  slice {k}: {need.Count(t => t.slices.Where(s => s > 2).Distinct().SequenceEqual(new[] { k }))}");
        P("== per pack, playable after slice 2 / 3 / 4 / 5 / 6 / 7");
        foreach (var g in need.GroupBy(t => t.r[0]).OrderBy(g => g.Key))
            P($"  {g.Key,-36} n={g.Count(),2}  " + string.Join(" / ", Enumerable.Range(2, 6).Select(k => g.Count(t => t.slices.All(s => s <= k)))));
    }
}
