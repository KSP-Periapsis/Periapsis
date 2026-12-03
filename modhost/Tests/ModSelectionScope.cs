// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Sets <see cref="ModSelection.Loaded"/> (the process-wide mod set that <see cref="ConfigDatabase.ForInstall"/> reads) for one test, and puts the previous
/// value back when the test ends. A test that set it and kept it made every later test in the process read a catalogue without the other mods (plan 2000:
/// the Firespitter tests left "Firespitter" loaded, and the DMagic and editor tests after them lost their parts).
/// </summary>
internal sealed class ModSelectionScope : IDisposable
{
    private readonly ModSet? _previous;

    private ModSelectionScope(ModSet? previous) => _previous = previous;

    public static ModSelectionScope Set(ModSet? set)
    {
        var scope = new ModSelectionScope(ModSelection.Loaded);
        ModSelection.Loaded = set;
        return scope;
    }

    public void Dispose() => ModSelection.Loaded = _previous;
}
