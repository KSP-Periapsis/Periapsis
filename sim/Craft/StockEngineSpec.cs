using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>One propellant entry from a PROPELLANT sub-node (name + ratio pair).</summary>
public readonly record struct PropellantEntry(string Name, double Ratio);

/// <summary>
/// Parsed stock engine specification from a ModuleEngines / ModuleEnginesFX block.
/// All values are data literals from the PART cfg (docs/18 §3–§5).
/// </summary>
public sealed record StockEngineSpec(
    double MaxThrustKiloNewtons,
    double VacuumIspSeconds,
    double SeaLevelIspSeconds,
    string? ThrustVectorTransformName,
    IReadOnlyList<PropellantEntry> Propellants,
    string EngineType)
{
    /// <summary>Max thrust in newtons.</summary>
    public double MaxThrustNewtons => MaxThrustKiloNewtons * 1000.0;
}
