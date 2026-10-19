// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Sim.Crew;

/// <summary>
/// The game's people (plan 071a), in roster order. Owned by the <see cref="World.World"/> so it saves and
/// loads with the flight state. Names are unique; lookups are by name.
/// </summary>
public sealed class CrewRoster
{
    private readonly List<CrewMember> _members = new();

    /// <summary>Every member, in roster order (save order).</summary>
    public IReadOnlyList<CrewMember> Members => _members;

    public CrewRoster(IEnumerable<CrewMember>? members = null)
    {
        if (members is null)
            return;
        foreach (var m in members)
            Add(m);
    }

    /// <summary>The member called <paramref name="name"/>, or null.</summary>
    public CrewMember? Find(string name) => _members.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.Ordinal));

    /// <summary>Add a member. A name already in the roster is refused.</summary>
    public void Add(CrewMember member)
    {
        Guard.ThrowIfNull(member);
        if (Find(member.Name) is not null)
            throw new ArgumentException($"A crew member named '{member.Name}' is already in the roster.", nameof(member));
        _members.Add(member);
    }

    /// <summary>Plan 395: replaces the member called <paramref name="name"/> with <paramref name="change"/> of it; false when no such member.</summary>
    public bool Update(string name, Func<CrewMember, CrewMember> change)
    {
        var i = _members.FindIndex(m => string.Equals(m.Name, name, StringComparison.Ordinal));
        if (i < 0)
            return false;
        _members[i] = change(_members[i]);
        return true;
    }

    /// <summary>Set a member's status; false when no such member.</summary>
    public bool SetStatus(string name, CrewStatus status)
    {
        var i = _members.FindIndex(m => string.Equals(m.Name, name, StringComparison.Ordinal));
        if (i < 0)
            return false;
        _members[i] = _members[i] with { Status = status };
        return true;
    }

    /// <summary>
    /// Plan 334: how long a member who went missing (their vessel terminated) is away, in seconds: two home days of six hours. [H] the original's default
    /// difficulty has a respawn delay of its own that this project could not confirm; the value is our choice and a constant so a later reading changes one line.
    /// </summary>
    public const double RespawnDelaySeconds = 2 * 6 * 3600.0;

    /// <summary>Plan 334: marks a member missing, back in the roster at <paramref name="returnUt"/>; false when no such member.</summary>
    public bool SetMissing(string name, double returnUt)
    {
        var i = _members.FindIndex(m => string.Equals(m.Name, name, StringComparison.Ordinal));
        if (i < 0)
            return false;
        _members[i] = _members[i] with { Status = CrewStatus.Missing, RespawnAtUt = returnUt };
        return true;
    }

    /// <summary>Plan 334: every missing member whose return time is at or before <paramref name="universalTime"/> is available again; returns their names (usually none).</summary>
    public IReadOnlyList<string> ReleaseRespawned(double universalTime)
    {
        List<string>? back = null;
        for (var i = 0; i < _members.Count; i++)
        {
            var m = _members[i];
            if (m.Status != CrewStatus.Missing || m.RespawnAtUt is not double due || due > universalTime)
                continue;
            _members[i] = m with { Status = CrewStatus.Available, RespawnAtUt = null };
            (back ??= new List<string>()).Add(m.Name);
        }
        return back ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>Members that can be seated now, in roster order.</summary>
    public IEnumerable<CrewMember> Assignable => _members.Where(m => m.IsAssignable);

    /// <summary>A deep-enough copy (members are immutable records).</summary>
    public CrewRoster Clone() => new(_members);

    /// <summary>
    /// The roster a new game starts with: <paramref name="count"/> generated people, roles in turn
    /// pilot, engineer, scientist. Deterministic for a seed. [H] — our choice of size and mix.
    /// </summary>
    public static CrewRoster Default(int seed = DefaultSeed, int count = DefaultSize)
    {
        var names = CrewNames.Generate(seed, count);
        var roles = new[] { CrewRole.Pilot, CrewRole.Engineer, CrewRole.Scientist };
        var roster = new CrewRoster();
        for (var i = 0; i < names.Count; i++)
            roster.Add(new CrewMember(names[i], roles[i % roles.Length], CrewStatus.Available, Female: i % 2 == 1));
        return roster;
    }

    /// <summary>Default roster size. [H]</summary>
    public const int DefaultSize = 8;

    /// <summary>Default name seed. [H]</summary>
    public const int DefaultSeed = 71;
}
