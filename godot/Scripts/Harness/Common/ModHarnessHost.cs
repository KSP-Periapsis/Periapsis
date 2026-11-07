// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1532 (ADR-019): what the Godot head gives the harness scenarios a mod head adds (<see cref="ModHeads"/>, <c>mods/&lt;ModName&gt;/Head/</c>): the session, a camera, screenshots and the drawn vessel read in engine-neutral terms.
/// </summary>
public sealed class ModHarnessHost : IModHarnessHost
{
    private readonly OrbitCamera? _camera;
    private readonly Action<string> _saveShot;

    public ModHarnessHost(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
    {
        Session = session;
        Vessel = new VesselView(vessel);
        _camera = camera;
        _saveShot = saveShot;
        OutDirectory = outDir;
    }

    public DemoFreePlaySession Session { get; }

    public string OutDirectory { get; }

    public double FixedStepSeconds => Harness.FixedStepSeconds;

    public IModVesselView Vessel { get; }

    public bool HasCamera => _camera is not null;

    public void SetFreeView(Vec3 position, Vec3 target, Vec3 up) => _camera?.SetFreeView(ToGodot(position), ToGodot(target), ToGodot(up));

    public void SaveShot(string path) => _saveShot(path);

    private static Vector3 ToGodot(Vec3 v) => new(v.X, v.Y, v.Z);

    private static Vec3 FromGodot(Vector3 v) => new(v.X, v.Y, v.Z);

    private sealed class VesselView : IModVesselView
    {
        private readonly VesselNodes _vessel;

        public VesselView(VesselNodes vessel) => _vessel = vessel;

        public Vec3 Up => FromGodot((_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized());

        public Vec3 PartPosition(int index) => FromGodot(_vessel.PartNodes[index].GlobalPosition);

        public Vec3 VesselDirection(Vec3 simDirection) => FromGodot(_vessel.Root.GlobalBasis * GodotFrames.Direction(simDirection));

        public IReadOnlyList<double> SpinAngles()
        {
            var angles = new List<double>();
            foreach (var spin in SpinsUnder(_vessel.Root))
                angles.AddRange(spin.Angles);
            return angles;
        }

        public int BlurredCopies()
        {
            var count = 0;
            foreach (var spin in SpinsUnder(_vessel.Root))
                count += spin.BlurredCount;
            return count;
        }

        public ModWheelSpinView? WheelSpin(int index)
        {
            if (_vessel.PartPoses.Count <= index || _vessel.PartPoses[index] is not { Spin: { } spin } poses)
                return null;
            var rotation = spin.Node.Transform.Basis.Orthonormalized().GetRotationQuaternion();
            return new ModWheelSpinView(new Quat(rotation.X, rotation.Y, rotation.Z, rotation.W), FromGodot(spin.Node.GlobalPosition),
                poses.Wheel?.RadiusMetres, poses.Wheel?.SpinScale);
        }

        private static IEnumerable<PartSpinNodes> SpinsUnder(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is PartSpinNodes spin)
                    yield return spin;
                foreach (var inner in SpinsUnder(child))
                    yield return inner;
            }
        }
    }
}
