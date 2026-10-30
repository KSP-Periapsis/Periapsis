// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Thermal;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 129: the heat budget of the stock Kerbal X's radial batteries at 38.4 km and 1,093 m/s (the plan 128 ascent's
/// overheat), read from the real catalogue through <see cref="DemoFreePlaySession.ThermalBudget"/>. Corpus-guarded.
/// </summary>
[Trait("Tier", "Install")]
public class AscentHeatBudget129Tests
{
    private readonly ITestOutputHelper _out;
    public AscentHeatBudget129Tests(ITestOutputHelper o) => _out = o;

    private const double Altitude = 38_400;
    private const double Airspeed = 1_093;

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    /// <summary>Kerbal X in flight at 38.4 km, 1,093 m/s on the nose, at the given flight path angle; null without an install.</summary>
    private DemoFreePlaySession? Flying(double flightPathDegrees)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        var physicsCfg = Path.Combine(root, "Physics.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase) || !File.Exists(physicsCfg))
        {
            _out.WriteLine("no Kerbal X, PartDatabase or Physics.cfg");
            return null;
        }
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: Altitude,
            bodiesConfigText: bodiesText,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(physicsCfg),
            dragCubes: DragCubeSet.ParseFile(partDatabase));

        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up);
        east = east.SqrMagnitude > 1e-12 ? east.Normalized : Vec3.UnitX;
        var gamma = flightPathDegrees * System.Math.PI / 180.0;
        var direction = east * System.Math.Cos(gamma) + up * System.Math.Sin(gamma);
        var velocity = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod) + direction * Airspeed;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, velocity, session.UniversalTime, phys.Mass));
        var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
        session.SetPrimaryAttitude((FromTo(noseNow, direction) * session.EffectiveAttitude).Normalized);
        return session;
    }

    private static string Describe(DemoFreePlaySession.PartThermalBudget b)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{b.Title} [{b.PartName}] {b.InstanceId}, parent {b.ParentInstanceId ?? "(none)"}");
        sb.AppendLine($"  mass used {b.MassKg:F1} kg, capacity {b.HeatCapacity:F0} J/K, T {b.Kelvin:F1} K, limit {b.LimitKelvin:F0} K, emissivity {b.Emissivity:F2}");
        sb.AppendLine($"  exposed {b.ExposedArea:F3} m2 of total {b.TotalArea:F3} m2");
        sb.AppendLine($"  flow: ambient {b.AmbientKelvin:F1} K, density {b.Density:F5} kg/m3, speed {b.Speed:F0} m/s, Mach {b.Mach:F2}, " +
                      $"recovery {b.RecoveryKelvin:F0} K, h {b.ConvectiveCoefficient:F2} W/m2K");
        sb.AppendLine($"  convective {b.ConvectiveWatts:F0} W, radiative {b.RadiativeWatts:F0} W (loss), conductive {b.ConductiveWatts:F0} W, internal {b.InternalWatts:F0} W");
        foreach (var l in b.Links)
            sb.AppendLine($"  link to {l.PartnerName} {l.PartnerInstanceId}: {l.ConductanceWattsPerKelvin:F1} W/K");
        return sb.ToString();
    }

    [InstallTheory]
    [InlineData(35.0)]
    [InlineData(50.0)]
    public void Corpus_battery_budget_at_38km_and_1093(double flightPathDegrees)
    {
        var session = Flying(flightPathDegrees);
        if (session == null) return;

        session.Step(0.02);
        var all = session.ThermalBudget("");
        _out.WriteLine($"{all.Count} parts, flight path {flightPathDegrees} deg");
        foreach (var b in all.OrderByDescending(x => x.ExposedArea))
            _out.WriteLine($"  {b.PartName,-28} {b.InstanceId,-26} mass {b.MassKg,8:F1} cap {b.HeatCapacity,9:F0} exp {b.ExposedArea,6:F3}/{b.TotalArea,6:F3} " +
                           $"T {b.Kelvin,6:F1} lim {b.LimitKelvin,5:F0} parent {b.ParentInstanceId} links {b.Links.Count}");

        var batteries = session.ThermalBudget("battery");
        Assert.NotEmpty(batteries);
        foreach (var b in batteries)
        {
            _out.WriteLine(Describe(b));
            // Every battery is wired into the assembly tree and conducts to its parent.
            Assert.NotNull(b.ParentInstanceId);
            Assert.Contains(b.Links, l => l.PartnerInstanceId == b.ParentInstanceId);
            Assert.All(b.Links, l => Assert.True(l.ConductanceWattsPerKelvin > 0));
            var parent = all.Single(x => x.InstanceId == b.ParentInstanceId);
            _out.WriteLine("  parent: " + Describe(parent));
        }
    }

    [InstallFact]
    public void Corpus_battery_part_data_and_time_to_limit()
    {
        var session = Flying(40.0);
        if (session == null) return;
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var def = catalogue.Parts.Single(p => p.Name == "ksp_r_largeBatteryPack");
        foreach (var pair in def.SourceNode.Pairs)
            _out.WriteLine($"  cfg {pair.Key} = {pair.Value}");
        var keys = PartThermal.Read(def);
        _out.WriteLine($"thermal keys: limit {keys.LimitKelvin} K, emissivity {keys.Emissivity}, mass modifier {keys.ThermalMassModifier}, " +
                       $"conductivity {keys.Conductivity}, fallback {keys.LimitIsFallback}");

        session.Step(0.02);
        var battery = session.ThermalBudget("largeBatteryPack").First();
        Assert.Equal(20.0, battery.MassKg, 6);
        Assert.Equal(0.02 * 1000.0 * 800.0, battery.HeatCapacity, 6);
        var parent = session.ThermalBudget("").Single(x => x.InstanceId == battery.ParentInstanceId);

        // The budget terms recomputed from the model's own functions and the budget's own flow figures.
        // Plan 578: the coefficient is Physics.cfg's law (fitted unit), and the power goes through the turbulent multiplier and the law's
        // area (above Mach 1.5 the exposed area) into the skin.
        var law = ConvectionLaw.FromConfig(Periapsis.Data.Physics.PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")));
        var h = law.Coefficient(battery.Density, battery.Speed, battery.Mach);
        Assert.Equal(h, battery.ConvectiveCoefficient, 6);
        Assert.Equal(h * law.Turbulence(battery.Speed, battery.Density) * battery.ExposedArea * (battery.RecoveryKelvin - battery.SkinKelvin),
            battery.ConvectiveWatts, 3);
        Assert.Equal(PartThermalModel.HeatCapacity(battery.MassKg, keys.ThermalMassModifier), battery.HeatCapacity, 6);
        Assert.Equal(PartThermalModel.Conductance(keys.Conductivity, PartThermal.Read(
            catalogue.Parts.Single(p => p.Name == parent.PartName)).Conductivity), battery.Links.Single().ConductanceWattsPerKelvin, 6);

        // Time for the battery to reach its limit if this flow held: the model's own step on the battery and its tank.
        var flow = new ThermalFlow(battery.AmbientKelvin, battery.RecoveryKelvin, battery.ConvectiveCoefficient);
        var inputs = new[]
        {
            new PartThermalInput("battery", battery.HeatCapacity, battery.LimitKelvin, battery.Emissivity, battery.ExposedArea, battery.TotalArea, 0),
            new PartThermalInput("tank", parent.HeatCapacity, parent.LimitKelvin, parent.Emissivity, parent.ExposedArea, parent.TotalArea, 0),
        };
        var links = new[] { new ThermalLink(0, 1, battery.Links.Single().ConductanceWattsPerKelvin) };
        var t = new[] { battery.Kelvin, parent.Kelvin };
        double seconds = 0;
        while (t[0] <= battery.LimitKelvin && seconds < 120)
        {
            t = PartThermalModel.Step(inputs, t, links, flow, 0.1).Temperatures;
            seconds += 0.1;
        }
        // Where the budget's heat comes from: the recovery temperature the flow drives the surface toward. Plan 129 finding:
        // the [H] blend toward the shock temperature (070) puts it far above the flow's total temperature at this Mach.
        var stagnation = battery.AmbientKelvin * (1 + 0.2 * battery.Mach * battery.Mach);
        _out.WriteLine($"Mach {battery.Mach:F2}: stagnation (total) temperature {stagnation:F0} K, model recovery {battery.RecoveryKelvin:F0} K, " +
                       $"battery limit {battery.LimitKelvin:F0} K, heat flux {battery.ConvectiveCoefficient * (battery.RecoveryKelvin - battery.Kelvin) / 1e6:F2} MW/m2");
        Assert.True(stagnation < battery.LimitKelvin, "with the stagnation value the battery would settle below its limit");
        // Plan 130 changed this: with the shipped blend exponent (Physics.cfg newtonianMachTempLerpExponent = 3) the recovery
        // temperature at Mach 3.3 is ~1,100-1,350 K instead of plan 070's linear ~2,230 K, so the battery's limit is no
        // longer exceeded at this flow. Before plan 130 this asserted the opposite.
        Assert.True(battery.RecoveryKelvin < battery.LimitKelvin,
            $"with the shipped blend the recovery temperature ({battery.RecoveryKelvin:F0} K) stays under the battery's limit");
        var burnable = session.ThermalBudget("").Where(x => x.ExposedArea > 1e-3 && x.LimitKelvin < battery.RecoveryKelvin)
            .OrderBy(x => x.HeatCapacity / (x.ConvectiveCoefficient * x.ExposedArea)).Take(8);
        foreach (var x in burnable)
            _out.WriteLine($"  {x.PartName,-26} limit {x.LimitKelvin:F0} K, exposed {x.ExposedArea:F3} m2, tau {x.HeatCapacity / (x.ConvectiveCoefficient * x.ExposedArea):F1} s");
        _out.WriteLine($"battery reaches {battery.LimitKelvin} K after {seconds:F1} s at this flow; tank then {t[1]:F1} K; " +
                       $"tau = C/(hA) = {battery.HeatCapacity / (battery.ConvectiveCoefficient * battery.ExposedArea):F1} s");
    }
}
