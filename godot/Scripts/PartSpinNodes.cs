// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1464: the rotors of a part (<c>WBIPropSpinner</c>, <see cref="ModuleBehaviourRegistry.PropSpinsOf"/>): each frame the named rotor transform of the part's model turns about its own axis while the part's engine runs
/// (<see cref="ModuleScalarIds.EngineRunning"/>, <see cref="ModuleScalarIds.EngineThrust"/>, written by the session), the blades are replaced by the blurred disc at high thrust and the disc turns. The turn is the
/// published rule (<see cref="PropSpinRules"/>): angular speed <c>rpm * 60</c> degrees a second, scaled by a spool that follows the engine with the spool time. The rotation is done in the model's own authored axes and
/// carried back through the import frame (<see cref="GodotFrames.ModelBasis"/>), as for the look constraints, so the reflection of the import does not reverse the spin.
/// </summary>
public sealed partial class PartSpinNodes : Node3D
{
    private sealed class Rotor
    {
        public required PropSpinSpec Spec;
        public required Node3D Node;
        public Basis RestRotation;
        public Vector3 RestScale;
        public Vector3 Origin;
        public List<Node3D> Blades = new();
        public Node3D? Blurred;
        /// <summary>Plan 1484: every transform of the blurred name (a Firespitter propeller with duplicated blades has one blur copy beside each blade); <see cref="Blurred"/> is the first.</summary>
        public List<Node3D> BlurredAll = new();
        public Basis BlurredRestRotation;
        public Vector3 BlurredRestScale;
        public Vector3 BlurredOrigin;
        public double Spool;
        public bool IsBlurred;
        public double Angle;
        public double BlurredAngle;
    }

    private readonly List<Rotor> _rotors = new();
    private System.Func<IReadOnlyDictionary<string, double>?>? _scalars;

    /// <summary>The rotors that found their transform (harness).</summary>
    public int Count => _rotors.Count;

    /// <summary>The accumulated turn in degrees of each rotor (harness).</summary>
    public IReadOnlyList<double> Angles
    {
        get
        {
            var list = new List<double>(_rotors.Count);
            foreach (var rotor in _rotors)
                list.Add(rotor.Angle);
            return list;
        }
    }

    /// <summary>How many rotors show their blurred disc now (harness).</summary>
    public int BlurredCount
    {
        get
        {
            var count = 0;
            foreach (var rotor in _rotors)
                if (rotor.IsBlurred)
                    count++;
            return count;
        }
    }

    /// <summary>Builds the rotors of <paramref name="definition"/> under <paramref name="clone"/> (the part's model root); null when it has none or none of its transforms exist. <paramref name="scalars"/> gives the part's module scalars each frame.</summary>
    public static PartSpinNodes? Capture(Node3D clone, PartDefinition definition, System.Func<IReadOnlyDictionary<string, double>?> scalars)
    {
        var specs = ModuleBehaviourRegistry.PropSpinsOf(definition);
        if (specs.Count == 0)
            return null;
        var node = new PartSpinNodes { Name = "PropSpinners", _scalars = scalars };
        foreach (var spec in specs)
        {
            var found = new List<Node3D>();
            PlumeNodes.CollectByName(clone, spec.Rotor, found);
            if (found.Count == 0)
                continue;
            var rotor = new Rotor { Spec = spec, Node = found[0] };
            Split(rotor.Node.Transform, out rotor.RestRotation, out rotor.RestScale, out rotor.Origin);
            foreach (var name in spec.Blades)
            {
                var blades = new List<Node3D>();
                PlumeNodes.CollectByName(clone, name, blades);
                rotor.Blades.AddRange(blades);
            }
            if (spec.Blurred is { } blurredName)
            {
                var blurred = new List<Node3D>();
                PlumeNodes.CollectByName(clone, blurredName, blurred);
                if (blurred.Count > 0)
                {
                    rotor.Blurred = blurred[0];
                    Split(rotor.Blurred.Transform, out rotor.BlurredRestRotation, out rotor.BlurredRestScale, out rotor.BlurredOrigin);
                    rotor.BlurredAll = blurred;
                    foreach (var copy in blurred)
                        copy.Visible = false;
                }
            }
            node._rotors.Add(rotor);
        }
        if (node._rotors.Count == 0)
        {
            node.Free();
            return null;
        }
        clone.AddChild(node);
        return node;
    }

    private static void Split(Transform3D transform, out Basis rotation, out Vector3 scale, out Vector3 origin)
    {
        scale = transform.Basis.Scale;
        rotation = transform.Basis.Orthonormalized();
        origin = transform.Origin;
    }

    public override void _Process(double delta) => Step(delta);

    /// <summary>Advances every rotor by <paramref name="delta"/> seconds from the part's scalars and writes the nodes.</summary>
    public void Step(double delta)
    {
        delta = System.Math.Clamp(delta, 0.0, 0.1);
        var scalars = _scalars?.Invoke();
        var running = scalars is not null && scalars.TryGetValue(ModuleScalarIds.EngineRunning, out var run) && run > 0.5;
        var thrust = scalars is not null && scalars.TryGetValue(ModuleScalarIds.EngineThrust, out var t) ? t : 0.0;
        double? rpm = scalars is not null && scalars.TryGetValue(ModuleScalarIds.EngineRpm, out var r) ? r : null; // plan 1484
        foreach (var rotor in _rotors)
        {
            if (!GodotObject.IsInstanceValid(rotor.Node))
                continue;
            var step = PropSpinRules.Next(rotor.Spec, new PropSpinRules.State(rotor.Spool, rotor.IsBlurred, rotor.Angle, rotor.BlurredAngle), running, thrust, delta, rpm);
            rotor.Spool = step.Spool;
            rotor.Angle = step.Angle;
            rotor.BlurredAngle = step.BlurredAngle;
            if (step.IsBlurred != rotor.IsBlurred)
            {
                rotor.IsBlurred = step.IsBlurred;
                foreach (var blade in rotor.Blades)
                    if (GodotObject.IsInstanceValid(blade))
                        blade.Visible = !rotor.IsBlurred;
                foreach (var disc in rotor.BlurredAll)
                    if (GodotObject.IsInstanceValid(disc))
                        disc.Visible = rotor.IsBlurred;
            }
            Write(rotor.Node, rotor.RestRotation, rotor.RestScale, rotor.Origin, rotor.Spec, rotor.Angle);
            if (!rotor.Spec.DuplicatedBlades && rotor.Blurred is { } blurred && GodotObject.IsInstanceValid(blurred))
                Write(blurred, rotor.BlurredRestRotation, rotor.BlurredRestScale, rotor.BlurredOrigin, rotor.Spec, rotor.BlurredAngle);
        }
    }

    // The node's local basis is its authored rotation turned about the authored axis (Unity's own-axis Rotate), carried through the import frame.
    private static void Write(Node3D node, Basis restRotation, Vector3 restScale, Vector3 origin, PropSpinSpec spec, double degrees)
    {
        var axis = new Vector3((float)spec.AxisX, (float)spec.AxisY, (float)spec.AxisZ);
        if (axis.LengthSquared() < 1e-12f)
            return;
        var f = GodotFrames.ModelBasis;
        var turn = f * new Basis(axis.Normalized(), Mathf.DegToRad((float)degrees)) * f.Inverse();
        node.Transform = new Transform3D(restRotation * turn * Basis.FromScale(restScale), origin);
    }
}
