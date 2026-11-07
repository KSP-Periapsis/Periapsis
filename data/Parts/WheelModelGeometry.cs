// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1484: the numbers of a model's wheel collider that the wheel physics needs, in metres and the part's own frame: the radius, the suspension travel and the direction the suspension acts (<c>Down</c>, a unit
/// vector: the collider's own <c>-Y</c>, Unity's suspension direction, carried to the part frame). A mod that takes a wheel's numbers from its model reads them (<see cref="Modules.ModuleBehaviourDefinition"/> and
/// <see cref="Mods.IPeriapsisMod.ResolvePartModels"/>) and hands them to the definition with <see cref="PartDefinition.SetWheelModelGeometry"/>.
/// </summary>
public sealed record WheelModelGeometry(double Radius, double SuspensionDistance, double DownX = 0.0, double DownY = -1.0, double DownZ = 0.0);

/// <summary>
/// Plan 1531: the keys a stock wheel node carries when a mod's wheel is the same thing as a stock wheel whose numbers come from its model (the mod's definition writes them, <see cref="WheelPartData"/> reads them).
/// </summary>
public static class WheelModelKeys
{
    /// <summary>The name of the model's wheel collider object (the mod's reader finds it in the part's model).</summary>
    public const string ColliderName = "periapsisWheelCollider";

    /// <summary>Set: the radius and travel are the model's (<see cref="WheelModelGeometry"/>); the config values are placeholders until the model is read.</summary>
    public const string ModelGeometry = "periapsisModelGeometry";

    /// <summary>The roll is about the mesh's Z, not its X.</summary>
    public const string SpinAxisZ = "periapsisSpinAxisZ";

    /// <summary>The factor of the physical roll the mesh turns by.</summary>
    public const string SpinScale = "periapsisSpinScale";
}
