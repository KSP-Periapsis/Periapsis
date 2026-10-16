// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Api;

[assembly: PeriapsisPlugin("periapsis.demo-generator", 1)]

namespace Periapsis.Mods.DemoPlugin;

/// <summary>The one custom part module of plan 288's first demonstration: a generator that adds <c>rate</c> units of a resource per second.</summary>
public sealed class DemoPlugin : IPlugin
{
    /// <summary>Static state, to show it dies with the load context.</summary>
    public static int LoadCount;

    public const string ModuleName = "ModuleDemoGenerator";

    public void OnLoad(IPluginContext context)
    {
        LoadCount++;
        context.RegisterPartModule(ModuleName, () => new DemoGenerator());
        context.Log("registered " + ModuleName + " at API level " + context.ApiLevel);
    }

    public void OnUnload()
    {
    }
}

public sealed class DemoGenerator : IPartModule
{
    private double _rate = 1.0;
    private string _resource = "ElectricCharge";

    public void OnInit(IReadOnlyDictionary<string, string> config)
    {
        if (config.TryGetValue("rate", out var rate) && double.TryParse(rate, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r))
            _rate = r;
        if (config.TryGetValue("resource", out var resource))
            _resource = resource;
    }

    public void OnFixedSimStep(IPartModuleContext context) => context.AddResource(_resource, _rate * context.DeltaTime);
}
