using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Save;

/// <summary>
/// Partial flight-save vessel extract (docs/01 §12.4): name/sit, ORBIT, part type names.
/// Not a full career <c>GAME</c> load.
/// </summary>
public sealed class FlightVesselSnapshot
{
    public FlightVesselSnapshot(
        string? name,
        string? sit,
        OrbitalElements orbit,
        IReadOnlyList<string> partNames)
    {
        Name = name;
        Sit = sit;
        Orbit = orbit;
        PartNames = partNames ?? throw new ArgumentNullException(nameof(partNames));
    }

    public string? Name { get; }

    /// <summary>Raw <c>sit</c> token if present (e.g. ORBITING) — not validated against an enum.</summary>
    public string? Sit { get; }

    public OrbitalElements Orbit { get; }

    /// <summary>
    /// Type names from each PART child: prefer save key <c>name</c>, else craft-style <c>part</c>
    /// (stripped of trailing <c>_digits</c> when that pattern matches).
    /// </summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>
    /// Map to on-rails vessel. <c>REF</c> must match a body id with μ.
    /// Universal time = orbit <c>EPH</c> (epoch on the ORBIT node).
    /// </summary>
    public RailsVessel ToRailsVessel(IReadOnlyList<BodyRecord> bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        BodyRecord? found = null;
        foreach (var b in bodies)
        {
            if (b.Id == Orbit.BodyRefId)
            {
                found = b;
                break;
            }
        }

        if (found is null)
            throw new InvalidOperationException(
                $"ORBIT REF={Orbit.BodyRefId} not found in body catalogue.");
        if (found.Value.Mu <= 0)
            throw new InvalidOperationException($"Body {Orbit.BodyRefId} has non-positive μ.");

        return new RailsVessel(Orbit.BodyRefId, Orbit, Orbit.Epoch, Name);
    }

    /// <summary>Resolve against a single body (must match REF).</summary>
    public RailsVessel ToRailsVessel(BodyRecord body)
    {
        if (body.Id != Orbit.BodyRefId)
            throw new InvalidOperationException(
                $"Body id {body.Id} does not match ORBIT REF={Orbit.BodyRefId}.");
        return ToRailsVessel(new[] { body });
    }

    /// <summary>Write ORBIT child via <see cref="OrbitConfigMap"/> (round-trip helper).</summary>
    public Periapsis.Data.Config.ConfigNode ToOrbitNode() => OrbitConfigMap.ToNode(Orbit);
}
