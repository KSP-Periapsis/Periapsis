// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1658: the Transfer tool's course correction, run alone with <c>PERIAPSIS_MAP_PHASE=correction</c> (<c>-site orbit</c>; steps 320 to 329). The craft is put on an inward transfer about the star
/// whose coasting path passes 186,000 km outside the innermost planet 16 days ahead (the owner's case). The Transfer panel, the planet targeted through its Target row, must show the "correct the current path"
/// option with the near miss; Plan must add a correction node (not a fresh transfer) and the planned path the map draws must enter the planet's sphere (<c>transfer-correction.png</c>,
/// <c>transfer-correction-encounter.png</c>).
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the correction phase runs (<c>PERIAPSIS_MAP_PHASE=correction</c>).</summary>
    public static bool CorrectionOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "correction";

    private const double CorrectionMissMetres = 1.86e8;
    private const double CorrectionAheadSeconds = 16 * 86_400.0;

    private TransferPanel? CorrectionPanel() => _map.GetTree().Root.FindChild("TransferPanel", true, false) as TransferPanel;

    private void CorrectionDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 320:
            {
                PlaceNearMiss();
                _session.ManoeuvrePlan.Restore(System.Array.Empty<ManoeuvreNode>(), -1);
                _session.SetTargetBody(_targetId);
                Key(Godot.Key.M);
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                _map.Camera.OrbitMetres = 1.5e10;
                _map.Camera.Pitch = 1.3;
                if (CorrectionPanel() is { } panel)
                {
                    panel.Visible = true;
                    panel.TargetRowButton.EmitSignal(BaseButton.SignalName.Pressed);
                }
                _nextAt = t + 1.2;
                _step = 321;
                break;
            }
            case 321:
            {
                var panel = CorrectionPanel();
                var offer = _session.TransferCorrectionOfferFor(_targetId);
                _report["correctionOffer"] = new Dictionary<string, object?>
                {
                    ["panelFound"] = panel is not null, ["targetRowInUse"] = panel?.TargetRowSelected, ["optionVisible"] = panel?.CorrectCheck.Visible,
                    ["optionOn"] = panel?.CorrectCheck.ButtonPressed, ["offerLine"] = panel?.CorrectionOfferText,
                    ["approachMetres"] = offer?.DistanceMetres, ["approachInSeconds"] = offer is { } o ? o.ApproachUt - _session.UniversalTime : null,
                };
                if (panel is null || offer is null || !panel.CorrectCheck.Visible)
                {
                    Fail("the Transfer panel does not offer a correction for a path 186,000 km from the planet 16 days ahead");
                    _done = true;
                    _finish();
                    return;
                }
                panel.PlanButton.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 1.0;
                _step = 322;
                break;
            }
            case 322:
            {
                var panel = CorrectionPanel();
                var plan = _session.LastCorrectionPlan;
                var target = default(Periapsis.Sim.Bodies.BodyRecord);
                foreach (var b in _session.World.Bodies)
                {
                    if (b.Id == _targetId)
                        target = b;
                }
                var section = new Dictionary<string, object?>
                {
                    ["wasCorrection"] = _session.LastPlanWasCorrection, ["resultText"] = panel?.ResultText, ["statusText"] = panel?.StatusText,
                    ["nodes"] = _session.ManoeuvrePlan.Count, ["node"] = _session.ManoeuvrePlan.Count > 0 ? _session.ManoeuvrePlan.Nodes[0] : null,
                    ["deltaV"] = plan?.DeltaVMetresPerSecond, ["burnShareOfCoast"] = plan?.BurnShareOfCoast,
                    ["plannedPeriapsisMetres"] = plan?.PredictedPeriapsisMetres, ["targetSphereMetres"] = target.SphereOfInfluenceRadius,
                };
                _report["correctionPlan"] = section;
                if (!_session.LastPlanWasCorrection || plan is null || _session.ManoeuvrePlan.Count != 1)
                    Fail("Plan did not add exactly one correction node");
                // The sim's own chained path after the node added (what the map draws) must enter the planet's sphere with a periapsis above its surface.
                var vessel = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
                double? drawnPe = null;
                if (_session.ManoeuvrePlan.Count > 0
                    && _session.ManoeuvrePlan.GetChainedStates(vessel, _session.World.Bodies, _session.World.BodyPositions, _session.World.BodyVelocities) is { } states
                    && _session.ManoeuvrePlan.GetChainedSegments(states, _session.World.Bodies, _session.World.BodyPositions, _session.World.BodyVelocities, OrbitLines.GhostSamplesPerSegment) is { } segments)
                {
                    foreach (var p in segments[0].Patches)
                    {
                        if (p.BodyId == _targetId && PatchGeometry.TryPeriapsis(target.Mu, p, out var pe, out _, out _))
                            drawnPe = pe;
                    }
                }
                section["drawnPeriapsisMetres"] = drawnPe;
                if (drawnPe is not double d || d >= target.SphereOfInfluenceRadius || d <= (target.EquatorialRadius ?? 0.0))
                    Fail($"the planned path has no encounter with the planet above its surface (drawn periapsis {drawnPe?.ToString("F0") ?? "none"} m)");
                _saveShot(System.IO.Path.Combine(_outDir, "transfer-correction.png"));
                if (panel is not null)
                    panel.Visible = false;
                _map.FocusBody(_targetId);
                _map.Camera.OrbitMetres = 4.0e7;
                _map.Camera.Pitch = 1.2;
                _nextAt = t + 1.0;
                _step = 323;
                break;
            }
            case 323:
                _saveShot(System.IO.Path.Combine(_outDir, "transfer-correction-encounter.png"));
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
        }
    }

    /// <summary>
    /// The craft on an inward transfer from the home planet's orbit radius whose periapsis is <see cref="CorrectionMissMetres"/> outside the innermost planet's position <see cref="CorrectionAheadSeconds"/>
    /// from now, moving along the planet's motion (so the miss is across the track).
    /// </summary>
    private void PlaceNearMiss()
    {
        var world = _session.World;
        var planet = InnermostPlanet();
        _targetId = planet.Id;
        var star = world.Bodies[0];
        foreach (var b in world.Bodies)
        {
            if (b.ParentId is null)
                star = b;
        }
        var home = Home();
        var ra = home.Ephemeris is { } homeEph ? homeEph.Elements.SemiMajorAxis : 2.0 * planet.Ephemeris!.Value.Elements.SemiMajorAxis;
        var now = _session.UniversalTime;
        var tA = now + CorrectionAheadSeconds;
        var p = TwoBody.StateFromElements(star.Mu, planet.Ephemeris!.Value.Elements, tA);
        var position = p.Position + p.Position.Normalized * CorrectionMissMetres;
        var rp = position.Magnitude;
        var vp = System.Math.Sqrt(star.Mu * 2.0 * ra / (rp * (ra + rp)));
        var elements = TwoBody.ElementsFromState(star.Mu, new StateVector(position, p.Velocity.Normalized * vp), tA, star.Id);
        var state = TwoBody.StateFromElements(star.Mu, elements, now);
        if (!_session.TryPrimaryPhys(out var phys, out _))
            throw new System.InvalidOperationException("the map scenario needs a vessel under physics (-site orbit)");
        _session.SetPrimaryPhysics(new PhysicsState(star.Id, state.Position, state.Velocity, now, phys.Mass));
    }
}
