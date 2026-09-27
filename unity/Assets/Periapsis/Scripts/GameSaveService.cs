// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Periapsis.Sim.Save;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Manage save slots on disk under <c>%LOCALAPPDATA%/Periapsis/Saves/</c>,
    /// one subdirectory per slot holding <c>persistent.sfs</c> (world config text) and
    /// <c>meta.json</c> (display name, version, timestamp, vessel count, world mode).
    /// Reads and writes metadata; never parses persistent.sfs — that is the caller's
    /// responsibility (via <see cref="Periapsis.Sim.Save.FlightSave"/> and
    /// <see cref="Periapsis.Sim.World.World"/>).
    /// </summary>
    public static class GameSaveService
    {
        private static readonly JsonSerializerSettings JsonSettings = new()
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore,
        };

        private const string SavesDirectoryName = "Saves";
        private const string MetaFileName = "meta.json";
        private const string PersistentSaveFileName = "persistent.sfs";

        /// <summary>Fixed slug for the quicksave slot (F5). Never suffixed.</summary>
        private const string QuicksaveSlug = "quicksave";

        /// <summary>Display name shown in the load list for the quicksave slot.</summary>
        public const string QuicksaveDisplayName = "Quicksave";

        /// <summary>
        /// Root directory for save slots:
        /// <c>%LOCALAPPDATA%/Periapsis/Saves/</c> (e.g. <c>C:\Users\...\AppData\Local\Periapsis\Saves\</c>).
        /// Matches the cache root convention from <c>UnityCachePathProvider</c> — same product
        /// folder, no company segment. Created on demand by save operations.
        /// </summary>
        public static string SavesRoot
        {
            get
            {
                var baseDir = System.Environment.GetFolderPath(
                    System.Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(baseDir, "Periapsis", SavesDirectoryName);
            }
        }

        /// <summary>
        /// Slot description: display name, metadata, and paths to its files.
        /// Returned by <see cref="EnumerateSlots"/> or <see cref="TryGetSlot"/>.
        /// </summary>
        public sealed class SaveSlot
        {
            /// <summary>Display name (the unslugged name the player entered).</summary>
            public string DisplayName { get; internal set; }

            /// <summary>Directory slug (lowercased, alphanumerics and hyphens only).</summary>
            public string Slug { get; internal set; }

            /// <summary>Absolute path to the slot's directory.</summary>
            public string DirectoryPath { get; internal set; }

            /// <summary>Absolute path to persistent.sfs.</summary>
            public string PersistentSavePath { get; internal set; }

            /// <summary>Absolute path to meta.json.</summary>
            public string MetaPath { get; internal set; }

            /// <summary>Loaded metadata (display name, UT, timestamp, vessel count, mode).</summary>
            public GameSave Meta { get; internal set; }

            /// <summary>The world mode as a <see cref="Periapsis.UnityIntegration.WorldMode"/> enum value.</summary>
            public WorldMode WorldMode
            {
                get
                {
                    if (Meta?.WorldMode != null &&
                        System.Enum.TryParse<WorldMode>(Meta.WorldMode, true, out var mode))
                    {
                        return mode;
                    }
                    return WorldMode.Flight;
                }
            }
        }

        /// <summary>
        /// Enumerate all readable save slots, newest-first by meta.json write time.
        /// Slots with missing or corrupt meta.json are skipped (not thrown).
        /// </summary>
        public static IReadOnlyList<SaveSlot> EnumerateSlots()
        {
            var root = SavesRoot;
            if (!Directory.Exists(root))
            {
                Debug.LogWarning("[Periapsis.GameSaveService] EnumerateSlots: saves root does not exist: " + root);
                return Array.Empty<SaveSlot>();
            }

            var slots = new List<SaveSlot>();
            var directories = Directory.GetDirectories(root);
            Debug.Log("[Periapsis.GameSaveService] EnumerateSlots: found " + directories.Length + " subdirector(ies) under " + root);

            foreach (var slotDir in directories)
            {
                var slot = TryGetSlot(slotDir);
                if (slot != null)
                    slots.Add(slot);
                else
                    Debug.LogWarning("[Periapsis.GameSaveService] EnumerateSlots: TryGetSlot returned null for " + slotDir);
            }

            // Sort by write time, newest first.
            //
            // Two things here are deliberate rather than incidental. First, the timestamp is parsed
            // into a key ONCE per slot rather than inside the comparator: a comparator that returns
            // 0 whenever a parse fails is not a strict weak ordering, and List.Sort is entitled to
            // throw "IComparer.Compare() method returns inconsistent results" when transitivity
            // breaks. Sorting on precomputed keys is a total order whatever the input.
            //
            // Second, parsing is invariant-culture with RoundtripKind, matching how GameSave writes
            // the field with ToString("O"). Plain TryParse is culture-sensitive and drops the UTC
            // designator, so it yields a Kind=Local value and can fail outright under some cultures.
            // That matters more than it looks: Resume is defined as "the most recently written
            // slot", so a misordered list does not merely look wrong, it opens the wrong save.
            var keyed = new List<KeyValuePair<System.DateTime, SaveSlot>>(slots.Count);
            for (int i = 0; i < slots.Count; i++)
                keyed.Add(new KeyValuePair<System.DateTime, SaveSlot>(ParseWriteTime(slots[i]), slots[i]));

            keyed.Sort((a, b) => b.Key.CompareTo(a.Key));

            var ordered = new List<SaveSlot>(keyed.Count);
            for (int i = 0; i < keyed.Count; i++)
                ordered.Add(keyed[i].Value);

            return ordered;
        }

        /// <summary>
        /// Parse a slot's ISO 8601 write time into a sort key. A slot whose timestamp is missing or
        /// unparseable sorts oldest rather than being dropped — it is still a real save the player
        /// can pick from the list, it just cannot claim to be the newest.
        /// </summary>
        private static System.DateTime ParseWriteTime(SaveSlot slot)
        {
            var raw = slot?.Meta?.WriteTime;
            if (string.IsNullOrEmpty(raw))
                return System.DateTime.MinValue;

            System.DateTime parsed;
            if (System.DateTime.TryParse(
                    raw,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out parsed))
            {
                return parsed.ToUniversalTime();
            }

            Debug.LogWarning(
                "[Periapsis.GameSaveService] Unparseable write time '" + raw +
                "' in slot '" + (slot != null ? slot.Slug : "(null)") +
                "'; sorting it oldest.");
            return System.DateTime.MinValue;
        }

        /// <summary>
        /// Try to load a save slot from a directory. Returns null if the directory
        /// does not exist or meta.json is missing/unreadable.
        /// </summary>
        public static SaveSlot TryGetSlot(string slotDirectoryPath)
        {
            if (string.IsNullOrEmpty(slotDirectoryPath) || !Directory.Exists(slotDirectoryPath))
                return null;

            var metaPath = Path.Combine(slotDirectoryPath, MetaFileName);
            if (!File.Exists(metaPath))
            {
                Debug.LogWarning("[Periapsis.GameSaveService] TryGetSlot: no meta.json at " + metaPath);
                return null;
            }

            GameSave meta = null;
            try
            {
                var json = File.ReadAllText(metaPath);
                meta = JsonConvert.DeserializeObject<GameSave>(json, JsonSettings);
                if (meta == null)
                {
                    Debug.LogWarning("[Periapsis.GameSaveService] TryGetSlot: deserialized meta is null for " + metaPath);
                    return null;
                }
            }
            catch (JsonException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to parse meta.json: " + ex.Message);
                return null;
            }
            catch (IOException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to read meta.json: " + ex.Message);
                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Access denied to meta.json: " + ex.Message);
                return null;
            }

            if (meta == null)
                return null;

            // Version check: unknown newer version is refused
            if (meta.FormatVersion > GameSave.CurrentFormatVersion)
            {
                Debug.LogWarning(
                    "[Periapsis.GameSaveService] Save slot '" + meta.DisplayName +
                    "' uses format version " + meta.FormatVersion +
                    " but this engine supports version " + GameSave.CurrentFormatVersion +
                    ". Please upgrade your engine or use an older save.");
                return null;
            }

            var slug = Path.GetFileName(slotDirectoryPath);
            var persistentPath = Path.Combine(slotDirectoryPath, PersistentSaveFileName);

            return new SaveSlot
            {
                DisplayName = meta.DisplayName,
                Slug = slug,
                DirectoryPath = slotDirectoryPath,
                MetaPath = metaPath,
                PersistentSavePath = persistentPath,
                Meta = meta,
            };
        }

        /// <summary>
        /// Create a new save slot with the given display name. Slugifies the name
        /// (lowercase, non-alphanumerics to hyphens, collapse runs). If a collision
        /// occurs, appends a numeric suffix. Returns the created slot.
        /// </summary>
        public static SaveSlot CreateSlot(
            string displayName,
            double universalTime,
            int vesselCount,
            string worldMode)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = "Unnamed Save";

            var root = SavesRoot;
            Directory.CreateDirectory(root);

            var baseSlug = Slugify(displayName);

            // The quicksave slug is reserved for F5. A player-named slot that would collide
            // (e.g. displayName "Quicksave") gets suffixed so F5 never overwrites it.
            if (baseSlug == QuicksaveSlug)
                baseSlug = baseSlug + "-player";

            var slug = baseSlug;
            var slotDir = Path.Combine(root, slug);

            // Handle collisions
            var attempt = 1;
            while (Directory.Exists(slotDir))
            {
                slug = baseSlug + "-" + attempt;
                slotDir = Path.Combine(root, slug);
                attempt++;
            }

            Directory.CreateDirectory(slotDir);

            var metaPath = Path.Combine(slotDir, MetaFileName);
            var persistentPath = Path.Combine(slotDir, PersistentSaveFileName);

            var meta = new GameSave(displayName, universalTime, vesselCount, worldMode);
            WriteMetaFile(metaPath, meta);

            return new SaveSlot
            {
                DisplayName = meta.DisplayName,
                Slug = slug,
                DirectoryPath = slotDir,
                MetaPath = metaPath,
                PersistentSavePath = persistentPath,
                Meta = meta,
            };
        }

        /// <summary>
        /// Write the persistent.sfs config-text content to a slot.
        /// Creates the parent directory if needed.
        /// </summary>
        public static void WritePersistentSave(SaveSlot slot, string configText)
        {
            if (slot == null)
                throw new ArgumentNullException(nameof(slot));
            if (string.IsNullOrEmpty(slot.DirectoryPath))
                throw new InvalidOperationException("Slot has no directory path.");

            Directory.CreateDirectory(slot.DirectoryPath);
            File.WriteAllText(slot.PersistentSavePath, configText);
        }

        /// <summary>
        /// Read the persistent.sfs config-text content from a slot.
        /// Returns null if the file does not exist.
        /// </summary>
        public static string ReadPersistentSave(SaveSlot slot)
        {
            if (slot == null)
                throw new ArgumentNullException(nameof(slot));
            if (!File.Exists(slot.PersistentSavePath))
                return null;

            try
            {
                return File.ReadAllText(slot.PersistentSavePath);
            }
            catch (IOException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to read persistent.sfs: " + ex.Message);
                return null;
            }
        }

        /// <summary>Flight camera pose saved beside a slot's persistent save (051).</summary>
        public struct CameraState
        {
            public double OrbitMetres;
            public float Pitch;
            public float Yaw;
        }

        private const string CameraFileName = "camera.cfg";

        /// <summary>
        /// Write the flight camera pose next to the slot's persistent save. Presentation state, so it
        /// lives here and not in the sim's save text (ADR-002).
        /// </summary>
        public static void WriteCameraState(SaveSlot slot, CameraState state)
        {
            if (slot == null || string.IsNullOrEmpty(slot.DirectoryPath))
                return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Directory.CreateDirectory(slot.DirectoryPath);
            File.WriteAllText(Path.Combine(slot.DirectoryPath, CameraFileName),
                "orbitMetres = " + state.OrbitMetres.ToString("R", inv) + "\n" +
                "pitch = " + state.Pitch.ToString("R", inv) + "\n" +
                "yaw = " + state.Yaw.ToString("R", inv) + "\n");
        }

        /// <summary>The slot's saved camera pose, or null when none was saved (older saves) or it is unreadable.</summary>
        public static CameraState? ReadCameraState(SaveSlot slot)
        {
            if (slot == null || string.IsNullOrEmpty(slot.DirectoryPath))
                return null;
            var path = Path.Combine(slot.DirectoryPath, CameraFileName);
            if (!File.Exists(path))
                return null;
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var line in File.ReadAllLines(path))
                {
                    var eq = line.IndexOf('=');
                    if (eq > 0)
                        values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (values.TryGetValue("orbitMetres", out var o) && double.TryParse(o, System.Globalization.NumberStyles.Float, inv, out var orbit) && orbit > 0
                    && values.TryGetValue("pitch", out var p) && float.TryParse(p, System.Globalization.NumberStyles.Float, inv, out var pitch)
                    && values.TryGetValue("yaw", out var y) && float.TryParse(y, System.Globalization.NumberStyles.Float, inv, out var yaw))
                    return new CameraState { OrbitMetres = orbit, Pitch = pitch, Yaw = yaw };
            }
            catch (IOException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to read camera state: " + ex.Message);
            }
            return null;
        }

        /// <summary>
        /// Update a slot's metadata (e.g. when saving in-flight).
        /// Writes the updated meta.json to disk.
        /// </summary>
        public static void UpdateSlotMetadata(SaveSlot slot, GameSave meta)
        {
            if (slot == null)
                throw new ArgumentNullException(nameof(slot));
            if (meta == null)
                throw new ArgumentNullException(nameof(meta));

            slot.Meta = meta;
            WriteMetaFile(slot.MetaPath, meta);
        }

        /// <summary>
        /// Shared save routine used by both the Esc-menu Save button and the F5 quicksave.
        /// Prepares the world, writes persistent.sfs, camera state and updated metadata to the
        /// given slot. Returns null on success, or a human-readable reason on failure.
        /// Does not touch <c>WorldState.ActiveSaveSlot</c> — callers decide that.
        /// </summary>
        public static string SaveToSlot(SaveSlot slot, DemoFreePlayHost host)
        {
            if (slot == null) return "No save slot.";
            if (host == null) return "No flight host.";

            var session = host.Session;
            if (session == null) return "Session not available.";

            var world = session.World;
            if (world == null) return "World not available.";

            try
            {
                session.PrepareWorldForSave();
                var saveText = world.ToFlightSaveText();
                WritePersistentSave(slot, saveText);

                var solarCam = host.GetComponent<SolarSystemCamera>();
                if (solarCam != null)
                {
                    WriteCameraState(slot, new CameraState
                    {
                        OrbitMetres = solarCam.orbitMetres,
                        Pitch = solarCam.pitch,
                        Yaw = solarCam.yaw,
                    });
                }

                var meta = new GameSave(
                    slot.DisplayName,
                    world.UniversalTime,
                    world.Vessels.Count,
                    WorldState.CurrentMode.ToString());
                UpdateSlotMetadata(slot, meta);

                return null;
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
                return ex.Message;
            }
        }

        /// <summary>
        /// Return the fixed quicksave slot, creating it if it does not yet exist on disk.
        /// The slug is always <c>quicksave</c> — never suffixed — so F5 always overwrites the
        /// same directory. Does not set <c>WorldState.ActiveSaveSlot</c>.
        /// </summary>
        public static SaveSlot GetOrCreateQuicksaveSlot(double universalTime, int vesselCount, string worldMode)
        {
            var slotDir = Path.Combine(SavesRoot, QuicksaveSlug);
            var existing = TryGetSlot(slotDir);
            if (existing != null)
                return existing;

            Directory.CreateDirectory(SavesRoot);
            Directory.CreateDirectory(slotDir);

            var metaPath = Path.Combine(slotDir, MetaFileName);
            var meta = new GameSave(QuicksaveDisplayName, universalTime, vesselCount, worldMode);
            WriteMetaFile(metaPath, meta);

            return new SaveSlot
            {
                DisplayName = QuicksaveDisplayName,
                Slug = QuicksaveSlug,
                DirectoryPath = slotDir,
                MetaPath = metaPath,
                PersistentSavePath = Path.Combine(slotDir, PersistentSaveFileName),
                Meta = meta,
            };
        }

        /// <summary>
        /// Return the quicksave slot if it exists on disk, otherwise null.
        /// Used by F9 to decide between "No quicksave yet" and loading.
        /// </summary>
        public static SaveSlot TryGetQuicksaveSlot()
        {
            var slotDir = Path.Combine(SavesRoot, QuicksaveSlug);
            return TryGetSlot(slotDir);
        }

        /// <summary>
        /// Slugify a display name: lowercase, non-alphanumerics become hyphens,
        /// collapse multiple hyphens into one, trim hyphens from ends.
        /// </summary>
        private static string Slugify(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "unnamed";

            // Lowercase and replace non-alphanumeric with hyphen
            var slug = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "-");

            // Collapse multiple hyphens
            slug = Regex.Replace(slug, @"-+", "-");

            // Trim hyphens from ends
            slug = slug.Trim('-');

            // Fallback if result is empty
            if (string.IsNullOrEmpty(slug))
                slug = "unnamed";

            return slug;
        }

        /// <summary>Write metadata to meta.json.</summary>
        private static void WriteMetaFile(string metaPath, GameSave meta)
        {
            var dir = Path.GetDirectoryName(metaPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            try
            {
                var json = JsonConvert.SerializeObject(meta, JsonSettings);
                File.WriteAllText(metaPath, json);
            }
            catch (IOException ex)
            {
                Debug.LogWarning("[Periapsis.GameSaveService] Failed to write meta.json: " + ex.Message);
                throw;
            }
        }
    }
}
