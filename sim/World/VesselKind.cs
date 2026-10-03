namespace Periapsis.Sim.World;

/// <summary>Kind of vessel (plan 071a).</summary>
public enum VesselKind
{
    /// <summary>Crewed or uncrewed spacecraft.</summary>
    Craft,

    /// <summary>Individual on EVA with jetpack and propellant (plan 071b).</summary>
    Eva,

    /// <summary>Planted flag (plan 071b).</summary>
    Flag,
}
