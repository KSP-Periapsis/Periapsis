// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Scanning;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1404: the big scan map, run alone with <c>PERIAPSIS_MAP_PHASE=scanmap</c> (<c>-harness map -site orbit</c>; steps 250 to 259). The scan is a <b>fixture</b>: the craft is put in a polar orbit 200 km up
/// and the real <see cref="ScanPass"/> runs over 14 orbits with three made-up scanners (low-resolution altimetry 8 degrees, high-resolution altimetry with biome and resource 5 degrees, low-resolution resource 6 degrees),
/// because the harness craft carries no scanner part (plan 1402's tests fly the part). Then: the rail's Scan map tool opens the window; for each layer every sampled pixel of the texture is dark exactly where the session
/// says the cell is not scanned; the percentages shown are the session's; with no change in coverage the picture is not rebuilt for 2 s (rebuild count unchanged) and one more orbit rebuilds it once.
/// <c>scanmap.png</c> is the shot.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the scan map phase runs.</summary>
    public static bool ScanMapOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "scanmap";

    private readonly Dictionary<string, object?> _sm = new();
    private int _smLayer;
    private int _smFrames;
    private ulong _smMicros;
    private int _smRebuilds;

    private static readonly ScanMapLayer[] SmLayers = { ScanMapLayer.Altimetry, ScanMapLayer.Slope, ScanMapLayer.Biome, ScanMapLayer.Resource };

    private int RunScanOrbits(Periapsis.Sim.Bodies.BodyRecord body, double r, int orbits)
    {
        var mu = body.Mu;
        var n = Math.Sqrt(mu / (r * r * r));
        var period = 2.0 * Math.PI / n;
        var t0 = _session.UniversalTime;
        var radius = body.EquatorialRadius ?? 600_000.0;
        ScanSample? Sample(double t)
        {
            var a = n * (t - t0);
            var inertial = new Vec3(r * Math.Cos(a), 0, r * Math.Sin(a));
            var fixedPoint = BodyFixedFrame.FromInertial(inertial, body.RotationAngleAt(t));
            var (lat, lon, rad) = BodyFixedFrame.ToElevationSpherical(fixedPoint);
            return new ScanSample(lat * 180.0 / Math.PI, lon * 180.0 / Math.PI, rad - radius, true);
        }
        var specs = new[]
        {
            new ScannerSpec(ScanBits.AltimetryLoRes, 8.0, 50_000, 500_000, 200_000, false, "fixture lo", 0),
            new ScannerSpec(ScanBits.AltimetryHiRes | ScanBits.Biome | ScanBits.ResourceHiRes, 5.0, 50_000, 500_000, 200_000, false, "fixture hi", 0),
            new ScannerSpec(ScanBits.ResourceLoRes, 6.0, 50_000, 500_000, 200_000, false, "fixture res", 0),
        };
        return ScanPass.Run(_session.ScanMaps, new ScanBody(body.Name ?? "", radius, body.SphereOfInfluenceRadius - radius), specs, t0, t0 + orbits * period, period / 16.0, Sample);
    }

    private void ScanMapPixelCheck(ScanMapWindow window, string body, ScanMapLayer layer, string name)
    {
        var image = window.Canvas.Texture?.GetImage();
        if (image is null)
        {
            Fail("the scan map has no picture for " + name);
            return;
        }
        var (ur, ug, ub) = ScanMapPalette.Unscanned;
        var wrong = 0;
        var tested = 0;
        var litCells = 0;
        for (var y = 3; y < ScanMapBase.Height; y += 7)
            for (var x = 5; x < ScanMapBase.Width; x += 9)
            {
                var lat = ScanMapBase.LatitudeOfRow(y);
                var lon = ScanMapBase.ElevationLongitudeOf(ScanMapBase.LongitudeOfColumn(x));
                var bits = layer switch
                {
                    ScanMapLayer.Altimetry => ScanBits.AltimetryLoRes,
                    ScanMapLayer.Slope => ScanBits.AltimetryHiRes,
                    ScanMapLayer.Biome => ScanBits.Biome,
                    _ => ScanBits.ResourceLoRes,
                };
                var scanned = _session.ScanIsScanned(body, bits, lat, lon)
                    || (layer == ScanMapLayer.Altimetry && _session.ScanIsScanned(body, ScanBits.AltimetryHiRes, lat, lon))
                    || (layer == ScanMapLayer.Resource && _session.ScanIsScanned(body, ScanBits.ResourceHiRes, lat, lon));
                var c = image.GetPixel(x, y);
                var dark = Math.Abs(c.R8 - ur) + Math.Abs(c.G8 - ug) + Math.Abs(c.B8 - ub) == 0;
                tested++;
                litCells += dark ? 0 : 1;
                // A scanned cell can by chance have the dark colour only if the ground does; the fixture bodies' ground never does.
                if (dark == scanned)
                    wrong++;
            }
        _sm[name + "PixelsTested"] = tested;
        _sm[name + "PixelsShown"] = litCells;
        _sm[name + "PixelsWrong"] = wrong;
        if (wrong != 0)
            Fail(name + ": " + wrong + " of " + tested + " sampled pixels disagree with the session's coverage");
        if (litCells == 0)
            Fail(name + ": nothing is shown although cells are scanned");
    }

    private readonly Dictionary<string, object?> _so = new();
    private readonly Dictionary<string, object?> _si = new();

    /// <summary>Plan 1414: every sampled texel of the overlay on the sphere is clear exactly where the session says the cell is not scanned (the sphere layout: row 0 south, u the elevation longitude).</summary>
    private void ScanOverlayTexelCheck(int bodyId, string body, int bits, string name)
    {
        var image = _map.ScanTextureOf(bodyId)?.GetImage();
        if (image is null)
        {
            Fail("the overlay has no picture for " + name);
            return;
        }
        var wrong = 0;
        var tested = 0;
        var shown = 0;
        for (var y = 3; y < image.GetHeight(); y += 7)
            for (var x = 5; x < image.GetWidth(); x += 9)
            {
                var lat = (y + 0.5) / image.GetHeight() * 180.0 - 90.0;
                var elevationLon = (x + 0.5) / image.GetWidth() * 360.0;
                var lon = ScanMapBase.WrapDegrees(elevationLon);
                var scanned = false;
                foreach (var bit in new[] { ScanBits.AltimetryLoRes, ScanBits.AltimetryHiRes, ScanBits.Biome, ScanBits.ResourceLoRes, ScanBits.ResourceHiRes })
                    if ((bits & bit) != 0 && _session.ScanIsScanned(body, bit, lat, lon))
                        scanned = true;
                var lit = image.GetPixel(x, y).A8 > 0;
                tested++;
                shown += lit ? 1 : 0;
                if (lit != scanned)
                    wrong++;
            }
        _so[name + "TexelsTested"] = tested;
        _so[name + "TexelsShown"] = shown;
        _so[name + "TexelsWrong"] = wrong;
        if (wrong != 0)
            Fail(name + " overlay: " + wrong + " of " + tested + " sampled texels disagree with the session's coverage");
        if (shown == 0)
            Fail(name + " overlay: nothing is shown although cells are scanned");
    }

    private void ScanMapDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        var window = Hud?.ScanMap;
        switch (_step)
        {
            case 250:
            {
                if (!_session.TryPrimaryPhys(out var phys, out var body))
                {
                    Fail("the scan map phase needs a vessel under physics (-site orbit)");
                    _done = true;
                    _finish();
                    return;
                }
                _session.SetResourceSeed(20261102);
                var r = (body.EquatorialRadius ?? 600_000.0) + 200_000.0;
                _session.SetPrimaryPhysics(new PhysicsState(body.Id, new Vec3(r, 0, 0), new Vec3(0, 0, Math.Sqrt(body.Mu / r)), _session.UniversalTime, phys.Mass));
                var marked = RunScanOrbits(body, r, 8);
                var name = body.Name ?? "";
                _sm["fixture"] = "FIXTURE: polar orbit 200 km, 8 orbits of three made-up scanners through the real ScanPass, " + name + ", resource seed 20261102";
                _sm["cellsMarked"] = marked;
                foreach (var (label, bits) in new[] { ("altLo", ScanBits.AltimetryLoRes), ("altHi", ScanBits.AltimetryHiRes), ("biome", ScanBits.Biome), ("resLo", ScanBits.ResourceLoRes), ("resHi", ScanBits.ResourceHiRes) })
                    _sm["percent_" + label] = _session.ScanPercent(name, bits);
                _nextAt = t + 0.5;
                _step = 251;
                break;
            }
            case 251:
            {
                if (Hud?.Rail is null || window is null)
                {
                    Fail("no HUD rail or scan map window");
                    _done = true;
                    _finish();
                    return;
                }
                _sm["railToolListed"] = Hud.Rail.ButtonFor(ToolRail.ScanMapId) is not null;
                Hud.Rail.ButtonFor(ToolRail.ScanMapId).EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 2.5;
                _step = 252;
                break;
            }
            case 252:
            {
                var body = Home().Name ?? "";
                _sm["windowVisible"] = window!.Visible;
                _sm["body"] = window.Body;
                _sm["busy"] = window.Busy;
                if (!window.Visible || window.Body != body)
                    Fail("the window is not open on the home body: " + window.Body);
                if (window.RebuildCount < 1)
                    Fail("no picture was made");
                _sm["baseBuildMs"] = window.LastBaseMs;
                _sm["renderMs"] = window.LastRenderMs;
                ScanMapPixelCheck(window, body, ScanMapLayer.Altimetry, "altimetry");
                var expected = _session.ScanPercent(body, ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes).ToString("0.0", CultureInfo.InvariantCulture) + " %";
                _sm["coverageText"] = window.CoverageText;
                if (!window.CoverageText.StartsWith("Altimetry " + expected, StringComparison.Ordinal))
                    Fail("the coverage text should start with Altimetry " + expected + ": " + window.CoverageText);
                _saveShot(System.IO.Path.Combine(_outDir, "scanmap.png"));
                _smLayer = 1;
                _nextAt = t + 0.2;
                _step = 253;
                break;
            }
            case 253:
            {
                // One layer at a time through the window's own choosers.
                var layer = SmLayers[_smLayer];
                window!.Show(Home().Name ?? "", layer, layer == ScanMapLayer.Resource && window.ResourceChooser.ItemCount > 0 ? window.ResourceChooser.GetItemText(0) : null);
                _nextAt = t + 1.5;
                _step = 254;
                break;
            }
            case 254:
            {
                var layer = SmLayers[_smLayer];
                var body = Home().Name ?? "";
                ScanMapPixelCheck(window!, body, layer, layer.ToString().ToLowerInvariant());
                _sm[layer.ToString().ToLowerInvariant() + "Text"] = window!.CoverageText;
                if (++_smLayer < SmLayers.Length)
                {
                    _step = 253;
                    _nextAt = t + 0.1;
                    break;
                }
                // Idle: the picture is not rebuilt while the coverage stays as it is.
                window.Show(Home().Name ?? "", ScanMapLayer.Altimetry);
                _nextAt = t + 1.5;
                _step = 255;
                break;
            }
            case 255:
            {
                _smRebuilds = window!.RebuildCount;
                _smFrames = Engine.GetFramesDrawn();
                _smMicros = Time.GetTicksUsec();
                _nextAt = t + 2.5;
                _step = 256;
                break;
            }
            case 256:
            {
                var frames = Engine.GetFramesDrawn() - _smFrames;
                var seconds = (Time.GetTicksUsec() - _smMicros) / 1e6;
                _sm["idleRebuilds"] = window!.RebuildCount - _smRebuilds;
                _sm["idleFramesPerSecondWindowOpen"] = frames / seconds;
                if (window.RebuildCount != _smRebuilds)
                    Fail("the picture was rebuilt " + (window.RebuildCount - _smRebuilds) + " times with no change in coverage");
                // One more orbit: one rebuild.
                _session.TryPrimaryPhys(out _, out var body);
                var before = _session.ScanPercent(body.Name ?? "", ScanBits.AltimetryHiRes);
                RunScanOrbits(body, (body.EquatorialRadius ?? 600_000.0) + 200_000.0, 1);
                _sm["percentHiBefore"] = before;
                _sm["percentHiAfter"] = _session.ScanPercent(body.Name ?? "", ScanBits.AltimetryHiRes);
                _nextAt = t + 1.5;
                _step = 257;
                break;
            }
            case 257:
            {
                var rebuilds = window!.RebuildCount - _smRebuilds;
                _sm["rebuildsAfterNewCoverage"] = rebuilds;
                if (rebuilds != 1)
                    Fail("one new orbit of coverage should rebuild the picture once, not " + rebuilds);
                window.Canvas.ZoomBy(2f);
                _sm["zoomAfterWheel"] = window.Canvas.Zoom;
                _sm["markers"] = window.Canvas.Markers.Count;
                _sm["trackPoints"] = window.Canvas.Track.Count;
                if (window.Canvas.Markers.Count < 1 || window.Canvas.Track.Count < 10)
                    Fail("the map shows no vessel marker or no ground track");
                window.Canvas.ResetView();
                window.Visible = false;
                _report["scanMap"] = _sm;
                // Plan 1414: the planetary overlay on the 3D map.
                Key(Godot.Key.M);
                _nextAt = t + 0.8;
                _step = 258;
                break;
            }
            case 258:
            {
                _map.FocusBody(Home().Id);
                if (Hud?.Overlays is { Visible: false } panel)
                    Hud.TogglePanel(panel, Periapsis.GodotHead.Ui.ToolRail.OverlaysId);
                _map.Camera.OrbitMetres = 1.9e6;
                // The sun high over the spot: look from the sun's side.
                var sun = _map.SunDirection;
                _map.Camera.Yaw = Math.Atan2(sun.X, sun.Z) + 0.3;
                _map.Camera.Pitch = Math.Clamp(Math.Asin(Math.Clamp(sun.Y, -1f, 1f)), 0.0, 1.0) + 0.3;
                _so["sunDirection"] = sun.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + sun.Y.ToString("0.00", CultureInfo.InvariantCulture) + "," + sun.Z.ToString("0.00", CultureInfo.InvariantCulture);
                Hud?.Overlays?.Refresh();
                _so["rowsBefore"] = Hud?.Overlays?.RowIds.ToArray();
                _so["meshBeforeSwitch"] = _map.ScanMeshOf(Home().Id)?.Visible;
                Hud?.Overlays?.ButtonFor(MapView.ScanOverlayId(ScanMapLayer.Altimetry))?.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 3.0;
                _step = 259;
                break;
            }
            case 259:
            {
                var home = Home();
                var name = home.Name ?? "";
                _so["layerOn"] = _map.ScanLayerOn?.ToString();
                var mesh = _map.ScanMeshOf(home.Id);
                _so["meshVisible"] = mesh?.Visible;
                _so["detail"] = Hud?.Overlays?.DetailOf(MapView.ScanOverlayId(ScanMapLayer.Altimetry));
                if (_map.ScanLayerOn != ScanMapLayer.Altimetry || mesh is not { Visible: true })
                    Fail("the altimetry overlay is not on the home body after its row was pressed");
                ScanOverlayTexelCheck(home.Id, name, ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes, "altimetry");
                _saveShot(System.IO.Path.Combine(_outDir, "scanoverlay.png"));
                _so["redrawsAltimetry"] = _map.ScanRedraws;
                // A resource layer replaces the stock abundance overlay.
                var rowId = Hud?.Overlays?.RowIds.FirstOrDefault(r => r.StartsWith("scan:resource:", StringComparison.Ordinal));
                _so["resourceRow"] = rowId;
                _so["stockOverlayBefore"] = _map.AbundanceOn;
                if (rowId is null)
                    Fail("no scanned resource row is listed");
                else
                    Hud!.Overlays!.ButtonFor(rowId)!.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 3.0;
                _step = 260;
                break;
            }
            case 260:
            {
                var home = Home();
                var name = home.Name ?? "";
                _so["resourceLayerOn"] = _map.ScanLayerOn?.ToString();
                _so["stockOverlayWhileResourceOn"] = _map.AbundanceOn;
                if (_map.ScanLayerOn != ScanMapLayer.Resource || _map.AbundanceOn)
                    Fail("the resource layer should be on and the stock overlay off");
                ScanOverlayTexelCheck(home.Id, name, ScanBits.ResourceLoRes | ScanBits.ResourceHiRes, "resource");
                _saveShot(System.IO.Path.Combine(_outDir, "scanoverlay-resource.png"));
                // Quiet: no redraw while nothing changes.
                _smRebuilds = _map.ScanRedraws;
                _nextAt = t + 2.0;
                _step = 261;
                break;
            }
            case 261:
            {
                _so["idleRedraws"] = _map.ScanRedraws - _smRebuilds;
                if (_map.ScanRedraws != _smRebuilds)
                    Fail("the overlay was redrawn with no change in coverage");
                var rowId = Hud?.Overlays?.RowIds.FirstOrDefault(r => r.StartsWith("scan:resource:", StringComparison.Ordinal));
                if (rowId is not null)
                    Hud!.Overlays!.ButtonFor(rowId)!.EmitSignal(BaseButton.SignalName.Pressed); // off
                _nextAt = t + 0.5;
                _step = 262;
                break;
            }
            case 262:
            {
                _so["offLayer"] = _map.ScanLayerOn?.ToString();
                _so["offMeshVisible"] = _map.ScanMeshOf(Home().Id)?.Visible;
                _so["stockOverlayRestored"] = _map.AbundanceOn;
                if (_map.ScanLayerOn is not null || _map.ScanMeshOf(Home().Id)?.Visible == true || !_map.AbundanceOn)
                    Fail("switching the layer off should hide it and bring the stock overlay back");
                _report["scanOverlay"] = _so;
                Key(Godot.Key.M);
                _nextAt = t + 0.3;
                _step = 263;
                break;
            }
            case 263:
            {
                // Plan 1416: the scan instruments window from the rail.
                _si["railToolListed"] = Hud?.Rail?.ButtonFor(ToolRail.ScanInstrumentsId) is not null;
                if (Hud?.Rail?.ButtonFor(ToolRail.ScanInstrumentsId) is not { } button)
                {
                    Fail("no scan instruments tool in the rail");
                    _done = true;
                    _finish();
                    return;
                }
                button.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 1.0;
                _step = 264;
                break;
            }
            case 264:
            {
                var panel = Hud!.ScanInstruments!;
                _si["visible"] = panel.Visible;
                var r = _session.ScanInstrumentsOf();
                if (!panel.Visible || r is null)
                {
                    Fail("the scan instruments window is not open or the session reads nothing");
                    _done = true;
                    _finish();
                    return;
                }
                foreach (var (key, _) in ScanInstrumentsPanel.Rows)
                    _si[key] = panel.ValueOf(key);
                var name = r.Body;
                var covered = (int bit) => _session.ScanIsScanned(name, bit, r.LatitudeDegrees, ScanMapBase.ElevationLongitudeOf(r.LongitudeDegrees));
                _si["altHiCovered"] = covered(ScanBits.AltimetryHiRes);
                _si["biomeCovered"] = covered(ScanBits.Biome);
                _si["resourceCovered"] = covered(ScanBits.ResourceLoRes) || covered(ScanBits.ResourceHiRes);
                _si["terrainMetres"] = r.TerrainMetres;
                _si["slopeDegrees"] = r.SlopeDegrees;
                _si["biomeName"] = r.Biome;
                _si["resourceCount"] = r.Resources.Count;
                // Each row is shown exactly where its scan covers the cell under the vessel.
                if (panel.ValueOf("body") != name)
                    Fail("the body row reads " + panel.ValueOf("body") + ", not " + name);
                if ((r.TerrainMetres is not null) != (covered(ScanBits.AltimetryLoRes) || covered(ScanBits.AltimetryHiRes)))
                    Fail("terrain is shown where its scan does not cover, or the reverse");
                if ((r.SlopeDegrees is not null) != covered(ScanBits.AltimetryHiRes) && r.TerrainMetres is not null)
                    Fail("slope is shown where the high-resolution altimetry does not cover, or the reverse");
                if ((r.Biome is not null) != (covered(ScanBits.Biome) && _session.Biomes?.HasMap(Home().Id) == true))
                    Fail("biome is shown where its scan does not cover, or the reverse");
                if ((panel.ValueOf("terrain") == "not scanned") != (r.TerrainMetres is null))
                    Fail("the terrain row does not match the readout");
                _saveShot(System.IO.Path.Combine(_outDir, "scaninstruments.png"));
                _report["scanInstruments"] = _si;
                _nextAt = t + 0.3;
                _step = 265;
                break;
            }
            case 265:
            {
                _done = true;
                _finish();
                break;
            }
        }
    }
}
