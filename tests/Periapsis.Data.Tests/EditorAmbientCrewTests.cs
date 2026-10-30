// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 546: <see cref="EditorAmbientCrewReader"/> against the observation that specified it (<c>docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md</c>, whose tables are
/// <c>data/OBS-2026-10-23-editor-crew-actors.csv</c> with 243 figures and <c>-waypoints.csv</c> with 210). Every figure and waypoint of the six interior scenes must be found at the room-frame
/// position and heading the observation measured. Corpus-backed: skips when no install is present.
/// </summary>
[Trait("Tier", "Install")]
public class EditorAmbientCrewTests
{
    private static readonly (int Level, EditorFacility Facility, int Tier)[] Scenes =
    {
        (12, EditorFacility.SPH, 1), (13, EditorFacility.SPH, 2), (14, EditorFacility.SPH, 3),
        (15, EditorFacility.VAB, 1), (16, EditorFacility.VAB, 2), (17, EditorFacility.VAB, 3),
    };

    private static string? Csv(string name)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "docs", "observations", "data", name);
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    /// <summary>
    /// A row of the observation's tables as it stands in the true hierarchy. The observation's room frame composed the crew root with its ancestors' positions and scales but left out their
    /// rotations; only <c>level17</c>'s interior node carries one (+90 degrees about the up axis, which turns the crew with the room it stands in), so that scene's rows are turned a quarter turn
    /// (the observation's correction, plan 546).
    /// </summary>
    private static (double X, double Z, double Yaw) Observed(int level, double x, double z, double yaw) =>
        level == 17 ? (z, -x, yaw + 90.0) : (x, z, yaw);

    private static double P(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [InstallFact]
    public void FiguresAndWaypointsMatchTheObservation()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null) return;
        var actorsCsv = Csv("OBS-2026-10-23-editor-crew-actors.csv");
        var waypointsCsv = Csv("OBS-2026-10-23-editor-crew-waypoints.csv");
        Assert.NotNull(actorsCsv);
        Assert.NotNull(waypointsCsv);
        var actorRows = File.ReadAllLines(actorsCsv!).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
        var waypointRows = File.ReadAllLines(waypointsCsv!).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
        Assert.Equal(243, actorRows.Count);
        Assert.Equal(210, waypointRows.Count);

        var actorsMatched = 0;
        var waypointsMatched = 0;
        foreach (var (level, facility, tier) in Scenes)
        {
            var crew = EditorAmbientCrewReader.Read(dataDir, facility, tier);
            Assert.NotNull(crew);
            Assert.Equal(0, crew!.MalformedScripts);
            Assert.Equal(0, crew.PrototypeMismatches);
            Assert.Equal(9, crew.Kinds.Count);
            Assert.Equal(35, crew.Waypoints.Count);

            var rows = actorRows.Where(r => r[0] == level.ToString(CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(crew.Actors.Count, rows.Count);
            var taken = new bool[rows.Count];
            foreach (var actor in crew.Actors)
            {
                var (x, y, z) = crew.ToRoomFrame(actor.X, actor.Y, actor.Z);
                // The heading in the room frame: where the figure's forward axis points after the chain.
                var (fx, _, fz) = crew.ToRoomFrame(actor.X + Math.Sin(actor.Yaw), actor.Y, actor.Z + Math.Cos(actor.Yaw));
                var yaw = Math.Atan2(fx - x, fz - z) * 180.0 / Math.PI;
                var found = -1;
                for (var i = 0; i < rows.Count && found < 0; i++)
                {
                    if (taken[i] || rows[i][3] != actor.Name)
                        continue;
                    var (ex, ez, eyaw) = Observed(level, P(rows[i][4]), P(rows[i][6]), P(rows[i][7]));
                    var dyaw = Math.IEEERemainder(yaw - eyaw, 360.0);
                    if (Math.Abs(ex - x) < 0.01 && Math.Abs(P(rows[i][5]) - y) < 0.01 && Math.Abs(ez - z) < 0.01 && Math.Abs(dyaw) < 0.5)
                        found = i;
                }
                Assert.True(found >= 0, $"level{level}: {actor.Name} at room ({x:F3}, {y:F3}, {z:F3}) yaw {yaw:F1} is not in the observation");
                taken[found] = true;
                actorsMatched++;
                // The script: the first value and the waypoint list the observation recorded.
                Assert.Equal(P(rows[found][9]), actor.Field0, 3);
                var listed = string.Join(" ", actor.Waypoints.Select(w => crew.Waypoints[w].Name));
                Assert.Equal(rows[found][11], listed);
            }

            var wRows = waypointRows.Where(r => r[0] == level.ToString(CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(crew.Waypoints.Count, wRows.Count);
            foreach (var w in crew.Waypoints)
            {
                var (x, y, z) = crew.ToRoomFrame(w.X, w.Y, w.Z);
                var row = wRows.FirstOrDefault(r => r[2] == w.Name);
                Assert.NotNull(row);
                var (wx, wz, _) = Observed(level, P(row![3]), P(row[5]), 0.0);
                Assert.True(Math.Abs(wx - x) < 0.01 && Math.Abs(P(row[4]) - y) < 0.01 && Math.Abs(wz - z) < 0.01, $"level{level}: {w.Name} at ({x:F3}, {y:F3}, {z:F3})");
                waypointsMatched++;
            }
        }
        Assert.Equal(243, actorsMatched);
        Assert.Equal(210, waypointsMatched);
    }
}
