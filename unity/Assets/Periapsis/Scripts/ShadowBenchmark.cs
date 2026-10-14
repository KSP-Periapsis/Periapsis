// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Settings;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 189 M2: the <c>-shadow-benchmark &lt;seconds&gt;</c> player mode. Once the flight is up it settles for 5 s,
    /// then for each shadow quality level applies it (through <see cref="GraphicsSettingsApplier.ApplyShadows"/>,
    /// the same path the settings pane uses, so the sun light changes too), waits 2 s, records unscaled frame
    /// times for the requested duration, and logs one line per level. Then quits.
    /// <code>Periapsis.exe -craft &lt;path&gt; -shadow-benchmark 10 [-shadow-benchmark-view map]</code>
    /// Lives on a DontDestroyOnLoad object so the scene load that <c>-craft</c> performs does not kill it.
    /// </summary>
    public sealed class ShadowBenchmark : MonoBehaviour
    {
        public const string Argument = "-shadow-benchmark";
        public const string ViewArgument = "-shadow-benchmark-view";
        public const string RoundsArgument = "-shadow-benchmark-rounds";

        private const float SettleSeconds = 15f;
        private const float WarmupSeconds = 2f;
        private const float FlightWaitTimeoutSeconds = 120f;

        private static bool _started;

        private float _measureSeconds;
        private bool _mapView;
        private int _rounds = 3;

        /// <summary>Start the benchmark if the command line asks for it. Safe to call more than once.</summary>
        public static void TryStartFromCommandLine()
        {
            if (_started || Application.isEditor)
                return;

            var raw = BootArguments.ReadArgument(Argument);
            if (raw == null)
                return;

            if (!float.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0f)
            {
                Debug.LogWarning($"[Periapsis.ShadowBench] '{Argument} {raw}' is not a positive number of seconds; not running.");
                return;
            }

            _started = true;
            var go = new GameObject("ShadowBenchmark");
            DontDestroyOnLoad(go);
            var bench = go.AddComponent<ShadowBenchmark>();
            bench._measureSeconds = seconds;
            if (int.TryParse(BootArguments.ReadArgument(RoundsArgument), out var rounds) && rounds > 0)
                bench._rounds = rounds;
            bench._mapView = string.Equals(BootArguments.ReadArgument(ViewArgument), "map",
                System.StringComparison.OrdinalIgnoreCase);
        }

        private IEnumerator Start()
        {
            // The -craft launch loads the world scene; flight is ready once the camera exists.
            var waited = 0f;
            while (FindFirstObjectByType<SolarSystemCamera>() == null)
            {
                waited += Time.unscaledDeltaTime;
                if (waited > FlightWaitTimeoutSeconds)
                {
                    Debug.LogError("[Periapsis.ShadowBench] Flight never became ready; quitting.");
                    Application.Quit();
                    yield break;
                }
                yield return null;
            }

            if (_mapView)
                Debug.Log("[Periapsis.ShadowBench] " + PeriapsisHarness.SetMapView(true));

            // Measure the cost, not the display rate: with vsync on every level reads as the refresh interval.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Debug.Log("[Periapsis.ShadowBench] vsync off, frame cap off, " + Screen.width + "x" + Screen.height);
            yield return new WaitForSecondsRealtime(SettleSeconds);

            var baseSettings = GraphicsSettingsApplier.LoadOrDefaults();
            var levels = new[]
            {
                (GraphicsSettings.ShadowQualityOff, "Off"),
                (GraphicsSettings.ShadowQualityLow, "Low"),
                (GraphicsSettings.ShadowQualityMedium, "Medium"),
                (GraphicsSettings.ShadowQualityHigh, "High"),
            };

            // Plan 189: one pass in a fixed order was dominated by terrain streaming and other load (Medium read faster
            // than Off). Levels run interleaved over several rounds; the summary is the median of each level's round
            // medians.
            var samples = new List<float>(4096);
            var roundMedians = new List<float>[levels.Length];
            for (var i = 0; i < levels.Length; i++)
                roundMedians[i] = new List<float>();
            for (var round = 1; round <= _rounds; round++)
            {
                for (var li = 0; li < levels.Length; li++)
                {
                    var (level, name) = levels[li];
                    var copy = new GraphicsSettings
                    {
                        ResolutionWidth = baseSettings.ResolutionWidth,
                        ResolutionHeight = baseSettings.ResolutionHeight,
                        FullscreenMode = baseSettings.FullscreenMode,
                        QualityLevel = baseSettings.QualityLevel,
                        VSyncCount = baseSettings.VSyncCount,
                        ShadowQuality = level,
                        ShadowDistanceMetres = baseSettings.ShadowDistanceMetres,
                    };
                    GraphicsSettingsApplier.ApplyShadows(copy);

                    yield return new WaitForSecondsRealtime(WarmupSeconds);

                    samples.Clear();
                    var elapsed = 0f;
                    while (elapsed < _measureSeconds)
                    {
                        yield return null;
                        var dt = Time.unscaledDeltaTime;
                        samples.Add(dt * 1000f);
                        elapsed += dt;
                    }

                    Report(name + " round=" + round, samples);
                    roundMedians[li].Add(Median(samples));
                }
            }

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (var li = 0; li < levels.Length; li++)
                Debug.Log("[Periapsis.ShadowBench] SUMMARY level=" + levels[li].Item2 + " rounds=" + _rounds
                    + " median_of_round_medians_ms=" + Median(roundMedians[li]).ToString("F2", inv));

            Application.Quit();
        }

        private static float Median(List<float> values)
        {
            if (values.Count == 0)
                return 0f;
            var sorted = new List<float>(values);
            sorted.Sort();
            var mid = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[mid] : 0.5f * (sorted[mid - 1] + sorted[mid]);
        }

        private static void Report(string name, List<float> samples)
        {
            if (samples.Count == 0)
            {
                Debug.Log($"[Periapsis.ShadowBench] level={name} frames=0 mean_ms=0 p95_ms=0");
                return;
            }

            double sum = 0;
            foreach (var s in samples)
                sum += s;
            var sorted = new List<float>(samples);
            sorted.Sort();
            var index = Mathf.Min(sorted.Count - 1, (int)System.Math.Ceiling(sorted.Count * 0.95) - 1);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[Periapsis.ShadowBench] level=" + name + " frames=" + samples.Count
                + " mean_ms=" + (sum / samples.Count).ToString("F2", inv)
                + " median_ms=" + Median(samples).ToString("F2", inv)
                + " p95_ms=" + sorted[Mathf.Max(0, index)].ToString("F2", inv));
        }
    }
}
