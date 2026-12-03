// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1875: the light shifter that Kopernicus's loader puts under a star's scaled body. The loader makes it in the injector's prefab pass
/// (<c>LightShifter.Prefab</c>, parented to the body's scaled-version object and named after the body); the stock game's scaled body then holds it.
/// The host spawns the system without that pass, so the star's scaled body had none, and Kopernicus's star component threw an index error in its Start
/// (it reads the first light shifter under the scaled body). This makes the mod's own prefab the way its loader does, and only when the mod is loaded
/// (the type is looked up by name; nothing is attached without it).
/// </summary>
public static class KopernicusStarLight
{
    /// <summary>The light shifter type's full name (a data literal the mod's assembly must match).</summary>
    public const string LightShifterTypeName = "Kopernicus.Components.LightShifter";

    /// <summary>The Kopernicus star component's type (a data literal the mod's assembly must match).</summary>
    public const string StarTypeName = "Kopernicus.Components.KopernicusStar";

    /// <summary>
    /// Plan 1884: before a behaviour's <c>Start</c>, a Kopernicus star gets its light shifter under the body it names (<c>Sun.sun</c>, the base
    /// class's field that its <c>Start</c> reads), not under the spawn's body. The spawn's body and the body Kopernicus gives the star differ once the
    /// sun's body loads (plan 1879's run: <c>KopernicusStar.Start</c> threw an index error the spawn-time attach had prevented in plan 1875).
    /// Other behaviours are left alone; a failure here must not stop the star's start, so it is contained.
    /// </summary>
    public static void BeforeStart(MonoBehaviour behaviour)
    {
        if (behaviour is null || behaviour.GetType().FullName != StarTypeName)
            return;
        try
        {
            var field = behaviour.GetType().BaseType?.GetField("sun", BindingFlags.Public | BindingFlags.Instance);
            if (field?.GetValue(behaviour) is CelestialBody star)
            {
                var attached = Attach(star, new[] { behaviour.GetType().Assembly });
                var spawn = PSystemManager.Instance?.systemPrefab?.rootBody?.celestialBody;
                UnityEngine.Debug.Log($"[Periapsis] Kopernicus star '{star.bodyName}' before Start: light shifter attached now {attached is not null}, " +
                                      $"the spawn's star is the same body {ReferenceEquals(star, spawn)}");
            }
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogException(e);
        }
    }

    /// <summary>
    /// Parents the type's static <c>Prefab</c> under the star's scaled body and names it after the star. Returns the attached object, or null when the
    /// star has no scaled body, the type is not loaded, the body already holds one, or the type has no prefab.
    /// </summary>
    public static GameObject? Attach(CelestialBody star, IEnumerable<Assembly> assemblies, string typeName = LightShifterTypeName)
    {
        if (star is null || star.scaledBody is null)
            return null;
        var type = assemblies.Select(a => a.GetType(typeName, false)).FirstOrDefault(t => t is not null);
        if (type is null)
            return null;
        if (star.scaledBody.GetComponentsInChildren<Component>(true).Any(c => c is not null && type.IsInstanceOfType(c)))
            return null;
        // The prefab property is typed as the light shifter component itself (its object is made by the getter).
        if (type.GetProperty("Prefab", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is not Component prefab)
            return null;
        prefab.transform.SetParent(star.scaledBody.transform);
        prefab.gameObject.name = star.bodyName;
        return prefab.gameObject;
    }

    /// <summary>The star component's type (a data literal the mod's assembly must match): the component its loader adds to a star's scaled body.</summary>
    public const string StarComponentTypeName = "Kopernicus.RuntimeUtility.StarComponent";

    /// <summary>
    /// Plan 1926: the Sun the stand-in lists (<c>FlightGlobals.Bodies</c>, index 0) takes the scaled body of the Sun Kopernicus's loader made, when that
    /// scaled body holds the star component. The loader replaces the prefab tree's Sun with its own clone and gives the clone's scaled body the star
    /// component; the listed Sun kept the spawn's scaled body, which has none. Kopernicus's <c>StarLightSwitcher</c> reads the star component from the
    /// listed body with flightGlobalsIndex 0, found none, and threw in its scene lambda (three times per ascent). In the original the list holds the
    /// bodies the loader made (the spawn instantiates them), so the listed Sun and the star name one scaled body. The listed body keeps its own object and
    /// its mirrored state; only its scaled body is the loader's. The light shifter is attached to it when it has none. Returns true when the swap was made.
    /// </summary>
    public static bool AdoptLoaderSun(CelestialBody? loaderSun, CelestialBody? listedSun, IEnumerable<Assembly> assemblies)
    {
        if (loaderSun is null || listedSun is null || ReferenceEquals(loaderSun, listedSun))
        {
            UnityEngine.Debug.Log($"[Periapsis] Kopernicus Sun not adopted: loader body {(loaderSun is null ? "none" : "is the listed body")}");
            return false;
        }
        var scaled = loaderSun.scaledBody;
        if (scaled is null || !scaled.GetComponentsInChildren<Component>(true).Any(c => c is not null && c.GetType().FullName == StarComponentTypeName))
        {
            UnityEngine.Debug.Log($"[Periapsis] Kopernicus Sun not adopted: the loader's scaled body of '{loaderSun.bodyName}' holds no star component");
            return false;
        }
        listedSun.scaledBody = scaled;
        // The star component binds its body in its own Start (the listed body whose scaled body is its object). That Start can run before this swap
        // (the loader's objects start with the addons), and it would then have bound none: the binding is made here, as the Start makes it.
        var bound = 0;
        foreach (var component in scaled.GetComponentsInChildren<Component>(true).Where(c => c is not null && c.GetType().FullName == StarComponentTypeName))
        {
            var setter = component.GetType().GetProperty("CelestialBody", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetSetMethod(true);
            if (setter is null)
                continue;
            setter.Invoke(component, new object[] { listedSun });
            bound++;
        }
        var shifter = Attach(listedSun, assemblies);
        UnityEngine.Debug.Log($"[Periapsis] Kopernicus Sun '{listedSun.bodyName}': the listed body takes the loader's scaled body (star component on it, bound {bound}); " +
                              $"light shifter attached now {shifter is not null}");
        return true;
    }
}
