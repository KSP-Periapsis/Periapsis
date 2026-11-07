// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Periapsis.Data.Settings;

/// <summary>
/// Load/save player preferences under the user config directory (never the git repo, never the
/// reference install).
/// </summary>
/// <remarks>
/// <para>
/// Default path: <c>%AppData%/Periapsis/settings.json</c> on Windows
/// (<see cref="Environment.SpecialFolder.ApplicationData"/>), equivalent on other OSes. Missing or
/// corrupt file → <see cref="GameSettingsFile.Default"/>. Pass an explicit path for tests, or set the
/// <c>PERIAPSIS_GAME_SETTINGS</c> environment variable — the same override shape
/// <see cref="Periapsis.Data.Content.ContentRootSettingsStore"/> uses.
/// </para>
/// <para>
/// <see cref="Save"/> writes the whole file, so a caller changing one category must load first and
/// carry the others across (<c>Load().WithGraphics(g)</c>), or it will erase them. That is why the
/// model exposes <c>With…</c> copies rather than mutable setters.
/// </para>
/// </remarks>
public static class GameSettingsStore
{
    public const string EnvSettingsPath = "PERIAPSIS_GAME_SETTINGS";
    public const string FileName = "settings.json";
    public const string AppFolderName = "Periapsis";

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
    };

    /// <summary>
    /// Default user-local preferences path (<c>ApplicationData/Periapsis/settings.json</c>).
    /// </summary>
    public static string DefaultSettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppFolderName,
            FileName);

    /// <summary>
    /// Resolve the preferences path: explicit argument, else env <see cref="EnvSettingsPath"/>,
    /// else <see cref="DefaultSettingsPath"/>.
    /// </summary>
    public static string ResolveSettingsPath(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return FileInFolderOrSelf(explicitPath.Trim());

        var env = Environment.GetEnvironmentVariable(EnvSettingsPath);
        if (!string.IsNullOrWhiteSpace(env))
            return FileInFolderOrSelf(env.Trim());

        return DefaultSettingsPath;
    }

    /// <summary>Plan 717: a folder given where the file belongs (an existing folder, or a name ending in a separator) means <see cref="FileName"/> inside it; saving onto a folder threw.</summary>
    private static string FileInFolderOrSelf(string given)
    {
        var full = Path.GetFullPath(given);
        return Directory.Exists(full) || given.EndsWith('/') || given.EndsWith('\\')
            ? Path.Combine(full, FileName)
            : full;
    }

    /// <summary>
    /// Load preferences. Missing, unreadable or corrupt file → <see cref="GameSettingsFile.Default"/>.
    /// Never writes, and never throws for a damaged file: losing preferences must not stop a launch.
    /// </summary>
    public static GameSettingsFile Load(string? settingsPath = null)
    {
        var path = ResolveSettingsPath(settingsPath);
        if (!File.Exists(path))
            return GameSettingsFile.Default;

        try
        {
            var json = File.ReadAllText(path);
            var dto = JsonConvert.DeserializeObject<FileDto>(json, JsonSettings);
            if (dto is null)
                return GameSettingsFile.Default;

            return new GameSettingsFile
            {
                SchemaVersion = dto.SchemaVersion > 0
                    ? dto.SchemaVersion
                    : GameSettingsFile.CurrentSchemaVersion,
                Graphics = ToModel(dto.Graphics),
                Controls = ToModel(dto.Controls),
                Ui = ToModel(dto.Ui),
                Sound = ToModel(dto.Sound),
                Physics = ToModel(dto.Physics),
                Landing = ToModel(dto.Landing),
                Heads = ToModel(dto.Heads),
                UnknownKeys = ToUnknownKeys(dto.Unknown),
            };
        }
        catch (JsonException)
        {
            return GameSettingsFile.Default;
        }
        catch (IOException)
        {
            return GameSettingsFile.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return GameSettingsFile.Default;
        }
    }

    /// <summary>
    /// Persist preferences to the user config path, creating parent directories as needed.
    /// </summary>
    /// <remarks>
    /// The write is atomic — temp file in the same directory, then move, the pattern
    /// <c>CacheManager.SaveManifest</c> uses. A move within one volume is atomic, so a crash or a
    /// concurrent reader can never observe a half-written file that every later launch would then
    /// silently discard as corrupt. Unlike <c>SaveManifest</c> this rethrows: a preference the player
    /// just set and that failed to persist is worth surfacing, not swallowing.
    /// </remarks>
    public static void Save(GameSettingsFile settings, string? settingsPath = null)
    {
        Guard.ThrowIfNull(settings);

        var path = ResolveSettingsPath(settingsPath);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var dto = new FileDto
        {
            SchemaVersion = settings.SchemaVersion > 0
                ? settings.SchemaVersion
                : GameSettingsFile.CurrentSchemaVersion,
            Graphics = ToDto(settings.Graphics),
            Controls = ToDto(settings.Controls),
            Ui = ToDto(settings.Ui),
            Sound = ToDto(settings.Sound),
            Physics = ToDto(settings.Physics),
            Landing = ToDto(settings.Landing),
            Heads = ToDto(settings.Heads),
            Unknown = ToUnknownDto(settings.UnknownKeys),
        };

        var json = JsonConvert.SerializeObject(dto, JsonSettings);
        var tempPath = path + ".tmp";

        try
        {
            File.WriteAllText(tempPath, json);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tempPath, path);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>Delete the preferences file if present. Returns false when there was nothing to delete.</summary>
    public static bool Clear(string? settingsPath = null)
    {
        var path = ResolveSettingsPath(settingsPath);
        if (!File.Exists(path))
            return false;

        File.Delete(path);
        return true;
    }

    private static GraphicsSettings? ToModel(GraphicsDto? dto)
    {
        if (dto is null)
            return null;

        return new GraphicsSettings
        {
            ResolutionWidth = dto.ResolutionWidth,
            ResolutionHeight = dto.ResolutionHeight,
            FullscreenMode = dto.FullscreenMode,
            QualityLevel = dto.QualityLevel,
            VSyncCount = dto.VSyncCount,
            ShadowQuality = ResolveShadowQuality(dto),
            ShadowDistanceMetres = dto.ShadowDistanceMetres,
        };
    }

    /// <summary>
    /// A file with a <c>ShadowQuality</c> key uses it. Without one, the legacy <c>Shadows = false</c> maps to Off and
    /// anything else (true, or no key at all) maps to the default level.
    /// </summary>
    private static int ResolveShadowQuality(GraphicsDto dto)
    {
        if (dto.ShadowQuality.HasValue)
            return dto.ShadowQuality.Value;
        return dto.Shadows == false ? GraphicsSettings.ShadowQualityOff : GraphicsSettings.DefaultShadowQuality;
    }

    private static GraphicsDto? ToDto(GraphicsSettings? model)
    {
        if (model is null)
            return null;

        return new GraphicsDto
        {
            ResolutionWidth = model.ResolutionWidth,
            ResolutionHeight = model.ResolutionHeight,
            FullscreenMode = model.FullscreenMode,
            QualityLevel = model.QualityLevel,
            VSyncCount = model.VSyncCount,
            ShadowQuality = model.ShadowQuality,
            ShadowDistanceMetres = model.ShadowDistanceMetres,
        };
    }

    /// <summary>
    /// Controls come back null when the file has no <c>controls</c> key at all, and as
    /// <see cref="ControlsSettings.Empty"/> when the key is present but holds no overrides. Callers
    /// treat both as "every action uses its default", but the distinction is preserved so a round trip
    /// does not invent a category the player never had.
    /// </summary>
    private static ControlsSettings? ToModel(ControlsDto? dto)
    {
        if (dto is null)
            return null;

        return ControlsSettings.FromBindings(dto.Bindings);
    }

    private static ControlsDto? ToDto(ControlsSettings? model)
    {
        if (model is null)
            return null;

        Dictionary<string, string>? bindings = null;
        if (model.Bindings.Count > 0)
        {
            // Copied rather than handed over: the DTO is about to be serialised, and the model's map is
            // the live backing store of an object callers may still be holding.
            bindings = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in model.Bindings)
                bindings[pair.Key] = pair.Value;
        }

        return new ControlsDto { Bindings = bindings };
    }

    private static UiSettings? ToModel(UiDto? dto)
    {
        if (dto is null)
            return null;

        var ui = new UiSettings { OpenFlightToolId = dto.OpenFlightToolId };
        if (dto.UiScale is { } stored)
            ui.UiScale = stored; // plan 1488: only a stored value counts as chosen
        return ui;
    }

    private static UiDto? ToDto(UiSettings? model)
    {
        if (model is null)
            return null;

        return new UiDto
        {
            OpenFlightToolId = model.OpenFlightToolId,
            // Written only when a scale was chosen (plan 1488: also 100 %, so a chosen 100 % is not replaced by the screen's default), so a file nobody scaled keeps the shape it had.
            UiScale = model.UiScaleChosen ? model.UiScale : null,
        };
    }

    private static PhysicsSettings? ToModel(PhysicsDto? dto)
    {
        if (dto is null)
            return null;
        return PhysicsSettings.Of(dto.TickHighHz ?? PhysicsSettings.DefaultTickHighHz, dto.TickLowHz ?? PhysicsSettings.DefaultTickLowHz);
    }

    private static PhysicsDto? ToDto(PhysicsSettings? model)
    {
        if (model is null)
            return null;
        // Written only when it differs from the default, as the UI scale is.
        return new PhysicsDto
        {
            TickHighHz = Math.Abs(model.TickHighHz - PhysicsSettings.DefaultTickHighHz) < 1e-9 ? null : model.TickHighHz,
            TickLowHz = Math.Abs(model.TickLowHz - PhysicsSettings.DefaultTickLowHz) < 1e-9 ? null : model.TickLowHz,
        };
    }

    private static LandingAidSettings? ToModel(LandingDto? dto)
    {
        if (dto is null)
            return null;
        return LandingAidSettings.Of(dto.StopMarginMetres ?? LandingAidSettings.DefaultStopMarginMetres, dto.ReactionSeconds ?? LandingAidSettings.DefaultReactionSeconds);
    }

    private static LandingDto? ToDto(LandingAidSettings? model)
    {
        if (model is null)
            return null;
        return new LandingDto
        {
            StopMarginMetres = Math.Abs(model.StopMarginMetres - LandingAidSettings.DefaultStopMarginMetres) < 1e-9 ? null : model.StopMarginMetres,
            ReactionSeconds = Math.Abs(model.ReactionSeconds - LandingAidSettings.DefaultReactionSeconds) < 1e-9 ? null : model.ReactionSeconds,
        };
    }

    private static SoundSettings? ToModel(SoundDto? dto)
    {
        if (dto is null)
            return null;

        return new SoundSettings
        {
            Master = dto.Master ?? SoundSettings.DefaultMaster,
            Effects = dto.Effects ?? SoundSettings.DefaultEffects,
            Ui = dto.Ui ?? SoundSettings.DefaultUi,
            Music = dto.Music ?? SoundSettings.DefaultMusic,
            VacuumEngineGain = dto.VacuumEngineGain ?? SoundSettings.DefaultVacuumEngineGain,
        };
    }

    private static SoundDto? ToDto(SoundSettings? model)
    {
        if (model is null)
            return null;

        // A volume is written only when it differs from the default, as the UI scale is.
        return new SoundDto
        {
            Master = Math.Abs(model.Master - SoundSettings.DefaultMaster) < 1e-9 ? null : model.Master,
            Effects = Math.Abs(model.Effects - SoundSettings.DefaultEffects) < 1e-9 ? null : model.Effects,
            Ui = Math.Abs(model.Ui - SoundSettings.DefaultUi) < 1e-9 ? null : model.Ui,
            Music = Math.Abs(model.Music - SoundSettings.DefaultMusic) < 1e-9 ? null : model.Music,
            VacuumEngineGain = Math.Abs(model.VacuumEngineGain - SoundSettings.DefaultVacuumEngineGain) < 1e-9 ? null : model.VacuumEngineGain,
        };
    }

    private static IReadOnlyDictionary<string, HeadSettings>? ToModel(Dictionary<string, Dictionary<string, string>?>? dto)
    {
        if (dto is null || dto.Count == 0)
            return null;
        var heads = new Dictionary<string, HeadSettings>(StringComparer.Ordinal);
        foreach (var pair in dto)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null)
                continue;
            heads[pair.Key.Trim()] = HeadSettings.FromValues(pair.Value);
        }
        return heads.Count == 0 ? null : heads;
    }

    private static Dictionary<string, Dictionary<string, string>?>? ToDto(IReadOnlyDictionary<string, HeadSettings>? model)
    {
        if (model is null || model.Count == 0)
            return null;
        var heads = new Dictionary<string, Dictionary<string, string>?>(StringComparer.Ordinal);
        foreach (var pair in model)
            heads[pair.Key] = new Dictionary<string, string>(pair.Value.Values, StringComparer.Ordinal);
        return heads;
    }

    private static IReadOnlyDictionary<string, string>? ToUnknownKeys(Dictionary<string, JToken>? extra)
    {
        if (extra is null || extra.Count == 0)
            return null;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in extra)
            map[pair.Key] = pair.Value.ToString(Formatting.None);
        return map;
    }

    private static Dictionary<string, JToken>? ToUnknownDto(IReadOnlyDictionary<string, string>? raw)
    {
        if (raw is null || raw.Count == 0)
            return null;
        var map = new Dictionary<string, JToken>(StringComparer.Ordinal);
        foreach (var pair in raw)
        {
            try
            {
                map[pair.Key] = JToken.Parse(pair.Value);
            }
            catch (JsonException)
            {
                // A value that no longer parses (a hand-damaged file) is dropped rather than failing the save.
            }
        }
        return map.Count == 0 ? null : map;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover .tmp next to the real file is harmless; the next save overwrites it.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // Mutable DTOs, mapped to and from the init-only public models by hand. Deserialising straight
    // into init-only properties is not something to rely on across Newtonsoft versions, and
    // ContentRootSettingsStore already established this shape — keeping the wire format in a private
    // type also means the public model can change without silently orphaning saved files.
    private sealed class FileDto
    {
        public int SchemaVersion { get; set; } = GameSettingsFile.CurrentSchemaVersion;
        public GraphicsDto? Graphics { get; set; }
        public ControlsDto? Controls { get; set; }
        public UiDto? Ui { get; set; }
        public SoundDto? Sound { get; set; }
        public PhysicsDto? Physics { get; set; }
        public LandingDto? Landing { get; set; }
        public Dictionary<string, Dictionary<string, string>?>? Heads { get; set; }

        /// <summary>Every top-level key this build has no property for (plan 273): carried across a save as it was read.</summary>
        [JsonExtensionData]
        public Dictionary<string, JToken>? Unknown { get; set; }
    }

    private sealed class ControlsDto
    {
        /// <summary>Action id → key name. Null or empty when nothing is overridden.</summary>
        public Dictionary<string, string>? Bindings { get; set; }
    }

    private sealed class GraphicsDto
    {
        public int ResolutionWidth { get; set; }
        public int ResolutionHeight { get; set; }
        public int FullscreenMode { get; set; } = GraphicsSettings.DefaultFullscreenMode;
        public int QualityLevel { get; set; } = GraphicsSettings.DefaultQualityLevel;
        public int VSyncCount { get; set; } = GraphicsSettings.DefaultVSyncCount;
        /// <summary>Null when the file has no key (older files); see <see cref="ResolveShadowQuality"/>.</summary>
        public int? ShadowQuality { get; set; }

        /// <summary>Legacy on/off key, read for migration only and never written (null is ignored on save).</summary>
        public bool? Shadows { get; set; }
        public double ShadowDistanceMetres { get; set; } = GraphicsSettings.DefaultShadowDistanceMetres;
    }

    private sealed class UiDto
    {
        public string? OpenFlightToolId { get; set; }

        /// <summary>Null when the file has no key (the default scale).</summary>
        public double? UiScale { get; set; }
    }

    private sealed class PhysicsDto
    {
        /// <summary>Null when the file has no key (the default rate).</summary>
        public double? TickHighHz { get; set; }

        /// <summary>Null when the file has no key (the default rate).</summary>
        public double? TickLowHz { get; set; }
    }

    private sealed class LandingDto
    {
        /// <summary>Null when the file has no key (the default margin).</summary>
        public double? StopMarginMetres { get; set; }

        /// <summary>Null when the file has no key (the default reaction time).</summary>
        public double? ReactionSeconds { get; set; }
    }

    private sealed class SoundDto
    {
        public double? Master { get; set; }
        public double? Effects { get; set; }
        public double? Ui { get; set; }
        public double? Music { get; set; }
        public double? VacuumEngineGain { get; set; }
    }
}
