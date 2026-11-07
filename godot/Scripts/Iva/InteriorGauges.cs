// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Config;
using Periapsis.Data.Interior;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.GodotHead.Ui;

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
        private NavReferenceFrame? _lastFrame;

        /// <summary>Plan 1536: the symbols that stand where the prop's own marker quads sit at rest, one per marker, children of <see cref="MarkerRoot"/> (the ball's centre, in the prop model's frame).</summary>
        public readonly List<(IvaNavballRules.Marker Marker, Sprite3D Sprite)> Markers = new();
        public Node3D? MarkerRoot;
        public double Radius;

        /// <summary>Plan 1536: the ball is drawn by the flight navball's shader; the node is turned so its mesh axes meet the shader's (<see cref="ToFlight"/>).</summary>
        public bool Sharp;
        public ShaderMaterial? SharpMaterial;
        public Basis ToFlight;
        public Basis FrameOfParentInverse;
        public Vector3 RestScale = Vector3.One;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            if (NavballPose.TryOrientation(hud.VesselForwardInFrame, hud.VesselUpInFrame, out var orientation))
                _orientation = orientation;
            var ball = new Basis(new Vector3((float)_orientation.RowX.X, (float)_orientation.RowX.Y, (float)_orientation.RowX.Z),
                new Vector3((float)_orientation.RowY.X, (float)_orientation.RowY.Y, (float)_orientation.RowY.Z),
                new Vector3((float)_orientation.RowZ.X, (float)_orientation.RowZ.Y, (float)_orientation.RowZ.Z)).Transposed();
            // The markers follow the direction they stand for, not only the attitude: a craft that holds still while its velocity turns moves prograde.
            var frame = hud.NavReference;
            var frameMoved = _lastFrame is not { } last || !last.Equals(frame);
            if (!snap && _written && !frameMoved && ball.IsEqualApprox(_last))
                return;
            _written = true;
            _last = ball;
            _lastFrame = frame;
            // The ball's display-frame turn, carried into the prop's model frame (a rotation conjugated by a rotation: the display's right, up and toward-viewer are the prop's x, z and y).
            if (Sharp)
                Sphere.Basis = FrameOfParentInverse * (DisplayToModel * ball * ToFlight) * Basis.FromScale(RestScale);
            else
                Pivot.Set(DisplayToModel * ball * DisplayToModel.Inverse());
            PlaceMarkers(frame);
        }

        /// <summary>
        /// Harness (plan 1536), read from the nodes' global transforms, in sharp mode: the angle between the ball's point under the viewer (the mesh point whose flight-ball direction is the craft's nose)
        /// and the prop's face normal, and the largest angle between a shown marker's direction from the ball's centre and the mesh point its frame direction names. Both are 0 when the chain of
        /// frames from the mesh to the room is right. Null with no markers or a ball not in the tree.
        /// </summary>
        public (double PoseDegrees, double MarkerDegrees, int Checked)? Measure()
        {
            if (!Sharp || MarkerRoot is null || !GodotObject.IsInstanceValid(Sphere) || !Sphere.IsInsideTree() || !MarkerRoot.IsInsideTree() || _lastFrame is not { } frame)
                return null;
            var model = (Node3D)MarkerRoot.GetParent();
            var toMesh = ToFlight.Inverse();
            var nose = new Vector3((float)_orientation.RowZ.X, (float)_orientation.RowZ.Y, (float)_orientation.RowZ.Z);
            var seen = (Sphere.GlobalBasis * (toMesh * nose)).Normalized();
            var expected = (model.GlobalBasis * (DisplayToModel * new Vector3(0, 0, 1))).Normalized();
            var pose = Mathf.RadToDeg(seen.AngleTo(expected));
            var worst = 0.0;
            var count = 0;
            foreach (var place in IvaNavballRules.Place(_orientation, frame))
            {
                if (!place.Shown)
                    continue;
                var sprite = Markers.First(m => m.Marker == place.Marker).Sprite;
                var world = IvaNavballRules.DirectionOf(frame, place.Marker) ?? new Vec3(0, 0, 1);
                var local = NavReference.ToFrameLocal(world, frame.Right, frame.Up, frame.Forward);
                var mesh = toMesh * new Vector3((float)local.X, (float)local.Y, (float)local.Z);
                var onBall = (Sphere.GlobalBasis * mesh).Normalized();
                var drawn = (sprite.GlobalPosition - MarkerRoot.GlobalPosition).Normalized();
                worst = Math.Max(worst, Mathf.RadToDeg(onBall.AngleTo(drawn)));
                count++;
            }
            return (pose, worst, count);
        }

        /// <summary>Forgets what was written, so the next update poses the ball and the markers again (the ball's look changed).</summary>
        public void Invalidate()
        {
            _written = false;
            _lastFrame = null;
        }

        private void PlaceMarkers(NavReferenceFrame frame)
        {
            if (Markers.Count == 0 || MarkerRoot is null)
                return;
            var places = IvaNavballRules.Place(_orientation, frame);
            foreach (var place in places)
            {
                foreach (var (marker, sprite) in Markers)
                {
                    if (marker != place.Marker)
                        continue;
                    if (sprite.Visible != place.Shown)
                        sprite.Visible = place.Shown;
                    if (!place.Shown)
                        break;
                    var direction = DisplayToModel * new Vector3((float)place.Display.X, (float)place.Display.Y, (float)place.Display.Z);
                    var position = direction * (float)(Radius * (1.0 + IvaNavballRules.MarkerLiftOfRadius));
                    if ((sprite.Position - position).LengthSquared() > 1e-14f)
                        sprite.Position = position;
                    break;
                }
            }
        }
    }

    /// <summary>Plan 1110: an axis indicator's bar, slid along the config's <c>min</c> to <c>max</c> by the commanded rate of its axis.</summary>
    private sealed class AxisGauge : Gauge
    {
        public Node3D Node = null!;
        public Vector3 Min, Max;
        public InteriorGauges Owner = null!;
        public Func<FlightControls, double> Command = null!;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            var target = IvaGaugeRules.AxisFraction(Command(Owner._controls));
            Shown = snap ? target : IvaGaugeRules.Follow(Shown, target, seconds, IvaGaugeRules.NeedleRate);
            var position = GodotFrames.ModelBasis * Min.Lerp(Max, (float)((Shown + 1.0) * 0.5));
            if ((Node.Position - position).LengthSquared() > 1e-12f)
                Node.Position = position;
        }
    }

    /// <summary>Plan 1110: the speed panel; its line is a <see cref="Label3D"/> over the panel's green quad, rewritten only when the text changes.</summary>
    private sealed class SpeedGauge : Gauge
    {
        public Label3D Label = null!;
        public IvaGaugeRules.SpeedMode Mode;
        public string Text = "";
        public FlightHudSnapshot LastHud;

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
            LastHud = hud;
            var text = IvaGaugeRules.SpeedText(Mode, hud);
            Shown = IvaGaugeRules.SpeedOf(Mode, hud);
            if (text == Text)
                return;
            Text = text;
            Label.Text = text;
        }
    }

    /// <summary>Plan 1110: a button the player presses with the mouse; the lamp lights while it is on (<c>InternalButtonLight</c>, off at the start).</summary>
    private sealed class ButtonGauge : Gauge
    {
        public readonly List<StandardMaterial3D> Materials = new();
        public Color On, Off;
        public bool Lit;

        public void Set(bool lit)
        {
            Lit = lit;
            Shown = lit ? 1.0 : 0.0;
            foreach (var material in Materials)
            {
                material.AlbedoColor = lit ? On : Off;
                material.EmissionEnabled = lit;
                material.Emission = On;
            }
        }

        public override void Update(in FlightHudSnapshot hud, double seconds, bool snap)
        {
        }
    }

    /// <summary>What a press on a prop's node does: the node's meshes are the target.</summary>
    private sealed class Clickable
    {
        public Node3D Node = null!;
        public Action Press = null!;
        public string Kind = "";
    }

    private FlightControls _controls;
    private readonly List<Clickable> _clickables = new();

    /// <summary>How many nodes answer a mouse press (harness).</summary>
    public int ClickableCount => _clickables.Count;

    /// <summary>The button lamps lit and in all (harness).</summary>
    public (int Lit, int Total) Buttons
    {
        get
        {
            var lit = 0;
            var total = 0;
            foreach (var g in _gauges)
            {
                if (g is ButtonGauge b)
                {
                    total++;
                    if (b.Lit)
                        lit++;
                }
            }
            return (lit, total);
        }
    }

    /// <summary>The world centre of each clickable's meshes, with its kind (harness: a press is aimed at it).</summary>
    public IEnumerable<(string Kind, Vector3 Centre)> ClickableCentres
    {
        get
        {
            foreach (var clickable in _clickables)
            {
                if (!GodotObject.IsInstanceValid(clickable.Node) || !clickable.Node.IsInsideTree())
                    continue;
                var sum = Vector3.Zero;
                var count = 0;
                foreach (var mesh in LampMeshes(clickable.Node))
                {
                    if (mesh.Mesh is not { } shape)
                        continue;
                    sum += mesh.GlobalTransform * (shape.GetAabb().Position + shape.GetAabb().Size * 0.5f);
                    count++;
                }
                if (count > 0)
                    yield return (clickable.Kind, sum / count);
            }
        }
    }

    /// <summary>The text of the speed panels, one per panel (harness).</summary>
    public IEnumerable<string> SpeedTexts
    {
        get
        {
            foreach (var g in _gauges)
            {
                if (g is SpeedGauge s)
                    yield return s.Text;
            }
        }
    }

    /// <summary>The clickable whose meshes the ray (<paramref name="origin"/>, unit <paramref name="direction"/>, world space) hits first, as a kind, or null; with <paramref name="press"/> it is pressed.</summary>
    public string? PickClickable(Vector3 origin, Vector3 direction, bool press)
    {
        Clickable? best = null;
        var bestDistance = double.MaxValue;
        foreach (var clickable in _clickables)
        {
            if (!GodotObject.IsInstanceValid(clickable.Node) || !clickable.Node.IsInsideTree())
                continue;
            if (HitDistance(clickable.Node, origin, direction) is { } d && d < bestDistance)
            {
                bestDistance = d;
                best = clickable;
            }
        }
        if (best is null)
            return null;
        if (press)
            best.Press();
        return best.Kind;
    }

    /// <summary>The distance along the ray at which it enters <paramref name="box"/> (0 when it starts inside), or null when it misses (slab test).</summary>
    private static double? RayEntersBox(Aabb box, Vector3 origin, Vector3 direction)
    {
        double near = 0.0, far = double.MaxValue;
        var low = box.Position;
        var high = box.Position + box.Size;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = origin[axis];
            var d = direction[axis];
            if (Math.Abs(d) < 1e-12)
            {
                if (o < low[axis] || o > high[axis])
                    return null;
                continue;
            }
            var t0 = (low[axis] - o) / d;
            var t1 = (high[axis] - o) / d;
            if (t0 > t1)
                (t0, t1) = (t1, t0);
            near = Math.Max(near, t0);
            far = Math.Min(far, t1);
            if (near > far)
                return null;
        }
        return near;
    }

    private static double? HitDistance(Node3D node, Vector3 origin, Vector3 direction)
    {
        double? best = null;
        foreach (var mesh in LampMeshes(node))
        {
            if (mesh.Mesh is not { } shape)
                continue;
            var toLocal = mesh.GlobalTransform.AffineInverse();
            var localOrigin = toLocal * origin;
            var localDirection = (toLocal.Basis * direction).Normalized();
            if (RayEntersBox(shape.GetAabb().Grow(0.002), localOrigin, localDirection) is { } t)
            {
                var distance = (mesh.GlobalTransform * (localOrigin + localDirection * t) - origin).Length();
                if (best is null || distance < best)
                    best = distance;
            }
        }
        return best;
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
                    case AxisGauge a: yield return (g.Kind, a.Node); break;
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
                        var ball = new NavballGauge { Kind = kind, Prop = prop.Name, Sphere = sphere, Pivot = new Pivot(sphere, FaceNormal), DisplayToModel = map };
                        BindNavballMarkers(holder, module, ball);
                        _gauges.Add(ball);
                    }
                    break;
                case "InternalIndicatorPanel":
                    BindIndicators(holder, prop, module);
                    break;
                case "InternalAxisIndicatorPitch":
                    BindAxis(holder, prop, module, kind, c => c.PitchRate);
                    break;
                case "InternalAxisIndicatorYaw":
                    BindAxis(holder, prop, module, kind, c => c.YawRate);
                    break;
                case "InternalAxisIndicatorRoll":
                    BindAxis(holder, prop, module, kind, c => c.RollRate);
                    break;
                case "InternalSpeed":
                    BindSpeed(holder, prop, kind);
                    break;
                case "InternalButtonLight":
                    BindButton(holder, prop, module, kind);
                    break;
            }
        }
    }

    /// <summary>The module's keys that name a marker quad (the install's navball props stack all of them, and two the config does not name, at one rest spot).</summary>
    private static readonly string[] MarkerNodeKeys =
    {
        "progradeVectorName", "retrogradeVectorName", "progradeWaypointName", "retrogradeWaypointName", "normalVectorName", "antiNormalVectorName",
        "radialInVectorName", "radialOutVectorName", "maneuverArrowName", "navWaypointVectorName",
    };

    private static readonly string[] MarkerNodesUnnamed = { "progradeDeltaV", "retrogradeDeltaV" };

    /// <summary>
    /// Plan 1536: the prop's marker quads sit at one spot on the ball and the one with no image drew a plain white square over the rest. They are hidden, and the flight navball's symbols
    /// (<see cref="NavballSymbols"/>, the same shapes and tints) are placed on the ball by <see cref="IvaNavballRules"/>. The symbols hang from a node at the ball's centre in the prop model's frame.
    /// </summary>
    private void BindNavballMarkers(Node3D holder, ConfigNode module, NavballGauge ball)
    {
        foreach (var key in MarkerNodeKeys)
        {
            if (NodeOf(holder, module, key) is { } quad)
                quad.Visible = false;
        }
        foreach (var name in MarkerNodesUnnamed)
        {
            if (InteriorNodes.FindModelNode(holder, name) is { } quad)
                quad.Visible = false;
        }
        Node3D? model = null;
        for (Node? p = ball.Sphere; p is not null; p = p.GetParent())
        {
            if (p.Name == "Model" && p is Node3D wrapper)
            {
                model = wrapper;
                break;
            }
        }
        var mesh = LampMeshes(ball.Sphere).FirstOrDefault(m => m.Mesh is not null);
        if (model is null || mesh?.Mesh is not { } shape)
            return;
        var relative = RelativeTo(ball.Sphere, model);
        ball.Radius = shape.GetAabb().Size.X * 0.5 * relative.Basis.X.Length();
        ball.MarkerRoot = new Node3D { Name = "NavMarkers", Position = relative.Origin };
        model.AddChild(ball.MarkerRoot);
        var side = IvaNavballRules.MarkerSideOfRadius * ball.Radius;
        foreach (var marker in IvaNavballRules.All)
        {
            var sprite = new Sprite3D
            {
                Name = marker.ToString(),
                Texture = NavballSymbols.Get(SymbolOf(marker)),
                Shaded = false,
                DoubleSided = true,
                PixelSize = (float)(side / NavballSymbols.TextureSize),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Visible = false,
                Basis = ball.DisplayToModel,
            };
            ball.MarkerRoot.AddChild(sprite);
            ball.Markers.Add((marker, sprite));
        }
        // The mesh's own axes to the flight ball's (mesh vertex (x, y, z) of the file sits at (-x, z, -y) there): the shader reads a direction in the flight ball's axes.
        var meshMap = new Basis(GodotFrames.ModelPoint(new Vector3(1, 0, 0)), GodotFrames.ModelPoint(new Vector3(0, 1, 0)), GodotFrames.ModelPoint(new Vector3(0, 0, 1)));
        var flightMap = new Basis(new Vector3(-1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0));
        ball.ToFlight = flightMap * meshMap.Inverse();
        ball.RestScale = new Vector3(0.998f, 0.998f, 0.998f);
        var frame = Basis.Identity;
        for (var p = ball.Sphere.GetParent() as Node3D; p is not null && p.Name != "Model"; p = p.GetParent() as Node3D)
            frame = p.Basis * frame;
        ball.FrameOfParentInverse = frame.Inverse();
    }

    private static NavballSymbols.Symbol SymbolOf(IvaNavballRules.Marker marker) => marker switch
    {
        IvaNavballRules.Marker.Prograde => NavballSymbols.Symbol.Prograde,
        IvaNavballRules.Marker.Retrograde => NavballSymbols.Symbol.Retrograde,
        IvaNavballRules.Marker.Normal => NavballSymbols.Symbol.Normal,
        IvaNavballRules.Marker.AntiNormal => NavballSymbols.Symbol.AntiNormal,
        IvaNavballRules.Marker.RadialOut => NavballSymbols.Symbol.RadialOut,
        IvaNavballRules.Marker.RadialIn => NavballSymbols.Symbol.RadialIn,
        IvaNavballRules.Marker.Target => NavballSymbols.Symbol.Target,
        IvaNavballRules.Marker.AntiTarget => NavballSymbols.Symbol.AntiTarget,
        _ => NavballSymbols.Symbol.Manoeuvre,
    };

    /// <summary>
    /// Plan 1536: the room's balls wear the flight navball's procedural face (<paramref name="assets"/>' palette and glyph field) when <paramref name="sharp"/>, else the install's map as the model
    /// has it. Called every frame by the view; it does nothing once the answer is applied (the glyph field is drawn by a worker, so the first frames may still show the install's map).
    /// </summary>
    public void SetNavballLook(NavballAssets? assets, bool sharp)
    {
        foreach (var gauge in _gauges)
        {
            if (gauge is not NavballGauge ball || ball.Sharp == sharp || ball.Markers.Count == 0)
                continue;
            if (sharp)
            {
                if (assets?.Sharp.TryGetTexture() is not { } glyphs)
                    continue;
                ball.SharpMaterial = NavballShader.CreateMaterial(glyphs, assets.Sharp.Palette, ball.ToFlight);
                foreach (var mesh in LampMeshes(ball.Sphere))
                    mesh.MaterialOverride = ball.SharpMaterial;
                ball.Sharp = true;
            }
            else
            {
                foreach (var mesh in LampMeshes(ball.Sphere))
                    mesh.MaterialOverride = null;
                ball.Sharp = false;
                ball.SharpMaterial = null;
            }
            ball.Invalidate();
        }
    }

    /// <summary>True when every navball of the room wears the flight ball's procedural face (harness).</summary>
    public bool NavballsSharp
    {
        get
        {
            var any = false;
            foreach (var g in _gauges)
            {
                if (g is NavballGauge b)
                {
                    any = true;
                    if (!b.Sharp)
                        return false;
                }
            }
            return any;
        }
    }

    /// <summary>Harness: each navball's measured pose and marker errors (see <c>NavballGauge.Measure</c>).</summary>
    public IEnumerable<(double PoseDegrees, double MarkerDegrees, int Checked)> NavballMeasures
    {
        get
        {
            foreach (var g in _gauges)
            {
                if (g is NavballGauge b && b.Measure() is { } m)
                    yield return m;
            }
        }
    }

    /// <summary>The navball markers drawn now and the markers in all (harness).</summary>
    public (int Shown, int Total) NavballMarkers
    {
        get
        {
            var shown = 0;
            var total = 0;
            foreach (var g in _gauges)
            {
                if (g is not NavballGauge b)
                    continue;
                foreach (var (_, sprite) in b.Markers)
                {
                    total++;
                    if (sprite.Visible)
                        shown++;
                }
            }
            return (shown, total);
        }
    }

    /// <summary>The prop quads of the navball markers still drawn (harness: 0 once they are replaced).</summary>
    public int PropMarkerQuadsVisible(Node3D holder)
    {
        var count = 0;
        foreach (var name in MarkerNodesUnnamed.Concat(new[] { "progradeVector", "retrogradeVector", "progradeWaypoint", "retrogradeWaypoint", "NormalVector", "antiNormalVector", "RadialInVector", "RadialOutVector", "NavWaypointVector", "ManeuverArrow" }))
        {
            if (InteriorNodes.FindModelNode(holder, name) is { } quad && quad.Visible)
                count++;
        }
        return count;
    }

    private void BindAxis(Node3D holder, InternalPropDefinition prop, ConfigNode module, string kind, Func<FlightControls, double> command)
    {
        if (NodeOf(holder, module, "indicatorName") is not { } bar)
        {
            Missed.Add(prop.Name + ": no indicator node");
            return;
        }
        _gauges.Add(new AxisGauge { Kind = kind, Prop = prop.Name, Node = bar, Min = Vector(module, "min"), Max = Vector(module, "max"), Owner = this, Command = command });
    }

    /// <summary>The transform of <paramref name="node"/> in the frame of <paramref name="ancestor"/> (a chain of local transforms; the nodes need not be in the tree).</summary>
    private static Transform3D RelativeTo(Node3D node, Node3D ancestor)
    {
        var result = Transform3D.Identity;
        for (Node? n = node; n is not null && n != ancestor; n = n.GetParent())
        {
            if (n is Node3D n3)
                result = n3.Transform * result;
        }
        return result;
    }

    private void BindSpeed(Node3D holder, InternalPropDefinition prop, string kind)
    {
        // The config names no node; the model's own <c>textLabel</c> is an empty transform, so the text goes over the green quad (<c>ledPanel</c>).
        if ((InteriorNodes.FindModelNode(holder, "ledPanel") ?? InteriorNodes.FindModelNode(holder, "textLabel")) is not { } face || holder.GetChildCount() == 0 || holder.GetChild(0) is not Node3D template)
        {
            Missed.Add(prop.Name + ": no ledPanel node");
            return;
        }
        // The quad's corners in the template's frame, projected on the display's right and up (the prop's model x and z; the map is a rotation, as for the ball).
        var f = GodotFrames.ModelBasis;
        // This quad's text reads upside down on the navball's map, so right and up are the reverse (a half turn about the normal).
        var map = new Basis(f * new Vector3(-1f, 0f, 0f), f * new Vector3(0f, 0f, -1f), f * new Vector3(0f, 1f, 0f));
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue, depth = 0.0;
        var any = false;
        foreach (var mesh in LampMeshes(face))
        {
            if (mesh.Mesh is not { } shape)
                continue;
            var toTemplate = RelativeTo(mesh, template);
            var box = shape.GetAabb();
            for (var i = 0; i < 8; i++)
            {
                var p = toTemplate * box.GetEndpoint(i);
                var x = p.Dot(map.Column0);
                var y = p.Dot(map.Column1);
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
                depth = Math.Max(depth, p.Dot(map.Column2));
                any = true;
            }
        }
        if (!any || maxX - minX < 1e-4)
        {
            Missed.Add(prop.Name + ": ledPanel has no mesh");
            return;
        }
        var width = maxX - minX;
        var height = maxY - minY;
        var centre = map.Column0 * ((minX + maxX) * 0.5) + map.Column1 * ((minY + maxY) * 0.5) + map.Column2 * (depth + 0.0004);
        var label = new Label3D
        {
            Name = "SpeedText",
            Text = "SRF 0.0 m/s",
            Shaded = false,
            DoubleSided = false,
            FontSize = 48,
            OutlineSize = 0,
            Modulate = new Color(0.45f, 1f, 0.5f),
            // About twelve characters of the default font fit the quad's width.
            PixelSize = (float)(width * 0.92 / 330.0),
            Transform = new Transform3D(map, centre),
        };
        // The line's height must fit the quad too: shrink when the panel is short and wide.
        if (height > 1e-4 && 48.0 * label.PixelSize > height * 0.9)
            label.PixelSize = (float)(height * 0.9 / 48.0);
        template.AddChild(label);
        var speed = new SpeedGauge { Kind = kind, Prop = prop.Name, Label = label };
        _gauges.Add(speed);
        foreach (var name in new[] { "toggleButton", "toggleButton0", "circularButton", "circularButton0" })
        {
            if (InteriorNodes.FindModelNode(holder, name) is { } button)
                _clickables.Add(new Clickable { Node = button, Kind = kind, Press = () => speed.Mode = IvaGaugeRules.NextSpeedMode(speed.Mode, speed.LastHud) });
        }
    }

    private void BindButton(Node3D holder, InternalPropDefinition prop, ConfigNode module, string kind)
    {
        if (NodeOf(holder, module, "buttonName") is not { } node)
        {
            Missed.Add(prop.Name + ": no button node");
            return;
        }
        var button = new ButtonGauge
        {
            Kind = kind,
            Prop = prop.Name,
            On = Colour(InternalPropDefinition.Value(module, "buttonColorOn"), new Color(0f, 1f, 0f)),
            Off = Colour(InternalPropDefinition.Value(module, "buttonColorOff"), new Color(0f, 0f, 0f)),
        };
        foreach (var found in LampMeshes(node))
        {
            var source = found.Mesh?.SurfaceGetMaterial(0) as StandardMaterial3D;
            var material = source is not null ? (StandardMaterial3D)source.Duplicate() : new StandardMaterial3D();
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            found.MaterialOverride = material;
            button.Materials.Add(material);
        }
        if (button.Materials.Count == 0)
        {
            Missed.Add(prop.Name + ": the button has no mesh");
            return;
        }
        button.Set(string.Equals(InternalPropDefinition.Value(module, "defaultValue"), "true", StringComparison.OrdinalIgnoreCase));
        _gauges.Add(button);
        _clickables.Add(new Clickable { Node = node, Kind = kind, Press = () => button.Set(!button.Lit) });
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
    public void Update(in FlightHudSnapshot hud, in FlightControls controls, double seconds, bool snap)
    {
        _controls = controls;
        foreach (var gauge in _gauges)
            gauge.Update(hud, seconds, snap);
    }
}
