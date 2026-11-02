// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config.Expressions;

public static partial class ExprLibrary
{
    private static List<object?> L<T>(IEnumerable<T> items) => items.Select(i => (object?)i).ToList();

    private static List<object?> BodiesWhere(ExprContext c, string kind) =>
        L(c.World.Bodies.Where(b => c.World.BodyProgress?.Invoke(b.Name, kind) ?? false));

    private static IEnumerable<ResearchSubjectOption> SubjectsOf(ExprContext c, Func<ResearchSubjectOption, bool>? filter = null) =>
        c.World.Subjects.Where(s => filter is null || filter(s));

    private static void RegisterGlobals()
    {
        // numbers (NumericValueExpressionParser: Random, Min, Max, Pow, Log, Round, trigonometry; the conversion functions int, long, uint, ulong, float, double, bool)
        G("Random", 0, 0, (c, a) => c.World.Random.NextDouble());
        G("Random", 2, 2, (c, a) =>
        {
            var lo = D(a, 0);
            var hi = D(a, 1);
            return c.World.Random.NextDouble() * (hi - lo) + lo;
        });
        G("Min", 2, 2, (c, a) => System.Math.Min(D(a, 0), D(a, 1)));
        G("Max", 2, 2, (c, a) => System.Math.Max(D(a, 0), D(a, 1)));
        G("Pow", 2, 2, (c, a) => System.Math.Pow(D(a, 0), D(a, 1)));
        G("Log", 1, 2, (c, a) => a.Length == 1 ? System.Math.Log(D(a, 0)) : System.Math.Log(D(a, 0), D(a, 1)));
        G("Round", 1, 2, (c, a) =>
        {
            var precision = a.Length == 2 ? D(a, 1) : 1.0;
            return precision * System.Math.Round(D(a, 0) / precision);
        });
        G("Sin", 1, 1, (c, a) => System.Math.Sin(D(a, 0)));
        G("Cos", 1, 1, (c, a) => System.Math.Cos(D(a, 0)));
        G("Tan", 1, 1, (c, a) => System.Math.Tan(D(a, 0)));
        G("Asin", 1, 1, (c, a) => System.Math.Asin(D(a, 0)));
        G("Acos", 1, 1, (c, a) => System.Math.Acos(D(a, 0)));
        G("Atan", 1, 1, (c, a) => System.Math.Atan(D(a, 0)));
        G("Sinh", 1, 1, (c, a) => System.Math.Sinh(D(a, 0)));
        G("Cosh", 1, 1, (c, a) => System.Math.Cosh(D(a, 0)));
        G("Tanh", 1, 1, (c, a) => System.Math.Tanh(D(a, 0)));
        foreach (var name in new[] { "int", "long", "uint", "ulong" })
            G(name, 1, 1, (c, a) => a[0] is null ? 0.0 : System.Math.Round(D(a, 0)));
        foreach (var name in new[] { "float", "double" })
            G(name, 1, 1, (c, a) => a[0] is null ? 0.0 : D(a, 0));
        G("bool", 1, 1, (c, a) => a[0] is not null && ExprValues.ToBool(a[0]));
        G("IteratorCurrentIndex", 0, 0, (c, a) => (double)c.IteratorIndex);

        // game state (the player's funds, reputation, science and the clock; reputation and science are as the game shows them)
        G("Funds", 0, 0, (c, a) => c.World.Funds);
        G("StartingFunds", 0, 0, (c, a) => c.World.StartingFunds);
        G("Reputation", 0, 0, (c, a) => c.World.Reputation);
        G("StartingReputation", 0, 0, (c, a) => c.World.StartingReputation);
        G("Science", 0, 0, (c, a) => c.World.Science);
        G("StartingScience", 0, 0, (c, a) => c.World.StartingScience);
        G("UniversalTime", 0, 0, (c, a) => c.World.UniversalTime);
        G("ContractMultiplier", 0, 0, (c, a) => c.World.ContractMultiplier);
        G("Prestige", 0, 0, (c, a) => new EnumValue("Prestige", c.World.Prestige));

        // bodies (CelestialBodyParser)
        G("HomeWorld", 0, 0, (c, a) => c.World.Home ?? throw new ExprException("the world has no home body"));
        G("Sun", 0, 0, (c, a) => c.World.Bodies.FirstOrDefault(b => b.IsSun) ?? throw new ExprException("the world has no sun"));
        G("AllBodies", 0, 0, (c, a) => L(c.World.Bodies));
        G("OrbitedBodies", 0, 0, (c, a) => BodiesWhere(c, "ORBITED"));
        G("LandedBodies", 0, 0, (c, a) => BodiesWhere(c, "LANDED"));
        G("EscapedBodies", 0, 0, (c, a) => BodiesWhere(c, "ESCAPED"));
        G("ReachedBodies", 0, 0, (c, a) => BodiesWhere(c, "REACHED"));
        G("ReturnedFromBodies", 0, 0, (c, a) => BodiesWhere(c, "RETURNED_FROM"));
        G("CelestialBody", 1, 1, (c, a) => ExprValues.ToBody(a[0], c.World));
        G("NextUnreachedBody", 0, 0, (c, a) => c.World.NextUnreached?.Invoke(1).Select(n => c.World.Body(n)).FirstOrDefault());
        G("NextUnreachedBodies", 1, 1, (c, a) => L((c.World.NextUnreached?.Invoke((int)D(a, 0)) ?? System.Array.Empty<string>()).Select(n => c.World.Body(n)).Where(b => b is not null)));

        // vessels, parts, kerbals
        G("AllVessels", 0, 0, (c, a) => L(c.World.Vessels));
        G("Vessel", 1, 1, (c, a) => a[0] is BareWord w ? c.World.DefinedVessel?.Invoke(w.Text) : a[0]);
        G("AllParts", 0, 0, (c, a) => L(c.World.Parts));
        G("AvailablePart", 1, 1, (c, a) => ExprValues.Convert("AvailablePart", a[0], c.World));
        G("AllKerbals", 0, 0, (c, a) => L(c.World.Kerbals));
        G("Kerbal", 1, 1, (c, a) => a[0]);
        G("RandomKerbalName", 1, 1, (c, a) => KerbalName(c, ExprValues.Text(a[0])));
        G("NewKerbal", 0, 3, (c, a) => NewKerbal(c, a.Length > 0 ? ExprValues.Text(a[0]) : null, a.Length > 1 ? ExprValues.Text(a[1]) : null, a.Length > 2 ? ExprValues.Text(a[2]) : null));
        G("NewKerbalWithTrait", 1, 1, (c, a) => NewKerbal(c, null, null, ExprValues.Text(a[0])));
        G("NewKerbals", 1, 2, (c, a) => L(Enumerable.Range(0, (int)D(a, 0)).Select(_ => NewKerbal(c, null, null, a.Length > 1 ? ExprValues.Text(a[1]) : null))));
        G("AllExperienceTraits", 0, 0, (c, a) => L(new[] { "Pilot", "Engineer", "Scientist", "Tourist" }));
        G("AllExperienceTraitsNoTourist", 0, 0, (c, a) => L(new[] { "Pilot", "Engineer", "Scientist" }));
        GUnsupported("NextKerbalHireCost", "the hire cost needs the roster's hire counter (a career-roster query, not in ConfigWorld)");

        // places and biomes
        G("KSCLocation", 0, 0, (c, a) => c.World.Home is { Site: { } site } home ? new LocationValue(home.Name, site.LatitudeDegrees, site.LongitudeDegrees) : null);
        G("KSCBiomes", 0, 0, (c, a) => L(HomeBiomes(c).Where(b => b.IsKsc)));
        G("MainKSCBiomes", 0, 0, (c, a) => L(HomeBiomes(c).Where(b => b.IsKsc && !b.Name.Contains("Shores", StringComparison.Ordinal))));
        G("OtherKerbinBiomes", 0, 0, (c, a) => L(HomeBiomes(c).Where(b => !b.IsKsc)));

        // science (ExperimentParser, SubjectParser)
        G("AllExperiments", 0, 0, (c, a) => L(c.World.Experiments));
        G("AvailableExperiments", 1, 1, (c, a) => L(c.World.Experiments.Where(e => c.World.Subjects.Any(s => s.ExperimentId == e.Id && s.Body == ExprValues.ToBody(a[0], c.World)?.Name))));
        G("AllScienceSubjects", 0, 0, (c, a) => L(SubjectsOf(c)));
        G("AllScienceSubjectsByBody", 1, 1, (c, a) => L(SubjectsOf(c, s => BodyNames(c, a[0]).Contains(s.Body))));
        G("AllScienceSubjectsByExperiment", 1, 1, (c, a) => L(SubjectsOf(c, s => ExperimentIds(a[0]).Contains(s.ExperimentId))));
        G("AllScienceSubjectsByBiome", 1, 1, (c, a) => L(SubjectsOf(c, s => BiomeKeys(a[0]).Contains((s.Body, s.BiomeKey ?? "")))));
        G("AllScienceSubjectsByBodyExperiment", 2, 2, (c, a) => L(SubjectsOf(c, s => BodyNames(c, a[0]).Contains(s.Body) && ExperimentIds(a[1]).Contains(s.ExperimentId))));
        G("AllScienceSubjectsByBiomeExperiment", 2, 2, (c, a) => L(SubjectsOf(c, s => BiomeKeys(a[0]).Contains((s.Body, s.BiomeKey ?? "")) && ExperimentIds(a[1]).Contains(s.ExperimentId))));
        G("DifficultScienceSubjects", 0, 0, (c, a) => L(SubjectsOf(c, s => s.SiteDistanceMetres is > 0)));
        G("DifficultScienceSubjectsByBody", 1, 1, (c, a) => L(SubjectsOf(c, s => s.SiteDistanceMetres is > 0 && BodyNames(c, a[0]).Contains(s.Body))));

        // identity functions the original registers for each of its types (they only name the expected type)
        foreach (var name in new[] { "Duration", "Orbit", "Resource", "VesselIdentifier", "ExperienceTrait", "Agent" })
            G(name, 1, 1, (c, a) => a[0] is BareWord w ? w.Text : a[0]);

        // names the original has and this layer has no model for yet
        GUnsupported("Format", "Localizer.Format needs the localization tables in the expression layer");
        GUnsupported("AllTech", "the tech tree is not part of ConfigWorld yet");
        GUnsupported("UnlockedTech", "the tech tree is not part of ConfigWorld yet");
        GUnsupported("Tech", "the tech tree is not part of ConfigWorld yet");
        GUnsupported("MaxTechLevelUnlocked", "the tech tree is not part of ConfigWorld yet");
        GUnsupported("AllAgents", "agencies are not part of ConfigWorld yet");
        GUnsupported("KSC", "a PQS city (a launch site's building group) has no model here");
        GUnsupported("AllLaunchSites", "launch sites are not part of ConfigWorld yet");
        GUnsupported("AllEnabledLaunchSites", "launch sites are not part of ConfigWorld yet");
        GUnsupported("AllStockLaunchSites", "launch sites are not part of ConfigWorld yet");
        GUnsupported("AllNonStockLaunchSites", "launch sites are not part of ConfigWorld yet");
    }

