// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 426: an orbit target in the map with its match indicator, run alone with <c>PERIAPSIS_MAP_PHASE=contracts</c> (<c>-site orbit</c>; steps 120 to 139). The session is given a career game's contracts engine,
/// the vessel goes onto a 120 by 800 km equatorial ellipse and an accepted contract asks for that height in a plane tilted 40 degrees: the ghost orbit is amber with its periapsis and apoapsis marked "ok" and the
/// inclination 40 degrees off (<c>contract-map-partial.png</c>; a vessel that met all three would complete the contract at once, which the unit tests cover); then the contract asks for a 300 by 900 km orbit and each
/// limit says how far off it is (<c>contract-map-off.png</c>).
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the contracts phase runs (<c>PERIAPSIS_MAP_PHASE=contracts</c>).</summary>
    public static bool ContractsOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "contracts";

    private const string ContractCatalogueText = """
        Contracts
        {
            Satellite
            {
                MinimumDeviationWindow = 750
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1000
                    BaseReward = 4000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 10
                    BaseFailure = 5
                }
            }
        }
        """;

    private Contract? _contract;

    private void ContractsDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 120:
            {
                var state = new CareerState { Funds = 100_000 };
                _session.GameMode = GameModeRules.Career;
                _session.Difficulty = DifficultyPresets.ForMode(GameModeRules.Career);
                _session.Funds = new FundsAccount(state, () => _session.Difficulty);
                _session.ContractCatalogue = ContractsCatalogue.FromText(ContractCatalogueText);
                _session.BindContracts(state, 3, null);
                if (_session.Contracts is not { } engine)
                {
                    Fail("the session did not bind a contracts engine");
                    _done = true;
                    _finish();
                    return;
                }
                var home = Home();
                var radius = home.EquatorialRadius ?? 0;
                SetEllipse(radius + HomePeriapsisAltitude, radius + HomeApoapsisAltitude, 0.7);
                _contract = new Contract
                {
                    Id = engine.Book.NextId++,
                    TypeName = ContractTypes.Satellite,
                    Body = home.Name,
                    State = ContractState.Active,
                    TitleKey = ContractTextKeys.SatelliteSpecificTitle,
                    TitleArgs = new List<string> { home.Name ?? "" },
                    Parameters =
                    {
                        new ContractParameter
                        {
                            Id = 1,
                            Kind = ParameterKind.ReachOrbit,
                            Body = home.Name,
                            PeriapsisAltitude = HomePeriapsisAltitude,
                            ApoapsisAltitude = HomeApoapsisAltitude,
                            InclinationDegrees = 40,
                            AltitudeTolerance = 5,
                            AngleTolerance = 9,
                            TitleKey = ContractTextKeys.SatelliteOrbitParameter,
                        },
                    },
                };
                engine.Book.Contracts.Add(_contract);
                Key(Godot.Key.M);
                _map.Camera.OrbitMetres = 4.0e6;
                _map.Camera.Pitch = 0.9;
                _nextAt = t + 1.2;
                _step = 121;
                break;
            }
            case 121:
            {
                // The contract asks for the height the vessel is at, in a plane tilted 40 degrees: periapsis and apoapsis are met, the inclination is not (a vessel that met all three would have completed it).
                var targets = _map.ContractTargets;
                var partial = targets.Orbits.Count == 1 && targets.Orbits[0].Match is { PeriapsisOk: true, ApoapsisOk: true, InclinationOk: false };
                var line = _map.LastSet.Lines.FirstOrDefault(l => l.Kind == Periapsis.Sim.Presentation.OrbitLineKind.Contract);
                var labels = _map.LastSet.ContractMarkers.Select(m => m.Label).ToList();
                _report["partial"] = new Dictionary<string, object?>
                {
                    ["targets"] = targets.Orbits.Count, ["partial"] = partial, ["line"] = line is not null, ["lineMatched"] = line?.Matched, ["labels"] = labels,
                    ["active"] = _session.Contracts?.Active.Count,
                };
                if (!partial)
                    Fail("a vessel at the height the contract asks for must meet periapsis and apoapsis and miss the inclination (read " + (targets.Orbits.Count == 0 ? "no target" : targets.Orbits[0].Match?.ToString()) + ")");
                if (line is null || line.Matched)
                    Fail("the ghost orbit must be drawn amber while one limit is missed");
                if (labels.Count < 3 || !labels[0].EndsWith("ok", StringComparison.Ordinal) || !labels[1].EndsWith("ok", StringComparison.Ordinal) || !labels.Any(l => l.StartsWith("AN ", StringComparison.Ordinal) && l.Contains("-40.0°", StringComparison.Ordinal)))
                    Fail("the markers must say periapsis ok, apoapsis ok and the inclination 40 degrees off (read " + string.Join(" | ", labels) + ")");
                CheckLabels("contract-map-partial");
                _saveShot(System.IO.Path.Combine(_outDir, "contract-map-partial.png"));
                // Now a different orbit: 300 by 900 km.
                var p = _contract!.Parameters[0];
                p.PeriapsisAltitude = 300_000;
                p.ApoapsisAltitude = 900_000;
                _nextAt = t + 1.4;
                _step = 122;
                break;
            }
            case 122:
            {
                var targets = _map.ContractTargets;
                var off = targets.Orbits.Count == 1 && targets.Orbits[0].Match is { Met: false };
                var line = _map.LastSet.Lines.FirstOrDefault(l => l.Kind == Periapsis.Sim.Presentation.OrbitLineKind.Contract);
                var labels = _map.LastSet.ContractMarkers.Select(m => m.Label).ToList();
                _report["off"] = new Dictionary<string, object?>
                {
                    ["matched"] = targets.Orbits.Count == 1 ? targets.Orbits[0].Matched : null, ["lineMatched"] = line?.Matched, ["labels"] = labels,
                    ["periapsisError"] = targets.Orbits.Count == 1 ? targets.Orbits[0].Match?.PeriapsisError : null,
                };
                if (!off)
                    Fail("a vessel on another orbit must not match");
                if (line is null || line.Matched)
                    Fail("the ghost orbit must be drawn in the amber state while the vessel is off it");
                if (labels.Count != 3 || labels.Any(l => l.Contains("ok", StringComparison.Ordinal)) || !labels[0].Contains("-180,000", StringComparison.Ordinal))
                    Fail("the markers must say how far off each limit is, the periapsis 180,000 m below (read " + string.Join(" | ", labels) + ")");
                CheckLabels("contract-map-off");
                _saveShot(System.IO.Path.Combine(_outDir, "contract-map-off.png"));
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
            }
        }
    }
}
