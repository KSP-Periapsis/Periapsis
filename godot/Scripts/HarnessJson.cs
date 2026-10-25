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
            return body.ToJsonString(options);
        var result = new JsonObject { ["version"] = BuildInfo.Display };
        foreach (var member in body.ToList())
        {
            body.Remove(member.Key);
            result[member.Key] = member.Value;
        }
        return result.ToJsonString(options);
    }
}
