using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for wheel module parsing (plan 039a).
/// Includes both unit tests and corpus-backed measurement tests.
/// </summary>
public class WheelPartDataTests
{
    [Fact]
    public void TryParseWheel_single_wheel_module()
    {
        var text = @"
PART
{
    name = testWheel
    mass = 0.5
    MODULE
    {
        name = ModuleWheelBase
        radius = 0.5
        wheelTransformName = Wheel
        mass = 0.2
    }
    MODULE
    {
        name = ModuleWheelSuspension
        springRatio = 28
        damperRatio = 2.0
        suspensionDistance = 0.2
        maximumLoad = 10.0
        suspensionTransformName = suspensionPivot
    }
    MODULE
    {
        name = ModuleWheelMotor
        wheelSpeedMax = 20
    }
    MODULE
    {
        name = ModuleWheelBrakes
        maxBrakeTorque = 2.0
    }
    MODULE
    {
        name = ModuleWheelSteering
        steeringRange = 25
        caliperTransformName = SteeringPivot
    }
}";
        var def = PartDefinition.Parse(text);
        var found = WheelPartData.TryParseWheel(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal("Wheel", spec!.WheelName);
        Assert.Equal(0.5, spec.RadiusMetres);
        Assert.Equal(28.0, spec.SpringRatio);
        Assert.Equal(2.0, spec.DamperRatio);
        Assert.Equal(0.2, spec.SuspensionDistanceMetres);
        Assert.Equal(10.0, spec.MaximumLoadKg);
        Assert.Equal(2.0, spec.MaxBrakeTorque);
        Assert.Equal(25.0, spec.SteeringRangeDegreesOrZero);
        Assert.Equal(20.0, spec.WheelSpeedMax);
        Assert.True(spec.HasMotor);
        Assert.Equal("suspensionPivot", spec.SuspensionTransformName);
        Assert.Equal("SteeringPivot", spec.SteeringTransformName);
    }

    [Fact]
    public void TryParseWheel_no_module_returns_false()
    {
        var text = @"
PART
{
    name = plainPart
    mass = 1.0
}";
        var def = PartDefinition.Parse(text);
        var found = WheelPartData.TryParseWheel(def, out var spec);

        Assert.False(found);
    }

    [Fact]
    public void TryParseWheel_large_wheel_motor_steering()
    {
        // ModuleWheelMotorSteering combines motor and steering (like the XL3 wheel)
        var text = @"
PART
{
    name = largeWheel
    mass = 1.0
    MODULE
    {
        name = ModuleWheelBase
        radius = 1.0
        wheelTransformName = BigWheel
    }
    MODULE
    {
        name = ModuleWheelSuspension
        springRatio = 44
        damperRatio = 1.0
        suspensionDistance = 0.25
        maximumLoad = 60.0
    }
    MODULE
    {
        name = ModuleWheelMotorSteering
        wheelSpeedMax = 14
    }
    MODULE
    {
        name = ModuleWheelBrakes
        maxBrakeTorque = 30
    }
}";
        var def = PartDefinition.Parse(text);
        var found = WheelPartData.TryParseWheel(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        Assert.Equal(1.0, spec!.RadiusMetres);
        Assert.Equal(44.0, spec.SpringRatio);
        Assert.Equal(1.0, spec.DamperRatio);
        Assert.Equal(0.25, spec.SuspensionDistanceMetres);
        Assert.Equal(60.0, spec.MaximumLoadKg);
        Assert.Equal(30.0, spec.MaxBrakeTorque);
        Assert.Equal(0.0, spec.SteeringRangeDegreesOrZero); // Not specified with ModuleWheelMotorSteering
        Assert.Equal(14.0, spec.WheelSpeedMax);
        Assert.True(spec.HasMotor);
    }

    [Fact]
    public void TryParseWheel_missing_suspension_uses_defaults()
    {
        var text = @"
PART
{
    name = simpleWheel
    MODULE
    {
        name = ModuleWheelBase
        radius = 0.3
        wheelTransformName = wheel
    }
    MODULE
    {
        name = ModuleWheelMotor
        wheelSpeedMax = 15
    }
}";
        var def = PartDefinition.Parse(text);
        var found = WheelPartData.TryParseWheel(def, out var spec);

        Assert.True(found);
        Assert.NotNull(spec);
        // Uses defaults when suspension module is absent
        Assert.Equal(28.0, spec!.SpringRatio);
        Assert.Equal(2.0, spec.DamperRatio);
        Assert.Equal(0.2, spec.SuspensionDistanceMetres);
        Assert.Equal(10.0, spec.MaximumLoadKg);
    }

    // ── Corpus-backed measurement tests (plan 039a, Block 3) ────────────────

    /// <summary>
    /// Parse every wheel part in the corpus and report success count (N of N).
    /// Corpus-backed: skips when no reference install is present.
    /// </summary>
    [Fact]
    public void CorpusWheelParts_AllParsableWithoutException()
    {
        var dataDirectory = KspCorpus.KspDataDirectory;
        if (dataDirectory == null)
            return; // Corpus not available, skip this test.

        var installRoot = KspCorpus.InstallRoot;
        if (installRoot == null)
            return;

        var gameDataPath = Path.Combine(installRoot, "GameData");
        if (!Directory.Exists(gameDataPath))
            return;

        int successCount = 0;
        var index = PartConfigIndex.BuildFromGameData(gameDataPath, out _);

        // Try to parse every part definition; count how many have wheels.
        foreach (var entry in index.Entries.Values)
        {
            // Extract PART nodes from the config file
            foreach (var node in entry.File.Nodes)
            {
                if (!PartDefinition.TryParse(node, out var partDef) || partDef == null)
                    continue;

                if (WheelPartData.TryParseWheel(partDef, out var spec))
                {
                    successCount++;
                    // Spot-check: every parsed wheel should have positive values.
                    Assert.True(spec!.RadiusMetres > 0, $"Wheel {spec.WheelName} has invalid radius");
                    Assert.True(spec.SpringRatio > 0, $"Wheel {spec.WheelName} has invalid spring ratio");
                    Assert.True(spec.SuspensionDistanceMetres > 0, $"Wheel {spec.WheelName} has invalid suspension distance");
                }
            }
        }

        // Report the denominator as per docs/05-reverse-engineering-method.md
        // The corpus has 5 stock wheel parts (excluding reaction wheel, which is different).
        Assert.True(successCount >= 5, $"Expected to parse at least 5 wheel parts, got {successCount} of {index.Entries.Count} total parts");
    }

    /// <summary>
    /// Verify that BuildByPartName correctly indexes wheel data by part name.
    /// </summary>
    [Fact]
    public void BuildByPartName_IndexesWheelsByPartName()
    {
        var dataDirectory = KspCorpus.KspDataDirectory;
        if (dataDirectory == null)
            return; // Corpus not available, skip this test.

        var installRoot = KspCorpus.InstallRoot;
        if (installRoot == null)
            return;

        var gameDataPath = Path.Combine(installRoot, "GameData");
        if (!Directory.Exists(gameDataPath))
            return;

        var index = PartConfigIndex.BuildFromGameData(gameDataPath, out _);
        var partDefs = new List<PartDefinition>();

        // Extract all PART definitions from the index
        foreach (var entry in index.Entries.Values)
        {
            foreach (var node in entry.File.Nodes)
            {
                if (PartDefinition.TryParse(node, out var partDef) && partDef != null)
                    partDefs.Add(partDef);
            }
        }

        var wheelsByName = WheelPartData.BuildByPartName(partDefs);

        // Verify that the index is non-empty and contains expected parts.
        Assert.NotEmpty(wheelsByName);

        // All keyed parts should actually have wheels.
        foreach (var (name, spec) in wheelsByName)
        {
            Assert.NotNull(spec);
            Assert.True(spec!.RadiusMetres > 0);
            Assert.True(spec.SpringRatio > 0);
        }
    }
}
