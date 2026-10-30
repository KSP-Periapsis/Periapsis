// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Physics;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 130: the shock-temperature blend's band and exponent come from <c>Physics.cfg</c>. Skipped without the
/// reference install, like <see cref="PhysicsConfigTests"/>.
/// </summary>
[Trait("Tier", "Install")]
public class HeatingLerp130Tests
{
    [InstallFact]
    public void Corpus_PhysicsCfg_gives_the_blend_band_2_to_5_and_exponent_3()
    {
        var root = KspCorpus.InstallRoot;
        var path = root == null ? null : Path.Combine(root, "Physics.cfg");
        if (path == null || !File.Exists(path))
            return;

        var config = PhysicsConfig.ParseFile(path);

        Assert.Equal(2.0, config.MachTempLerpStartMach, 12);
        Assert.Equal(5.0, config.MachTempLerpEndMach, 12);
        Assert.Equal(3.0, config.MachTempLerpExponent, 12);
    }
}
