using System.Text.Json;
using System.Text.Json.Serialization;

namespace Periapsis.Data.Content;

/// <summary>
/// Load/save optional install path under the user config directory (not the git repo,
/// never under the reference install).
/// </summary>
/// <remarks>
/// Default path: <c>%AppData%/Periapsis/content-root.json</c> on Windows
/// (<see cref="Environment.SpecialFolder.ApplicationData"/>), equivalent on other OSes.
/// Missing file → demo-only defaults. Pass an explicit path for tests or
/// <c>PERIAPSIS_CONTENT_ROOT_SETTINGS</c> env override.
/// </remarks>
public static class ContentRootSettingsStore
{
    public const string EnvSettingsPath = "PERIAPSIS_CONTENT_ROOT_SETTINGS";
    public const string FileName = "content-root.json";
    public const string AppFolderName = "Periapsis";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Default user-local settings path
    /// (<c>ApplicationData/Periapsis/content-root.json</c>).
    /// </summary>
    public static string DefaultSettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppFolderName,
            FileName);

    /// <summary>
    /// Resolve settings file path: explicit argument, else env <see cref="EnvSettingsPath"/>,
    /// else <see cref="DefaultSettingsPath"/>.
    /// </summary>
    public static string ResolveSettingsPath(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(explicitPath.Trim());

        var env = Environment.GetEnvironmentVariable(EnvSettingsPath);
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env.Trim());

        return DefaultSettingsPath;
    }

    /// <summary>
    /// Load settings. Missing or unreadable file → <see cref="ContentRootSettings.DemoOnly"/>.
    /// Never writes.
    /// </summary>
    public static ContentRootSettings Load(string? settingsPath = null)
    {
        var path = ResolveSettingsPath(settingsPath);
        if (!File.Exists(path))
            return ContentRootSettings.DemoOnly;

        try
        {
            var json = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<SettingsDto>(json, JsonOptions);
            if (dto is null)
                return ContentRootSettings.DemoOnly;

            var install = string.IsNullOrWhiteSpace(dto.InstallPath) ? null : dto.InstallPath.Trim();
            return new ContentRootSettings
            {
                SchemaVersion = dto.SchemaVersion > 0
                    ? dto.SchemaVersion
                    : ContentRootSettings.CurrentSchemaVersion,
                InstallPath = install,
            };
        }
        catch (JsonException)
        {
            return ContentRootSettings.DemoOnly;
        }
        catch (IOException)
        {
            return ContentRootSettings.DemoOnly;
        }
        catch (UnauthorizedAccessException)
        {
            return ContentRootSettings.DemoOnly;
        }
    }

    /// <summary>
    /// Persist settings to the user config path. Creates parent directories.
    /// Does not write into a reference install.
    /// </summary>
    public static void Save(ContentRootSettings settings, string? settingsPath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var path = ResolveSettingsPath(settingsPath);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var dto = new SettingsDto
        {
            SchemaVersion = settings.SchemaVersion > 0
                ? settings.SchemaVersion
                : ContentRootSettings.CurrentSchemaVersion,
            InstallPath = string.IsNullOrWhiteSpace(settings.InstallPath)
                ? null
                : settings.InstallPath.Trim(),
        };

        var json = JsonSerializer.Serialize(dto, JsonOptions);
        File.WriteAllText(path, json);
    }

    /// <summary>Delete the settings file if present (demo-only after clear).</summary>
    public static bool Clear(string? settingsPath = null)
    {
        var path = ResolveSettingsPath(settingsPath);
        if (!File.Exists(path))
            return false;

        File.Delete(path);
        return true;
    }

    private sealed class SettingsDto
    {
        public int SchemaVersion { get; set; } = ContentRootSettings.CurrentSchemaVersion;
        public string? InstallPath { get; set; }
    }
}
