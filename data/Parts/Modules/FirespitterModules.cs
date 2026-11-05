// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1484: the plugin modules of Firespitter (the aircraft, wheel and engine pack). Provenance <b>[P]</b>: the keys are the shipped configs' (the modded test copy); the rules are read as text from the mod's published
/// source, https://github.com/snjo/Firespitter (<c>Firespitter/engine/FS engine modules/FSengine.cs</c>, <c>engine/FSplanePropellerSpinner.cs</c>, <c>engine/FSalternator.cs</c>, <c>wheel/FSwheel.cs</c>,
/// <c>wheel/FSwheelAlignment.cs</c>, <c>wheel/WheelList.cs</c>); no binary was opened. Every module that moves a craft is mapped to the stock module it is the same thing as (<see cref="ModuleBehaviourDefinition.StockEquivalents"/>),
/// so staging, activation, throttle, fuel, effects and saves are the stock systems' and none of them is touched.
/// </summary>
public static class FirespitterModules
{
    /// <summary>The definitions registered by <see cref="ModuleBehaviourRegistry"/>.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new FsEngineDefinition(), new FsPropellerSpinnerDefinition(), new FsAlternatorDefinition(), new FsWheelDefinition(),
        // Modules that only draw an editor guide, a pop-up window or a part-window row: accepted, nothing to follow (see FsEditorAidDefinition).
        new FsEditorAidDefinition("FSwheelAlignment"), new FsEditorAidDefinition("FSengineMenuCleaner"), new FsEditorAidDefinition("FSinputVisualizer"),
        new FsEditorAidDefinition("FSpartDirectionGuide"), new FsEditorAidDefinition("FSinfoPopup"), new FsEditorAidDefinition("FSmaintenanceInfo"), new FsEditorAidDefinition("FSradarAltitude"),
    };

    /// <summary>The unit of one Firespitter speed key (m/s) in the Mach number the engine's jet curves use: the speed of sound at sea level.</summary>
    internal const double SpeedOfSound = 340.0;

    internal static string Text(ConfigNode node, string key) => ModuleBehaviourRegistry.Text(node, key) ?? "";

    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}

/// <summary>One key of a Firespitter float curve (<c>time,value</c>, optionally <c>,inTangent,outTangent</c>).</summary>
public readonly record struct FsKey(double Time, double Value, double? InTangent, double? OutTangent);

/// <summary>
/// Firespitter's curve strings (<c>"0,1;200,0.8;300,0"</c>, keys split by <c>;</c>, fields by <c>,</c>, spaces ignored; four fields give the tangents too), the format <c>Tools.stringToFloatCurve</c> reads.
/// </summary>
public static class FsCurve
{
    /// <summary>The keys of <paramref name="text"/> in file order (an unparsable key is skipped; the default text when <paramref name="text"/> is empty).</summary>
    public static List<FsKey> Parse(string? text, string fallback)
    {
        var keys = new List<FsKey>();
        foreach (var chunk in (string.IsNullOrWhiteSpace(text) ? fallback : text!).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var f = chunk.Split(',', StringSplitOptions.TrimEntries);
            if (f.Length < 2 || !Num(f[0], out var t) || !Num(f[1], out var v))
                continue;
            if (f.Length >= 4 && Num(f[2], out var inT) && Num(f[3], out var outT))
                keys.Add(new FsKey(t, v, inT, outT));
            else
                keys.Add(new FsKey(t, v, null, null));
        }
        keys.Sort((a, b) => a.Time.CompareTo(b.Time));
        return keys;
    }

    /// <summary>The curve's value at <paramref name="x"/> (0 for no keys).</summary>
    public static double Evaluate(List<FsKey> keys, double x)
    {
        if (keys.Count == 0)
            return 0.0;
        var frames = new List<Keyframe>(keys.Count);
        foreach (var k in keys)
            frames.Add(k.InTangent is { } i && k.OutTangent is { } o ? Keyframe.Explicit(k.Time, k.Value, i, o) : Keyframe.Implicit(k.Time, k.Value));
        return new HermiteCurve(frames).Evaluate(x);
    }

