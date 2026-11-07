// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1525: a module that holds the vessel's climb rate with the part's own engine (a hover assist). While its switch is on the part's engine ignores the main throttle and runs at
/// <paramref name="Throttle"/> of the climb rate and the target each physics step. The session reads this and never names the module.
/// </summary>
/// <param name="ModuleName">The module's name (the key of its switch, runtime value and behaviour).</param>
/// <param name="SwitchFlag">The module switch that turns the hold on.</param>
/// <param name="TargetKey">The runtime value (m/s) that holds the target climb rate.</param>
/// <param name="Throttle">The engine's throttle (0 to 1, of its limiter) for a climb rate and a target climb rate.</param>
public sealed record ClimbHoldSpec(string ModuleName, string SwitchFlag, string TargetKey, Func<double, double, double> Throttle);
