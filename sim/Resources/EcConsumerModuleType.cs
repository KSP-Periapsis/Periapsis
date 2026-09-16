namespace Periapsis.Sim.Resources;

/// <summary>
/// Module type that consumes EC.
/// <see cref="ElectricalSystem.BuildConsumers"/> uses this.
/// </summary>
public enum EcConsumerModuleType
{
    /// <summary>
    /// <c>ModuleLight</c> — nav lights, spotlights, light strips. Each instance has a
    /// discrete <c>rate</c> (EC/sec) while on, plus <c>resourceAmount</c> per-activation
    /// (legacy KSP 1.x behaviour). Only the rate is modelled.
    /// </summary>
    Light
    // Future extensions: RCS, comms, instruments.
}