    /// <summary>A config node <paramref name="name"/> with one <c>key = time value [in out]</c> line per key, the time axis multiplied by <paramref name="timeScale"/> (the tangents follow: a slope per unit of time divides by the scale).</summary>
    public static ConfigNode ToNode(string name, List<FsKey> keys, double timeScale = 1.0)
    {
        var node = new ConfigNode(name);
        foreach (var k in keys)
        {
            var line = FirespitterModules.Number(k.Time * timeScale) + " " + FirespitterModules.Number(k.Value);
            if (k.InTangent is { } i && k.OutTangent is { } o)
                line += " " + FirespitterModules.Number(i / timeScale) + " " + FirespitterModules.Number(o / timeScale);
            node.Add(new ConfigPair("key", line));
        }
        return node;
    }

    private static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
}

/// <summary>
/// <c>FSengine</c> (the Firespitter piston and turboprop engines, 5 parts): a force along <c>thrustTransformName</c> of <c>maxThrust * throttle * throttleThrust(throttle) * RPM/maxRPM * atmosphericThrust(density) *
/// velocityLimit(speed)</c>, fuel taken at <c>fuelConsumption(thrust share) * maxThrust * ratio</c> units a second per row of <c>resources</c>. The rotor speed RPM is the module's own state: while ignited and fed it rises by
/// <c>powerProduction</c> a second (times the share of fuel received), otherwise it falls by <c>engineBrake + throttle * powerDrain</c> a second; so the engine winds up by itself after it is activated and the throttle
/// only scales what the wound-up rotor gives (published source, <b>[P]</b>). Mapped to a stock <c>ModuleEngines</c> node: <c>maxThrust</c>, the thrust vector transform, the <c>PROPELLANT</c> rows (<c>IntakeAir</c> flagged
/// <c>ignoreForIsp</c> as on the stock jets), a <c>velCurve</c> (the key speeds m/s divided by 340 into Mach) and an <c>atmCurve</c> (the key densities kg/m3 divided by 1.225 into the density ratio the jets use) for the
/// two curves, an Isp that makes the first non-air propellant flow at the published rate (<c>1 / (fuelRate * ratio * density * g0)</c>), and three <c>periapsisFs*</c> rates (rise, brake, drain, as shares of <c>maxRPM</c> a
/// second) with a <c>throttleCurve</c> that the session reads for the rotor model (<see cref="FsRpm"/>). <b>[H] gaps:</b> the tweakable <c>maxThrottle</c> slider, the idle fuel burn at zero throttle (0.0001 of the
/// full rate, not drawn), the speed of sound being 340 m/s everywhere (the jets' Mach is the real one), and electric variants (<c>resources = ElectricCharge</c>): the engine is mapped with the charge as its propellant
/// and the draw at the published rate.
/// </summary>
public sealed class FsEngineDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "FSengine";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <summary>Standard gravity (m/s2) of the stock Isp definition.</summary>
    private const double G0 = 9.80665;

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        var maxThrust = Math.Max(0.0, ModuleBehaviourRegistry.Number(module, "maxThrust", 100.0));
        var maxRpm = Math.Max(1.0, ModuleBehaviourRegistry.Number(module, "maxRPM", 600.0));
        var fuel = FsCurve.Parse(ModuleBehaviourRegistry.Text(module, "fuelConsumption"), "0,0.0001;1,0.01");
        var rate = Math.Max(1e-9, FsCurve.Evaluate(fuel, 1.0));
        var rows = ParseResources(ModuleBehaviourRegistry.Text(module, "resources") ?? "LiquidFuel,1;IntakeAir,15");

        // The row the Isp is made of: the first that is neither air nor charge (a charge-only engine takes the charge row).
        var main = rows.FirstOrDefault(r => !IsAir(r.Name) && r.Name != "ElectricCharge");
        if (main.Name is null)
            main = rows.FirstOrDefault(r => r.Name == "ElectricCharge");
        var density = main.Name is null ? 0.005 : DensityOf(main.Name);
        var isp = main.Name is null || main.Ratio <= 0.0 ? 1000.0 : 1.0 / (rate * main.Ratio * Math.Max(density, 1e-6) * G0);

        var stock = new ConfigNode("MODULE") { SourceFile = module.SourceFile };
        stock.Add(new ConfigPair("name", "ModuleEngines"));
        stock.Add(new ConfigPair("thrustVectorTransformName", ModuleBehaviourRegistry.Text(module, "thrustTransformName") ?? "thrustTransform"));
        stock.Add(new ConfigPair("maxThrust", FirespitterModules.Number(maxThrust)));
        stock.Add(new ConfigPair("useVelCurve", "True"));
        stock.Add(new ConfigPair("useAtmCurve", "True"));
        var powerProduction = Math.Max(0.0, ModuleBehaviourRegistry.Number(module, "powerProduction", 20.0));
        var brake = Math.Max(0.0, ModuleBehaviourRegistry.Number(module, "engineBrake", 15.0));
        var drain = Math.Max(0.0, ModuleBehaviourRegistry.Number(module, "powerDrain", 10.0));
        // The stock path's spool keys also say "this engine has a spool", whatever the rotor model reads.
        stock.Add(new ConfigPair("engineAccelerationSpeed", FirespitterModules.Number(powerProduction / maxRpm)));
        stock.Add(new ConfigPair("engineDecelerationSpeed", FirespitterModules.Number(brake / maxRpm)));
        stock.Add(new ConfigPair(FsRpm.KeyRise, FirespitterModules.Number(powerProduction / maxRpm)));
        stock.Add(new ConfigPair(FsRpm.KeyBrake, FirespitterModules.Number(brake / maxRpm)));
        stock.Add(new ConfigPair(FsRpm.KeyDrain, FirespitterModules.Number(drain / maxRpm)));

        var atmosphere = new ConfigNode("atmosphereCurve");
        atmosphere.Add(new ConfigPair("key", "0 " + FirespitterModules.Number(isp)));
        atmosphere.Add(new ConfigPair("key", "1 " + FirespitterModules.Number(isp)));
        stock.Add(atmosphere);

        // Mass propellant first, then the others in file order.
        foreach (var row in rows.Where(r => r.Name == main.Name).Concat(rows.Where(r => r.Name != main.Name)))
        {
            var p = new ConfigNode("PROPELLANT");
            p.Add(new ConfigPair("name", row.Name));
            p.Add(new ConfigPair("ratio", FirespitterModules.Number(row.Ratio)));
            if (IsAir(row.Name))
                p.Add(new ConfigPair("ignoreForIsp", "True"));
            stock.Add(p);
        }

        stock.Add(FsCurve.ToNode("velCurve", FsCurve.Parse(ModuleBehaviourRegistry.Text(module, "velocityLimit"), "0,1;200,1;500,0"), 1.0 / FirespitterModules.SpeedOfSound));
        stock.Add(FsCurve.ToNode("atmCurve", FsCurve.Parse(ModuleBehaviourRegistry.Text(module, "atmosphericThrust"), "0,0;1,1"), 1.0 / 1.225));
        stock.Add(FsCurve.ToNode(FsRpm.ThrottleCurveNode, FsCurve.Parse(ModuleBehaviourRegistry.Text(module, "throttleThrust"), "0,0;1,1")));
        if (main.Name == "ElectricCharge")
            stock.Add(new ConfigPair(ModuleEngineTuning.EcRateKey, FirespitterModules.Number(rate * maxThrust * main.Ratio)));
        return new[] { stock };
    }

    private static bool IsAir(string name) => string.Equals(name, "IntakeAir", StringComparison.Ordinal);

    private static double DensityOf(string name) => name switch
    {
        "MonoPropellant" => 0.004,
        "SolidFuel" => 0.0075,
        "XenonGas" => 0.0001,
        "ElectricCharge" => 0.005,
        _ => 0.005, // LiquidFuel, Oxidizer and anything unknown
    };

    private static List<(string Name, double Ratio)> ParseResources(string text)
    {
        var rows = new List<(string, double)>();
        foreach (var chunk in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var f = chunk.Split(',', StringSplitOptions.TrimEntries);
            if (f.Length >= 2 && f[0].Length > 0 && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio) && ratio > 0.0)
                rows.Add((f[0], ratio));
        }
        return rows;
    }
}

