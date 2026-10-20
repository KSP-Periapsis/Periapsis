// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Crew;

/// <summary>
/// Where a hire is paid from (plan 408): career step 02 (funds) owns the balance; until it lands the head connects this to <c>CareerState.Funds</c>. A session with no funds hook hires for free.
/// </summary>
public interface ICrewFunds
{
    /// <summary>Funds in hand.</summary>
    double Balance { get; }

    /// <summary>Takes <paramref name="amount"/> when the balance holds it; false (nothing taken) otherwise.</summary>
    bool TrySpend(double amount);
}

/// <summary>
/// Hiring at the Astronaut Complex (plan 408, career step 11): the applicants on offer, what the next hire costs, and the count that drives both. The applicants are a pure function of the
/// game's seed, the hire round and the roster, so nothing but two integers is saved (<c>career.json</c>). Every number here is a tuning value with a source: the install has the words and
/// the order of the screen but neither the cost sequence nor the applicant count (owner observations, plan 408), so they are <c>[H]</c>.
/// </summary>
public sealed class CrewHiring
{
    /// <summary>Applicants offered at a time. [H]</summary>
    public const int ApplicantCount = 5;

    /// <summary>Funds the first hire costs. [H]</summary>
    public const double BaseCost = 10000.0;

    /// <summary>The cost grows by this fraction of the base for each person already hired. [H]</summary>
    public const double GrowthPerHire = 0.5;

    /// <summary>People hired so far (the starting roster is not counted).</summary>
    public int Hired { get; set; }

    /// <summary>How many times the applicant list has been renewed (after every hire).</summary>
    public int Round { get; set; }

    /// <summary>Raised when <see cref="Hired"/> or <see cref="Round"/> changed, so the head saves them.</summary>
    public event Action? Changed;

    /// <summary>Funds the next hire costs: the base times one plus the growth for each person already hired.</summary>
    public double NextCost => CostOf(Hired);

    /// <summary>The cost of a hire when <paramref name="alreadyHired"/> people were hired before.</summary>
    public static double CostOf(int alreadyHired) => BaseCost * (1.0 + GrowthPerHire * System.Math.Max(0, alreadyHired));

    /// <summary>Counts a hire and renews the list.</summary>
    public void RecordHire()
    {
        Hired++;
        Round++;
        Changed?.Invoke();
    }

    /// <summary>The applicants for the current round, none sharing a name with the <paramref name="roster"/>. Deterministic for <paramref name="seed"/>, the round and the roster's names.</summary>
    public IReadOnlyList<CrewMember> Applicants(int seed, CrewRoster roster)
    {
        var names = CrewNames.Generate(unchecked(seed * 7919 + Round * 104729 + 13), ApplicantCount + roster.Members.Count + 4);
        var random = new Random(unchecked(seed * 31 + Round * 977 + 5));
        var roles = new[] { CrewRole.Pilot, CrewRole.Engineer, CrewRole.Scientist };
        var list = new List<CrewMember>();
        foreach (var name in names)
        {
            if (list.Count >= ApplicantCount)
                break;
            if (roster.Find(name) is not null)
                continue;
            var applicant = new CrewMember(name, roles[(list.Count + Round) % roles.Length], CrewStatus.Available, Female: random.Next(2) == 1, SaveType: "Applicant")
                .WithPair("brave", random.NextDouble().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
                .WithPair("dumb", random.NextDouble().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
                .WithPair("veteran", "False");
            list.Add(applicant);
        }
        return list;
    }
}
