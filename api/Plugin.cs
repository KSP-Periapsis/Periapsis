// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Api;

/// <summary>The API level of this build of <c>Periapsis.Api</c>. A breaking change to anything in this assembly raises it (<c>docs/12</c> section 3.2).</summary>
public static class ApiInfo
{
    public const int Level = 1;
}

/// <summary>
/// Declares a plugin assembly: its id and the lowest API level it was written against. Put it on the assembly
/// (<c>[assembly: PeriapsisPlugin("my.mod", 1)]</c>). The host refuses a plugin whose level is above its own, before running any plugin code.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class PeriapsisPluginAttribute : Attribute
{
    public PeriapsisPluginAttribute(string id, int minApiLevel)
    {
        Id = id;
        MinApiLevel = minApiLevel;
    }

    public string Id { get; }

    public int MinApiLevel { get; }
}

/// <summary>The entry point of a plugin: one public, parameterless-constructor class per assembly implements this.</summary>
public interface IPlugin
{
    /// <summary>Called once after the assembly is loaded. Register everything here; an exception rejects the plugin and unloads it.</summary>
    void OnLoad(IPluginContext context);

    /// <summary>Called once before the plugin is unloaded (also after a fault, best effort). Release anything static: threads, timers, event subscriptions.</summary>
    void OnUnload();
}

/// <summary>What the host gives a plugin while it loads. It holds no engine type.</summary>
public interface IPluginContext
{
    /// <summary>The host's <see cref="ApiInfo.Level"/>.</summary>
    int ApiLevel { get; }

    /// <summary>The mod folder the plugin came from (read its own data files here).</summary>
    string ModFolder { get; }

    /// <summary>
    /// Binds a part module name to a behaviour: a part's <c>MODULE { name = ... }</c> node with this name gets one instance made by
    /// <paramref name="factory"/> (<c>docs/12</c> section 3.3). A second plugin registering the same name is rejected, not merged.
    /// </summary>
    void RegisterPartModule(string moduleName, Func<IPartModule> factory);

    /// <summary>A line for the game log, prefixed with the plugin id.</summary>
    void Log(string message);
}

/// <summary>One instance of a custom module on one part.</summary>
public interface IPartModule
{
    /// <summary>Called when the module's part is created in a flight; <paramref name="config"/> is the module node's key/value pairs.</summary>
    void OnInit(IReadOnlyDictionary<string, string> config);

    /// <summary>Called on every fixed simulation step while the part exists.</summary>
    void OnFixedSimStep(IPartModuleContext context);
}

/// <summary>The simulation state a module may read and change during a step: plain numbers and names, never an engine object.</summary>
public interface IPartModuleContext
{
    /// <summary>Length of the step, seconds.</summary>
    double DeltaTime { get; }

    /// <summary>Universal time at the end of the step, seconds.</summary>
    double UniversalTime { get; }

    /// <summary>The part's internal name.</summary>
    string PartName { get; }

    /// <summary>What the part's own resource tank holds now, units; 0 for a resource it has none of.</summary>
    double GetResource(string resourceName);

    /// <summary>Adds (positive) or takes (negative) units; the host clamps to the tank and returns what actually moved.</summary>
    double AddResource(string resourceName, double amount);
}
