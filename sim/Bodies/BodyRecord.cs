namespace Periapsis.Sim.Bodies;

/// <summary>
/// Minimal celestial body input for patched-conic domain selection (docs/09 §1.2 schema subset).
/// Values are supplied by the caller; stock catalogue is not loaded here.
/// </summary>
/// <param name="Id">Stable integer id (maps save REF roles in a full product).</param>
/// <param name="Mu">Gravitational parameter μ = GM (m³/s²).</param>
/// <param name="SphereOfInfluenceRadius">R_SOI (m). Root may use a large sentinel.</param>
/// <param name="ParentId">Parent body id, or null for the system root.</param>
/// <param name="EquatorialRadius">
/// Optional spherical radius R (m) for altitude gates. Synthetic only when set; not stock.
/// </param>
/// <param name="Ephemeris">
/// Optional orbital elements defining this body's orbit around its parent (docs/09 §1.2).
/// When present, <see cref="BodyPropagator"/> computes live positions instead of static layout.
/// </param>
public readonly record struct BodyRecord(
    int Id,
    double Mu,
    double SphereOfInfluenceRadius,
    int? ParentId,
    double? EquatorialRadius = null,
    BodyEphemeris? Ephemeris = null);
