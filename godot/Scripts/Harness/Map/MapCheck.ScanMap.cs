// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Mod.ScanMap.Head;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Scanning;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1404: the big scan map, run alone with <c>PERIAPSIS_MAP_PHASE=scanmap</c> (<c>-harness map -site orbit</c>; steps 250 to 259). The scan is a <b>fixture</b>: the craft is put in a polar orbit 200 km up
/// and the real <see cref="ScanPass"/> runs over 14 orbits with four made-up scanners (low-resolution altimetry 8 degrees, high-resolution altimetry with biome and resource 5 degrees, low-resolution resource 6 degrees, the imager's visual type 4 degrees, plan 1699),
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

    /// <summary>Plan 2030: the scan map mod's body overlay on this map (null while the mod is off).</summary>
    private ScanMapBodyOverlay? Overlay => _map.ModLayer<ScanMapBodyOverlay>();

    /// <summary>
    /// Plan 2030: with the scan map mod switched off, the rail has no scan map tool and no small-map tool, the Overlays tool lists no scanned-ground row, and no
    /// window exists. Writes what it found to <c>scanMap</c> in the report and a picture of the map.
    /// </summary>
    private void ScanMapOffCheck()
    {
        _sm["modOn"] = false;
        _sm["railToolListed"] = Hud!.Rail!.HasButton(ScanMapHead.ScanMapKey);
        _sm["smallRailToolListed"] = Hud.Rail.HasButton(ScanMapHead.SmallMapKey);
        _sm["scanDataRailToolListed"] = Hud.Rail.HasButton("scaninstruments");
        _sm["scanOverlayRows"] = _map.Overlays.Entries.Count(entry => entry.Id.StartsWith("scan:", StringComparison.Ordinal));
        if (_sm["railToolListed"] is true || _sm["smallRailToolListed"] is true || _sm["scanDataRailToolListed"] is true)
            Fail("the scan map mod is off, yet a scan map rail tool is listed");
        if (Hud.ScanMap is not null || Hud.ScanSmallMap is not null)
            Fail("the scan map mod is off, yet a scan map window exists");
        if ((int)_sm["scanOverlayRows"]! != 0)
            Fail("the scan map mod is off, yet the Overlays tool lists scanned-ground rows");
        _saveShot(System.IO.Path.Combine(_outDir, "scanmap-off.png"));
        _report["scanMap"] = _sm;
    }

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
            // Plan 1699: the imager's visual type (VisualHiRes), covered on the same grid as the others.
            new ScannerSpec(ScanBits.VisualHiRes, 4.0, 50_000, 500_000, 200_000, false, "fixture imager", 0),
        };
        return ScanPass.Run(_session.ScanMaps, new ScanBody(body.Name ?? "", radius, body.SphereOfInfluenceRadius - radius), specs, t0, t0 + orbits * period, period / 16.0, Sample);
    }

    private string? _smHoverBiome;
    private bool _smHovered;

    /// <summary>Plan 1678: puts the cursor over a cell the biome and high-resolution altimetry scans covered, near the middle of the map, and keeps the biome the session finds there.</summary>
    private void HoverScannedBiome(ScanMapWindow window)
    {
        var body = Home().Name ?? "";
        _smHoverBiome = null;
        for (var ring = 0; ring < 80 && _smHoverBiome is null; ring++)
            for (var k = -ring; k <= ring && _smHoverBiome is null; k++)
            {
                var lat = 10.5 + k * 0.5;
                var lon = 20.5 + ring * (k % 2 == 0 ? 1.0 : -1.0);
                var elevationLon = ScanMapBase.ElevationLongitudeOf(lon);
                if (!_session.ScanIsScanned(body, ScanBits.Biome | ScanBits.AltimetryHiRes, lat, elevationLon))
                    continue;
                if (_session.ScanMapProbe(body, lat, lon) is not { Biome: { } name, AltitudeMetres: > 0.0 })
                    continue;
                _smHoverBiome = name;
                window.Canvas.HoverAt(window.Canvas.ScreenOf(lat, lon));
                _sm["hoverAt"] = new[] { lat, lon };
            }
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
                    ScanMapLayer.Imager => ScanBits.VisualHiRes,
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
    private readonly Dictionary<string, object?> _sp = new();
    private readonly Dictionary<string, object?> _sz = new();
    private int _smHash;

    private static int ImageHash(Image? image)
    {
        if (image is null)
            return 0;
        var hash = new HashCode();
        hash.AddBytes(image.GetData());
        return hash.ToHashCode();
    }

    /// <summary>The small map's picture: a sampled texel is lit exactly where the session says one of the scans covers its cell.</summary>
    private void SmallPixelCheck(Image? image, int bits, string body, string name)
    {
        if (image is null)
        {
            Fail("the small scan map has no picture for " + name);
            return;
        }
        var (ur, ug, ub) = ScanMapPalette.Unscanned;
        var wrong = 0;
        var tested = 0;
        var lit = 0;
        for (var y = 3; y < image.GetHeight(); y += 7)
            for (var x = 5; x < image.GetWidth(); x += 9)
            {
                var lat = 90.0 - (y + 0.5) / image.GetHeight() * 180.0;
                var lon = ScanMapBase.LongitudeOfColumn(x);
                var elon = ScanMapBase.ElevationLongitudeOf(lon);
                var scanned = false;
                foreach (var bit in new[] { ScanBits.AltimetryLoRes, ScanBits.AltimetryHiRes, ScanBits.Biome, ScanBits.ResourceLoRes, ScanBits.ResourceHiRes })
                    if ((bits & bit) != 0 && _session.ScanIsScanned(body, bit, lat, elon))
                        scanned = true;
                var c = image.GetPixel(x, y);
                var shown = !(c.R8 == ur && c.G8 == ug && c.B8 == ub);
                tested++;
                lit += shown ? 1 : 0;
                if (shown != scanned)
                    wrong++;
            }
        _sp[name + "TexelsTested"] = tested;
        _sp[name + "TexelsShown"] = lit;
        _sp[name + "TexelsWrong"] = wrong;
        if (wrong != 0)
            Fail(name + ": " + wrong + " of " + tested + " sampled texels disagree with the session's coverage");
        if (lit == 0)
            Fail(name + ": nothing is shown although cells are scanned");
    }

    /// <summary>Plan 1414: every sampled texel of the overlay on the sphere is clear exactly where the session says the cell is not scanned (the sphere layout: row 0 south, u the elevation longitude).</summary>
    private void ScanOverlayTexelCheck(int bodyId, string body, int bits, string name)
    {
        var image = Overlay?.ScanTextureOf(bodyId)?.GetImage();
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
                _sm["fixture"] = "FIXTURE: polar orbit 200 km, 8 orbits of four made-up scanners through the real ScanPass, " + name + ", resource seed 20261102";
                _sm["cellsMarked"] = marked;
                foreach (var (label, bits) in new[] { ("altLo", ScanBits.AltimetryLoRes), ("altHi", ScanBits.AltimetryHiRes), ("biome", ScanBits.Biome), ("resLo", ScanBits.ResourceLoRes), ("resHi", ScanBits.ResourceHiRes), ("imager", ScanBits.VisualHiRes) })
                    _sm["percent_" + label] = _session.ScanPercent(name, bits);
                _nextAt = t + 0.5;
                // PERIAPSIS_SCAN_POLISH_ONLY=1 goes straight to plan 1443's checks (steps 265 on), skipping the big map, overlay and instruments of plans 1404, 1414 and 1416.
                _step = System.Environment.GetEnvironmentVariable("PERIAPSIS_SCAN_POLISH_ONLY") == "1" ? 265 : 251;
                break;
            }
            case 251:
            {
                if (Hud?.Rail is null)
                {
                    Fail("no HUD rail");
                    _done = true;
                    _finish();
                    return;
                }
                if (window is null)
                {
                    // Plan 2030: the scan map mod is switched off: no rail tool, no window, no scanned ground on the map. The fixture above ran; nothing else is checked.
                    ScanMapOffCheck();
                    _done = true;
                    _finish();
                    return;
                }
                _sm["railToolListed"] = Hud.Rail.HasButton(ScanMapHead.ScanMapKey);
                Hud.Rail.ButtonFor(ScanMapHead.ScanMapKey).EmitSignal(BaseButton.SignalName.Pressed);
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
                if (layer == ScanMapLayer.Biome)
                    HoverScannedBiome(window);
                else
                    window.Canvas.HoverAt(null);
                _nextAt = t + 1.5;
                _step = 254;
                break;
            }
            case 254:
            {
                var layer = SmLayers[_smLayer];
                var body = Home().Name ?? "";
                if (layer == ScanMapLayer.Biome && !_smHovered)
                {
                    // The legend under the map changes the map's height once it is in: point again after the layout settled.
                    _smHovered = true;
                    HoverScannedBiome(window!);
                    _nextAt = t + 0.5;
                    break;
                }
                ScanMapPixelCheck(window!, body, layer, layer.ToString().ToLowerInvariant());
                _sm[layer.ToString().ToLowerInvariant() + "Text"] = window!.CoverageText;
                if (layer == ScanMapLayer.Imager)
                {
                    // Plan 1699: the imager layer's own coverage, its percent covered and nothing else.
                    var imagerPercent = _session.ScanPercent(body, ScanBits.VisualHiRes);
                    var expectedImager = "Imager " + imagerPercent.ToString("0.0", CultureInfo.InvariantCulture) + " % covered";
                    _sm["imagerPercent"] = imagerPercent;
                    if (imagerPercent <= 0.0 || window.CoverageText != expectedImager)
                        Fail("the imager layer should read \"" + expectedImager + "\" with cells covered: " + window.CoverageText);
                }
                if (layer == ScanMapLayer.Biome)
                {
                    // Plan 1678: the readout under the cursor names the biome the session finds there, and the legend lists the body's biomes.
                    var lines = window.Canvas.HoverLines;
                    _sm["hoverLines"] = lines.ToList();
                    _sm["legend"] = window.LegendNames.ToList();
                    var expectedBiome = _smHoverBiome;
                    if (expectedBiome is null || !lines.Any(l => l.Contains(expectedBiome, StringComparison.Ordinal)))
                        Fail("the hover readout should name the biome " + (expectedBiome ?? "(none found)") + ": " + string.Join(" | ", lines));
                    if (lines.Count < 3)
                        Fail("the hover readout should give position, biome and altitude over a high-resolution cell: " + string.Join(" | ", lines));
                    var legend = _session.ScanMapLegend(body);
                    if (legend.Count == 0 || !window.LegendNames.SequenceEqual(legend.Select(e => e.Name)))
                        Fail("the legend should list the body's biomes: " + string.Join(", ", window.LegendNames));
                    _saveShot(System.IO.Path.Combine(_outDir, "scanmap-biome-hover.png"));
                }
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
                _so["meshBeforeSwitch"] = Overlay?.ScanMeshOf(Home().Id)?.Visible;
                Hud?.Overlays?.ButtonFor(ScanMapBodyOverlay.ScanOverlayId(ScanMapLayer.Altimetry))?.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 3.0;
                _step = 259;
                break;
            }
            case 259:
            {
                var home = Home();
                var name = home.Name ?? "";
                _so["layerOn"] = Overlay?.ScanLayerOn?.ToString();
                var mesh = Overlay?.ScanMeshOf(home.Id);
                _so["meshVisible"] = mesh?.Visible;
                _so["detail"] = Hud?.Overlays?.DetailOf(ScanMapBodyOverlay.ScanOverlayId(ScanMapLayer.Altimetry));
                if (Overlay?.ScanLayerOn != ScanMapLayer.Altimetry || mesh is not { Visible: true })
                    Fail("the altimetry overlay is not on the home body after its row was pressed");
                ScanOverlayTexelCheck(home.Id, name, ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes, "altimetry");
                _saveShot(System.IO.Path.Combine(_outDir, "scanoverlay.png"));
                _so["redrawsAltimetry"] = (Overlay?.ScanRedraws ?? 0);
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
                _so["resourceLayerOn"] = Overlay?.ScanLayerOn?.ToString();
                _so["stockOverlayWhileResourceOn"] = _map.AbundanceOn;
                if (Overlay?.ScanLayerOn != ScanMapLayer.Resource || _map.AbundanceOn)
                    Fail("the resource layer should be on and the stock overlay off");
                ScanOverlayTexelCheck(home.Id, name, ScanBits.ResourceLoRes | ScanBits.ResourceHiRes, "resource");
                _saveShot(System.IO.Path.Combine(_outDir, "scanoverlay-resource.png"));
                // Quiet: no redraw while nothing changes.
                _smRebuilds = (Overlay?.ScanRedraws ?? 0);
                _nextAt = t + 2.0;
                _step = 261;
                break;
            }
            case 261:
            {
                _so["idleRedraws"] = (Overlay?.ScanRedraws ?? 0) - _smRebuilds;
                if ((Overlay?.ScanRedraws ?? 0) != _smRebuilds)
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
                _so["offLayer"] = Overlay?.ScanLayerOn?.ToString();
                _so["offMeshVisible"] = Overlay?.ScanMeshOf(Home().Id)?.Visible;
                _so["stockOverlayRestored"] = _map.AbundanceOn;
                if (Overlay?.ScanLayerOn is not null || Overlay?.ScanMeshOf(Home().Id)?.Visible == true || !_map.AbundanceOn)
                    Fail("switching the layer off should hide it and bring the stock overlay back");
                _report["scanOverlay"] = _so;
                Key(Godot.Key.M);
                _nextAt = t + 0.3;
                _step = 263;
                break;
            }
            case 263:
            {
                // Plan 2030 (plan 1416's instruments, folded in): the instruments are a section of the scan map window, with no rail button of their own.
                _si["railToolListed"] = Hud?.Rail?.HasButton("scaninstruments") == true;
                if (_si["railToolListed"] is true)
                    Fail("the scan instruments still have a rail button of their own");
                if (window is null)
                {
                    Fail("no scan map window to hold the instruments");
                    _done = true;
                    _finish();
                    return;
                }
                if (!window.Visible)
                    window.Visible = true;
                _si["sectionInWindow"] = window.Instruments is not null;
                _nextAt = t + 1.0;
                _step = 264;
                break;
            }
            case 264:
            {
                var section = window!.Instruments;
                section.Refresh(_session); // the same frame's reading as the one the rows are checked against
                _si["visible"] = window.Visible;
                var r = _session.ScanInstrumentsOf();
                if (!window.Visible || r is null)
                {
                    Fail("the scan map window is not open or the session reads nothing");
                    _done = true;
                    _finish();
                    return;
                }
                foreach (var (key, _) in ScanInstrumentsSection.Rows)
                    _si[key] = section.ValueOf(key);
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
                if (section.ValueOf("body") != name)
                    Fail("the body row reads " + section.ValueOf("body") + ", not " + name);
                if ((r.TerrainMetres is not null) != (covered(ScanBits.AltimetryLoRes) || covered(ScanBits.AltimetryHiRes)))
                    Fail("terrain is shown where its scan does not cover, or the reverse");
                if ((r.SlopeDegrees is not null) != covered(ScanBits.AltimetryHiRes) && r.TerrainMetres is not null)
                    Fail("slope is shown where the high-resolution altimetry does not cover, or the reverse");
                if ((r.Biome is not null) != (covered(ScanBits.Biome) && _session.Biomes?.HasMap(Home().Id) == true))
                    Fail("biome is shown where its scan does not cover, or the reverse");
                if ((section.ValueOf("terrain") == Periapsis.Data.Localization.OwnText.Get("#PERI_scan_ins_not_scanned")) != (r.TerrainMetres is null))
                    Fail("the terrain row does not match the readout");
                _saveShot(System.IO.Path.Combine(_outDir, "scaninstruments.png"));
                _report["scanInstruments"] = _si;
                _nextAt = t + 0.3;
                _step = 265;
                break;
            }
            case 265:
            {
                // Plan 1443, plan 2030, plan 2044: the small map opens from the big map's icon button (tooltip the mini-map's), and the rail lists no button for it. The
                // big map is closed first (the state step 263 leaves it in is open), then opened from its rail button, as a player does.
                Hud!.ScanMap!.Visible = false;
                _sp["railToolListed"] = Hud.Rail!.HasButton(ScanMapHead.SmallMapKey);
                if (_sp["railToolListed"] is true)
                    Fail("the small scan map must not have a rail button of its own");
                Hud!.Rail!.ButtonFor(ScanMapHead.ScanMapKey)!.EmitSignal(BaseButton.SignalName.Pressed);
                var openButton = Hud!.ScanMap!.SmallMapButton;
                _sp["openButtonTooltip"] = openButton.TooltipText;
                if (!openButton.Visible || openButton.TooltipText != Periapsis.Data.Localization.OwnText.Get("#PERI_tool_mini_map_tip"))
                {
                    Fail("the big scan map has no visible icon button with the small map's tooltip");
                    _done = true;
                    _finish();
                    return;
                }
                openButton.EmitSignal(BaseButton.SignalName.Pressed);
                _nextAt = t + 2.5;
                _step = 266;
                break;
            }
            case 266:
            {
                var small = Hud!.ScanSmallMap!;
                var body = Home().Name ?? "";
                _sp["visible"] = small.Visible;
                _sp["body"] = small.Body;
                _sp["rebuilds"] = small.RebuildCount;
                _sp["coverageText"] = small.CoverageText;
                _sp["markers"] = small.Canvas.Markers.Count;
                _sp["canvasSize"] = small.Canvas.Size.X.ToString("0", CultureInfo.InvariantCulture) + "x" + small.Canvas.Size.Y.ToString("0", CultureInfo.InvariantCulture);
                if (!small.Visible || small.Body != body || small.RebuildCount < 1)
                    Fail("the small scan map is not open on the home body or has no picture: " + small.Body);
                SmallPixelCheck(small.Canvas.Texture?.GetImage(), ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes, body, "small altimetry");
                _saveShot(System.IO.Path.Combine(_outDir, "scansmall.png"));
                small.ShowLayer(ScanMapLayer.Biome);
                _nextAt = t + 1.5;
                _step = 267;
                break;
            }
            case 267:
            {
                var small = Hud!.ScanSmallMap!;
                SmallPixelCheck(small.Canvas.Texture?.GetImage(), ScanBits.Biome, Home().Name ?? "", "small biome");
                _sp["biomeText"] = small.CoverageText;
                _report["scanSmallMap"] = _sp;
                small.Visible = false;
                // Plan 1443: the big map, zoomed on the vessel (it is still open from step 265: the small map opened from its button).
                window = Hud.ScanMap!;
                window.Visible = true;
                window.Show(Home().Name ?? "", ScanMapLayer.Altimetry);
                _nextAt = t + 2.0;
                _step = 268;
                break;
            }
            case 268:
            {
                window = Hud!.ScanMap!;
                var marker = window.Canvas.Markers.FirstOrDefault(m => m.Primary);
                _sz["flatTextureW"] = window.Canvas.Texture?.GetWidth();
                _sz["baseRebuilds"] = window.RebuildCount;
                _sz["libraryGroups"] = ScanMapStyles.Ready?.Library.GroupNames.Count;
                _sz["configBodies"] = ScanMapStyles.Ready?.Config.Bodies.Count;
                window.Canvas.ZoomTo(6f, marker.LatitudeDegrees, marker.LongitudeDegrees);
                _sz["zoom"] = window.Canvas.Zoom;
                _smRebuilds = window.DetailRebuildCount;
                _nextAt = t + 3.0; // the view must rest for one look (0.5 s), then the picture is made on a worker
                _step = 269;
                break;
            }
            case 269:
            {
                window = Hud!.ScanMap!;
                var body = Home().Name ?? "";
                _sz["detailRebuilds"] = window.DetailRebuildCount - _smRebuilds;
                _sz["detailMs"] = window.LastDetailMs;
                if (window.DetailRebuildCount - _smRebuilds < 1 || window.Canvas.DetailTexture is null)
                    Fail("no hi-def picture was made for the zoomed view");
                else
                {
                    var region = window.Canvas.DetailRegion!.Value;
                    _sz["detailRegion"] = region.LonMin.ToString("0.0", CultureInfo.InvariantCulture) + ".." + region.LonMax.ToString("0.0", CultureInfo.InvariantCulture) + " x " + region.LatMin.ToString("0.0", CultureInfo.InvariantCulture) + ".." + region.LatMax.ToString("0.0", CultureInfo.InvariantCulture);
                    var image = window.Canvas.DetailTexture.GetImage();
                    _sz["detailSize"] = image.GetWidth() + "x" + image.GetHeight();
                    _sz["baseSize"] = ScanMapBase.Width + "x" + ScanMapBase.Height;
                    if (image.GetWidth() <= 0 || image.GetHeight() <= 0)
                        Fail("the hi-def picture is empty");
                    var wrong = 0;
                    var tested = 0;
                    var lit = 0;
                    var (ur, ug, ub) = ScanMapPalette.Unscanned;
                    var dLon = (region.LonMax - region.LonMin) / image.GetWidth();
                    var dLat = (region.LatMax - region.LatMin) / image.GetHeight();
                    for (var y = 3; y < image.GetHeight(); y += 7)
                        for (var x = 5; x < image.GetWidth(); x += 9)
                        {
                            var lat = region.LatMax - (y + 0.5) * dLat;
                            var elon = ScanMapBase.ElevationLongitudeOf(region.LonMin + (x + 0.5) * dLon);
                            var scanned = _session.ScanIsScanned(body, ScanBits.AltimetryLoRes, lat, elon) || _session.ScanIsScanned(body, ScanBits.AltimetryHiRes, lat, elon);
                            var c = image.GetPixel(x, y);
                            var shown = !(c.R8 == ur && c.G8 == ug && c.B8 == ub);
                            tested++;
                            lit += shown ? 1 : 0;
                            if (shown != scanned)
                                wrong++;
                        }
                    _sz["detailTexelsTested"] = tested;
                    _sz["detailTexelsShown"] = lit;
                    _sz["detailTexelsWrong"] = wrong;
                    if (wrong != 0)
                        Fail("hi-def picture: " + wrong + " of " + tested + " sampled pixels disagree with the session's coverage");
                }
                // No further picture while the view stays put.
                _smRebuilds = window.DetailRebuildCount;
                _saveShot(System.IO.Path.Combine(_outDir, "scanzoom.png"));
                _nextAt = t + 2.0;
                _step = 270;
                break;
            }
            case 270:
            {
                window = Hud!.ScanMap!;
                _sz["idleDetailRebuilds"] = window.DetailRebuildCount - _smRebuilds;
                if (window.DetailRebuildCount != _smRebuilds)
                    Fail("the hi-def picture was remade with the view and the coverage unchanged");
                // The palette: pick a group of the mod's library (RdGy when it has it) and the picture must change, the scanned cells must not.
                window.Canvas.ResetView();
                _nextAt = t + 1.2;
                _step = 271;
                break;
            }
            case 271:
            {
                window = Hud!.ScanMap!;
                _sz["paletteItems"] = window.PaletteChooser.ItemCount;
                _sz["paletteBefore"] = window.PaletteChoice.Group;
                _smHash = ImageHash(window.Canvas.Texture?.GetImage());
                var group = Enumerable.Range(0, window.PaletteChooser.ItemCount).Select(i => window.PaletteChooser.GetItemText(i)).FirstOrDefault(g => g == "RdGy") ?? Enumerable.Range(0, window.PaletteChooser.ItemCount).Select(i => window.PaletteChooser.GetItemText(i)).FirstOrDefault(g => g != "Default");
                if (group is null)
                {
                    _sz["paletteSkipped"] = "the install has no scanner colour files";
                    _step = 273;
                    _nextAt = t + 0.1;
                    break;
                }
                window.SetPalette(group, 11, true, false);
                _sz["paletteAfter"] = window.PaletteChoice.Group + "/" + window.PaletteChoice.Size + (window.PaletteChoice.Reverse ? "/reverse" : "");
                _nextAt = t + 2.0;
                _step = 272;
                break;
            }
            case 272:
            {
                window = Hud!.ScanMap!;
                var hash = ImageHash(window.Canvas.Texture?.GetImage());
                _sz["pictureChangedByPalette"] = hash != _smHash;
                if (hash == _smHash)
                    Fail("choosing another palette did not change the picture");
                ScanMapPixelCheck(window, Home().Name ?? "", ScanMapLayer.Altimetry, "altimetry with the new palette");
                _saveShot(System.IO.Path.Combine(_outDir, "scanpalette.png"));
                _nextAt = t + 0.2;
                _step = 273;
                break;
            }
            case 273:
            {
                // Export: a PNG and a CSV into the game's folder; nothing is opened.
                window = Hud!.ScanMap!;
                _sz["openedBefore"] = ExternalOpen.Opened.Count;
                window.StartExport(true);
                _nextAt = t + 6.0;
                _step = 274;
                break;
            }
            case 274:
            {
                window = Hud!.ScanMap!;
                _sz["pngPath"] = window.LastExportPath;
                if (window.LastExportPath is not { } png || !System.IO.File.Exists(png))
                {
                    Fail("the PNG export wrote no file: " + window.StatusText);
                }
                else
                {
                    var image = Image.LoadFromFile(png);
                    _sz["pngSize"] = image.GetWidth() + "x" + image.GetHeight();
                    var (ur, ug, ub) = ScanMapPalette.Unscanned;
                    var lit = 0;
                    for (var y = 0; y < image.GetHeight(); y += 9)
                        for (var x = 0; x < image.GetWidth(); x += 9)
                        {
                            var c = image.GetPixel(x, y);
                            lit += c.R8 == ur && c.G8 == ug && c.B8 == ub ? 0 : 1;
                        }
                    _sz["pngLitSamples"] = lit;
                    if (image.GetWidth() != ScanMapWindow.ExportWidth || image.GetHeight() != ScanMapWindow.ExportHeight || lit == 0)
                        Fail("the exported PNG has the wrong size or shows nothing");
                    System.IO.File.Copy(png, System.IO.Path.Combine(_outDir, "scanexport.png"), true);
                }
                window.StartExport(false);
                _nextAt = t + 4.0;
                _step = 275;
                break;
            }
            case 275:
            {
                window = Hud!.ScanMap!;
                _sz["csvPath"] = window.LastExportPath;
                if (window.LastExportPath is not { } csv || !csv.EndsWith(".csv", StringComparison.Ordinal) || !System.IO.File.Exists(csv))
                {
                    Fail("the CSV export wrote no file: " + window.StatusText);
                }
                else
                {
                    var lines = System.IO.File.ReadAllLines(csv);
                    _sz["csvRows"] = lines.Length - 1;
                    _sz["csvHeader"] = lines[0];
                    var body = Home().Name ?? "";
                    // A row for every cell any scan covered: at least as many rows as the largest single map has cells.
                    var scannedCells = new[] { ScanBits.AltimetryLoRes, ScanBits.AltimetryHiRes, ScanBits.Biome, ScanBits.ResourceLoRes, ScanBits.ResourceHiRes }
                        .Max(bit => _session.ScanMaps.Find(body, bit)?.Count ?? 0);
                    _sz["csvLargestSingleMap"] = scannedCells;
                    if (lines.Length - 1 < scannedCells)
                        Fail("the CSV has fewer rows than the largest scan map has cells");
                }
                // Open folder: recorded, never opened.
                ((Button)window.FindChild("ScanExportOpen", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
                _sz["openedAfter"] = ExternalOpen.Opened.Count;
                _sz["openedTarget"] = ExternalOpen.Opened.LastOrDefault();
                if (ExternalOpen.Stub is false || ExternalOpen.Opened.Count != (int)_sz["openedBefore"]! + 1)
                    Fail("Open folder should only be recorded in a scripted run");
                _report["scanZoomPalette"] = _sz;
                _nextAt = t + 0.3;
                _step = 280;
                break;
            }
            case 280:
            {
                _done = true;
                _finish();
                break;
            }
        }
    }
}
