namespace Periapsis.Sim.Resources;

/// <summary>
/// Resource type (docs/09 §1.6). Density is mass per resource unit (kg/unit in SI tests).
/// Density 0 does not contribute to vessel mass (electric-style).
/// </summary>
public readonly record struct ResourceDefinition(string Name, double Density)
{
    public static ResourceDefinition Create(string name, double density)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Resource name is required.", nameof(name));
        if (density < 0)
            throw new ArgumentOutOfRangeException(nameof(density), "Density must be ≥ 0.");
        return new ResourceDefinition(name.Trim(), density);
    }

    /// <summary>Electric charge — zero mass density (not a propellant by weight).</summary>
    public static ResourceDefinition ElectricCharge =>
        Create("ElectricCharge", density: 0.0);
}
