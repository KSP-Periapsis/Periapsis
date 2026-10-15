// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;
using Periapsis.Data.Cache;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
// System.Diagnostics is needed for Stopwatch, which collides with UnityEngine.Debug.
// Alias rather than dropping the using: every Debug call in this file is a Unity log.
using Debug = UnityEngine.Debug;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads textures incrementally across frames using batched background tasks.
    /// No reliance on ContentRootService lifecycle quirks — just reads the config file directly.
    /// </summary>
    public class LoadingSceneManager : MonoBehaviour
    {
        private Image _progressBarFill;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _percentText;
        private TextMeshProUGUI _runMessageText;
        private float _lastPercent = -1f;
        private string _lastStatus = null;

        private int _textureCount;
        private bool _started;

        /// <summary>
        /// Max number of tasks to maintain in flight during parallel phases.
        /// Defaults from Environment.ProcessorCount, clamped to reasonable range.
        /// </summary>
        private int _maxInFlightDegree = -1;

        /// <summary>
        /// Tracks the overall progress bar position (0 to 1) across all phases.
        /// </summary>
        private float _currentProgress = 0f;

        /// <summary>
        /// Defines the phases and their weights in the overall progress bar.
        /// Each phase reports 0-1 completion within its allocated bar segment.
        /// </summary>
        private List<PhaseInfo> _phases;

        /// <summary>
        /// The index of the currently active phase, for mapping phase-local progress to bar position.
        /// </summary>
        private int _currentPhaseIndex = 0;

        /// <summary>
        /// Measured duration (milliseconds) for each phase, collected during this run.
        /// Used to compute next run's weights via PlayerPrefs.
        /// </summary>
        private List<long> _phaseMeasuredMilliseconds;

        #region MonoBehaviour lifecycle

        void Start()
        {
            BuildProgressUI();

            // Read install root directly from ContentRootService singleton.
            // It should exist (created by SceneBuilder for LoadingScene).
            var svc = ContentRootService.Instance;

            // Defensive: the service resolves its roots in Awake(), which Unity runs before any
            // Start(), so they should already be populated. Ask anyway — the call is idempotent,
            // and routing to PathPicker for a configured install is a much worse failure than a
            // redundant check.
            if (svc != null)
                svc.EnsureInitialized();

            // Plan 272: the routing decision (no valid install goes to the picker) is shared with the Godot head.
            if (svc == null || string.IsNullOrEmpty(svc.Roots?.InstallRoot)
                || Periapsis.Data.Content.BootRouting.Decide(svc.Roots.InstallRoot, Periapsis.Data.Content.BootEntry.None)
                    == Periapsis.Data.Content.BootDestination.PathPicker)
            {
                // No install path — route to PathPicker for setup.
                Debug.LogWarning("[Loading] No install root configured — loading PathPicker first.");
                SceneManager.LoadScene("PathPicker");
                return;
            }

            Debug.Log($"[Loading] Using install path: {svc.Roots.InstallRoot}");
            RunPipeline(svc.Roots.InstallRoot);
        }

        private void RunPipeline(string installRoot)
        {
            if (_started) return;
            _started = true;

            // Clamp max-in-flight degree to reasonable range (2 to processor count).
            _maxInFlightDegree = Mathf.Max(2, Mathf.Min(Environment.ProcessorCount, 32));
            Debug.Log($"[Loading] Parallel degree: {_maxInFlightDegree} (ProcessorCount={Environment.ProcessorCount})");

            // Initialize the phase model: each phase with its weight on the bar.
            // Weights must sum to 1.0; each phase reports 0-1 completion within its segment.
            // Try to load measured weights from the previous run's PlayerPrefs; fall back to static defaults.
            _phases = LoadPhaseWeights();
            _currentPhaseIndex = 0;

            // Initialize storage for measured durations this run (will be saved at the end).
            _phaseMeasuredMilliseconds = new List<long>(_phases.Count);
            for (int i = 0; i < _phases.Count; i++)
            {
                _phaseMeasuredMilliseconds.Add(0);
            }

            UpdatePhaseProgress(0f, "Preparing…");

            StartBiomeTicker(installRoot);

            // Ensure the catalogue is built exactly once (EnsureCatalog is a no-op if already loaded).
            var contentService = ContentRootService.Instance;
            if (contentService?.Roots?.InstallRoot != null)
                BodyTextureLoader.EnsureCatalog(contentService.Roots.InstallRoot);

            // Plan 216: build or find the original part-shader bundle in the background; parts need it from the
            // construction phase on (EnsureLoaded there).
            if (contentService?.CacheManager != null)
                PartShaderLibrary.Prepare(installRoot, contentService.CacheManager.GetCacheRootPath());

            // Create PartRegistry early, mark DontDestroyOnLoad, set GameData path
            var registry = CreatePartRegistry(installRoot);

            // Compute fingerprint and classify the run
            var fingerprint = ComputeAndClassifyRun(contentService?.Roots?.InstallRoot);

            // Set the run message once, before the long phases begin
            SetRunMessage(fingerprint.classification);

            var textureNames = CollectTextureNames();
            _textureCount = textureNames.Count;
            Debug.Log($"[Loading] Found {_textureCount} textures to decode.");

            // Launch index build phase, which chains to decode
            StartCoroutine(RunIndexPhase(fingerprint, textureNames, registry));
        }

        #region Biome ticker (plan 211)

        /// <summary>Name of the ticker's text GameObject, for reading it live from Unity_RunCommand.</summary>
        public const string BiomeTickerObjectName = "BiomeTickerText";

        private TextMeshProUGUI _biomeTickerText;

        // Latest line any thread has set; the coroutine shows it on the main thread. Intermediate values written
        // faster than a frame are skipped on screen but still land in the history.
        private volatile string _biomeTickerLatest = "";

        private static readonly List<string> _biomeTickerHistory = new List<string>();
        private static readonly object _biomeTickerHistoryGate = new object();

        /// <summary>
        /// Every line set on the ticker (shown or not), oldest first, kept after the scene is left (capped at
        /// 2000). A snapshot copy; safe from any thread.
        /// </summary>
        public static string[] BiomeTickerHistory
        {
            get { lock (_biomeTickerHistoryGate) return _biomeTickerHistory.ToArray(); }
        }

        /// <summary>The line the ticker currently shows ("" when idle), or null before it exists. Main thread.</summary>
        public string BiomeTickerCurrentText => _biomeTickerText != null ? _biomeTickerText.text : null;

        /// <summary>Set the ticker line from any thread. Touches no Unity API.</summary>
        private void SetTicker(string line)
        {
            _biomeTickerLatest = line;
            lock (_biomeTickerHistoryGate)
            {
                if (_biomeTickerHistory.Count < 2000)
                    _biomeTickerHistory.Add(line);
            }
        }

        /// <summary>
        /// Builds the biome catalogue on a background task, setting the ticker to each biome as its map binds.
        /// The task touches no Unity API (Debug.Log aside); the display coroutine runs on the main thread.
        /// </summary>
        private void StartBiomeTicker(string installRoot)
        {
            lock (_biomeTickerHistoryGate) _biomeTickerHistory.Clear();
            if (_biomeTickerText == null || string.IsNullOrEmpty(installRoot))
                return;

            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Periapsis.Data.Localization.LocalizationDictionary dictionary = null;
                    try
                    {
                        var path = System.IO.Path.Combine(installRoot, "GameData", "Squad", "Localization", "dictionary.cfg");
                        if (System.IO.File.Exists(path))
                            dictionary = Periapsis.Data.Localization.LocalizationDictionary.Load(System.IO.File.ReadAllText(path));
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[Loading] Biome ticker: localization not loaded: {ex.Message}");
                    }

                    BodyHeightMapLoader.EnsureCatalog(installRoot, (bodyName, map) =>
                    {
                        foreach (var attribute in map.Attributes)
                        {
                            var display = dictionary?.Lookup("en-us", attribute.DisplayKey);
                            var text = string.IsNullOrWhiteSpace(display) ? attribute.Name : display;
                            SetTicker($"Charting biomes: {bodyName} — {text}");
                        }
                    });
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Biome ticker background build failed: {ex.Message}");
                }
            });

            StartCoroutine(RunBiomeTicker());
        }

        /// <summary>Shows the latest line each frame. Never waits on anything; ends with the scene.</summary>
        private IEnumerator RunBiomeTicker()
        {
            while (true)
            {
                var latest = _biomeTickerLatest;
                if (latest != _biomeTickerText.text)
                    _biomeTickerText.text = latest;
                yield return null;
            }
        }

        #endregion

        /// <summary>
        /// Creates and initializes a PartRegistry for the session.
        /// Marks it DontDestroyOnLoad and sets the GameData path.
        /// Returns the registry, or null if initialization fails.
        /// </summary>
        private PartRegistry CreatePartRegistry(string installRoot)
        {
            if (string.IsNullOrEmpty(installRoot))
                return null;

            var registry = new GameObject("PartRegistry").AddComponent<PartRegistry>();
            DontDestroyOnLoad(registry.gameObject);
            var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
            registry.SetGameDataPath(gameDataPath);
            Debug.Log($"[Loading] PartRegistry created and configured with GameData path: {gameDataPath}");
            return registry;
        }

        /// <summary>
        /// Computes install fingerprint and classifies the run.
        /// Returns both the fingerprint and classification for player messaging.
        /// </summary>
        private (InstallFingerprint current, RunStatus classification) ComputeAndClassifyRun(string installRoot)
        {
            if (string.IsNullOrEmpty(installRoot))
                return (null, null);

            var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
            var currentFingerprint = InstallFingerprint.ComputeFingerprint(gameDataPath);
            Debug.Log($"[Loading] Fingerprint computed: hash={currentFingerprint.Hash.Substring(0, 8)}..., " +
                      $"fileCount={currentFingerprint.FileCount}, status={currentFingerprint.Status}");

            // Load stored fingerprint
            var cacheManager = ContentRootService.Instance?.CacheManager;
            InstallFingerprint storedFingerprint = null;
            if (cacheManager != null)
            {
                try
                {
                    var fingerprintPath = cacheManager.GetCacheRootPath();
                    var layout = new CacheLayout(new UnityCachePathProvider());
                    var storedPath = layout.GetFingerprintPath();
                    storedFingerprint = InstallFingerprint.LoadFromFile(storedPath);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Failed to load stored fingerprint: {ex.Message}");
                }
            }

            var classification = currentFingerprint.ClassifyRun(storedFingerprint);
            Debug.Log($"[Loading] Run classification: {classification.Classification}, " +
                      $"filesAdded={classification.FilesAdded}, filesRemoved={classification.FilesRemoved}");

            return (currentFingerprint, classification);
        }

        #endregion

        #region Index phase — parallel config index build

        /// <summary>
        /// Build or load the persistent part config index.
        /// On matching fingerprint, deserialize from disk (zero parses).
        /// On mismatch or Indeterminate, build in memory (will not persist).
        /// Chains to decoding phase when done.
        /// </summary>
        private IEnumerator RunIndexPhase((InstallFingerprint current, RunStatus classification) fingerprintInfo, List<string> textureNames, PartRegistry registry)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var cacheManager = ContentRootService.Instance?.CacheManager;
            var installRoot = ContentRootService.Instance?.Roots?.InstallRoot;
            var gameDataPath = installRoot != null ? System.IO.Path.Combine(installRoot, "GameData") : null;

            _currentPhaseIndex = 1; // Index phase

            PartConfigIndex index = null;
            int parseCount = 0;

            // Try to load from cache if fingerprint matches
            if (fingerprintInfo.classification?.Classification == RunClassification.Warm &&
                fingerprintInfo.current != null && cacheManager != null)
            {
                try
                {
                    UpdatePhaseProgressWithinPhase("Loading index…", 0, 1);
                    var layout = new CacheLayout(new UnityCachePathProvider());
                    var indexPath = layout.GetPartConfigIndexPath(fingerprintInfo.current.Hash);
                    index = PartConfigIndex.LoadFromFile(indexPath, fingerprintInfo.current.Hash);
                    if (index != null)
                    {
                        parseCount = 0; // Zero parses on warm load
                        UpdatePhaseProgressWithinPhase("Loading index…", 1, 1);
                        Debug.Log($"[Loading] Index loaded from cache: 0 parses, {index.KeySet.Count} parts found");
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Failed to load cached index: {ex.Message}");
                    index = null;
                }
            }

            // Build index if not loaded from cache
            if (index == null && gameDataPath != null)
            {
                UpdatePhaseProgressWithinPhase("Building index…", 0, 1);

                // Collect .cfg files
                var cfgFiles = new List<string>();
                try
                {
                    cfgFiles.AddRange(System.IO.Directory.EnumerateFiles(gameDataPath, "*.cfg", System.IO.SearchOption.AllDirectories));
                }
                catch
                {
                    // If enumeration fails, skip index building
                }

                if (cfgFiles.Count > 0)
                {
                    // Build index using parallel scheduler
                    index = new PartConfigIndex();
                    var completedCount = 0;

                    yield return RunParallelPhase(
                        cfgFiles,
                        cfgPath => index.ParseFileAsync(cfgPath),
                        (completed, total) =>
                        {
                            completedCount = completed;
                            UpdatePhaseProgressWithinPhase($"Building index… ({completed}/{total})", completed, total);
                        },
                        onFaulted: ex =>
                        {
                            Debug.LogWarning($"[Loading] Index parse task failed: {ex?.InnerException?.Message}");
                        }
                    );

                    parseCount = cfgFiles.Count;
                    UpdatePhaseProgressWithinPhase("Building index…", 1, 1);
                }
                else
                {
                    index = new PartConfigIndex();
                    UpdatePhaseProgressWithinPhase("Building index…", 1, 1);
                }

                // Persist index only if the run is not Indeterminate
                if (fingerprintInfo.classification?.Classification != RunClassification.Indeterminate &&
                    fingerprintInfo.current != null && cacheManager != null)
                {
                    try
                    {
                        var layout = new CacheLayout(new UnityCachePathProvider());
                        var indexPath = layout.GetPartConfigIndexPath(fingerprintInfo.current.Hash);
                        index.SaveToFile(indexPath, fingerprintInfo.current.Hash);
                        Debug.Log($"[Loading] Index persisted: {indexPath}");
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[Loading] Failed to persist index: {ex.Message}");
                    }
                }
            }

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Index phase complete: {parseCount} parses, {index?.KeySet.Count ?? 0} parts in {elapsed} ms");

            // Record measured duration for weight calculation on next run
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = elapsed;

            // Hand index to PartLoader
            if (index != null)
            {
                PartLoader.SetCachedIndex(index);
            }

            // Chain to decoding phase
            if (_textureCount == 0)
            {
                Debug.LogWarning("[Loading] No textures found — skipping decode.");
                yield return ApplyPhase(fingerprintInfo, registry);
            }
            else
            {
                yield return RunDecodingPhase(textureNames, fingerprintInfo, registry);
            }
        }

        #endregion

        #region Decoding phase — rolling scheduler

        private IEnumerator RunDecodingPhase(List<string> textureNames, (InstallFingerprint current, RunStatus classification) fingerprintInfo, PartRegistry registry)
        {
            var stopwatch = Stopwatch.StartNew();
            var cacheManager = ContentRootService.Instance?.CacheManager;
            BodyTextureLoader.ResetCacheStats();

            _currentPhaseIndex = 2; // Decoding phase
            var completedCount = 0;
            var faultedCount = 0;

            // Use the generic parallel scheduler for texture decoding
            yield return RunParallelPhase(
                textureNames,
                textureName => BodyTextureLoader.PreheatTextureAsync(textureName, cacheManager),
                (completed, total) =>
                {
                    completedCount = completed;
                    var remaining = total - completed;
                    UpdatePhaseProgressWithinPhase($"Decoding textures… ({remaining} remaining)", completed, total);
                },
                onFaulted: ex =>
                {
                    faultedCount++;
                    Debug.LogWarning($"[Loading] Decode task failed: {ex?.InnerException?.Message}");
                }
            );

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            var cacheHits = BodyTextureLoader.GetCacheHits();
            var cacheTotal = BodyTextureLoader.GetCacheTotal();
            Debug.Log($"[Loading] Decode complete: {completedCount} succeeded, {faultedCount} failed, " +
                      $"{cacheHits}/{cacheTotal} cache hits in {elapsed} ms");

            // Record measured duration for weight calculation on next run
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = elapsed;

            // Flush the manifest after all registrations
            if (cacheManager != null)
                cacheManager.FlushManifest();

            yield return ApplyPhase(fingerprintInfo, registry);
        }

        #endregion

        #region Apply phase — main thread

        private IEnumerator ApplyPhase((InstallFingerprint current, RunStatus classification) fingerprintInfo, PartRegistry registry)
        {
            var stopwatch = Stopwatch.StartNew();

            // Apply phase: main thread work on preheated textures
            _currentPhaseIndex = 3; // Applying phase
            UpdatePhaseProgressWithinPhase("Applying textures…", 0, 1);
            BodyTextureLoader.ApplyPreheatedTextures();
            UpdatePhaseProgressWithinPhase("Applying textures…", 1, 1);
            yield return null; // Let frame render

            stopwatch.Stop();
            var applyElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Apply phase complete in {applyElapsed} ms");

            // Record Apply phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = applyElapsed;

            // Part warming phase: pre-warm mesh/texture caches on worker threads
            stopwatch.Restart();
            _currentPhaseIndex = 4; // Warming phase
            yield return RunPartWarmingPhase(registry);
            stopwatch.Stop();
            var warmingElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Part warming phase complete in {warmingElapsed} ms");

            // Record Warming phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = warmingElapsed;

            // Part construction phase: build templates on main thread
            stopwatch.Restart();
            _currentPhaseIndex = 5; // Constructing phase

            // Plan 216: part materials bind the original shaders, so the bundle must be loaded before the first part.
            UpdatePhaseProgressWithinPhase("Preparing part shaders…", 0, 1);
            yield return PartShaderLibrary.LoadAsync();
            yield return RunPartConstructionPhase(registry);
            stopwatch.Stop();
            var constructionElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Part construction phase complete in {constructionElapsed} ms");

            // Record Construction phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = constructionElapsed;

            // Facility prewarm phase: build the hub site's inert structure templates on the main
            // thread under a frame budget, so SpaceCenter entry attaches them instead of
            // extracting them progressively (037 fold-in; plan 030's "loading is the slow place").
            stopwatch.Restart();
            _currentPhaseIndex = 6; // Facilities phase
            yield return RunFacilityPrewarmPhase();
            stopwatch.Stop();
            var facilitiesElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Facility prewarm phase complete in {facilitiesElapsed} ms");

            // Record Facilities phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = facilitiesElapsed;

            // Preview pre-render phase: render all previews at the shared size
            stopwatch.Restart();
            _currentPhaseIndex = 7; // Previews phase
            yield return RunPreviewPreRenderPhase(registry);
            stopwatch.Stop();
            var previewElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Preview pre-render phase complete in {previewElapsed} ms");

            // Record Preview phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = previewElapsed;

            // Navball phase: parse the .mu file
            stopwatch.Restart();
            _currentPhaseIndex = 8; // Navball phase
            UpdatePhaseProgressWithinPhase("Loading navball…", 0, 1);
            // Yield once so this status line actually paints: EnsureLoaded parses the .mu
            // synchronously and would otherwise block through the very frame meant to show it.
            yield return null;
            var installRoot = ContentRootService.Instance?.Roots?.InstallRoot;
            NavballAssets.EnsureLoaded(installRoot);
            UpdatePhaseProgressWithinPhase("Loading navball…", 1, 1);
            stopwatch.Stop();
            var navballElapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Navball phase complete in {navballElapsed} ms");

            // Record Navball phase measurement
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = navballElapsed;

            // Final phase: handoff to WorldScene
            _currentPhaseIndex = 9; // Finishing phase
            stopwatch.Restart();
            UpdatePhaseProgressWithinPhase("Launching…", 0, 1);
            yield return null;

            // Save fingerprint only if the run was classified (not Indeterminate)
            if (fingerprintInfo.classification?.Classification != RunClassification.Indeterminate &&
                fingerprintInfo.current != null)
            {
                try
                {
                    var cacheManager = ContentRootService.Instance?.CacheManager;
                    if (cacheManager != null)
                    {
                        var layout = new CacheLayout(new UnityCachePathProvider());
                        var fingerprintPath = layout.GetFingerprintPath();
                        fingerprintInfo.current.SaveToFile(fingerprintPath);
                        Debug.Log($"[Loading] Fingerprint saved: {fingerprintPath}");
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Failed to save fingerprint: {ex.Message}");
                }
            }

            stopwatch.Stop();
            var finishingElapsed = stopwatch.ElapsedMilliseconds;

            // Record Finishing phase measurement and save weights for next run
            if (_currentPhaseIndex < _phaseMeasuredMilliseconds.Count)
                _phaseMeasuredMilliseconds[_currentPhaseIndex] = finishingElapsed;

            // Save measured phase weights to PlayerPrefs for next run
            SavePhaseWeights(_phaseMeasuredMilliseconds);

            UpdatePhaseProgressWithinPhase("Launching…", 1, 1);

            // Plan 043: `-craft <path> [-site pad|runway]` goes straight to that flight and skips
            // the menu. Checked here, at the end of loading, because the content roots and caches
            // the craft needs are only ready now. Returns false when no such argument was given,
            // or when the craft could not be found — either way the normal menu still comes up.
            if (BootArguments.TryLaunchFromCommandLine())
                yield break;

            SceneManager.LoadScene("StartMenu");
        }

        #endregion

        #region Part warming phase — worker threads for mesh/texture blob caching

        /// <summary>
        /// Pre-warm mesh and texture caches for all parts on worker threads.
        /// Per part: resolve model path from index, ensure mesh and texture blobs exist on disk.
        /// Nothing on these threads may touch UnityEngine types, including Debug.Log.
        /// </summary>
        private IEnumerator RunPartWarmingPhase(PartRegistry registry)
        {
            var stopwatch = Stopwatch.StartNew();
            var cacheManager = ContentRootService.Instance?.CacheManager;
            var index = PartLoader.GetCachedIndex();

            _currentPhaseIndex = 4; // Warming phase
            UpdatePhaseProgressWithinPhase("Warming part caches…", 0, 1);

            if (registry == null || index == null || cacheManager == null)
            {
                Debug.LogWarning("[Loading] Registry, index, or cache manager not available — skipping part warming");
                UpdatePhaseProgressWithinPhase("Warming part caches…", 1, 1);
                yield break;
            }

            var partNames = new List<string>(index.KeySet);
            var completedCount = 0;
            var faultedCount = 0;
            var failedParts = new List<string>();

            // Use the generic parallel scheduler for warming work
            yield return RunParallelPhase(
                partNames,
                partName =>
                {
                    return System.Threading.Tasks.Task.Run(() =>
                    {
                        try
                        {
                            SetTicker($"Loading part: {partName}");
                            PartLoader.WarmPartCaches(partName, registry.GameDataPath, cacheManager);
                        }
                        catch (System.Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Loading] Part warming failed for {partName}: {ex.Message}");
                            lock (failedParts)
                            {
                                failedParts.Add(partName);
                            }
                        }
                    });
                },
                (completed, total) =>
                {
                    completedCount = completed;
                    var remaining = total - completed;
                    UpdatePhaseProgressWithinPhase($"Warming part caches… ({remaining} remaining)", completed, total);
                },
                onFaulted: ex =>
                {
                    faultedCount++;
                }
            );

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Part warming complete: {completedCount} succeeded, {failedParts.Count} failed in {elapsed} ms");
            if (failedParts.Count > 0)
                Debug.LogWarning($"[Loading] Failed parts: {string.Join(", ", failedParts)}");

            // No manifest flush here — warming phase does not register any meshes.
            // Manifest is flushed after construction phase when actual mesh blobs are written.

            UpdatePhaseProgressWithinPhase("Warming part caches…", 1, 1);
        }

        #endregion

        #region Part construction phase — main thread with per-frame millisecond budget

        /// <summary>
        /// Construct all part templates on the main thread with a per-frame millisecond budget.
        /// Calls PartLoader.LoadPart for each part, accumulating templates in PartRegistry.
        /// Per-part failures do not abort the phase; they are logged and skipped.
        /// </summary>
        private IEnumerator RunPartConstructionPhase(PartRegistry registry)
        {
            var stopwatch = Stopwatch.StartNew();
            var index = PartLoader.GetCachedIndex();
            const float MillisecondsPerFrame = 5f; // Budget per frame

            _currentPhaseIndex = 5; // Constructing phase

            if (registry == null || index == null)
            {
                Debug.LogWarning("[Loading] Registry or index not available — skipping part construction");
                UpdatePhaseProgressWithinPhase("Constructing parts…", 0, 1);
                UpdatePhaseProgressWithinPhase("Constructing parts…", 1, 1);
                yield break;
            }

            var partNames = new List<string>(index.KeySet);
            var completedCount = 0;
            var failedParts = new List<string>();
            var frameStopwatch = Stopwatch.StartNew();

            foreach (var partName in partNames)
            {
                // Check per-frame budget
                if (frameStopwatch.ElapsedMilliseconds > MillisecondsPerFrame)
                {
                    frameStopwatch.Restart();
                    yield return null; // Let the frame render
                }

                try
                {
                    SetTicker($"Loading part: {partName}");
                    // Try to get prewarmed model to skip re-parsing
                    var prewarmedModel = PartLoader.TakePrewarmedModel(partName);
                    var instance = PartLoader.LoadPart(partName, registry.GameDataPath, prewarmedModel);
                    if (instance != null)
                    {
                        // Keep the template inactive
                        instance.GameObject.SetActive(false);
                        registry.StoreTemplate(partName, instance);
                        completedCount++;
                    }
                    else
                    {
                        failedParts.Add(partName);
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Part construction failed for {partName}: {ex.Message}");
                    failedParts.Add(partName);
                }

                UpdatePhaseProgressWithinPhase($"Constructing parts… ({completedCount}/{partNames.Count})", completedCount, partNames.Count);
            }

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Part construction complete: {completedCount}/{partNames.Count} succeeded in {elapsed} ms");
            if (failedParts.Count > 0)
                Debug.LogWarning($"[Loading] Failed parts: {string.Join(", ", failedParts)}");

            // Clear prewarmed models to free memory
            PartLoader.ClearPrewarmedModels();

            // Flush the manifest after all mesh blobs are written to cache
            var cacheManager = ContentRootService.Instance?.CacheManager;
            if (cacheManager != null)
                cacheManager.FlushManifest();

            UpdatePhaseProgressWithinPhase("Constructing parts…", partNames.Count, partNames.Count);
        }

        #endregion

        #region Facility prewarm phase — inert templates for the hub site (plan 037)

        /// <summary>
        /// Pre-build every structure unit the hub site will attach at Space Center entry — the
        /// tier-3 facilities and all connector pieces — as INERT (inactive) GameObject templates
        /// under a DontDestroyOnLoad holder. Hub entry then attaches instantiated copies of these via
        /// SpaceCenterController.TryBuildFromTemplate instead of extracting them from
        /// sharedassets9.assets progressively. This is the prewarm half of 036d's progressive-build
        /// design ("if the hub is entered without a prewarm … the site builds progressively"), and
        /// mirrors the parts warming/construction phases above.
        ///
        /// Main-thread only under a per-frame millisecond budget: FacilityDataLoader's SerializedFile
        /// is a single shared handle, so extraction is deliberately not parallelised (the parts
        /// warming phase has per-file workers; sharedassets9 does not). Textures go through
        /// FacilityTextureLoader's worker preheat → main-thread apply exactly like the hub does,
        /// so the blob cache makes this a no-op on subsequent runs.
        ///
        /// Tier coupling: the templates are built for tier 3, matching SpaceCenterController's
        /// serialized <c>facilityTier</c> default (SceneBuilder bakes the C# initializer into the
        /// committed scenes). A different tier misses here and takes the unchanged progressive
        /// fallback at hub entry.
        /// </summary>
        private IEnumerator RunFacilityPrewarmPhase()
        {
            var stopwatch = Stopwatch.StartNew();
            const float MillisecondsPerFrame = 8f; // same corridor as the hub's structure build

            _currentPhaseIndex = 6; // Facilities phase
            UpdatePhaseProgressWithinPhase("Building facility templates…", 0, 1);

            var installRoot = ContentRootService.Instance?.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(installRoot))
            {
                Debug.LogWarning("[Loading] No install root — skipping facility prewarm.");
                UpdatePhaseProgressWithinPhase("Building facility templates…", 1, 1);
                yield break;
            }

            FacilityDataLoader.EnsureCatalog(installRoot);
            var catalogue = FacilityDataLoader.Catalogue;
            if (catalogue == null || catalogue.Nodes == null || catalogue.Nodes.Count == 0)
            {
                Debug.LogWarning("[Loading] Facility catalogue unavailable — skipping facility prewarm.");
                UpdatePhaseProgressWithinPhase("Building facility templates…", 1, 1);
                yield break;
            }

            // Container for the inert trees; it must outlive scene loads (Loading → StartMenu →
            // FreePlay) so the hub can take them later.
            var holder = new GameObject("KSC_FacilityTemplates");
            UnityEngine.Object.DontDestroyOnLoad(holder);

            // Pass 1: extract the prefabs in build order, collecting texture refs. Orders and tint
            // counts mirror FacilitySelection.PadFirstOrder / SpaceCenterController.StructureTint so a prewarmed site
            // is visually identical to one built progressively — and a mixed warm/cold attach keeps
            // the remaining cold tints in sequence.
            var units = new List<PrewarmedUnit>();
            var prewarmTier = PrewarmFacilityTier(); // plan 252
            var frameStopwatch = Stopwatch.StartNew();
            var built = 0;
            foreach (var node in FacilitySelection.PadFirstOrder(catalogue.Nodes))
            {
                if (frameStopwatch.ElapsedMilliseconds > MillisecondsPerFrame)
                {
                    frameStopwatch.Restart();
                    yield return null;
                }

                if (node.Tiers == null)
                {
                    if (node.PlacedConnectorRef == null) continue;
                    // Plan 223: one piece per connector; the template is placement-free (the node places it).
                    foreach (var pieceRef in new[] { node.PlacedConnectorRef.Value })
                    {
                        SetTicker("Laying paths between buildings");
                        var parsed = FacilityDataLoader.ExtractTierPrefab(pieceRef);
                        if (parsed.RootNode == null)
                        {
                            Debug.LogWarning($"[Loading] Connector piece (pathId={pieceRef.PathId}) did not resolve — skipped.");
                            continue;
                        }
                        units.Add(new PrewarmedUnit(node, parsed, PrewarmKind.ConnectorPiece,
                            SpaceCenterController.StructureTint(built, connector: true)));
                        built++;
                    }
                    continue;
                }

                SetTicker($"Reading facility: {node.Name}");
                // Plan 252: the tier of the most recently played game (3 when there is none). Prewarming all
                // three tiers took the facility phase from about 3-6 s to 13.6 s; a game at another tier still
                // builds, cold. Templates are keyed by the tier prefab.
                var tint = SpaceCenterController.StructureTint(built, connector: false);
                var anyTier = false;
                var chosenRef = FacilitySelection.ChosenTierRef(node, prewarmTier);
                foreach (var tierRef in new[] { chosenRef })
                {
                    var tierParsed = FacilityDataLoader.ExtractTierPrefab(tierRef);
                    if (tierParsed.RootNode == null)
                    {
                        Debug.LogWarning($"[Loading] '{node.Name}' tier prefab (pathId={tierRef.PathId}) did not resolve — skipped.");
                        continue;
                    }
                    units.Add(new PrewarmedUnit(node, tierParsed, PrewarmKind.Facility, tint));
                    anyTier = true;
                }
                if (anyTier) built++;
            }

            if (units.Count == 0)
            {
                Debug.LogWarning("[Loading] No facility templates could be prewarmed — skipping build.");
                UpdatePhaseProgressWithinPhase("Building facility templates…", 1, 1);
                yield break;
            }

            // Pass 2: preheat + apply all facility textures so BuildMaterials finds them. Blob-cached
            // (textures/facilities/), so warm runs are near-free.
            var texRefs = new List<FacilityModelExtractor.TextureReference>();
            foreach (var unit in units)
            {
                if (unit.Parsed.TextureReferences != null)
                    texRefs.AddRange(unit.Parsed.TextureReferences.Values);
            }

            if (texRefs.Count > 0)
            {
                UpdatePhaseProgressWithinPhase("Preparing facility textures…", 0, 1);
                IReadOnlyList<System.Threading.Tasks.Task> tasks;
                try
                {
                    tasks = FacilityTextureLoader.Preheat(
                        texRefs, FacilityDataLoader.DataDirectory, ContentRootService.Instance?.CacheManager);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Facility texture preheat failed: {ex.Message}");
                    tasks = Array.Empty<System.Threading.Tasks.Task>();
                }

                while (true)
                {
                    var done = true;
                    foreach (var task in tasks)
                    {
                        if (!task.IsCompleted) { done = false; break; }
                    }
                    if (done) break;
                    yield return null;
                }

                try
                {
                    FacilityTextureLoader.ApplyPreheated();
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Applying facility textures failed: {ex.Message}");
                }
                UpdatePhaseProgressWithinPhase("Preparing facility textures…", 1, 1);
            }

            // Pass 3: build the inert GO trees (mesh upload + MeshCollider cooking included) and
            // store them keyed by prefab pathId. Per-unit failures are logged and skipped — one
            // bad building must not abort the rest of the site.
            var stored = 0;
            frameStopwatch.Restart();
            for (var i = 0; i < units.Count; i++)
            {
                if (frameStopwatch.ElapsedMilliseconds > MillisecondsPerFrame)
                {
                    frameStopwatch.Restart();
                    yield return null;
                }

                var unit = units[i];
                SetTicker(unit.Kind == PrewarmKind.ConnectorPiece
                    ? "Laying paths between buildings"
                    : $"Building facility: {unit.StructureName}");
                try
                {
                    var go = new GameObject(unit.StructureName);
                    go.transform.SetParent(holder.transform, false);

                    FacilityModelBuilder.BuildHierarchy(go.transform, unit.Parsed.RootNode,
                        unit.Tint, unit.Parsed.MaterialsByGoName);

                    var template = new StructureTemplate
                    {
                        Root = go,
                        Tint = unit.Tint,
                        PieceName = unit.Kind == PrewarmKind.ConnectorPiece ? unit.Parsed.RootNode.Name : null,
                        RootNode = unit.Parsed.RootNode,
                    };
                    go.SetActive(false);
                    FacilityDataLoader.StoreStructureTemplate(unit.PrefabPathId, template);
                    stored++;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Facility template build failed for '{unit.Node.Name}': {ex.Message}");
                }

                UpdatePhaseProgressWithinPhase($"Building facility templates… ({stored}/{units.Count})", stored, units.Count);
            }

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Facility prewarm complete: {stored}/{units.Count} templates in {elapsed} ms");

            UpdatePhaseProgressWithinPhase("Building facility templates…", units.Count, units.Count);
        }

        private enum PrewarmKind { Facility, ConnectorPiece }

        /// <summary>Plan 252: the facility tier of the most recently played game, or 3 with no game.</summary>
        private static int PrewarmFacilityTier()
        {
            try
            {
                foreach (var game in GameSaveService.GetGameFolder().EnumerateGames())
                    return game.Info.ClampedFacilityTier; // newest-last-played first
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Loading] Could not read the last game's facility tier: " + ex.Message);
            }
            return Periapsis.Sim.Save.GameInfo.MaxFacilityTier;
        }

        /// <summary>One prewarm unit: a tier-3 facility or a single connector piece, in site build order.</summary>
        private sealed class PrewarmedUnit
        {
            public readonly FacilityNode Node;
            public readonly PrewarmKind Kind;
            public readonly ParsedTierPrefab Parsed;
            public readonly Color Tint;
            public readonly long PrefabPathId;

            /// <summary>The final structure name the hub uses, matching SpaceCenterController.BuildFacilityNode's composite naming.</summary>
            public string StructureName =>
                Kind == PrewarmKind.ConnectorPiece ? $"{Node.Name}_{Parsed.RootNode.Name}" : Node.Name;

            public PrewarmedUnit(FacilityNode node, ParsedTierPrefab parsed, PrewarmKind kind, Color tint)
            {
                Node = node;
                Parsed = parsed;
                Kind = kind;
                Tint = tint;
                PrefabPathId = parsed.PrefabPathId;
            }
        }

        #endregion

        #region Preview pre-render phase — main thread with per-frame millisecond budget

        /// <summary>
        /// Pre-render all part previews at the shared size, populating both the in-memory cache
        /// and the on-disk PNGs under the cache root.
        /// Strictly one render in flight, main thread, with per-frame millisecond budget.
        /// Per-part failures (unsafe names, load failures) are caught and logged;
        /// one failed part must not abort the entire phase.
        /// </summary>
        private IEnumerator RunPreviewPreRenderPhase(PartRegistry registry)
        {
            var stopwatch = Stopwatch.StartNew();
            var index = PartLoader.GetCachedIndex();
            const float MillisecondsPerFrame = 16f; // Budget per frame for preview rendering

            _currentPhaseIndex = 7; // Previews phase

            if (registry == null || index == null)
            {
                Debug.LogWarning("[Loading] Registry or index not available — skipping preview pre-render");
                UpdatePhaseProgressWithinPhase("Rendering previews…", 0, 1);
                UpdatePhaseProgressWithinPhase("Rendering previews…", 1, 1);
                yield break;
            }

            var partNames = new List<string>(index.KeySet);
            var completedCount = 0;
            var failedParts = new List<string>();
            var frameStopwatch = Stopwatch.StartNew();

            foreach (var partName in partNames)
            {
                // Check per-frame budget
                if (frameStopwatch.ElapsedMilliseconds > MillisecondsPerFrame)
                {
                    frameStopwatch.Restart();
                    yield return null; // Let the frame render
                }

                try
                {
                    SetTicker($"Rendering preview: {partName}");
                    // Render the preview at the shared size
                    var texture = PartPreviewRenderer.RenderPreview(partName, PartPreviewRenderer.PreviewSize);
                    if (texture != null)
                    {
                        completedCount++;
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Loading] Preview pre-render failed for {partName}: {ex.Message}");
                    failedParts.Add(partName);
                }

                UpdatePhaseProgressWithinPhase($"Rendering previews… ({completedCount}/{partNames.Count})", completedCount, partNames.Count);
            }

            stopwatch.Stop();
            var elapsed = stopwatch.ElapsedMilliseconds;
            Debug.Log($"[Loading] Preview pre-render complete: {completedCount}/{partNames.Count} succeeded in {elapsed} ms");
            if (failedParts.Count > 0)
                Debug.LogWarning($"[Loading] Failed preview renders: {string.Join(", ", failedParts)}");

            UpdatePhaseProgressWithinPhase("Rendering previews…", partNames.Count, partNames.Count);
        }

        #endregion

        #region UI

        private void BuildProgressUI()
        {
            var existingCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (existingCanvas == null)
            {
                var go = new GameObject("LoadingCanvas");
                var canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = Camera.main;
                canvas.planeDistance = 1;
                canvas.sortingOrder = UiLayers.Loading;
                go.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                go.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080);
                go.GetComponent<CanvasScaler>().matchWidthOrHeight = 0.5f;
                go.AddComponent<GraphicRaycaster>();
                existingCanvas = canvas;
            }

            var panelGo = new GameObject("OverlayPanel");
            panelGo.transform.SetParent(existingCanvas.transform, false);
            var panelRect = panelGo.AddComponent<UnityEngine.RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.sizeDelta = Vector2.zero;
            var panelImg = panelGo.AddComponent<UnityEngine.UI.Image>();
            panelImg.color = UiTheme.PanelBg;
            UiKit.Surface(panelImg);
            panelImg.raycastTarget = false;

            var containerGo = new GameObject("ProgressBarContainer");
            containerGo.transform.SetParent(panelGo.transform, false);
            var containerRect = containerGo.AddComponent<UnityEngine.RectTransform>();
            containerRect.anchorMin = new Vector2(0.5f, 0.45f);
            containerRect.anchorMax = new Vector2(0.5f, 0.45f);
            containerRect.anchoredPosition = Vector2.zero;
            containerRect.sizeDelta = new Vector2(900, 225 + UiTheme.ButtonHeight * 0.6f + UiTheme.Pad2);
            var containerLayout = containerGo.AddComponent<VerticalLayoutGroup>();
            containerLayout.padding = new RectOffset((int)(UiTheme.Pad3 * 2), (int)(UiTheme.Pad3 * 2), (int)UiTheme.Pad3, (int)UiTheme.Pad2);
            containerLayout.spacing = (int)UiTheme.Pad2;
            containerLayout.childForceExpandWidth = true;

            var bgGo = new GameObject("ProgressBarBg");
            bgGo.transform.SetParent(containerGo.transform, false);
            bgGo.AddComponent<UnityEngine.RectTransform>().sizeDelta = new Vector2(0, UiTheme.BarHeight);
            var bgImg = bgGo.AddComponent<UnityEngine.UI.Image>();
            bgImg.color = UiTheme.BarTrack;
            bgImg.raycastTarget = false;
            bgGo.AddComponent<HorizontalLayoutGroup>().childForceExpandHeight = true;

            var fillGo = new GameObject("ProgressBarFill");
            fillGo.transform.SetParent(bgGo.transform, false);
            fillGo.AddComponent<UnityEngine.RectTransform>().sizeDelta = new Vector2(0, UiTheme.BarHeight);
            _progressBarFill = fillGo.AddComponent<UnityEngine.UI.Image>();
            _progressBarFill.color = UiTheme.Good;
            _progressBarFill.raycastTarget = false;

            var runMessageGo = new GameObject("RunMessageText");
            runMessageGo.transform.SetParent(containerGo.transform, false);
            var runMessageRect = runMessageGo.AddComponent<UnityEngine.RectTransform>();
            runMessageRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight * 0.6f);
            _runMessageText = runMessageGo.AddComponent<TextMeshProUGUI>();
            _runMessageText.text = "";
            _runMessageText.font = TMP_Settings.defaultFontAsset;
            _runMessageText.fontSize = UiTheme.FontSmall;
            _runMessageText.alignment = TextAlignmentOptions.Center;
            _runMessageText.color = UiTheme.TextDim;
            _runMessageText.raycastTarget = false;

            var statusGo = new GameObject("StatusText");
            statusGo.transform.SetParent(containerGo.transform, false);
            var statusRect = statusGo.AddComponent<UnityEngine.RectTransform>();
            statusRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.text = "Preparing…";
            _statusText.font = TMP_Settings.defaultFontAsset;
            _statusText.fontSize = UiTheme.FontBody;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.color = UiTheme.Text;
            _statusText.raycastTarget = false;

            // Plan 211: the biome ticker, a muted sub-line under the status. Read its text live from the
            // GameObject named "BiomeTickerText".
            var tickerGo = new GameObject(BiomeTickerObjectName);
            tickerGo.transform.SetParent(containerGo.transform, false);
            var tickerRect = tickerGo.AddComponent<UnityEngine.RectTransform>();
            tickerRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight * 0.6f);
            _biomeTickerText = tickerGo.AddComponent<TextMeshProUGUI>();
            _biomeTickerText.text = "";
            _biomeTickerText.font = TMP_Settings.defaultFontAsset;
            _biomeTickerText.fontSize = UiTheme.FontSmall;
            _biomeTickerText.alignment = TextAlignmentOptions.Center;
            _biomeTickerText.color = UiTheme.TextDim;
            _biomeTickerText.raycastTarget = false;

            var percentGo = new GameObject("PercentText");
            percentGo.transform.SetParent(containerGo.transform, false);
            var percentRect = percentGo.AddComponent<UnityEngine.RectTransform>();
            percentRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight);
            _percentText = percentGo.AddComponent<TextMeshProUGUI>();
            _percentText.text = "0%";
            _percentText.font = TMP_Settings.defaultFontAsset;
            _percentText.fontSize = UiTheme.FontHeading;
            _percentText.fontStyle = FontStyles.Bold;
            _percentText.alignment = TextAlignmentOptions.Center;
            _percentText.color = UiTheme.Warning;
            _percentText.raycastTarget = false;
        }

        /// <summary>
        /// Updates the progress bar with an absolute bar percentage.
        /// Used during initialization and non-phased operations.
        /// The progress must never jump backwards; this method enforces monotonicity.
        /// </summary>
        private void UpdatePhaseProgress(float pct, string stage)
        {
            pct = Mathf.Clamp01(pct);

            // Enforce monotonicity — never jump backwards
            if (pct < _currentProgress)
                pct = _currentProgress;

            _currentProgress = pct;

            if (Mathf.Abs(pct - _lastPercent) < 0.001f && stage == _lastStatus) return;
            _lastPercent = pct;
            _lastStatus = stage;

            _progressBarFill.rectTransform.anchorMax = new Vector2(pct, 1f);
            _statusText.text = stage;
            _percentText.text = $"{Mathf.RoundToInt(pct * 100f)}%";
        }

        /// <summary>
        /// Updates progress within the current phase's allocated bar segment.
        /// Converts phase-local 0-1 progress to absolute bar position based on phase weights.
        /// </summary>
        private void UpdatePhaseProgressWithinPhase(string stage, int completed, int total)
        {
            if (_currentPhaseIndex < 0 || _currentPhaseIndex >= _phases.Count)
                return;

            var phase = _phases[_currentPhaseIndex];

            // Calculate the bar position for this phase
            float phaseStart = 0f;
            for (int i = 0; i < _currentPhaseIndex; i++)
            {
                phaseStart += _phases[i].Weight;
            }

            float phaseProgress = total > 0 ? (float)completed / total : 0f;
            phaseProgress = Mathf.Clamp01(phaseProgress);

            float barPosition = phaseStart + (phaseProgress * phase.Weight);
            barPosition = Mathf.Clamp01(barPosition);

            // Enforce monotonicity
            if (barPosition < _currentProgress)
                barPosition = _currentProgress;

            _currentProgress = barPosition;

            if (Mathf.Abs(barPosition - _lastPercent) < 0.001f && stage == _lastStatus) return;
            _lastPercent = barPosition;
            _lastStatus = stage;

            _progressBarFill.rectTransform.anchorMax = new Vector2(barPosition, 1f);
            _statusText.text = stage;
            _percentText.text = $"{Mathf.RoundToInt(barPosition * 100f)}%";
        }

        /// <summary>
        /// Sets the persistent run classification message, shown while waiting.
        /// On Warm or Indeterminate runs, the message remains empty (no gap).
        /// </summary>
        private void SetRunMessage(RunStatus classification)
        {
            if (classification == null || classification.Classification == RunClassification.Indeterminate)
            {
                _runMessageText.text = "";
                return;
            }

            if (classification.Classification == RunClassification.Warm)
            {
                _runMessageText.text = "";
                return;
            }

            if (classification.Classification == RunClassification.Cold)
            {
                _runMessageText.text = "Parts are being prepared — this happens once";
                return;
            }

            if (classification.Classification == RunClassification.Changed)
            {
                var added = classification.FilesAdded;
                var removed = classification.FilesRemoved;
                var net = added - removed;

                string changeMsg;
                if (net > 0)
                    changeMsg = $"{net} new part{(net != 1 ? "s" : "")} found";
                else if (net < 0)
                    changeMsg = $"{-net} part{(net != -1 ? "s" : "")} removed";
                else if (added > 0 || removed > 0)
                    changeMsg = $"{added} part{(added != 1 ? "s" : "")} added and {removed} removed";
                else
                    changeMsg = "install changed";

                _runMessageText.text = $"{changeMsg} — this start will be slow";
                return;
            }
        }

        #endregion

        #region Helpers

        /// <summary>
        /// Generic parallel scheduler maintaining a fixed max-in-flight degree.
        /// Given a list of work items and a task factory, processes items concurrently
        /// with a configurable degree of parallelism. No group boundaries — freed slots
        /// are refilled immediately. Faulted tasks are logged and counted but do not stall.
        /// Invokes a progress callback after each task retirement with (completed, total).
        /// </summary>
        private IEnumerator RunParallelPhase<T>(
            List<T> workItems,
            System.Func<T, System.Threading.Tasks.Task> taskFactory,
            System.Action<int, int> onProgress,
            System.Action<System.Exception> onFaulted = null)
        {
            var inFlightTasks = new List<System.Threading.Tasks.Task>();
            var completedCount = 0;
            var workIndex = 0;

            while (workIndex < workItems.Count || inFlightTasks.Count > 0)
            {
                // Retire completed or faulted tasks
                for (int i = inFlightTasks.Count - 1; i >= 0; i--)
                {
                    var task = inFlightTasks[i];
                    if (task.IsCompleted)
                    {
                        if (task.IsFaulted)
                        {
                            onFaulted?.Invoke(task.Exception);
                        }
                        else
                        {
                            completedCount++;
                        }
                        inFlightTasks.RemoveAt(i);
                    }
                }

                // Launch new tasks to fill available slots
                while (workIndex < workItems.Count && inFlightTasks.Count < _maxInFlightDegree)
                {
                    var workItem = workItems[workIndex];
                    var task = taskFactory(workItem);
                    inFlightTasks.Add(task);
                    workIndex++;
                }

                // Report progress after each slot update
                onProgress(completedCount, workItems.Count);

                yield return null; // Let frame render
            }
        }

        private static List<string> CollectTextureNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in BodyTextureNames.All)
            {
                if (kv.Key == 1) continue;
                foreach (var n in kv.Value.Diffuse) names.Add(n);
                foreach (var n in kv.Value.Normal) names.Add(n);
            }
            return new List<string>(names);
        }

        /// <summary>
        /// Load phase weights from the previous run's measured durations (stored in PlayerPrefs).
        /// Falls back to static default weights if no stored data or data is invalid.
        /// </summary>
        private List<PhaseInfo> LoadPhaseWeights()
        {
            // Default static weights (measured from a warm run, not guessed).
            var defaultPhases = new List<PhaseInfo>
            {
                new PhaseInfo { Name = "Preparing", Weight = 0.02f },      // 0-2%
                new PhaseInfo { Name = "Index", Weight = 0.03f },          // 2-5%
                new PhaseInfo { Name = "Decoding", Weight = 0.15f },       // 5-20%
                new PhaseInfo { Name = "Applying", Weight = 0.05f },       // 20-25%
                new PhaseInfo { Name = "Warming", Weight = 0.05f },        // 25-30%
                new PhaseInfo { Name = "Constructing", Weight = 0.30f },   // 30-60%
                new PhaseInfo { Name = "Facilities", Weight = 0.10f },     // 60-70%
                new PhaseInfo { Name = "Previews", Weight = 0.25f },       // 70-95%
                new PhaseInfo { Name = "Navball", Weight = 0.03f },        // 95-98%
                new PhaseInfo { Name = "Finishing", Weight = 0.02f },      // 98-100%
            };

            try
            {
                // Try to load stored total and per-phase durations
                var storedTotal = PlayerPrefs.GetString("LoadingPhasesTotal", "");
                if (string.IsNullOrEmpty(storedTotal))
                    return defaultPhases;

                // Parse stored data: format is "total_ms:phase1_ms,phase2_ms,...".
                var parts = storedTotal.Split(':');
                if (parts.Length != 2)
                    return defaultPhases;

                if (!long.TryParse(parts[0], out var totalMs) || totalMs <= 0)
                    return defaultPhases;

                var phaseMsStrings = parts[1].Split(',');
                if (phaseMsStrings.Length != defaultPhases.Count)
                    return defaultPhases;

                var phaseMs = new List<long>();
                for (int i = 0; i < phaseMsStrings.Length; i++)
                {
                    if (!long.TryParse(phaseMsStrings[i], out var ms) || ms < 0)
                        return defaultPhases;
                    phaseMs.Add(ms);
                }

                // Normalize measured durations to weights
                var phases = new List<PhaseInfo>(defaultPhases.Count);
                for (int i = 0; i < defaultPhases.Count; i++)
                {
                    var weight = totalMs > 0 ? (float)phaseMs[i] / totalMs : 0f;
                    weight = Mathf.Clamp01(weight);
                    phases.Add(new PhaseInfo { Name = defaultPhases[i].Name, Weight = weight });
                }

                Debug.Log($"[Loading] Loaded phase weights from PlayerPrefs (total {totalMs}ms)");
                return phases;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Loading] Failed to load stored phase weights: {ex.Message}");
                return defaultPhases;
            }
        }

        /// <summary>
        /// Save measured phase durations to PlayerPrefs for the next run.
        /// Stores as "total_ms:phase1_ms,phase2_ms,...".
        /// </summary>
        private void SavePhaseWeights(List<long> phaseMeasuredMs)
        {
            if (phaseMeasuredMs == null || phaseMeasuredMs.Count == 0)
                return;

            try
            {
                var totalMs = 0L;
                foreach (var ms in phaseMeasuredMs)
                    totalMs += ms;

                if (totalMs <= 0)
                    return;

                var phasesStr = string.Join(",", phaseMeasuredMs);
                var storedValue = $"{totalMs}:{phasesStr}";
                PlayerPrefs.SetString("LoadingPhasesTotal", storedValue);
                PlayerPrefs.Save();

                Debug.Log($"[Loading] Saved phase weights to PlayerPrefs (total {totalMs}ms)");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Loading] Failed to save phase weights: {ex.Message}");
            }
        }

        #endregion

        #region Error Handling

        private void HandleError(string message)
        {
            if (_statusText != null)
            {
                _statusText.color = UiTheme.Danger;
                _statusText.text = $"Error: {message}";
            }
            if (_percentText != null)
                _percentText.text = "Error";
        }

        #endregion
    }

    /// <summary>
    /// Describes a phase in the loading pipeline: its name and weight as a fraction of the total bar.
    /// </summary>
    public struct PhaseInfo
    {
        public string Name;
        public float Weight; // 0-1, should sum to 1.0 across all phases
    }
}
