// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 523: the buildings' distance haze against the terrain's. At each of several camera distances the hub is photographed three times (haze off; haze on without the buildings' second pass; haze on with it).
/// The haze fraction at a building pixel is worked from the pictures in linear light (the tone map is linear): picture with minus picture without = fraction times (the haze colour minus the picture without).
/// It is compared, point by point, with the terrain's own rule (<see cref="AerialPerspectiveRules"/>, the CPU twin of the terrain shader) at that point's real distance (the picker's hit position) and angle to the
/// local up. The ground beside each point (taken at the same screen row, so at about the same distance) is measured the same way as a cross-check.
/// </summary>
public sealed partial class HubCheck
{
    // The hub camera stops at HubController.MaxDistanceMetres (4500 m): a 6000 m row was the 4500 m picture again. At 4500 m the buildings are a few dozen pixels of a distant skyline (20 points at
    // quality 0, ratio 1.31 beside 1.02 and 1.03 at 1500 and 3000 m with 51 and 86 points; the picture's haze looks right), too few for a median to judge: MinUsablePoints leaves such a row to the report.
    private static readonly double[] HazeDistances = { 1500.0, 3000.0, HubController.MaxDistanceMetres };
    private const int MinUsablePoints = 40;
    private int _hazeIndex;
    private byte[] _hzOff = Array.Empty<byte>();
    private byte[] _hzNoPass = Array.Empty<byte>();
    private int _hzW;
    private readonly List<Vector2I> _hzBuilding = new();
    private readonly List<Vector2I> _hzGround = new();
    private readonly List<Vector3> _hzHits = new();
    private readonly List<object> _hazeRows = new();

    /// <summary>The terrain rule's haze opacity at each picked building point: the ray from the camera to the hit, its length and its cosine to the local up.</summary>
    private List<double> RuleHazes(Boot flight)
    {
        var values = new List<double>();
        if (flight.Atmosphere!.LastHaze is not { } p)
            return values;
        var cam = flight.FlightCamera!.GlobalPosition;
        var up = p.UpWorld.Normalized();
        foreach (var hit in _hzHits)
        {
            var ray = hit - cam;
            var cosUp = ray.Normalized().Dot(up);
            values.Add(AerialPerspectiveRules.Drawn(AerialPerspectiveRules.AirPathOpticalDepth(p.A.X, p.A.Y, p.B.X, p.B.Y, p.A.Z, cosUp, ray.Length())));
        }
        return values;
    }

    private static double Median(IEnumerable<double> v)
    {
        var s = v.OrderBy(x => x).ToList();
        return s.Count == 0 ? 0.0 : s[s.Count / 2];
    }

    private void HazeSet(Boot flight)
    {
        var camera = flight.FlightCamera!;
        camera.Distance = HazeDistances[_hazeIndex];
        camera.PitchDegrees = 6.0;
        camera.YawDegrees = 200.0;
        flight.Atmosphere!.SetHazeEnabledForHarness(false);
        HazeShader.SetOverlayEnabled(true);
        Next(Step.HazeA);
    }

