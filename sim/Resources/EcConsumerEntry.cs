// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Per-part EC consumer entry as resolved for the sim, read from
/// <see cref="EcConsumerData"/>. Mirrors the data-side record and is keyed by part name
/// at step time.
/// </summary>
public readonly record struct EcConsumerEntry(
    /// <summary>Part name that identified this entry.</summary>
    string PartName,
    /// <summary>Module type name (e.g. "ModuleLight").</summary>
    string ModuleType,
    /// <summary>EC consumed per second per instance while on (EC/sec).</summary>
    double RatePerInstance);
