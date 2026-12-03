// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1926: a diagnostic (<c>PERIAPSIS_STAR_DIAG=1</c>) for Kopernicus's <c>StarLightSwitcher</c> lambda. Its <c>HomeStar</c> takes
/// <c>PSystemManager.localBodies.First(b =&gt; b.flightGlobalsIndex == 0).scaledBody.GetComponent&lt;StarComponent&gt;()</c>, and the lambda calls
/// <c>SetAsActive</c> on the result. This logs, on each GUI-ready event (the lambda's event, subscribed here before the mod's scene addon), which
/// object the bodies list holds at index 0, which object the spawn's prefab tree and Kopernicus's own star list hold, and what the scaled body carries.
/// Object identity is <see cref="RuntimeHelpers.GetHashCode(object)"/>, so one object reads the same number in every line of a run.
/// </summary>
internal static class KopernicusStarDiagnostics
{
    /// <summary>The diagnostic is off unless the environment asks for it.</summary>
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("PERIAPSIS_STAR_DIAG") == "1";

    private const int MaxLines = 40;
    private static int _lines;

    /// <summary>Subscribes the diagnostic to the GUI-ready event, before the scene addons start. A no-op unless <see cref="Enabled"/>.</summary>
    internal static void Subscribe()
    {
        if (!Enabled)
            return;
        GameEvents.onLevelWasLoadedGUIReady.Add(scene => Describe($"GUIReady {scene}"));
    }

    /// <summary>Logs the bodies, the prefab tree, and Kopernicus's star list, each as one line per object.</summary>
    internal static void Describe(string when)
    {
        if (!Enabled || _lines >= MaxLines)
            return;
        try
        {
            var sb = new StringBuilder();
            sb.Append("[Periapsis] star diag ").Append(when).Append(": scene ").Append(HighLogic.LoadedScene);
            var bodies = FlightGlobals.Bodies;
            sb.Append(", FlightGlobals.Bodies ").Append(bodies?.Count ?? -1);
            var local0 = bodies?.FirstOrDefault(b => b != null && b.flightGlobalsIndex == 0);
            sb.Append(", localBodies[index 0] ").Append(Ident(local0));
            Log(sb.ToString());

            foreach (var b in (bodies ?? new List<CelestialBody>()).Take(3))
                Log("  body " + Ident(b) + " index " + b.flightGlobalsIndex + " scaled " + ScaledOf(b));

            var root = PSystemManager.Instance?.systemPrefab?.rootBody;
            Log("  prefab rootBody " + (root is null ? "null" : Node(root)));
            if (root?.celestialBody is { } loaderSun)
                Log("  prefab root body scaled " + ScaledOf(loaderSun) + ", same object as list index 0 " + ReferenceEquals(loaderSun, local0));
            if (root is not null)
                WalkTree(root, 0);

            foreach (var node in Resources.FindObjectsOfTypeAll<PSystemBody>())
                if (node != null && node.celestialBody != null && node.celestialBody.bodyName == "Sun")
                    Log("  every PSystemBody named Sun: " + Node(node) + " in tree " + (root is not null && InTree(root, node)));

            foreach (var line in KopernicusStars())
                Log("  " + line);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogException(e);
        }
    }

    private static void WalkTree(PSystemBody node, int depth)
    {
        if (depth > 3)
            return;
        foreach (var child in node.children)
        {
            if (child is null)
                continue;
            if (child.celestialBody != null && child.celestialBody.bodyName is "Sun" or "Kerbin")
                Log("  tree depth " + (depth + 1) + ": " + Node(child));
            WalkTree(child, depth + 1);
        }
    }

    private static bool InTree(PSystemBody root, PSystemBody target) =>
        ReferenceEquals(root, target) || root.children.Any(c => c is not null && InTree(c, target));

    private static IEnumerable<string> KopernicusStars()
    {
        var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Kopernicus.Components.KopernicusStar", false)).FirstOrDefault(t => t is not null);
        if (type is null)
        {
            yield return "Kopernicus star type not loaded";
            yield break;
        }
        const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var sunField = type.BaseType?.GetField("sun", BindingFlags.Public | BindingFlags.Instance);
        var stars = (type.GetField("Stars", any)?.GetValue(null) ?? type.GetProperty("Stars", any)?.GetValue(null)) as IEnumerable;
        var i = 0;
        if (stars is not null)
            foreach (var star in stars)
            {
                var sun = sunField?.GetValue(star) as CelestialBody;
                yield return $"Kopernicus star {i++}: sun {Ident(sun)} scaled {ScaledOf(sun)}";
            }
        yield return $"Kopernicus stars listed {i}";
    }

    private static string Node(PSystemBody node) =>
        $"{Ident(node)} celestial {Ident(node.celestialBody)} scaledVersion {(node.scaledVersion is null ? "null" : Hash(node.scaledVersion))} " +
        $"flightIndex {node.flightGlobalsIndex} children {node.children.Count}";

    private static string Ident(CelestialBody? b) =>
        b is null ? "null" : $"{b.bodyName}#{Hash(b)} index {b.flightGlobalsIndex}";

    private static string Ident(PSystemBody? n) => n is null ? "null" : $"PSystemBody#{Hash(n)} '{n.name}'";

    private static string Hash(object o) => RuntimeHelpers.GetHashCode(o).ToString("X8");

    private static string ScaledOf(CelestialBody? b)
    {
        if (b is null || b.scaledBody is null)
            return "none";
        var parts = b.scaledBody.GetComponentsInChildren<Component>(true)
            .Where(c => c is not null)
            .Select(c => c.GetType().Name + (c.GetType().Name == "StarComponent" ? "(StarComponent)" : ""));
        return $"{Hash(b.scaledBody)} [{string.Join(", ", parts)}]";
    }

    private static void Log(string text)
    {
        _lines++;
        UnityEngine.Debug.Log(text);
    }
}
