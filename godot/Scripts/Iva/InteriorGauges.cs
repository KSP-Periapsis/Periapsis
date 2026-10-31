// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Config;
using Periapsis.Data.Interior;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// The moving gauges of a built room (plan 787): for each placed prop whose config has a <c>MODULE</c> this knows (<c>InternalNavBall</c>, <c>InternalVSI</c>, <c>InternalRadarAltitude</c>,
/// <c>InternalAltimeterThreeHands</c>, <c>InternalCompass</c>, <c>InternalAtmosphereDepth</c>, <c>InternalLeverThrottle</c>, <c>InternalIndicatorPanel</c>) the node the module names is found in the
/// prop's built model and driven from the vessel's HUD snapshot. Our own design: the readings, ranges and smoothing are in <see cref="IvaGaugeRules"/>. A prop's face is its model's +y (the thin axis
/// of the config's <c>proxy</c> box), x is to the right and z up the face, so a needle turns about +y.
/// <para>Cost: a gauge writes its node only when its angle moved by more than a hundredth of a degree; the owner (<see cref="IvaView"/>) builds the snapshot a few times a second and calls
/// <see cref="Update"/> every frame only to ease the needles. Nothing exists until the room is built and everything is freed with it.</para>
/// </summary>
public sealed class InteriorGauges
{
    private const double WriteEpsilonDegrees = 0.01;

    /// <summary>The prop's face normal (toward the viewer), model axis y, in Godot's frame.</summary>
    private static Vector3 FaceNormal => GodotFrames.ModelBasis * new Vector3(0f, 1f, 0f);

    private abstract class Gauge
    {
        public string Kind = "";
        public string Prop = "";
        public double Shown;

        /// <summary>Steps toward the reading of <paramref name="hud"/> by <paramref name="seconds"/>; true when a node was written.</summary>
        public abstract void Update(in FlightHudSnapshot hud, double seconds, bool snap);
    }

    /// <summary>A node turned about the prop's face normal, in the frame of the model the prop was built in.</summary>
    private sealed class Pivot
    {
        private readonly Node3D _node;
        private readonly Basis _rest;
        private readonly Basis _frameOfParent;
        private readonly Basis _frameOfParentInverse;
        private readonly Vector3 _axis;
        private double _written = double.NaN;

        public Pivot(Node3D node, Vector3 axis)
        {
            _node = node;
            _rest = node.Basis;
            _axis = axis.Normalized();
            // The frame of the prop's model: the chain of parent bases from the node up to the wrapper the room put the model in.
            var frame = Basis.Identity;
            for (var p = node.GetParent() as Node3D; p is not null && p.Name != "Model"; p = p.GetParent() as Node3D)
                frame = p.Basis * frame;
            _frameOfParent = frame;
            _frameOfParentInverse = frame.Inverse();
        }

        public Node3D Node => _node;

        public void Turn(double degrees)
        {
            if (!double.IsNaN(_written) && Math.Abs(degrees - _written) < WriteEpsilonDegrees)
                return;
            _written = degrees;
            Set(new Basis(_axis, (float)(degrees * Math.PI / 180.0)));
        }

        /// <summary>Turns the node by <paramref name="rotation"/> given in the model's frame, from its rest pose.</summary>
        public void Set(Basis rotation) => _node.Basis = _frameOfParentInverse * rotation * _frameOfParent * _rest;
    }

