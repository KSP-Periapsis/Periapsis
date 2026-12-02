// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 796: a vessel standing on the launch site a launch was asked for.</summary>
/// <param name="VesselName">The vessel's name.</param>
public sealed record LaunchObstruction(string VesselName);

/// <summary>Plan 2145: a vessel standing on a launch site, as the space centre offers it to fly.</summary>
/// <param name="Index">Its index in the world.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">Its kind (the list's icon and class).</param>
/// <param name="TypeName">Its type name, as the vessel list reads it (null when none).</param>
/// <param name="IsControlled">True for the vessel the player controls now.</param>
/// <param name="FlyRefusal">Null when Fly is offered, else why control cannot move there.</param>
public sealed record SiteVessel(int Index, string Name, VesselKind Kind, string? TypeName, bool IsControlled, string? FlyRefusal);

/// <summary>
/// Plan 796: the words of the "launch site not clear" question, the install's own (<c>#autoLOC_253369</c> title, <c>#autoLOC_253374</c> line per vessel,
/// <c>#autoLOC_253379</c> confirming button, <c>#autoLOC_253384</c> cancel). The English defaults are the install's texts, used where the dictionary is not loaded (tests).
/// </summary>
public static class LaunchObstructionTexts
{
    private static string Text(string key, string fallback) => LocalizationDictionary.GuiText(key) ?? fallback;

    /// <summary>The site as the question names it.</summary>
    public static string SiteName(SpawnSite site) => site switch
    {
        SpawnSite.Pad => "LaunchPad",
        SpawnSite.Runway => "Runway",
        SpawnSite.IslandRunway => "Island Runway",
        SpawnSite.SecondaryPad => "Second Pad",
        SpawnSite.CovePad => "Cove Pad",
        SpawnSite.GlacierLakePad => "Glacier Lake Pad",
        SpawnSite.MahiMahiPad => "Mahi Mahi Pad",
        SpawnSite.CraterPad => "Crater Pad",
        _ => site.ToString(),
    };

    /// <summary>"LaunchPad not clear".</summary>
    public static string Title(string siteName) => LocalizationDictionary.Format(Text("#autoLOC_253369", "<<1>> not clear"), siteName);

    /// <summary>One line per vessel: "Name is already on the LaunchPad".</summary>
    public static string Message(string siteName, IReadOnlyList<LaunchObstruction> vessels) =>
        string.Join("\n", vessels.Select(v => LocalizationDictionary.Format(Text("#autoLOC_253374", "<<1>> is already on the <<2>>"), v.VesselName, siteName)));

    /// <summary>"Clear the LaunchPad and proceed" and, on a second line, "(Recover Name)".</summary>
    public static string ConfirmText(string siteName, IReadOnlyList<LaunchObstruction> vessels) =>
        LocalizationDictionary.Format(Text("#autoLOC_253379", "Clear the <<1>> and proceed\n(Recover <<2>>)"), siteName, string.Join(", ", vessels.Select(v => v.VesselName)));

    /// <summary>"Abort the launch".</summary>
    public static string CancelText() => Text("#autoLOC_253384", "Abort the launch");
}

