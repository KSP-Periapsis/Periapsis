// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

public sealed partial class ConfigRun
{
    /// <summary>The name the story dialogs of the monolith contract read the person by (<c>$starJebName</c>, kept in the data store).</summary>
    public const string MonolithPersonKey = "starJebName";

    /// <summary>
    /// Plan 1441: the <c>Monolith</c> parameter of the Anomaly Surveyor pack. The pack's published source
    /// (https://github.com/jrossignol/ContractPack-AnomalySurveyor, <c>MonolithParameter.cs</c>, read 2026-11-03, [P]) is a scripted cut scene: it waits for a person on EVA, and when that person is within 10 km of the monolith and
    /// nearer to it than the mother vessel (named <c>Discovery One</c> by the contract) for 10 seconds, or within 2 km at once, the person is the one the story is about; the monolith then carries them through the system and
    /// the parameter completes at the end. Here [H] the cut scene is not played (it moves a vessel by script, which this game has no way to do): the parameter completes on those two distance conditions, the person
    /// is recorded (<see cref="ConfigNodeState.Tracked"/>, and the data store's <c>starJebName</c>, which the contract's closing dialogs read), and nothing else happens to them.
    /// </summary>
    private ParameterState MonolithParameter(ConfigNodeState st)
    {
        if (st.IsDone("*"))
            return ParameterState.Complete;
        var monolithKey = ConfigVessels.KeyOf(Data, "Monolith") ?? (Book.Defined.TryGetValue("Monolith", out var defined) ? defined : null);
        var monolith = monolithKey is null ? null : Vessels.FirstOrDefault(v => v.Key == monolithKey);
        if (monolith?.BodyFixed is not { } there)
        {
            st.Until = null;
            return ParameterState.Incomplete;
        }
        var mother = Book.Defined.TryGetValue("Discovery One", out var motherKey) ? Vessels.FirstOrDefault(v => v.Key == motherKey) : null;
        var motherDistance = mother?.BodyFixed is { } here ? (here - there).Magnitude : double.MaxValue;
        VesselObservation? star = null;
        var near = false;
        foreach (var person in Vessels.Where(v => v.IsPerson && v.BodyFixed is not null && string.Equals(v.Body, monolith.Body, StringComparison.Ordinal)))
        {
            var distance = (person.BodyFixed!.Value - there).Magnitude;
            if (distance <= 2000.0)
            {
                star = person;
                near = true;
                break;
            }
            if (distance <= 10000.0 && distance < motherDistance && star is null)
                star = person;
        }
        if (star is null)
        {
            st.Until = null;
            return ParameterState.Incomplete;
        }
        if (!near)
        {
            st.Until ??= Ut + 10.0;
            if (Ut < st.Until)
                return ParameterState.Incomplete;
        }
        st.MarkDone("*");
        st.Tracked = star.Crew.FirstOrDefault() ?? star.Name;
        Book.Store[MonolithPersonKey] = ConfigValueCodec.Encode(st.Tracked);
        return ParameterState.Complete;
    }
}
