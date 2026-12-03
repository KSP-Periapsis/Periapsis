// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1624 goal 5: the census items added this slice: a config node's public node and value lists, file load and save, text parse and the
/// vector/colour helpers; a texture made from code keeps its pixels; the dialog skin, the save folder and the map view.
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInApiTests
{
    [Fact]
    public void Config_node_lists_load_save_and_parse()
    {
        var node = ConfigNode.Parse("// a comment\nversion = 2\nSETTINGS\n{\n\tscale = 1.5 // trailing\n\tCHILD { a = 1 }\n}\nSETTINGS\n{\n}\n");
        Assert.Equal("root", node.name);
        Assert.Equal("2", node.GetValue("version"));
        Assert.Equal(2, node.nodes.Count);
        Assert.Equal("1.5", node.nodes[0].GetValue("scale"));
        Assert.Equal("1", node.nodes[0].GetNode("CHILD").GetValue("a"));
        var names = new List<string>();
        foreach (ConfigNode n in node.nodes)
            names.Add(n.name);
        Assert.Equal(new[] { "SETTINGS", "SETTINGS" }, names);
        node.values.Add(new ConfigNode.Value("extra", "x"));
        Assert.Equal("x", node.GetValue("extra")); // the lists are views over the node's own

        var dir = Path.Combine(Path.GetTempPath(), "periapsis-1624-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "settings.cfg");
        Assert.True(node.Save(file));
        var back = ConfigNode.Load(file);
        Assert.NotNull(back);
        Assert.Equal("2", back.GetValue("version"));
        Assert.Equal(2, back.GetNodes("SETTINGS").Length);
        Assert.Equal("1", back.GetNode("SETTINGS").GetNode("CHILD").GetValue("a"));
        Assert.Null(ConfigNode.Load(Path.Combine(dir, "missing.cfg")));
        File.Delete(file);
        Directory.Delete(dir);

        var v = ConfigNode.ParseVector3("1, 2.5, -3");
        Assert.Equal(2.5f, v.y, 5);
        Assert.Equal(-3f, ConfigNode.ParseVector3(ConfigNode.WriteVector(v)).z, 5);
        var c = ConfigNode.ParseColor("0.5,0.25,1");
        Assert.Equal(1f, c.a, 5);
        Assert.Equal(128, ConfigNode.ParseColor32("128,0,0").r);
        var target = new ConfigNode("x");
        target.AddValue("mode", "Second");
        var mode = DayOfWeek.Sunday;
        Assert.False(target.TryGetEnum("missing", ref mode, DayOfWeek.Monday));
        Assert.Equal(DayOfWeek.Monday, mode);
    }

    /// <summary>
    /// Plan 1624 goal 1: the stand-in curve and our sim's curve evaluate the same keys to the same values (within float rounding), for keys with no
    /// tangents (both infer the central difference inside and flat ends) and for keys with explicit tangents. The VASIMR gaps of 1621/1622 therefore come
    /// from how each side builds its curve, not from evaluation: the mod adds its Isp-thrust keys with explicit zero tangents, the port reads them as
    /// tangent-less config keys.
    /// </summary>
    [Fact]
    public void The_stand_in_curve_and_ours_agree_on_the_same_keys()
    {
        var sets = new[]
        {
            new[] { (4000.0, 22.65), (6000.0, 14.70), (8000.0, 9.18) },
            new[] { (0.0, 6000.0), (1.0, 60.0), (2.0, 0.001) },
            new[] { (0.0, 6000.0), (1.0, 60.0), (4.0, 0.001) },
        };
        foreach (var explicitZero in new[] { false, true })
            foreach (var keys in sets)
            {
                var standIn = new FloatCurve();
                foreach (var (t, v) in keys)
                {
                    if (explicitZero)
                        standIn.Add((float)t, (float)v, 0f, 0f);
                    else
                        standIn.Add((float)t, (float)v);
                }
                var ours = new Periapsis.Sim.Curves.HermiteCurve(keys.Select(k => explicitZero
                    ? Periapsis.Sim.Curves.Keyframe.Explicit(k.Item1, k.Item2, 0, 0)
                    : Periapsis.Sim.Curves.Keyframe.Implicit(k.Item1, k.Item2)).ToList());
                var lo = keys[0].Item1;
                var hi = keys[^1].Item1;
                var scale = keys.Max(k => Math.Abs(k.Item2)); // float rounding is relative to the curve's largest value
                for (var i = 0; i <= 200; i++)
                {
                    var x = lo + (hi - lo) * i / 200.0;
                    var a = standIn.Evaluate((float)x);
                    var b = ours.Evaluate(x);
                    Assert.True(Math.Abs(a - b) <= 1e-6 * scale + 1e-4 * Math.Abs(b), $"x {x}: stand-in {a}, ours {b} (explicit zero {explicitZero})");
                }
            }
        // The mod's Isp-thrust curve at Isp 5000: the mod's own build (zero tangents) gives the straight-line midpoint; tangent-less keys give the port's number.
        var mod = new FloatCurve();
        mod.Add(4000f, 22.65f, 0f, 0f);
        mod.Add(6000f, 14.70f, 0f, 0f);
        mod.Add(8000f, 9.18f, 0f, 0f);
        Assert.Equal(18.675f, mod.Evaluate(5000f), 3);
        var port = new FloatCurve();
        port.Add(4000f, 22.65f);
        port.Add(6000f, 14.70f);
        port.Add(8000f, 9.18f);
        Assert.Equal(19.5169f, port.Evaluate(5000f), 3);
    }

    [Fact]
    public void A_texture_made_from_code_keeps_its_pixels()
    {
        var t = new Texture2D(4, 2);
        t.SetPixel(3, 1, new Color(1f, 0f, 0f, 1f));
        t.Apply();
        Assert.Equal(1, t.AppliedCount);
        Assert.Equal(1f, t.GetPixel(3, 1).r, 3);
        Assert.Equal(0f, t.GetPixel(0, 0).a, 3);
        t.SetPixels32(new Color32[8]);
        Assert.Equal(0f, t.GetPixel(3, 1).r, 3);
        Assert.Equal(8, t.GetPixels32().Length);
    }

    [Fact]
    public void Skin_save_folder_and_map_view()
    {
        _ = new NativeWorld(null, null, null);
        Assert.Same(UISkinManager.defaultSkin, HighLogic.UISkin);
        Assert.Equal("default", HighLogic.SaveFolder);
        Assert.False(MapView.MapIsEnabled);
        Periapsis.ModHost.Native.Game.GameHooks.MapViewOpen = true;
        Assert.True(MapView.MapIsEnabled);
        Assert.NotNull(MapView.MapCamera);
        Periapsis.ModHost.Native.Game.GameHooks.MapViewOpen = false;
    }
}
