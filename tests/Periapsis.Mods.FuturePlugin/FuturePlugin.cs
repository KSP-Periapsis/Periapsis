// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Api;

[assembly: PeriapsisPlugin("periapsis.future", 99)]

namespace Periapsis.Mods.FuturePlugin;

/// <summary>Asks for an API level far above this build's: the host must refuse it before running any of its code.</summary>
public sealed class FuturePlugin : IPlugin
{
    public static readonly int Touched = Environment.TickCount;

    public void OnLoad(IPluginContext context) => throw new InvalidOperationException("must never run");

    public void OnUnload()
    {
    }
}
