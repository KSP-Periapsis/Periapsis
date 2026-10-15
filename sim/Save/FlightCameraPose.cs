// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Save;

/// <summary>
/// The flight camera pose kept beside a save point (<c>&lt;name&gt;.camera.cfg</c>, plan 051/060): orbit distance, pitch and yaw. It is a
/// head-neutral record, not a camera: each head maps it onto its own (the Unity solar-system camera, the Godot orbit camera), so a save
/// made in one head frames the craft in the other. Plan 272 moved the file format here from the Unity <c>GameSaveService</c>.
/// </summary>
/// <param name="OrbitMetres">Camera distance from the focused vessel, in metres.</param>
/// <param name="Pitch">Pitch in degrees (the unit the Unity camera keeps; positive looks down on the craft).</param>
/// <param name="Yaw">Yaw in degrees around the vessel's local up. Its zero is each head's own, so the same yaw frames the craft from a different side in the two heads; distance and pitch mean the same in both.</param>
public readonly record struct FlightCameraPose(double OrbitMetres, float Pitch, float Yaw)
{
    /// <summary>The file text: one <c>key = value</c> line each for <c>orbitMetres</c>, <c>pitch</c> and <c>yaw</c> (round-trip format, invariant culture).</summary>
    public string ToCfg()
    {
        var inv = CultureInfo.InvariantCulture;
        return "orbitMetres = " + OrbitMetres.ToString("R", inv) + "\n" +
               "pitch = " + Pitch.ToString("R", inv) + "\n" +
               "yaw = " + Yaw.ToString("R", inv) + "\n";
    }

    /// <summary>
    /// Parses the text of a camera.cfg. Null when the text is null, empty or unparseable, or the orbit distance is not positive
    /// (an unusable pose is the same as none).
    /// </summary>
    public static FlightCameraPose? TryParse(string? cameraCfg)
    {
        if (string.IsNullOrEmpty(cameraCfg))
            return null;
        var inv = CultureInfo.InvariantCulture;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in cameraCfg.Split('\n'))
        {
            var eq = line.IndexOf('=');
            if (eq > 0)
                values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
        }
        if (values.TryGetValue("orbitMetres", out var o) && double.TryParse(o, NumberStyles.Float, inv, out var orbit) && orbit > 0
            && values.TryGetValue("pitch", out var p) && float.TryParse(p, NumberStyles.Float, inv, out var pitch)
            && values.TryGetValue("yaw", out var y) && float.TryParse(y, NumberStyles.Float, inv, out var yaw))
            return new FlightCameraPose(orbit, pitch, yaw);
        return null;
    }
}