    private static IReadOnlyList<BiomeValue> HomeBiomes(ExprContext c) =>
        c.World.Home is { } home && c.World.BiomesOf is { } of ? of(home.Name) : System.Array.Empty<BiomeValue>();

    private static HashSet<string> BodyNames(ExprContext c, object? v) =>
        ExprValues.ToList(v).Select(b => ExprValues.ToBody(b, c.World)?.Name).Where(n => n is not null).Select(n => n!).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> ExperimentIds(object? v) =>
        ExprValues.ToList(v).Select(e => e is ExperimentValue x ? x.Id : ExprValues.Text(e)).ToHashSet(StringComparer.Ordinal);

    private static HashSet<(string Body, string Key)> BiomeKeys(object? v) =>
        ExprValues.ToList(v).OfType<BiomeValue>().Select(b => (b.Body, b.Name)).ToHashSet();

    private static string KerbalName(ExprContext c, string gender) => NameFor(c.World, gender);

    /// <summary>Plan 1405: a made-up person for a <c>SpawnPassengers</c> with a <c>count</c> (a new name, a random gender).</summary>
    public static KerbalValue NewPerson(ConfigWorld world, string trait)
    {
        var gender = world.Random.Next(2) == 0 ? "Male" : "Female";
        return new KerbalValue(NameFor(world, gender), trait, 0, gender, "Tourist");
    }

