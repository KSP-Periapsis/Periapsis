using Periapsis.Data.Content;

namespace Periapsis.Data.Tests;

public class ContentRootTests
{
    [Fact]
    public void Demo_root_resolves_when_demo_bodies_findable()
    {
        var demo = ContentRootResolver.ResolveDemoRoot();
        Assert.NotNull(demo);
        Assert.True(Directory.Exists(demo));
        Assert.True(File.Exists(Path.Combine(demo!, ContentRootResolver.DemoMarkerFileName)));
        Assert.Equal("content", Path.GetFileName(demo), ignoreCase: true);
    }

    [Fact]
    public void Temp_dir_without_GameData_validation_fails_clearly()
    {
        var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "periapsis-cr-" + Guid.NewGuid().ToString("N")));
        try
        {
            var result = InstallValidator.Validate(temp.FullName);
            Assert.False(result.IsValid);
            Assert.Equal(InstallValidationCode.MissingGameData, result.Code);
            Assert.Contains("GameData", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Exception", result.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { temp.Delete(recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Temp_dir_with_empty_GameData_validation_succeeds()
    {
        var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "periapsis-cr-" + Guid.NewGuid().ToString("N")));
        try
        {
            var gameData = Directory.CreateDirectory(Path.Combine(temp.FullName, "GameData"));
            var result = InstallValidator.Validate(temp.FullName);
            Assert.True(result.IsValid);
            Assert.Equal(InstallValidationCode.Ok, result.Code);
            Assert.Equal(Path.GetFullPath(temp.FullName), result.InstallRoot);
            Assert.Equal(Path.GetFullPath(gameData.FullName), result.GameDataPath);
        }
        finally
        {
            try { temp.Delete(recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Null_or_empty_install_demo_only_mode_ok()
    {
        Assert.Equal(ContentRootMode.DemoOnly, ContentRootSettings.DemoOnly.Mode);
        Assert.Equal(ContentRootMode.DemoOnly, ContentRootSettings.WithInstall("").Mode);
        Assert.Equal(ContentRootMode.DemoOnly, ContentRootSettings.WithInstall("   ").Mode);

        var roots = ContentRootResolver.Resolve(ContentRootSettings.DemoOnly);
        Assert.Equal(ContentRootMode.DemoOnly, roots.Mode);
        Assert.Null(roots.InstallRoot);
        Assert.Null(roots.InstallValidation);
        Assert.True(roots.IsReady);

        var emptyValidate = InstallValidator.Validate(null);
        Assert.Equal(InstallValidationCode.PathEmpty, emptyValidate.Code);
        Assert.False(emptyValidate.IsValid);
    }

    [Fact]
    public void Path_not_found_and_not_directory_have_clear_codes()
    {
        var missing = Path.Combine(Path.GetTempPath(), "periapsis-no-such-" + Guid.NewGuid().ToString("N"));
        var missingResult = InstallValidator.Validate(missing);
        Assert.Equal(InstallValidationCode.PathNotFound, missingResult.Code);
        Assert.Contains(missing, missingResult.Message, StringComparison.OrdinalIgnoreCase);

        var file = Path.Combine(Path.GetTempPath(), "periapsis-file-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "x");
        try
        {
            var notDir = InstallValidator.Validate(file);
            Assert.Equal(InstallValidationCode.NotADirectory, notDir.Code);
        }
        finally
        {
            try { File.Delete(file); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Settings_save_reload_round_trip_to_temp_path()
    {
        var path = Path.Combine(Path.GetTempPath(), "periapsis-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var missing = ContentRootSettingsStore.Load(path);
            Assert.Equal(ContentRootMode.DemoOnly, missing.Mode);
            Assert.Null(missing.InstallPath);

            var installDir = Path.Combine(Path.GetTempPath(), "fake-install");
            var saved = ContentRootSettings.WithInstall(installDir);
            ContentRootSettingsStore.Save(saved, path);
            Assert.True(File.Exists(path));

            var loaded = ContentRootSettingsStore.Load(path);
            Assert.Equal(ContentRootMode.InstallAndDemo, loaded.Mode);
            Assert.Equal(installDir.Trim(), loaded.InstallPath);
            Assert.Equal(ContentRootSettings.CurrentSchemaVersion, loaded.SchemaVersion);

            Assert.True(ContentRootSettingsStore.Clear(path));
            Assert.False(File.Exists(path));
            Assert.Equal(ContentRootMode.DemoOnly, ContentRootSettingsStore.Load(path).Mode);
            Assert.False(ContentRootSettingsStore.Clear(path));
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Resolve_with_valid_install_sets_install_and_demo_mode()
    {
        var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "periapsis-cr-" + Guid.NewGuid().ToString("N")));
        try
        {
            Directory.CreateDirectory(Path.Combine(temp.FullName, "GameData"));
            var settings = ContentRootSettings.WithInstall(temp.FullName);
            var roots = ContentRootResolver.Resolve(settings);
            Assert.Equal(ContentRootMode.InstallAndDemo, roots.Mode);
            Assert.True(roots.IsReady);
            Assert.NotNull(roots.DemoRoot);
            Assert.True(roots.InstallValidation!.IsValid);
            Assert.Contains("content-roots:", roots.FormatSummary());
            Assert.Contains("read-only", roots.FormatSummary());
        }
        finally
        {
            try { temp.Delete(recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void ResolveSettingsPath_prefers_explicit_over_default()
    {
        var explicitPath = Path.Combine(Path.GetTempPath(), "explicit-settings.json");
        var resolved = ContentRootSettingsStore.ResolveSettingsPath(explicitPath);
        Assert.Equal(Path.GetFullPath(explicitPath), resolved);
        Assert.Contains("Periapsis", ContentRootSettingsStore.DefaultSettingsPath, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("content-root.json", ContentRootSettingsStore.DefaultSettingsPath, StringComparison.OrdinalIgnoreCase);
    }
}
