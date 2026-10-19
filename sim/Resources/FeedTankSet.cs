// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// The tank indices one engine group can draw from, plus the stage at which each tank is separated (plan 365).
/// It is an ordinary <see cref="HashSet{T}"/> to every caller that only asks "which tanks"; the drain and the stage readouts also read
/// <see cref="DropStage"/> to apply the original game's flow priority: the tank that is jettisoned soonest (the highest stage number, since a higher
/// stage fires earlier) is drawn first, the tank that is never jettisoned last. A tank with no entry counts as never jettisoned (-1).
/// </summary>
public sealed class FeedTankSet : HashSet<int>
{
    private readonly Dictionary<int, int> _dropStage = new();

    /// <summary>The separation stage of one tank (index into the inventory's tanks); -1 when it is not separated by any decoupler.</summary>
    public int DropStageOf(int tankIndex) => _dropStage.TryGetValue(tankIndex, out var s) ? s : -1;

    /// <summary>Records the stage at which the part owning <paramref name="tankIndex"/> is separated.</summary>
    public void SetDropStage(int tankIndex, int stage) => _dropStage[tankIndex] = stage;

    /// <summary>
    /// The flow priority of a tank within <paramref name="feed"/>: its separation stage, then its own stage number. A plain set (no drop stages) has priority 0 on the first
    /// component, so the order is the old one (own stage number only).
    /// </summary>
    public static (int Drop, int Stage) PriorityOf(IEnumerable<int>? feed, int tankIndex, int tankStage) =>
        feed is FeedTankSet set ? (set.DropStageOf(tankIndex), tankStage) : (0, tankStage);
}