/// <summary>Plan 1484: the keys of the rotor model a <see cref="FsEngineDefinition"/> writes into its stock engine node (and <c>DemoEngineModule</c> reads into <c>StockEngineSpec.Rpm</c>).</summary>
public static class FsRpm
{
    /// <summary>RPM rise per second as a share of <c>maxRPM</c> (<c>powerProduction / maxRPM</c>).</summary>
    public const string KeyRise = "periapsisFsRiseRate";

    /// <summary>RPM fall per second with the engine off (<c>engineBrake / maxRPM</c>).</summary>
    public const string KeyBrake = "periapsisFsBrakeRate";

    /// <summary>Extra RPM fall per second at full throttle with the engine off (<c>powerDrain / maxRPM</c>).</summary>
    public const string KeyDrain = "periapsisFsDrainRate";

    /// <summary>The curve node (time = throttle, value) the thrust is multiplied by besides the throttle itself (<c>throttleThrust</c>).</summary>
    public const string ThrottleCurveNode = "periapsisFsThrottleCurve";

    /// <summary>
    /// The RPM share (0..1) after <paramref name="deltaSeconds"/>: it rises at <paramref name="rise"/> a second while the engine runs (<paramref name="fed"/>, 0..1, the share of fuel it received; 1 when fed), falls at
    /// <paramref name="brake"/> + <paramref name="throttle"/> * <paramref name="drain"/> a second otherwise. Linear, clamped to 0..1, as the published module's per-step arithmetic.
    /// </summary>
    public static double NextRpm(double rpm, bool running, double fed, double throttle, double rise, double brake, double drain, double deltaSeconds)
    {
        var next = running ? rpm + rise * Math.Clamp(fed, 0.0, 1.0) * deltaSeconds : rpm - (brake + Math.Abs(throttle) * drain) * deltaSeconds;
        return Math.Clamp(next, 0.0, 1.0);
    }

