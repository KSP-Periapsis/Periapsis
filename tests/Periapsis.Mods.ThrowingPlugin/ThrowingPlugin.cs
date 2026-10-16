// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Api;

[assembly: PeriapsisPlugin("periapsis.throwing", 1)]

namespace Periapsis.Mods.ThrowingPlugin;

/// <summary>
/// A plugin that misbehaves on purpose, in the way its mod folder's <c>mode.txt</c> says (one DLL, three failures):
/// <c>load</c> throws in <see cref="OnLoad"/>, <c>step</c> registers a module that throws on its third step, <c>clash</c> registers the demo generator's module name.
/// </summary>
public sealed class ThrowingPlugin : IPlugin
{
    public void OnLoad(IPluginContext context)
    {
        var mode = File.ReadAllText(Path.Combine(context.ModFolder, "mode.txt")).Trim();
        switch (mode)
        {
            case "load":
                throw new InvalidOperationException("deliberate failure in OnLoad");
            case "step":
                context.RegisterPartModule("ModuleThrowingOnStep", () => new Throwing());
                break;
            case "clash":
                context.RegisterPartModule("ModuleDemoGenerator", () => new Throwing());
                break;
            default:
                throw new InvalidOperationException("unknown mode " + mode);
        }
    }

    public void OnUnload()
    {
    }
}

public sealed class Throwing : IPartModule
{
    private int _steps;

    public void OnInit(IReadOnlyDictionary<string, string> config)
    {
    }

    public void OnFixedSimStep(IPartModuleContext context)
    {
        if (++_steps >= 3)
            throw new InvalidOperationException("deliberate failure on step " + _steps);
    }
}
