// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Frames;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 1399: the contract types and groups of the install's Contract Configurator packs (read on the first offer, from the config database after patching). Set by the session bootstrap; null in a bare session, and
    /// no contract of that kind is offered then.
    /// </summary>
    public Lazy<ConfigContractSet?>? ConfigContractSource { get; set; }

    /// <summary>
    /// Plan 1399: what the expression language reads of this game: the bodies, the fleet, the roster, the parts, the progress and the hooks of plan 1396 section 4 (semi-major axes, orbits a body can have, antenna power,
    /// biomes, facility levels, research). The contract engine adds the data store, the clock and the contract book's own facts.
    /// </summary>
    private ConfigWorld? BuildConfigWorld()
    {
        if (BuildContractWorld() is not { } info)
            return null;
        var world = ConfigWorld.From(info);
        var bodies = World.Bodies;
        BodyRecord? Record(string name)
        {
            foreach (var b in bodies)
            {
                if (string.Equals(b.Name, name, StringComparison.Ordinal))
                    return b;
            }
            return null;
        }
        world.Kerbals = Roster.Members.Where(m => m.IsPlayerCrew).Select(m => new KerbalValue(m.Name, CrewTraits.TraitName(m.Role), LevelOf(m.Name), m.Female ? "Female" : "Male", m.SaveType, 0.0, KerbalStatusWord(m.Status))).ToList();
        // plan 1405: the scan coverage of plan 1402 (SCANsatCoverage(), the SCANsat parameter and requirements)
        world.ScanCoverage = (name, bits) => ScanPercent(name, bits);
        world.Localize = key => ContractTexts.Template(key);
        world.ScanLocationCovered = (name, bits, lat, lon) => ScanIsScanned(name, bits, lat, lon);
        if (TechParts is { } catalogue)
        {
            world.Parts = catalogue.Parts.Select(p => new PartValue(p.Name, PartDisplayName(p), p.Cost ?? 0.0, p.MassTonnes ?? 0.0, CrewCapacityOf(p.Name), PartAvailability.IsAvailable(p), p.Category ?? "None")).ToList();
        }
        world.PrimaryVesselKey = () => ContractObservationOfPrimary()?.Key;
        world.SemiMajorAxisOf = name => Record(name)?.Ephemeris?.Elements.SemiMajorAxis ?? 0.0;
        world.MassOf = name => Record(name) is { } b && b.Mu > 0.0 ? b.Mu / 6.67430e-11 : 0.0;
        world.RotationPeriodOf = name => Record(name)?.RotationPeriod ?? 0.0;
        world.SpaceThresholdOf = name => Record(name)?.AtmosphereTopAltitude ?? 0.0;
        world.FlyingThresholdOf = name => (Record(name)?.AtmosphereTopAltitude ?? 0.0) * 0.5;
        // Plan 1399 [H]: a Kolniya orbit has half the body's rotation period, a Tundra orbit one period, a synchronous orbit one; the body can have it when the apoapsis of that orbit (with the eccentricity given) stays inside
        // the sphere of influence and the periapsis above the atmosphere. The install records no such rule; the original's plugin tests the same two bounds.
        world.CanHaveOrbit = (name, kind, eccentricity) =>
        {
            if (Record(name) is not { } b || b.Mu <= 0.0 || b.RotationPeriod is not double rotation || rotation <= 0.0)
                return false;
            var period = kind.Equals("Kolniya", StringComparison.OrdinalIgnoreCase) ? rotation / 2.0 : rotation;
            var a = System.Math.Cbrt(b.Mu * period * period / (4.0 * System.Math.PI * System.Math.PI));
            var radius = b.EquatorialRadius ?? 0.0;
            var e = kind.Equals("Synchronous", StringComparison.OrdinalIgnoreCase) ? 0.0 : eccentricity;
            return a * (1.0 + e) < b.SphereOfInfluenceRadius && a * (1.0 - e) > radius + (b.AtmosphereTopAltitude ?? 0.0);
        };
        world.OrbitalSurveyComplete = _ => false;
        world.AntennaPower = (v, kind) =>
        {
            for (var i = 0; i < World.Vessels.Count; i++)
            {
                if (!string.Equals(World.Vessels[i].Pid ?? World.Vessels[i].Vessel.Name, v.Key, StringComparison.Ordinal))
                    continue;
                var summary = AntennaSummaryOf(i);
                return kind == "relay" ? (summary.HasRelay ? summary.Relay.CombinedMetres : 0.0) : summary.BestCombinedMetres;
            }
            return 0.0;
        };
        world.VesselLocation = v =>
        {
            if (v.BodyFixed is not { } p || p.Magnitude <= 0.0)
                return null;
            var (lat, lon, _) = BodyFixedFrame.ToSpherical(p);
            return new LocationValue(v.Body, lat * 180.0 / System.Math.PI, lon * 180.0 / System.Math.PI);
        };
        world.BiomesOf = _ => System.Array.Empty<BiomeValue>();
        world.CityLocation = (body, city) => CityPlace(body, city) is { } p ? new LocationValue(body, p.Latitude, p.Longitude) : null;
        world.FacilityLevel = name => Facilities is { Leveled: true } levels ? levels.StockLevelOf(name) : FacilityBuildings.MaxLevel; // plan 1666: contract configs count three levels
        world.TechResearched = name => !TechEnabled || (Tech?.Has(name) ?? true);
        world.Funds = FundsActive ? Funds?.Balance ?? 0.0 : 0.0;
        world.Reputation = Reputation?.Value ?? 0.0;
        world.Science = ScienceBalance;
        return world;
    }

    /// <summary>Plan 1405: the roster status as the expression language and the <c>RecoverKerbal</c> parameter read it (<c>Available</c>, <c>Assigned</c>, <c>Dead</c>, <c>Missing</c>).</summary>
    private static string KerbalStatusWord(CrewStatus status) => status switch
    {
        CrewStatus.Available => "Available",
        CrewStatus.Lost => "Dead",
        CrewStatus.Missing => "Missing",
        _ => "Assigned",
    };

    private readonly HashSet<string> _peopleToRemove = new(StringComparer.Ordinal);

    /// <summary>
    /// Plan 1405: puts the people of a configured contract in the roster as available tourists (or crew of the trait named); a name already there as the same sort of person stays as it is, one that is someone else's
    /// (a different type) refuses.
    /// </summary>
    public bool AddPeople(IReadOnlyList<ContractPerson> people)
    {
        foreach (var p in people)
        {
            if (Roster.Find(p.Name) is { } existing && (existing.Role == CrewRole.Tourist) != (p.Type == "Tourist"))
                return false;
        }
        foreach (var p in people)
        {
            if (Roster.Find(p.Name) is not null)
                continue;
            var role = p.Type == "Crew" ? CrewRosterConfig.ReadRole(p.Trait) : CrewRole.Tourist;
            World.Roster.Add(new CrewMember(p.Name, role, CrewStatus.Available, p.Female, p.Type == "Crew" ? CrewMember.CrewType : "Tourist"));
        }
        return true;
    }

    /// <summary>Plan 1405: takes the people of a finished configured contract out of the roster: at once when they are not aboard anything, else as soon as they are back (<see cref="SweepTourists"/>).</summary>
    public void RemovePeople(IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            if (Roster.Find(name) is not { } member)
                continue;
            if (member.Status is CrewStatus.Available or CrewStatus.Lost or CrewStatus.Missing)
                World.Roster.Remove(name);
            else
                _peopleToRemove.Add(name);
        }
    }

    /// <summary>Plan 1405: makes a roster person crew (or a tourist) with a trait; nobody else is changed.</summary>
    public void ChangePerson(string name, string type, string? trait)
    {
        World.Roster.Update(name, m =>
        {
            var role = type == "Crew" ? (trait is { Length: > 0 } ? CrewRosterConfig.ReadRole(trait) : m.Role == CrewRole.Tourist ? CrewRole.Pilot : m.Role) : CrewRole.Tourist;
            return m with { Role = role, SaveType = type == "Crew" ? CrewMember.CrewType : "Tourist" };
        });
    }

    /// <summary>Plan 1405: adds experience points to a roster person (the save's <c>extraXP</c>, as a lab's level-up does).</summary>
    public void AwardExperience(string name, double points)
    {
        if (Roster.Find(name) is { Role: Periapsis.Sim.Crew.CrewRole.Tourist })
            return; // Plan 1488: a tourist earns no experience.
        World.Roster.Update(name, m => m.WithPair("extraXP", (m.ExtraPoints + points).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>Plan 1399: a docking succeeded between the vessel flown and its target: the contracts' docking and rendezvous facts follow.</summary>
    private void ContractsDocked(string? keyA, string? keyB)
    {
        if (ContractsActive && keyA is not null && keyB is not null)
            Contracts!.OnVesselsDocked(keyA, keyB, World.UniversalTime);
    }
}