    /// <summary>The share of full thrust the engine gives (before the air and speed curves): <c>throttle * throttleCurve(throttle) * rpm</c>.</summary>
    public static double ThrustShare(double rpm, double throttle, HermiteCurve? throttleCurve)
    {
        var t = Math.Clamp(throttle, 0.0, 1.0);
        return rpm * t * (throttleCurve is null ? 1.0 : Math.Max(0.0, throttleCurve.Evaluate(t)));
    }
}

/// <summary>
/// <c>FSplanePropellerSpinner</c> (16 parts): turns the model transform <c>propellerName</c> about its own Z at <c>rotationSpeed</c> (RPM; the engine's <c>maxRPM</c> when the part's engine is a <c>FSengine</c>) times the engine's
/// normalised RPM, six degrees per RPM a second; with <c>useRotorDiscSwap</c> it hides the blades (<c>blade1</c> to <c>blade6</c>) above <c>rotorDiscFadeInStart</c> of full RPM and shows the disc <c>rotorDiscName</c>,
/// which turns at <c>rotorDiscSpeed</c> (with <c>duplicatedBlades</c> the blur copies sit beside the blades, the propeller itself turns at <c>rotorDiscSpeed * (1 + 5 * RPM)</c>). A part whose engine is not a <c>FSengine</c>
/// spools toward 1 while the engine runs and toward 0 otherwise, over <c>spinUpTime</c> (published source, <b>[P]</b>). <b>[H] gaps:</b> the windmill turn of an unpowered propeller in flight (<c>windmillRPM</c>), the
/// thrust-added speed (<c>thrustRPM</c>) and the deploy-animation lock (<c>usesDeployAnimation</c>) are not read.
/// </summary>
public sealed class FsPropellerSpinnerDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "FSplanePropellerSpinner";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<PropSpinSpec> PropSpins(ConfigNode module, ConfigNode part) => SpecFor(module, part) is { } spec ? new[] { spec } : Array.Empty<PropSpinSpec>();

    /// <summary>The rotor of the module as one <see cref="PropSpinSpec"/> given the part's own <c>FSengine</c> (null for none), or none when it names no propeller.</summary>
    internal static PropSpinSpec? SpecFor(ConfigNode module, ConfigNode part)
    {
        var rotor = ModuleBehaviourRegistry.Text(module, "propellerName") ?? "propeller";
        var engine = part.Nodes.FirstOrDefault(n => string.Equals(n.Name, "MODULE", StringComparison.Ordinal) && ModuleBehaviourRegistry.Text(n, "name") == FsEngineDefinition.ModuleName);
        var speed = engine is null ? ModuleBehaviourRegistry.Number(module, "rotationSpeed", -320.0) : ModuleBehaviourRegistry.Number(engine, "maxRPM", 600.0);
        var swap = ModuleBehaviourRegistry.Number(module, "useRotorDiscSwap", 0.0) >= 1.0;
        var blades = new List<string>();
        for (var i = 1; i <= 6; i++)
            if (ModuleBehaviourRegistry.Text(module, "blade" + i.ToString(CultureInfo.InvariantCulture)) is { Length: > 0 } blade)
                blades.Add(blade);
        var disc = swap ? ModuleBehaviourRegistry.Text(module, "rotorDiscName") ?? "rotorDisc" : null;
        var spin = Math.Max(0.1, ModuleBehaviourRegistry.Number(module, "spinUpTime", 10.0));
        // PropSpinRules turns rpm * 60 degrees a second; the module turns speed * 6, so a tenth of its RPM is the rule's.
        return new PropSpinSpec(rotor, blades, disc, 0.0, 0.0, 1.0, speed / 10.0, ModuleBehaviourRegistry.Number(module, "rotorDiscSpeed", -30.0) / 10.0, 1.0, spin,
            ModuleBehaviourRegistry.Number(module, "rotorDiscFadeInStart", 0.5), Firespitter: true, DuplicatedBlades: ModuleBehaviourRegistry.Bool(module, "duplicatedBlades", false));
    }

}