    private byte[] HazeCapture()
    {
        var image = GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.Rgb8);
        _hzW = image.GetWidth();
        return image.GetData();
    }

    private void HazeA(Boot flight)
    {
        _hzOff = HazeCapture();
        var size = GetViewport().GetVisibleRect().Size;
        var picker = flight.Hub!.Picker;
        _hzBuilding.Clear();
        _hzGround.Clear();
        _hzHits.Clear();
        for (var y = 8; y < (int)size.Y - 8; y += 6)
            for (var x = 48; x < (int)size.X - 48; x += 6)
            {
                var hit = picker.PickAt(new Vector2(x, y));
                if (hit is null || hit.Value.Name is "Runway" or "LaunchPad")
                    continue;
                // The ground beside it: a point 36 px to either side that picks nothing.
                foreach (var dx in new[] { -36, 36 })
                    if (picker.PickAt(new Vector2(x + dx, y)) is null)
                    {
                        _hzBuilding.Add(new Vector2I(x, y));
                        _hzGround.Add(new Vector2I(x + dx, y));
                        _hzHits.Add(hit.Value.Hit);
                        break;
                    }
            }
        flight.Atmosphere!.SetHazeEnabledForHarness(true);
        HazeShader.SetOverlayEnabled(false);
        Next(Step.HazeB);
    }

    private void HazeB(Boot flight)
    {
        _hzNoPass = HazeCapture();
        HazeShader.SetOverlayEnabled(true);
        Next(Step.HazeC);
    }

    private void HazeC(Boot flight)
    {
        var withPass = HazeCapture();
        var colour = flight.Atmosphere!.LastHaze is { } p ? p.Colour : Vector3.Zero;
        var rule = RuleHazes(flight);
        var building = PerPoint(_hzOff, withPass, _hzBuilding, colour);
        var buildingNoPass = PerPoint(_hzOff, _hzNoPass, _hzBuilding, colour);
        var ground = PerPoint(_hzOff, _hzNoPass, _hzGround, colour);
        // The points the pass reached (a building pixel the picker names but the picture shows as ground or sky, or one the pass lost the depth test on, has no haze from it).
        var ratios = new List<double>();
        var covered = 0;
        var usable = 0;
        for (var i = 0; i < building.Count && i < rule.Count; i++)
        {
            if (building[i] is not { } measured || rule[i] < 0.02)
                continue;
            usable++;
            if (measured > 0.25 * rule[i])
            {
                covered++;
                ratios.Add(measured / rule[i]);
            }
        }
        var d = HazeDistances[_hazeIndex];
        var row = new Dictionary<string, object?>
        {
            ["distanceMetres"] = d,
            ["points"] = _hzBuilding.Count,
            ["usablePoints"] = usable,
            ["coveredByPass"] = usable == 0 ? null : Math.Round((double)covered / usable, 3),
            ["buildingHazeMedian"] = Math.Round(Median(building.Where(v => v.HasValue).Select(v => v!.Value)), 4),
            ["buildingHazeWithoutPassMedian"] = Math.Round(Median(buildingNoPass.Where(v => v.HasValue).Select(v => v!.Value)), 4),
            ["groundBesideHazeMedian"] = Math.Round(Median(ground.Where(v => v.HasValue).Select(v => v!.Value)), 4),
            ["terrainRuleHazeMedian"] = Math.Round(Median(rule), 4),
            ["buildingOverRuleMedianRatio"] = ratios.Count == 0 ? null : Math.Round(Median(ratios), 3),
        };
        _hazeRows.Add(row);
        Shot($"hub-haze-{(int)d}.png");
        _hazeIndex++;
        if (_hazeIndex < HazeDistances.Length)
        {
            Next(Step.HazeSet);
            return;
        }
        _report["hazeByDistance"] = _hazeRows;
        foreach (Dictionary<string, object?> r in _hazeRows)
        {
            if (r["buildingOverRuleMedianRatio"] is double ratio && r["usablePoints"] is int n && n >= MinUsablePoints)
            {
                Check(Math.Abs(ratio - 1.0) < 0.10, $"at {r["distanceMetres"]} m a building's haze fraction must match the terrain rule's within 10 percent, the median point is {ratio:F3} of it");
                Check(r["coveredByPass"] is double c && c >= 0.6, $"at {r["distanceMetres"]} m the haze pass must reach most building points, it reached {r["coveredByPass"]}");
            }
        }
        flight.Atmosphere!.SetHazeEnabledForHarness(true);
        HazeShader.SetOverlayEnabled(true);
        PlaceSky(flight);
        Next(Step.Sky);
    }

    private static double ToLinear(byte v)
    {
        var c = v / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>The haze fraction at each point (null where no channel has room to show it): per channel (with minus without) / (haze colour minus without), the channels' mean, in linear light.</summary>
    private List<double?> PerPoint(byte[] without, byte[] with, List<Vector2I> points, Vector3 colour)
    {
        var values = new List<double?>();
        var hc = new[] { colour.X, colour.Y, colour.Z };
        foreach (var pt in points)
        {
            var i = (pt.Y * _hzW + pt.X) * 3;
            if (i + 2 >= without.Length || i + 2 >= with.Length)
            {
                values.Add(null);
                continue;
            }
            double sum = 0;
            var n = 0;
            for (var c = 0; c < 3; c++)
            {
                var l0 = ToLinear(without[i + c]);
                var l1 = ToLinear(with[i + c]);
                var span = hc[c] - l0;
                if (Math.Abs(span) < 0.08)
                    continue;
                sum += (l1 - l0) / span;
                n++;
            }
            values.Add(n > 0 ? sum / n : null);
        }
        return values;
    }
}
