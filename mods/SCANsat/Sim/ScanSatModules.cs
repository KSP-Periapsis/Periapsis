// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.SCANsat;

/// <summary>Plan 1532: the SCANsat experiment ids and the scan-type bit each one reads its coverage from (the published <c>SCANexperiment</c> mapping, <b>[P]</b>).</summary>
public static class ScanExperimentTypes
{
    /// <summary>The bit an experiment id reads its coverage from: the biome experiment reads <see cref="ScanTypes.Biome"/>, the resource one <see cref="ScanTypes.ResourceHiRes"/>, the visual one <see cref="ScanTypes.VisualHiRes"/>; 0 for another id.</summary>
    public static int Bits(string? experimentType) => (experimentType ?? "").Trim() switch
    {
        "SCANsatAltimetryLoRes" => ScanTypes.AltimetryLoRes,
        "SCANsatAltimetryHiRes" => ScanTypes.AltimetryHiRes,
        "SCANsatBiomeAnomaly" => ScanTypes.Biome,
        "SCANsatResources" => ScanTypes.ResourceHiRes,
        "SCANsatVisual" => ScanTypes.VisualHiRes,
        _ => 0,
    };
}

/// <summary>
/// The <c>SCANsat</c> module of the SCANsat mod (plan 1402): the scanner. Keys (<b>[C]</b> from the shipped part files): <c>sensorType</c> (scan-type bits), <c>fov</c>, <c>min_alt</c>, <c>max_alt</c>, <c>best_alt</c>,
/// <c>requireLight</c>, <c>scanName</c>, and a <c>RESOURCE</c> child naming <c>ElectricCharge</c> with a <c>rate</c> per second. Defaults of a missing key are the published code's (<b>[P]</b>, SCANsat.cs OnLoad: fov 3,
/// min 5000, max 500000, best 250000). A scanner scans whenever it is on and has charge, on every vessel, loaded or not; the player stops and starts it (the switch <c>Stopped</c>, default off, so a part
/// scans from the start). The deploy animation some parts name (<c>animationName</c>) is not required to scan here [H]. The scanning itself is the session's (<c>DemoFreePlaySession.Scan</c>): this class gives
/// the numbers, the electric draw and the part window.
/// </summary>
public sealed class ScanSatModuleDefinition : ScannerModuleDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "SCANsat";

    /// <summary>The switch that stops the scanner.</summary>
    public const string FlagStopped = "Stopped";

    /// <summary>Action ids.</summary>
    public const string ActionStart = "StartScan", ActionStop = "StopScan";

    /// <summary>Plan 1452: the name of the mod's stock-resource scanner module, which its patch adds to the stock survey and orbital scanners with the same keys.</summary>
    public const string ResourceScannerModuleName = "ModuleSCANresourceScanner";

    private readonly string _name;

    /// <summary>The scanner module under its own name (<see cref="ModuleName"/>), or under <paramref name="moduleName"/> (a module of the mod that has the same keys and rule).</summary>
    public ScanSatModuleDefinition(string moduleName = ModuleName) => _name = moduleName;

    /// <inheritdoc />
    public override string Name => _name;

    /// <inheritdoc />
    public override string? StoppedFlag => FlagStopped;

    /// <summary>Plan 1559 <b>[H]</b>: the scanner is an animated module in the sense of DMagic Orbital Science's published code (retracting its boom disables it, deploying enables it), so on a part with that animation it waits for the deploy.</summary>
    public override bool FollowsPartAnimation => true;

    /// <inheritdoc />
    public override ScannerSpec? ReadSpec(ConfigNode module)
    {
        var bits = (int)ModuleBehaviourRegistry.Number(module, "sensorType", 0.0);
        if (bits == 0)
            return null;
        var ec = 0.0;
        foreach (var child in module.Nodes)
            if (string.Equals(child.Name, "RESOURCE", StringComparison.Ordinal) && string.Equals(ModuleBehaviourRegistry.Text(child, "name"), "ElectricCharge", StringComparison.Ordinal))
                ec += ModuleBehaviourRegistry.Number(child, "rate", 0.0);
        return new ScannerSpec(bits, ModuleBehaviourRegistry.Number(module, "fov", 3.0), ModuleBehaviourRegistry.Number(module, "min_alt", 5000.0),
            ModuleBehaviourRegistry.Number(module, "max_alt", 500000.0), ModuleBehaviourRegistry.Number(module, "best_alt", 250000.0),
            ModuleBehaviourRegistry.Bool(module, "requireLight", false), ModuleBehaviourRegistry.Text(module, "scanName") ?? "Scanner", ec);
    }

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => ReadSpec(module) is { } spec ? new Instance(spec, _name) : null;

    private sealed class Instance : IModuleBehaviour
    {
        private readonly ScannerSpec _spec;

        public Instance(ScannerSpec spec, string name)
        {
            _spec = spec;
            ModuleName = name;
        }

        public string ModuleName { get; }

        public IReadOnlyList<ModuleAction> Actions { get; } = new[]
        {
            new ModuleAction(ActionStart, "Start scan"),
            new ModuleAction(ActionStop, "Stop scan"),
        };

        public ModuleStepOutput Step(IModuleStepContext c) =>
            _spec.EcRate > 0.0 && !c.Flag(FlagStopped) && c.PoolCharge > 0.0 ? new ModuleStepOutput(EcDrawRate: _spec.EcRate) : ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
        {
            string status;
            var scan = c.Scan;
            if (c.Flag(FlagStopped))
                status = "Stopped";
            else if (_spec.EcRate > 0.0 && c.PoolCharge <= 0.0)
                status = "No power";
            else if (scan is null)
                status = "Scanning";
            else
                status = _spec.Refusal(scan.Altitude, scan.Sunlit) switch { "no light" => "No light", "too low" => "Too low", "too high" => "Too high", _ => "Scanning" };
            var fields = new List<ModuleField>
            {
                new("Status", _spec.ScanName, status),
                new("Altitude", "Working altitude", (_spec.MinAlt / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " to " + (_spec.MaxAlt / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)
                    + " km, best " + (_spec.BestAlt / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " km"),
                new("Fov", "Swath", (_spec.Fov * 2.0).ToString("0.#", CultureInfo.InvariantCulture) + " degrees at best altitude"),
            };
            if (_spec.RequireLight)
                fields.Add(new ModuleField("Light", "Needs", "sunlight"));
            if (_spec.EcRate > 0.0)
                fields.Add(new ModuleField("Power", "Power", _spec.EcRate.ToString("0.##", CultureInfo.InvariantCulture) + " EC/s"));
            if (scan is not null)
                fields.Add(new ModuleField("Coverage", "Coverage of " + scan.BodyName, scan.CoveragePercent(_spec.TypeBits).ToString("0.0", CultureInfo.InvariantCulture) + "%"));
            return fields;
        }

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
        {
            ActionStart => new[] { new FlagChange(FlagStopped, false) },
            ActionStop => new[] { new FlagChange(FlagStopped, true) },
            _ => Array.Empty<FlagChange>(),
        };
    }
}

/// <summary>
/// The <c>SCANexperiment</c> module of the SCANsat mod (plan 1402): science from the coverage of the body below. Key (<b>[C]</b>): <c>experimentType</c>, one of the five experiment ids of the mod's
/// <c>ScienceDefs.cfg</c>. Rule (<b>[P]</b>, published SCANexperiment.cs / SCANsat.cs getAvailableScience, read as text 2026-11-02): the coverage percent of the experiment's scan type on the body (<see cref="ScanTypes.OfExperimentType"/>);
/// above 97.5 counts as 100, below 30 as 0, between as is; the fraction times the experiment's science cap, minus what the subject already earned, is the data. The action collects it into the part's store.
/// The session does the collecting (<c>DemoFreePlaySession.Scan</c>); this class names the module, its action and its readout.
/// </summary>
public sealed class ScanExperimentModuleDefinition : ScanScienceModuleDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "SCANexperiment";

    /// <summary>The action id of collecting a result.</summary>
    public const string ActionCollect = "CollectScanData";

    /// <summary>The module's experiment id (<c>experimentType</c>) of a part's module node, or null.</summary>
    public static string? ExperimentIdOf(ConfigNode module) => ModuleBehaviourRegistry.Text(module, "experimentType");

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override string CollectActionId => ActionCollect;

    /// <inheritdoc />
    public override ScanExperimentSpec? ReadExperiment(ConfigNode module) =>
        ExperimentIdOf(module) is { } id && ScanExperimentTypes.Bits(id) != 0 ? new ScanExperimentSpec(id, ScanExperimentTypes.Bits(id)) : null;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) =>
        ReadExperiment(module) is { } spec ? new Instance(spec.ExperimentId, spec.TypeBits) : null;

    private sealed class Instance : IModuleBehaviour
    {
        private readonly string _experimentId;
        private readonly int _bits;

        public Instance(string experimentId, int bits)
        {
            _experimentId = experimentId;
            _bits = bits;
        }

        public string ModuleName => ScanExperimentModuleDefinition.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = new[] { new ModuleAction(ActionCollect, "Collect scan data") };

        public ModuleStepOutput Step(IModuleStepContext c) => ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
        {
            var fields = new List<ModuleField> { new("Experiment", "Experiment", _experimentId) };
            if (c.Scan is { } scan)
            {
                var percent = scan.CoveragePercent(_bits);
                fields.Add(new ModuleField("Coverage", "Coverage of " + scan.BodyName, percent.ToString("0.0", CultureInfo.InvariantCulture) + "%"));
                fields.Add(new ModuleField("Science", "Counts", FractionOf(percent).ToString("0.##", CultureInfo.InvariantCulture) + " of the cap"));
            }
            return fields;
        }

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => Array.Empty<FlagChange>();
    }

    /// <summary>The share of the experiment's science cap a coverage percent is worth: 0 below 30, 1 above 97.5, else the percent as a fraction (the published rule, [P]).</summary>
    public static double FractionOf(double coveragePercent) => coveragePercent > 97.5 ? 1.0 : coveragePercent < 30.0 ? 0.0 : coveragePercent / 100.0;

    /// <inheritdoc />
    public override double ScienceFraction(double coveragePercent) => FractionOf(coveragePercent);
}