    private static string NameFor(ConfigWorld world, string gender)
    {
        // plan 1405: a made-up person must not share a name with anyone in the roster or with another made-up person of this world (a name is a roster identity), so the pool is large and a taken name is skipped
        var pool = gender.Equals("Female", StringComparison.OrdinalIgnoreCase) ? FemaleNames : MaleNames;
        var start = world.Random.Next(pool.Length);
        for (var i = 0; i < pool.Length * 2; i++)
        {
            var name = pool[(start + i) % pool.Length] + (i < pool.Length ? "" : " " + (i - pool.Length + 2)) + " Kerman";
            if (!world.Kerbals.Any(k => k.Name == name) && world.UsedKerbalNames.Add(name))
                return name;
        }
        return pool[start] + " " + world.UsedKerbalNames.Count + " Kerman";
    }

    private static readonly string[] FemaleNames =
    {
        "Valentina", "Wehrey", "Nedwin", "Lisa", "Gus", "Mildorf", "Sigrun", "Tiana", "Orlina", "Bettrix", "Camille", "Dorella", "Esmara", "Fenwyn", "Gilda", "Hestia", "Ivonne", "Jasmina", "Kestra", "Linnea",
        "Marlina", "Nerissa", "Odessa", "Petronel", "Quilla", "Rosalba", "Sabine", "Tamsin", "Ulrika", "Vesna", "Winnifa", "Xanthe", "Ysolde", "Zelda", "Amelda", "Brynja",
    };

    private static readonly string[] MaleNames =
    {
        "Jebediah", "Bill", "Bob", "Neildo", "Adlan", "Hanley", "Walt", "Gerdon", "Herbert", "Sheldon", "Ulysses", "Barzel", "Cedwin", "Dunfrey", "Elbart", "Fingal", "Gaspar", "Holmer", "Ignatz", "Jorvik",
        "Kelvan", "Lorcan", "Mortimer", "Nigel", "Osgood", "Percival", "Quentin", "Rufford", "Stanlow", "Thaddeus", "Uther", "Vernon", "Wolfram", "Xerxel", "Yorick", "Zebulon",
    };

    private static KerbalValue NewKerbal(ExprContext c, string? gender, string? name, string? trait)
    {
        gender ??= c.World.Random.Next(2) == 0 ? "Male" : "Female";
        return new KerbalValue(name ?? KerbalName(c, gender), trait ?? "Pilot", 0, gender, "Crew");
    }
}
