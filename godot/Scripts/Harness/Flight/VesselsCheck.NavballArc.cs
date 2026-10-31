// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 416, item 1: <c>navballarc</c> (<c>-site orbit</c>, Kerbal X). The vessel is put on the transfer to the moon (periapsis 100 km up, apoapsis at the moon's orbit radius), halfway out, and a retrograde burn is
/// played as the speed falling from 100 % to 80 % in 1 % steps, which takes the periapsis from 100 km through the 70 km line to under the surface. At every step the drawn prograde, retrograde and radial-out
/// markers must sit at the angles the state vector gives between them (the prograde the velocity, the retrograde opposite it, the radial out the radius), and the chip must say ORBIT: before the fix the automatic view
/// went to Surface under 70 km and the prograde swung about 96 degrees. Then the retrograde hold is armed at 90 % of the speed (periapsis under the line) and the nose must settle on the retrograde marker.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string NavballArcScenario = "navballarc";

    private IEnumerator<int> NavballArcScript()
    {
        yield return 30;
        var vessel = Session.World.Vessels[0].Vessel;
        var home = Session.World.Bodies.First(b => b.Id == vessel.DominantBodyId);
        var moon = Session.World.Bodies.Where(b => b.ParentId == home.Id && b.Ephemeris is not null).OrderBy(b => b.Ephemeris!.Value.Elements.SemiMajorAxis).First();
        var rp = (home.EquatorialRadius ?? 600_000.0) + 100_000.0;
        var ra = moon.Ephemeris!.Value.Elements.SemiMajorAxis;
        var a = 0.5 * (rp + ra);
        var radius = 0.5 * ra;
        var h = Math.Sqrt(home.Mu * a * (1.0 - Math.Pow((ra - rp) / (ra + rp), 2)));
        var speed0 = Math.Sqrt(home.Mu * (2.0 / radius - 1.0 / a));
        var gamma = Math.Acos(Math.Clamp(h / (radius * speed0), -1.0, 1.0));
        Session.TryPrimaryPhys(out var phys, out _);
        var nav = Hud.Navball!;

        PhysicsState StateAt(double scale)
        {
            var speed = speed0 * scale;
            return new PhysicsState(home.Id, new Vec3(radius, 0, 0), new Vec3(speed * Math.Sin(gamma), speed * Math.Cos(gamma), 0), Session.UniversalTime, phys.Mass);
        }

        var samples = 0;
        var worst = 0.0;
        var wrongChip = 0;
        var surfaceSamples = 0;
        double? firstSurface = null;
        var peAtLast = 0.0;
        for (var percent = 100; percent >= 80; percent--)
        {
            var scale = percent / 100.0;
            Session.SetPrimaryPhysics(StateAt(scale));
            yield return 4;
            var hud = HudNow()!.Value;
            var state = StateAt(scale);
            var v = state.Velocity.Normalized;
            var r = state.Position.Normalized;
            var prograde = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Prograde);
            var retro = nav.MarkerDisplayDirection(NavballSymbols.Symbol.Retrograde);
            var radial = nav.MarkerDisplayDirection(NavballSymbols.Symbol.RadialOut);
            if (prograde is not { } p || retro is not { } q || radial is not { } o)
                continue;
            var simAngle = AngleBetweenDegrees(v, r);
            var drawnAngle = AngleBetweenDegrees(p, o);
            var opposite = AngleBetweenDegrees(p, -q);
            worst = Math.Max(worst, Math.Max(Math.Abs(drawnAngle - simAngle), opposite));
            samples++;
            if (nav.ModeText != "ORBIT")
            {
                wrongChip++;
                firstSurface ??= percent;
            }
            if (hud.EffectiveViewMode == FlightViewMode.Surface)
                surfaceSamples++;
            peAtLast = hud.PeriapsisAltitudeMetres;
        }
        Step("sweep", new Dictionary<string, object?>
        {
            ["samples"] = samples,
            ["radiusMetres"] = Round(radius, 0),
            ["worstMarkerErrorDegrees"] = Round(worst, 4),
            ["samplesNotOrbitView"] = wrongChip,
            ["firstNotOrbitAtPercent"] = firstSurface,
            ["periapsisAtLastMetres"] = Round(peAtLast, 0),
        }, samples >= 18 && worst <= 0.3 && wrongChip == 0 && surfaceSamples == 0 && peAtLast < 70_000.0);
        Shot("navballarc-sweep.png");

        // The retrograde hold with the periapsis under the line: the nose goes to the retrograde marker and stays.
        Session.SetPrimaryPhysics(StateAt(0.9));
        Session.StabilityAssistEnabled = true;
        Session.StabilityHoldMode = StabilityHoldMode.Retrograde;
        var started = _now;
        Vector2? offset = null;
        foreach (var wait in Until(() =>
        {
            offset = nav.MarkerOffsetPixels(NavballSymbols.Symbol.Retrograde);
            return offset is { } o && o.Length() <= 3.0 && Session.HoldAttitudeErrorDegrees < 0.5;
        }, 150.0))
            yield return wait;
        var settled = offset is { } off && off.Length() <= 3.0;
        Step("retrogradeHold", new Dictionary<string, object?>
        {
            ["seconds"] = Round(_now - started, 1),
            ["markerOffsetPixels"] = offset is { } o2 ? Round(o2.Length(), 2) : null,
            ["holdErrorDegrees"] = Round(Session.HoldAttitudeErrorDegrees, 3),
            ["chip"] = nav.ModeText,
            ["periapsisMetres"] = Round(HudNow()!.Value.PeriapsisAltitudeMetres, 0),
        }, settled && nav.ModeText == "ORBIT");
        Shot("navballarc-hold.png");
    }
}