    private sealed class NeedleGauge : Gauge
    {
        public Pivot Pivot = null!;
        public IReadOnlyList<(double Angle, double Value)> Increments = Array.Empty<(double, double)>();
        public Func<FlightHudSnapshot, double> Reading = null!;
        public double Rate = IvaGaugeRules.NeedleRate;
        public double Sign = 1.0;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var target = IvaGaugeRules.NeedleAngle(Increments, Reading(hud));
            Shown = snap ? target : IvaGaugeRules.Follow(Shown, target, seconds, Rate);
            // Clockwise seen by the viewer, who is on the face-normal side: a right-handed turn about the normal is counter-clockwise from there.
            Pivot.Turn(-Sign * Shown);
        }
    }

    private sealed class HandGauge : Gauge
    {
        public Pivot Pivot = null!;
        public int Hand;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var (l, m, s) = IvaGaugeRules.AltimeterHands(hud.SeaLevelAltitudeMetres);
            var target = Hand == 0 ? l : Hand == 1 ? m : s;
            // A hand goes round, so it follows the short way; a stepping jump over the wrap is one turn, not a spin back.
            var delta = ((target - Shown + 540.0) % 360.0) - 180.0;
            Shown = snap ? target : Shown + delta * (1.0 - Math.Exp(-IvaGaugeRules.HandRate * seconds));
            Pivot.Turn(-Shown);
        }
    }

    private sealed class CompassGauge : Gauge
    {
        public Pivot Pivot = null!;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var target = IvaGaugeRules.CompassAngle(hud.HeadingDegrees);
            var delta = ((target - Shown + 540.0) % 360.0) - 180.0;
            Shown = snap ? target : Shown + delta * (1.0 - Math.Exp(-IvaGaugeRules.NeedleRate * seconds));
            Pivot.Turn(-Shown);
        }
    }

    private sealed class SlideGauge : Gauge
    {
        public Node3D Node = null!;
        public Vector3 Min, Max;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var target = IvaGaugeRules.AtmosphereDepth(hud.SeaLevelAltitudeMetres);
            Shown = snap ? target : IvaGaugeRules.Follow(Shown, target, seconds, IvaGaugeRules.NeedleRate);
            var position = GodotFrames.ModelBasis * Min.Lerp(Max, (float)Shown);
            if ((Node.Position - position).LengthSquared() > 1e-12f)
                Node.Position = position;
        }
    }

    /// <summary>The throttle lever: swings through <see cref="SweepDegrees"/> about the face's right axis (model x) from the throttle fully back to fully forward.</summary>
    private sealed class LeverGauge : Gauge
    {
        public const double SweepDegrees = 50.0;
        public Pivot Pivot = null!;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var target = Math.Clamp(hud.Throttle, 0.0, 1.0) * SweepDegrees;
            Shown = snap ? target : IvaGaugeRules.Follow(Shown, target, seconds, IvaGaugeRules.NeedleRate);
            Pivot.Set(new Basis((GodotFrames.ModelBasis * new Vector3(1f, 0f, 0f)).Normalized(), (float)(Shown * Math.PI / 180.0)));
        }
    }

    private sealed class NavballGauge : Gauge
    {
        public Node3D Sphere = null!;
        public Pivot Pivot = null!;
        public Basis DisplayToModel;
        private Basis _last = Basis.Identity;
        private bool _written;
        private NavballPose.NavballOrientation _orientation = new(new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            if (NavballPose.TryOrientation(hud.VesselForwardInFrame, hud.VesselUpInFrame, out var orientation))
                _orientation = orientation;
            var ball = new Basis(new Vector3((float)_orientation.RowX.X, (float)_orientation.RowX.Y, (float)_orientation.RowX.Z),
                new Vector3((float)_orientation.RowY.X, (float)_orientation.RowY.Y, (float)_orientation.RowY.Z),
                new Vector3((float)_orientation.RowZ.X, (float)_orientation.RowZ.Y, (float)_orientation.RowZ.Z)).Transposed();
            // The ball's display-frame turn, carried into the prop's model frame (a rotation conjugated by a rotation: the display's right, up and toward-viewer are the prop's x, z and y).
            if (!snap && _written && ball.IsEqualApprox(_last))
                return;
            _written = true;
            _last = ball;
            Pivot.Set(DisplayToModel * ball * DisplayToModel.Inverse());
        }
    }

    private sealed class IndicatorGauge : Gauge
    {
        public readonly List<(MeshInstance3D Mesh, StandardMaterial3D Material)> Lamps = new();
        public string Key = "";
        public Color On, Off;
        public bool Lit;
        public bool Written;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var lit = IvaGaugeRules.IndicatorOn(Key, hud);
            if (Written && lit == Lit)
                return;
            Written = true;
            Lit = lit;
            Shown = lit ? 1.0 : 0.0;
            foreach (var (_, material) in Lamps)
            {
                material.AlbedoColor = lit ? On : Off;
                material.EmissionEnabled = lit;
                material.Emission = On;
            }
        }
    }

    private readonly List<Gauge> _gauges = new();

    /// <summary>Modules whose nodes were not found, with what the prop holds (harness).</summary>
    public List<string> Missed { get; } = new();

    /// <summary>How many gauges are bound.</summary>
    public int Count => _gauges.Count;

    /// <summary>Gauges by kind (harness).</summary>
    public IEnumerable<(string Kind, string Prop, double Shown)> Rows
    {
        get
        {
            foreach (var g in _gauges)
                yield return (g.Kind, g.Prop, g.Shown);
        }
    }

    /// <summary>The nodes of the needles, hands, balls and levers, by kind (harness): the node's local basis can be compared before and after.</summary>
    public IEnumerable<(string Kind, Node3D Node)> MovingNodes
    {
        get
        {
            foreach (var g in _gauges)
            {
                switch (g)
                {
                    case NeedleGauge n: yield return (g.Kind, n.Pivot.Node); break;
                    case HandGauge h: yield return (g.Kind, h.Pivot.Node); break;
                    case CompassGauge c: yield return (g.Kind, c.Pivot.Node); break;
                    case SlideGauge s: yield return (g.Kind, s.Node); break;
                    case LeverGauge l: yield return (g.Kind, l.Pivot.Node); break;
                    case NavballGauge b: yield return (g.Kind, b.Pivot.Node); break;
                }
            }
        }
    }

    /// <summary>Lit lamps and lamps in all (harness).</summary>
    public (int Lit, int Total) Lamps
    {
        get
        {
            var lit = 0;
            var total = 0;
            foreach (var g in _gauges)
            {
                if (g is IndicatorGauge i)
                {
                    total++;
                    if (i.Lit)
                        lit++;
                }
            }
            return (lit, total);
        }
    }

    /// <summary>Binds the gauges of <paramref name="prop"/>'s modules to the nodes of the placed prop <paramref name="holder"/>.</summary>
    public void Bind(Node3D holder, InternalPropDefinition prop)
    {
        foreach (var module in prop.Modules)
        {
            var kind = InternalPropDefinition.Value(module, "name") ?? "";
            switch (kind)
            {
                case "InternalVSI":
                    BindNeedle(holder, prop, module, kind, "indicatorName", g => g.VerticalSpeedMetresPerSecond, 1.0);
                    break;
                case "InternalRadarAltitude":
                    BindNeedle(holder, prop, module, kind, "indicatorName", g => Math.Max(0.0, g.RadarAltitudeMetres), 1.0);
                    break;
                case "InternalAltimeterThreeHands":
                    for (var hand = 0; hand < 3; hand++)
                    {
                        if (NodeOf(holder, module, hand == 0 ? "hand100Name" : hand == 1 ? "hand1000Name" : "hand10000Name") is { } node)
                            _gauges.Add(new HandGauge { Kind = kind + hand, Prop = prop.Name, Pivot = new Pivot(node, FaceNormal), Hand = hand });
                    }
                    break;
                case "InternalCompass":
                    if (NodeOf(holder, module, "indicatorName") is { } tumbler)
                        _gauges.Add(new CompassGauge { Kind = kind, Prop = prop.Name, Pivot = new Pivot(tumbler, FaceNormal) });
                    break;
                case "InternalAtmosphereDepth":
                    if (NodeOf(holder, module, "indicatorName") is { } arrow)
                        _gauges.Add(new SlideGauge { Kind = kind, Prop = prop.Name, Node = arrow, Min = Vector(module, "min"), Max = Vector(module, "max") });
                    break;
                case "InternalLeverThrottle":
                    if (InteriorNodes.FindModelNode(holder, "throttleLever") is { } lever)
                        _gauges.Add(new LeverGauge { Kind = kind, Prop = prop.Name, Pivot = new Pivot(lever, FaceNormal) });
                    else
                        Missed.Add(prop.Name + ": no throttleLever node");
                    break;
                case "InternalNavBall":
                    if (NodeOf(holder, module, "navBallName") is { } sphere)
                    {
                        // Display right, up and toward-viewer are the prop's model x, z and y (a rotation: the model map reflects, and the order x, z, y reflects once more).
                        var f = GodotFrames.ModelBasis;
                        var map = new Basis(f * new Vector3(1f, 0f, 0f), f * new Vector3(0f, 0f, 1f), f * new Vector3(0f, 1f, 0f));
                        _gauges.Add(new NavballGauge { Kind = kind, Prop = prop.Name, Sphere = sphere, Pivot = new Pivot(sphere, FaceNormal), DisplayToModel = map });
                    }
                    break;
                case "InternalIndicatorPanel":
                    BindIndicators(holder, prop, module);
                    break;
            }
        }
    }

    private void BindNeedle(Node3D holder, InternalPropDefinition prop, ConfigNode module, string kind, string key, Func<FlightHudSnapshot, double> reading, double sign)
    {
        if (NodeOf(holder, module, key) is not { } node)
            return;
        var increments = InternalPropDefinition.Increments(module);
        if (increments.Count == 0)
            return;
        _gauges.Add(new NeedleGauge { Kind = kind, Prop = prop.Name, Pivot = new Pivot(node, FaceNormal), Increments = increments, Reading = reading, Sign = sign });
    }

    private void BindIndicators(Node3D holder, InternalPropDefinition prop, ConfigNode module)
    {
        foreach (var group in module.Nodes)
        {
            if (group.Name != "indicators")
                continue;
            foreach (var indicator in group.Nodes)
            {
                var name = InternalPropDefinition.Value(indicator, "name");
                var key = InternalPropDefinition.Value(indicator, "value");
                if (name is null || key is null || InteriorNodes.FindModelNode(holder, name) is not { } node)
                    continue;
                var gauge = new IndicatorGauge
                {
                    Kind = "InternalIndicatorPanel",
                    Prop = prop.Name,
                    Key = key,
                    On = Colour(InternalPropDefinition.Value(indicator, "colorOn"), new Color(0f, 1f, 0.23f)),
                    Off = Colour(InternalPropDefinition.Value(indicator, "colorOff"), new Color(0f, 0f, 0f)),
                };
                // Each placed prop gets its own materials: the template's are shared by every copy.
                foreach (var found in LampMeshes(node))
                {
                    var source = found.Mesh?.SurfaceGetMaterial(0) as StandardMaterial3D;
                    var material = source is not null ? (StandardMaterial3D)source.Duplicate() : new StandardMaterial3D();
                    material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                    found.MaterialOverride = material;
                    gauge.Lamps.Add((found, material));
                }
                if (gauge.Lamps.Count > 0)
                    _gauges.Add(gauge);
            }
        }
    }

    private static IEnumerable<MeshInstance3D> LampMeshes(Node3D node)
    {
        if (node is MeshInstance3D self)
            yield return self;
        foreach (var child in node.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is MeshInstance3D mesh)
                yield return mesh;
        }
    }

    private static Node3D? NodeOf(Node3D holder, ConfigNode module, string key) =>
        InternalPropDefinition.Value(module, key) is { Length: > 0 } name ? InteriorNodes.FindModelNode(holder, name) : null;

    private static Vector3 Vector(ConfigNode module, string key)
    {
        var v = InternalPropDefinition.Numbers(module, key, 3, 0f);
        return new Vector3(v[0], v[1], v[2]);
    }

    private static Color Colour(string? text, Color fallback)
    {
        var v = InternalPropDefinition.Numbers(text, 3, float.NaN);
        return float.IsNaN(v[0]) || float.IsNaN(v[1]) || float.IsNaN(v[2]) ? fallback : new Color(v[0], v[1], v[2]);
    }

    /// <summary>Eases every gauge toward <paramref name="hud"/> by <paramref name="seconds"/> (<paramref name="snap"/>: jump, for the first reading).</summary>
    public void Update(in FlightHudSnapshot hud, double seconds, bool snap)
    {
        foreach (var gauge in _gauges)
            gauge.Update(hud, seconds, snap);
    }
}