/// <summary>Plan 796: a launch onto a pad or runway where a vessel stands is refused until the player has it recovered.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>A vessel resting on the ground this close to the launch point (metres) is in the new craft's way.</summary>
    public const double LaunchSiteClearMetres = 100.0;

    /// <summary>
    /// Indices of the vessels standing on the body-fixed <paramref name="launchPoint"/> of the pad body: any craft or person resting within <see cref="LaunchSiteClearMetres"/>
    /// of it (the controlled one by the session's own state, the rest by their held point). A flag or a released clamp does not obstruct. Highest index first.
    /// </summary>
    private List<int> ObstructingIndices(Vec3 launchPoint)
    {
        var found = new List<int>();
        for (var i = World.Vessels.Count - 1; i >= 0; i--)
        {
            var other = World.Vessels[i];
            if (other.Kind is VesselKind.Flag or VesselKind.GroundFixture || other.Vessel.DominantBodyId != PadBodyId)
                continue;
            var at = false;
            if (i == PrimaryVesselIndex)
            {
                at = IsLanded && TryGetPrimaryRelativeState(out var rel, out _) && FindBody(World, PadBodyId) is { } body
                    && (BodyFixedFrame.FromInertial(rel.Position, body.RotationAngleAt(UniversalTime)) - launchPoint).Magnitude < LaunchSiteClearMetres;
            }
            else if (other.LandedBodyFixed is Vec3 landedAt)
            {
                at = (landedAt - launchPoint).Magnitude < LaunchSiteClearMetres;
            }
            if (at)
                found.Add(i);
        }
        return found;
    }

    /// <summary>
    /// Plan 2145: every vessel standing on <paramref name="site"/> now, the controlled one first then by index. The rule is <see cref="LaunchSiteOccupancy"/> with the launch
    /// clearance of <see cref="LaunchSiteClearMetres"/>, the radius a launch is refused on. Empty when the site is clear.
    /// </summary>
    public IReadOnlyList<SiteVessel> VesselsOnSite(SpawnSite site)
    {
        var point = ResolveLaunchPoint(site, null);
        var body = FindBody(World, PadBodyId);
        var candidates = new List<SiteVesselCandidate>(World.Vessels.Count);
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            Vec3? at = entry.LandedBodyFixed;
            if (i == PrimaryVesselIndex)
            {
                // The controlled vessel's own state is the session's, as in ObstructingIndices.
                at = null;
                if (IsVesselLanded(i) && TryGetPrimaryRelativeState(out var rel, out _))
                    at = BodyFixedFrame.FromInertial(rel.Position, body.RotationAngleAt(UniversalTime));
            }
            candidates.Add(new SiteVesselCandidate(i, entry.Kind, entry.Vessel.DominantBodyId, at));
        }
        var rows = new List<SiteVessel>();
        foreach (var i in LaunchSiteOccupancy.IndicesOnSite(candidates, PadBodyId, point, LaunchSiteClearMetres))
        {
            var entry = World.Vessels[i];
            var controlled = i == PrimaryVesselIndex;
            rows.Add(new SiteVessel(
                i,
                string.IsNullOrEmpty(entry.Vessel.Name) ? "vessel " + i : entry.Vessel.Name!,
                entry.Kind,
                VesselTypes.Effective(entry.Kind, entry.Vessel.Name, entry.TypeName),
                controlled,
                controlled ? null : SwitchRefusal(i)));
        }
        rows.Sort((a, b) => a.IsControlled != b.IsControlled ? (a.IsControlled ? -1 : 1) : a.Index.CompareTo(b.Index));
        return rows;
    }

    /// <summary>The vessels standing on the body-fixed <paramref name="launchPoint"/> (empty when it is clear).</summary>
    public IReadOnlyList<LaunchObstruction> LaunchObstructionsAt(Vec3 launchPoint) =>
        ObstructingIndices(launchPoint).Select(i => new LaunchObstruction(World.Vessels[i].Vessel.Name ?? "")).ToList();

    /// <summary>
    /// Recovers every vessel standing on <paramref name="launchPoint"/> (a craft that cannot be recovered, such as debris, is terminated). Null when the point is clear, else why
    /// something could not be removed (what was removed stays removed).
    /// </summary>
    public string? ClearLaunchPoint(Vec3 launchPoint)
    {
        for (var guard = World.Vessels.Count + 1; guard > 0; guard--)
        {
            var standing = ObstructingIndices(launchPoint);
            if (standing.Count == 0)
                return null;
            var index = standing[0];
            if (RemoveVessel(index, VesselRemoval.Recover) is not null && RemoveVessel(index, VesselRemoval.Terminate) is { } refusal)
                return refusal;
        }
        return "the launch site could not be cleared";
    }
}
