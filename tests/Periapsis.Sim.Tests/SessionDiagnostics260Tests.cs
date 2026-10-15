// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 260: the craft summary and torque-balance text moved out of the Unity host. The numbers are hand-computed from the fixture.</summary>
public sealed class SessionDiagnostics260Tests : IDisposable
{
    // The text uses the current culture, as the host code it came from did; pin it so the assertions read the same everywhere.
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public SessionDiagnostics260Tests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    [Fact]
    public void CraftSummary_reads_the_fixture_masses()
    {
        // Fixture: probe core 0.0015 t + tank 0.004 t = 5.5 kg dry. Tank resources 30 + 50 units of LiquidFuel at 0.000005 t/unit
        // (0.005 kg/unit) = 80 * 0.005 = 0.4 kg of propellant, so 5.9 kg total.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);

        var lines = SessionDiagnostics.CraftSummaryLines(session);

        Assert.True(lines.Count >= 1);
        Assert.StartsWith("[Periapsis] Craft diag: dryMass=5.50kg totalMass=5.90kg ", lines[0]);
        Assert.Equal(lines.Count - 1, int.Parse(lines[0].Split("tanks=")[1]));
        Assert.All(lines.Skip(1), l => Assert.StartsWith("[Periapsis]   tank: ", l));
    }

    [Fact]
    public void TorqueBalance_without_a_session_says_so()
    {
        Assert.Equal("[Periapsis] no session (not in flight?)", SessionDiagnostics.DescribeTorqueBalance(null, null));
    }

    [Fact]
    public void TorqueBalance_without_a_frame_reports_no_snapshot()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);

        var text = SessionDiagnostics.DescribeTorqueBalance(session, null);

        Assert.StartsWith("[Periapsis] ==== torque balance (body frame: X=pitch Y=yaw Z=roll) ====", text);
        Assert.Contains("landed=" + session.IsLanded, text);
        Assert.Contains("  (no force snapshot for the primary vessel this frame)", text);
    }

    [Fact]
    public void TorqueBalance_with_a_frame_prints_the_force_lines()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.Step(0.02);
        var frame = session.CaptureFrame();
        Assert.NotNull(frame.Vessels[0].ForceSnapshot);

        var text = SessionDiagnostics.DescribeTorqueBalance(session, frame);

        Assert.Contains("  MOMENT thrust=(", text);
        Assert.Contains("  CONTROL gimbal=(", text);
        Assert.DoesNotContain("no force snapshot", text);
    }
}
