namespace Periapsis.Sim.Presentation;

/// <summary>
/// Player-facing flight view / speed frame. The original game's Surface / Orbit /
/// Target trio: it drives the craft camera now, and is the hook a navball will
/// read later for surface-relative, orbital, and target-relative velocity.
/// <see cref="Auto"/> keeps the periapsis / landed picker until the player locks
/// one of the three.
/// </summary>
public enum FlightViewMode
{
    /// <summary>Pick <see cref="Surface"/>, <see cref="Rover"/>, or <see cref="Orbit"/> from vessel state and periapsis vs space line.</summary>
    Auto = 0,

    /// <summary>Radial-out camera up; later, surface-relative speed on the navball.</summary>
    Surface = 1,

    /// <summary>Inertial camera up; later, orbital speed on the navball.</summary>
    Orbit = 2,

    /// <summary>Look along the craft nose; later, target-relative speed on the navball.</summary>
    Docking = 3,

    /// <summary>Rover-focused camera for wheeled, grounded vessels (plan 039c).</summary>
    Rover = 4,
}
