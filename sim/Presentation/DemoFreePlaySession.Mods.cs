// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1808: the session's side of the mod hooks (<see cref="IPeriapsisModSession"/>). The session runs each installed mod's step hook, takes the lowest warp rate and step the mods allow,
/// and keeps the queue of requests a mod posts for its head. The session holds no mod's words: a mod that is not installed contributes nothing here.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Requests the mods posted since the head last drained the queue (<see cref="PostModRequest"/>, <see cref="TakeModRequests"/>).</summary>
    private readonly List<ModRequest> _modRequests = new();

    /// <summary>True once a mod asked for the warp to be put back to 1x (<see cref="RequestWarpReset"/>), until <see cref="TakeWarpKillRequest"/> reads it.</summary>
    private bool _warpResetRequested;

    /// <summary>
    /// Runs every session mod's end-of-step hook (<see cref="IPeriapsisModSession.OnStep"/>). Called from <see cref="Step"/> in every scene, after the universal time has advanced, in mod order.
    /// </summary>
    private void StepModSessions()
    {
        // Each mod runs its own check; a mod with nothing due returns at once, so the cost of an installed mod with no alarm is one call.
        foreach (var mod in ModSessions.Installed)
            mod.OnStep(this);
    }

    /// <summary>
    /// The warp rate the session's mods allow of <paramref name="rate"/>: each mod's <see cref="IPeriapsisModSession.LimitWarpRate"/> in turn, so the lowest one holds. Called every
    /// frame by the rails warp and by the heads that keep their own warp (the space centre, the station) through the same method.
    /// </summary>
    public double ModLimitedRate(double rate)
    {
        // Plan 2081: a loaded native mod's warp ceiling (its stand-in TimeWarp.SetRate), the same clamp as the session's own mods.
        rate = Periapsis.Sim.World.ExternalModules.Provider?.LimitWarpRate(rate) ?? rate;
        foreach (var mod in ModSessions.Installed)
            rate = mod.LimitWarpRate(this, rate);
        return rate;
    }

    /// <summary>The seconds of a step the session's mods allow of <paramref name="seconds"/> (a skip to a time must not pass a mod's stop).</summary>
    public double ModLimitedStep(double seconds)
    {
        foreach (var mod in ModSessions.Installed)
            seconds = mod.LimitStepSeconds(this, seconds);
        return seconds;
    }

    /// <summary>The earliest universal time a mod asks a step to end on, or null when no mod asks for one.</summary>
    public double? ModNextStopUt()
    {
        double? earliest = null;
        foreach (var mod in ModSessions.Installed)
        {
            if (mod.NextStopUt(this) is double ut && (earliest is null || ut < earliest.Value))
                earliest = ut;
        }
        return earliest;
    }

    /// <summary>Plan 1808: a mod posts a request for its head (drained by <see cref="TakeModRequests"/>); <paramref name="modId"/> is the mod's id.</summary>
    public void PostModRequest(string modId, string kind, object? payload = null) => _modRequests.Add(new ModRequest(modId, kind, payload));

    /// <summary>The requests posted since the last call, in order (a copy; the queue is emptied). The head calls this once per frame and hands each request to the mod it names.</summary>
    public IReadOnlyList<ModRequest> TakeModRequests()
    {
        if (_modRequests.Count == 0)
            return Array.Empty<ModRequest>();
        var taken = _modRequests.ToArray();
        _modRequests.Clear();
        return taken;
    }

    /// <summary>Plan 1808: the requests of one mod (<paramref name="modId"/>) posted since its last call, in order; they are removed from the queue, the other mods' requests stay for them.</summary>
    public IReadOnlyList<ModRequest> TakeModRequests(string modId)
    {
        List<ModRequest>? taken = null;
        for (var i = _modRequests.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(_modRequests[i].ModId, modId, StringComparison.Ordinal))
                continue;
            (taken ??= new List<ModRequest>()).Insert(0, _modRequests[i]);
            _modRequests.RemoveAt(i);
        }
        return taken is null ? Array.Empty<ModRequest>() : taken;
    }

    /// <summary>Plan 1808: a mod asks for the warp to be put back to 1x (an alarm that kills the warp, for one). Read with <see cref="TakeWarpKillRequest"/>.</summary>
    public void RequestWarpReset() => _warpResetRequested = true;

    /// <summary>True once after a mod asked for the warp to be reset (<see cref="RequestWarpReset"/>): the head puts its own warp rate back to 1x.</summary>
    public bool TakeWarpKillRequest()
    {
        var asked = _warpResetRequested;
        _warpResetRequested = false;
        // Plan 1653 (lost in plan 1808): a loaded mod's own warp stop (the provider's hook, e.g. the stock alarm clock's warp kill inside a native mod) reaches the head's rate the same way.
        if (Periapsis.Sim.World.ExternalModules.Provider?.TakeWarpStopRequest() == true)
            asked = true;
        return asked;
    }
}