/// <summary>
/// <c>FSalternator</c> (3 parts): makes <c>chargeRate</c> units of <c>resourceName</c> per physics step times the engine's normalised RPM (published source, <b>[P]</b>). The module asks for the amount every fixed update (50
/// of them a second at the original's default step), so the rate is <c>chargeRate * 50</c> a second at full RPM. Mapped to the stock <c>ModuleAlternator</c>, whose output follows the engine's output, which for a
/// <c>FSengine</c> is the RPM the session keeps (<c>EngineThrustFractions</c>).
/// </summary>
public sealed class FsAlternatorDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "FSalternator";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        var stock = new ConfigNode("MODULE") { SourceFile = module.SourceFile };
        stock.Add(new ConfigPair("name", AlternatorData.ModuleName));
        var resource = new ConfigNode(AlternatorData.ResourceNodeName);
        resource.Add(new ConfigPair(AlternatorData.KeyResourceName, ModuleBehaviourRegistry.Text(module, "resourceName") ?? "ElectricCharge"));
        resource.Add(new ConfigPair(AlternatorData.KeyRate, FirespitterModules.Number(ModuleBehaviourRegistry.Number(module, "chargeRate", 0.005) * 50.0)));
        stock.Add(resource);
        return new[] { stock };
    }
}

/// <summary>
/// A Firespitter module that only draws guide lines, a pop-up window or a part-window row, and changes nothing about how a craft flies (published source, <b>[P]</b>): <c>FSwheelAlignment</c> (7 parts: the F2 alignment guide
/// of a wheel in the editor), <c>FSengineMenuCleaner</c> (2: hides stock engine and intake rows of the part window), <c>FSinputVisualizer</c> (1) and <c>FSinfoPopup</c> (1: pop-up windows), <c>FSpartDirectionGuide</c> (2: editor
/// guide lines), <c>FSmaintenanceInfo</c> (1: the cockpit's maintenance counters) and <c>FSradarAltitude</c> (1: a radar-altitude row of the part window; <b>[H] gap:</b> the row is not shown, the flight data has the
/// altitude). Accepted with nothing to follow, so the part leaves the unsupported list.
/// </summary>
public sealed class FsEditorAidDefinition : ModuleBehaviourDefinition
{
    private readonly string _name;

    /// <summary>A definition for the module called <paramref name="name"/>.</summary>
    public FsEditorAidDefinition(string name) => _name = name;

    /// <inheritdoc />
    public override string Name => _name;
}

