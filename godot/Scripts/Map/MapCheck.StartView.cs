// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 635: the map opens looking at the vessel from its outer side, run alone with <c>PERIAPSIS_MAP_PHASE=startview</c> (<c>-site pad</c>; steps 150 to 159). The map is opened on
/// the pad (<c>map-startview-pad.png</c>), then with the vessel on a circular low orbit at three places round the planet; each time the angle between the camera's offset from the vessel
/// and the planet-to-vessel direction must be under 30 degrees. Left in the middle of the pad run, the angle to the space centre is read too.
/// </summary>
public sealed partial class MapCheck
{
    private const double StartViewLimitDegrees = 30.0;

    /// <summary>True when only the start-view phase runs (<c>PERIAPSIS_MAP_PHASE=startview</c>).</summary>
    public static bool StartViewOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "startview";

    private static readonly double[] StartViewAngles = { 0.7, 2.6, 4.4 };
    private readonly List<object> _svRows = new();
    private int _svOrbit;

    private void StartViewDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 150:
                Key(Godot.Key.M);
                _nextAt = t + 0.6;
                _step = 151;
                break;
            case 152:
                Key(Godot.Key.M); // off
                _nextAt = t + 0.4;
                _step = 153;
                break;
            case 153:
            {
                var home = Home();
                var r = (home.EquatorialRadius ?? 0) + 100_000.0;
                SetEllipse(r, r, StartViewAngles[_svOrbit]);
                _nextAt = t + 0.4;
                _step = 154;
                break;
            }
            case 154:
                Key(Godot.Key.M);
                _nextAt = t + 0.6;
                _step = 155;
                break;
            case 156:
                Key(Godot.Key.M); // off
                _nextAt = t + 0.4;
                _step = ++_svOrbit < StartViewAngles.Length ? 153 : 157;
                break;
        }
    }

    private void StartViewSample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 151:
            {
                var angle = _map.VesselFacingDegrees(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
                var centre = _map.SpaceCentreFacingDegrees();
                _svRows.Add(new Dictionary<string, object?> { ["where"] = "pad", ["vesselFacingDegrees"] = angle, ["spaceCentreFacingDegrees"] = centre });
                if (!(angle >= 0.0 && angle < StartViewLimitDegrees))
                    Fail($"map on the pad faces {angle:F1} degrees off the vessel's outward direction");
                _saveShot(System.IO.Path.Combine(_outDir, "map-startview-pad.png"));
                _nextAt = t + 0.2;
                _step = 152;
                break;
            }
            case 155:
            {
                var angle = _map.VesselFacingDegrees(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
                _svRows.Add(new Dictionary<string, object?> { ["where"] = "orbit " + StartViewAngles[_svOrbit], ["vesselFacingDegrees"] = angle });
                if (!(angle >= 0.0 && angle < StartViewLimitDegrees))
                    Fail($"map in orbit at angle {StartViewAngles[_svOrbit]} faces {angle:F1} degrees off the vessel's outward direction");
                _nextAt = t + 0.2;
                _step = 156;
                break;
            }
            case 157:
                _report["startView"] = _svRows;
                _done = true;
                _finish();
                break;
        }
    }
}
