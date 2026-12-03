// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1903: counts the bodies Kopernicus's injector loads. Kopernicus logs its failures and not its successes, so the injector's log says how many
/// bodies failed and never how many loaded. Its template loader fires <c>Events.OnTemplateLoaderPostApply</c> once a template's body is done; a body
/// that throws first does not fire it (the injector stops at the first failed body). The host subscribes through reflection, once, before the injector
/// starts, and logs one line per loaded body: <c>[modhost-native] Kopernicus body loaded (n): name</c>.
/// </summary>
public static class KopernicusBodyCount
{
    /// <summary>The mod's event hub (a data literal the mod's assembly must match).</summary>
    public const string EventsTypeName = "Kopernicus.Events";

    /// <summary>The event the body loader's PostApply fires (<c>Kopernicus.Configuration.Body</c>, one fire site after its children are applied [P]: a body
    /// whose child throws does not reach it). A data literal the mod's assembly must match.</summary>
    public const string EventName = "OnBodyPostApply";

    private static readonly List<string> _loaded = new();
    private static int _attached;

    /// <summary>The bodies loaded so far, in the order Kopernicus finished them.</summary>
    public static IReadOnlyList<string> Loaded
    {
        get
        {
            lock (_loaded)
                return _loaded.ToArray();
        }
    }

    /// <summary>Subscribes once. Returns false (and logs why) when the mod's event is not there.</summary>
    public static bool Attach(IEnumerable<Assembly> assemblies)
    {
        if (Interlocked.Exchange(ref _attached, 1) == 1)
            return true;
        var events = assemblies.Select(a => a.GetType(EventsTypeName, throwOnError: false)).FirstOrDefault(t => t is not null);
        // The mod declares its events as static getters (get_OnTemplateLoaderPostApply), not as properties.
        var eventData = events?.GetMethod("get_" + EventName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, null);
        var add = eventData?.GetType().GetMethods()
            .FirstOrDefault(m => m.Name == "Add" && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType.GetMethod("Invoke") is { } invoke && invoke.GetParameters().Length == 2);
        if (eventData is null || add is null)
        {
            // The mod sets its events up after its own start (the event is null until then): the caller tries again.
            _attached = 0;
            return false;
        }
        var delegateType = add.GetParameters()[0].ParameterType;
        var parameters = delegateType.GetMethod("Invoke")!.GetParameters()
            .Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
        var handler = typeof(KopernicusBodyCount).GetMethod(nameof(OnLoaded), BindingFlags.NonPublic | BindingFlags.Static)!;
        var call = Expression.Call(handler, Expression.Convert(parameters[0], typeof(object)), Expression.Convert(parameters[1], typeof(object)));
        var lambda = Expression.Lambda(delegateType, call, parameters).Compile();
        add.Invoke(eventData, new object[] { lambda });
        Debug.Log($"[modhost-native] Kopernicus body count: subscribed to {EventsTypeName}.{EventName} ({eventData.GetType().Name})");
        return true;
    }

    private static void OnLoaded(object loader, object node)
    {
        // The body's configuration node names the body (name = Eeloo); its own name member is a child node's, not the body's.
        var name = ValueOf(node, "name") ?? NameOf(loader) ?? "?";
        int count;
        lock (_loaded)
        {
            _loaded.Add(name);
            count = _loaded.Count;
        }
        Debug.Log($"[modhost-native] Kopernicus body loaded ({count}): {name}");
        // Plan 1919: a diagnostic run may enable a named body's on-demand maps here, once its maps are registered.
        KopernicusOnDemandProbe.OnBodyLoaded(loader.GetType().Assembly, name);
    }

    /// <summary>The value of a configuration node's key (<c>ConfigNode.GetValue(key)</c>), null when the node has none.</summary>
    private static string? ValueOf(object node, string key) =>
        node.GetType().GetMethod("GetValue", new[] { typeof(string) })?.Invoke(node, new object[] { key }) as string;

    /// <summary>The <c>name</c> member of a configuration node or loader (a property or a field; null when neither).</summary>
    private static string? NameOf(object o)
    {
        var t = o.GetType();
        var value = t.GetProperty("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o)
            ?? t.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o);
        return value as string;
    }
}