/// <summary>
/// <c>FSwheel</c> (8 parts: the landing gear of the biplane, fighter, bomber, Apache and float gear bay): a wheel on a Unity wheel collider the module finds in the model (<c>wheelColliderName</c>), with the mesh
/// <c>wheelMeshName</c> turned about its own Z by the collider's RPM (<c>rotationAdjustment</c> a degree per RPM and second, where a true roll is six), optional motor (<c>hasMotor</c>, <c>motorTorque</c>, <c>maxSpeed</c>),
/// brakes (<c>brakeTorque</c>) and a retract clip (<c>animationName</c>) (published source, <b>[P]</b>). Mapped to the stock wheel modules: <c>ModuleWheelBase</c> (free wheel, or motorised with a torque curve from 2 at rest to
/// 0 at <c>maxSpeed</c>), <c>ModuleWheelSuspension</c>, <c>ModuleWheelBrakes</c>, and <c>ModuleWheelDeployment</c> when the config names a clip. The radius and the suspension travel are the wheel collider chunk's in the
/// model (<see cref="FirespitterWheelGeometry"/>); the spring and damper are the small stock gear's ratios. The roll is about the mesh's Z, scaled <c>rotationAdjustment / 6</c> (<c>periapsisSpin*</c> keys).
/// <b>[H] gaps:</b> the original's friction curves and spring values (<c>forwards*</c>, <c>sideways*</c>, <c>suspensionSpring</c>) are Unity wheel numbers with no stock counterpart, the stock friction is used; the brake light,
/// the tyre smoke and the popup are not drawn; <c>numberOfWheels</c> above 1 (<c>Wheel2</c>...) is not read, the first wheel only.
/// </summary>
public sealed class FsWheelDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "FSwheel";

    /// <summary>The key of the wheel module node naming the model's wheel collider object (read by <see cref="FirespitterWheelGeometry"/>).</summary>
    public const string KeyColliderName = "periapsisFsWheelCollider";

    /// <summary>Set on the stock wheel node: the radius and travel are the model's (<see cref="FirespitterWheelGeometry"/>); the config values are placeholders until the model is read.</summary>
    public const string KeyModelGeometry = "periapsisFsModelGeometry";

    /// <summary>The roll is about the mesh's Z, not its X.</summary>
    public const string KeySpinAxisZ = "periapsisFsSpinAxisZ";

    /// <summary>The factor of the physical roll the mesh turns by (<c>rotationAdjustment / 6</c>).</summary>
    public const string KeySpinScale = "periapsisFsSpinScale";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        var hasMotor = ModuleBehaviourRegistry.Bool(module, "hasMotor", true);
        var maxSpeed = Math.Max(1.0, ModuleBehaviourRegistry.Number(module, "maxSpeed", 30.0));
        var nodes = new List<ConfigNode>();

        var baseNode = Module("ModuleWheelBase", module);
        baseNode.Add(new ConfigPair("wheelType", hasMotor ? "MOTORIZED" : "FREE"));
        baseNode.Add(new ConfigPair("wheelTransformName", ModuleBehaviourRegistry.Text(module, "wheelMeshName") ?? "Wheel"));
        baseNode.Add(new ConfigPair("radius", "0.25")); // placeholder until the model's collider is read
        baseNode.Add(new ConfigPair(KeyColliderName, ModuleBehaviourRegistry.Text(module, "wheelColliderName") ?? "wheelCollider"));
        baseNode.Add(new ConfigPair(KeyModelGeometry, "True"));
        baseNode.Add(new ConfigPair(KeySpinAxisZ, "True"));
        baseNode.Add(new ConfigPair(KeySpinScale, FirespitterModules.Number(ModuleBehaviourRegistry.Number(module, "rotationAdjustment", 1.0) / 6.0)));
        nodes.Add(baseNode);

        var suspension = Module("ModuleWheelSuspension", module);
        suspension.Add(new ConfigPair("suspensionDistance", "0.12"));
        suspension.Add(new ConfigPair("springRatio", "60"));
        suspension.Add(new ConfigPair("damperRatio", "2"));
        suspension.Add(new ConfigPair("maximumLoad", "10"));
        nodes.Add(suspension);

        var brakes = Module("ModuleWheelBrakes", module);
        brakes.Add(new ConfigPair("maxBrakeTorque", FirespitterModules.Number(Math.Max(0.1, ModuleBehaviourRegistry.Number(module, "brakeTorque", 15.0) / 4.0))));
        nodes.Add(brakes);

        if (hasMotor)
        {
            var motor = Module("ModuleWheelMotor", module);
            motor.Add(new ConfigPair("wheelSpeedMax", FirespitterModules.Number(maxSpeed)));
            var curve = new ConfigNode("torqueCurve");
            curve.Add(new ConfigPair("key", "0 " + FirespitterModules.Number(ModuleBehaviourRegistry.Number(module, "motorTorque", 2.0))));
            curve.Add(new ConfigPair("key", FirespitterModules.Number(maxSpeed) + " 0"));
            motor.Add(curve);
            nodes.Add(motor);
        }

        // A retract clip is only a clip when the config names one (the module's default name, Retract, is used by parts whose model has none).
        if (module.GetValues("animationName").Count > 0 && ModuleBehaviourRegistry.Text(module, "animationName") is { } clip)
        {
            var deployment = Module("ModuleWheelDeployment", module);
            deployment.Add(new ConfigPair("animationStateName", clip));
            deployment.Add(new ConfigPair("deployedPosition", "0")); // the clip retracts: its start is the deployed gear
            nodes.Add(deployment);
        }
        return nodes;
    }

    private static ConfigNode Module(string name, ConfigNode source)
    {
        var node = new ConfigNode("MODULE") { SourceFile = source.SourceFile };
        node.Add(new ConfigPair("name", name));
        return node;
    }
}
