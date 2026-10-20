// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>One kinematic servo part type (plan 432): its definition, the config values and the joint geometry read from its model.</summary>
public sealed class ServoPart
{
    public ServoPart(PartDefinition definition, RoboticServoSpec spec, RoboticJointGeometry geometry)
    {
        Definition = definition;
        Spec = spec;
        Geometry = geometry;
    }

    public PartDefinition Definition { get; }

    public RoboticServoSpec Spec { get; }

    public RoboticJointGeometry Geometry { get; }
}

/// <summary>
/// The hinges, pistons and rotation servos of a part catalogue that can be posed (plan 432, robotics step 4): those with a spec and the geometry of their model. Built once per session from the part catalogue and the
/// install's models (<see cref="PartModelData"/>); a catalogue without models (a test fixture without an install) is empty and no servo moves. Rotors are not here: their spin is robotics step 6.
/// </summary>
public sealed class ServoCatalogue
{
    /// <summary>A catalogue with no servo.</summary>
    public static readonly ServoCatalogue Empty = new(new Dictionary<string, PartDefinition>(StringComparer.Ordinal), null);

    private readonly Dictionary<string, ServoPart> _parts = new(StringComparer.Ordinal);

    /// <param name="definitions">The part definitions by part name.</param>
    /// <param name="geometry">The joint geometry by <see cref="PartDefinition.JoinKey"/>, or null.</param>
    public ServoCatalogue(IReadOnlyDictionary<string, PartDefinition> definitions, IReadOnlyDictionary<string, RoboticJointGeometry>? geometry)
    {
        Guard.ThrowIfNull(definitions);
        Definitions = definitions;
        if (geometry is null)
            return;
        foreach (var definition in definitions.Values)
        {
            if (definition.Robotics?.Servo is { IsPositionServo: true } spec && geometry.TryGetValue(definition.JoinKey, out var g))
                _parts[definition.JoinKey] = new ServoPart(definition, spec, g);
            // plan 458: the rotors and rotor engines, with the geometry of their model (the pivot and axis the blades turn about).
            else if (definition.Robotics?.Servo is { Kind: RoboticKind.Rotor } rotor && geometry.TryGetValue(definition.JoinKey, out var rg))
                _rotors[definition.JoinKey] = new ServoPart(definition, rotor, rg);
        }
    }

    private readonly Dictionary<string, ServoPart> _rotors = new(StringComparer.Ordinal);

    /// <summary>True when at least one rotor part type can spin (plan 458).</summary>
    public bool HasRotors => _rotors.Count > 0;

    /// <summary>The rotor or rotor-engine part type of <paramref name="partName"/>, or false for any other part (plan 458).</summary>
    public bool TryGetRotor(string? partName, out ServoPart part)
    {
        if (partName is not null && _rotors.TryGetValue(partName.Replace('.', '_'), out var found))
        {
            part = found;
            return true;
        }
        part = null!;
        return false;
    }

    /// <summary>True for a part name that is a rotor or rotor engine (plan 458).</summary>
    public bool IsRotor(string? partName) => TryGetRotor(partName, out _);

    /// <summary>The part definitions the catalogue was built from.</summary>
    public IReadOnlyDictionary<string, PartDefinition> Definitions { get; }

    /// <summary>True when at least one servo part type can be posed.</summary>
    public bool HasServos => _parts.Count > 0;

    /// <summary>The servo part type of <paramref name="partName"/>, or false for any other part.</summary>
    public bool TryGet(string? partName, out ServoPart part)
    {
        if (partName is not null && _parts.TryGetValue(partName.Replace('.', '_'), out var found))
        {
            part = found;
            return true;
        }
        part = null!;
        return false;
    }

    /// <summary>True for a part name that is a posable servo.</summary>
    public bool IsServo(string? partName) => TryGet(partName, out _);
}
