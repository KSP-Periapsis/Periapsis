// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1919: a diagnostic probe that activates Kopernicus's on-demand maps for named bodies. The mod's on-demand storage
/// (<c>OnDemandStorage</c>) loads a body's map files (<c>MapSODemand.Load</c>, through <c>KSPTextureLoader</c>) only when the body's maps are
/// enabled: a PQS sphere of the body becoming active, or a call to <c>OnDemandStorage.EnableBody</c>. This host runs no PQS sphere for a
/// planet-pack body (Periapsis draws its own terrain), so a launch never reaches the loader. The injector registers a body's maps
/// (<c>AddMap</c>) while it loads that body, so the probe calls the mod's own <c>EnableBody(string)</c> through reflection as each named body
/// finishes loading (<see cref="KopernicusBodyCount"/> calls <see cref="OnBodyLoaded"/>). Off unless <see cref="EnvVar"/> names bodies
/// (a comma-separated list); nothing in a player's game sets it.
/// </summary>
public static class KopernicusOnDemandProbe
{
    /// <summary>The environment variable that names the bodies (a data literal for the harness runs).</summary>
    public const string EnvVar = "PERIAPSIS_MODHOST_ONDEMAND_BODIES";

    /// <summary>The mod's on-demand storage type (a data literal the mod's assembly must match).</summary>
    public const string StorageTypeName = "Kopernicus.OnDemand.OnDemandStorage";

    /// <summary>The static method that enables one body's maps (a data literal the mod's assembly must match).</summary>
    public const string EnableMethodName = "EnableBody";

    /// <summary>The body names in <see cref="EnvVar"/>, in order (empty when the variable is unset).</summary>
    public static IReadOnlyList<string> RequestedBodies =>
        (Environment.GetEnvironmentVariable(EnvVar) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    /// <summary>
    /// Called once per loaded body by the injector's post-apply event. When the body is named in <see cref="EnvVar"/>, calls
    /// <c>OnDemandStorage.EnableBody(body)</c> from the mod's assembly (the one that declares the injector's loader type). Logs what it did and
    /// any exception the call threw (the mod's own log lines for the loads follow).
    /// </summary>
    public static void OnBodyLoaded(Assembly modAssembly, string body)
    {
        if (!RequestedBodies.Contains(body))
            return;
        var storage = modAssembly.GetType(StorageTypeName, throwOnError: false);
        var enable = storage?.GetMethod(EnableMethodName, BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        if (enable is null)
        {
            Debug.Log($"[modhost-native] [OD-probe] {StorageTypeName}.{EnableMethodName}(string) is not in {modAssembly.GetName().Name}; {body} not enabled");
            return;
        }
        try
        {
            enable.Invoke(null, new object[] { body });
            Debug.Log($"[modhost-native] [OD-probe] EnableBody({body}) returned");
        }
        catch (TargetInvocationException e)
        {
            Debug.Log($"[modhost-native] [OD-probe] EnableBody({body}) threw {e.InnerException?.GetType().FullName}: {e.InnerException?.Message}");
            Debug.LogException(e.InnerException ?? e);
        }
    }
}
