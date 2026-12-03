// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Engine;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2032: the process-wide GUI state a test that draws windows without a mod world depends on. The stand-ins keep one world and one default skin
/// per process; a test in the same process that ran before (a mod writing into <c>GUI.skin</c>, a world whose canvases stay active) changes what this
/// test lays out. A class that asserts on layout calls <see cref="Begin"/> in its constructor (xUnit makes one instance per test).
/// </summary>
internal static class GuiTestIsolation
{
    /// <summary>
    /// Starts the test from the engine's defaults: a fresh runtime with no canvases (the GUI pass also records every active canvas of the current
    /// runtime, <c>CanvasUiRecorder.Record</c>), and the default skin as the engine has it.
    /// </summary>
    public static void Begin()
    {
        EngineRuntime.Reset();
        GUI.ResetDefaultSkin();
    }
}
