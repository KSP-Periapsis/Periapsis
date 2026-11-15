// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Periapsis.Sim.Diagnostics;

namespace Periapsis.GodotHead;

/// <summary>
/// The one way a harness scenario writes its report (plan 641): the report as JSON with a <c>"version"</c> member first, the build's display version, so a result file says
/// which build made it. A report that already has a "version" member keeps it.
/// </summary>
public static class HarnessJson
{
    /// <summary>The report as JSON text (indented unless <paramref name="options"/> say otherwise) with "version" as its first member.</summary>
    public static string Serialize(object report, JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { WriteIndented = true };
        var node = JsonSerializer.SerializeToNode(report, report.GetType(), options);
        if (node is not JsonObject body)
            return new JsonObject { ["version"] = BuildInfo.Display, ["report"] = node }.ToJsonString(options);
        if (body.ContainsKey("version"))
        {
            AddRawKeys(body);
            return body.ToJsonString(options);
        }
        var result = new JsonObject { ["version"] = BuildInfo.Display };
        foreach (var member in body.ToList())
        {
            body.Remove(member.Key);
            result[member.Key] = member.Value;
        }
        AddRawKeys(result);
        return result.ToJsonString(options);
    }

    /// <summary>
    /// Plan 1546: every scenario's report passes through here, so the scene as it stands then is scanned once for a control that shows a raw <c>#PERI_</c> key
    /// (<see cref="MissingKeyScan"/>); a hit is written as <c>"missingKeysOnScreen"</c> (absent when clean). A sweep of the reports greps for the member.
    /// </summary>
    private static void AddRawKeys(JsonObject body)
    {
        // Plan 1702: the engine errors logged since the process started (absent when none). A scenario that must not log one fails on LogRing.EngineErrorTotal.
        if (LogRing.EngineErrorTotal > 0 && !body.ContainsKey("engineErrors"))
            body["engineErrors"] = new JsonArray(LogRing.EngineErrorSummary().Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        if (body.ContainsKey("missingKeysOnScreen"))
            return;
        try
        {
            if ((Godot.Engine.GetMainLoop() as Godot.SceneTree)?.Root is not { } root)
                return;
            var found = MissingKeyScan.Find(root);
            if (found.Count > 0)
                body["missingKeysOnScreen"] = new JsonArray(found.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
            var glyphs = MissingKeyScan.MissingGlyphs(root);
            if (glyphs.Count > 0)
                body["missingGlyphsOnScreen"] = new JsonArray(glyphs.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        }
        catch (System.Exception)
        {
            // the scene is gone or this is not the main thread: the scan is a convenience, never a reason to lose the report
        }
    }
}
