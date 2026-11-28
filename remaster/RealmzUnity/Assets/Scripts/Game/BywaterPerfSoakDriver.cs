using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Realmz.Cartography;
using Realmz.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Realmz.Game
{
    [Serializable]
    public sealed class PerfSoakSummary
    {
        public float durationSeconds;
        public int frameCount;
        public float avgFps;
        public float minFps;
        public float steadyMinFps;
        public float transitionMaxFrameMs;
        public float p50FrameMs;
        public float p95FrameMs;
        public float p99FrameMs;
        public float avgDrawCalls;
        public long maxDrawCalls;
        public float avgBatches;
        public long maxBatches;
        public float startMemoryMB;
        public float endMemoryMB;
        public float memoryDeltaMB;
        public string[] activeFlags = Array.Empty<string>();
    }

    /// <summary>
    /// Automated headless/windowed performance soak driver enabled via REALMZ_PERF_SOAK=1 or --perf-soak.
    /// Exercises exploration patrol, tactical pitch toggle, and auto-combat while sampling frame times,
    /// render draw calls/batches, and memory usage into a JSON report.
    /// </summary>
    public sealed class BywaterPerfSoakDriver : MonoBehaviour
    {
        private static readonly (int dx, int dy)[] PatrolDirections =
        {
            (1, 0),
            (0, 1),
            (-1, 0),
            (0, -1)
        };

        private BywaterGameController _controller;
        private Coroutine _soakRoutine;
        private ProfilerRecorder _drawCallsRecorder;
        private ProfilerRecorder _batchesRecorder;
        private ProfilerRecorder _totalMemoryRecorder;
        private ProfilerRecorder _gcAllocRecorder;
        private bool _recordersStarted;

        private bool _noFoliage;
        private bool _noDof;
        private bool _noBloom;
        private bool _noVfx;
        private bool _noShadows;
        private string[] _activeFlags = Array.Empty<string>();

        public static bool ShouldActivateFromEnvironment()
        {
            string envVal = Environment.GetEnvironmentVariable("REALMZ_PERF_SOAK");
            if (!string.IsNullOrEmpty(envVal) && envVal.Trim() == "1")
            {
                return true;
            }

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--perf-soak", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public void Initialize(BywaterGameController controller)
        {
            if (controller == null)
            {
                return;
            }

            _controller = controller;
            ParseEnvironmentFlags();
            StartRecorders();
            ApplyFeatureToggles();

            if (_soakRoutine != null)
            {
                StopCoroutine(_soakRoutine);
            }

            _soakRoutine = StartCoroutine(RunPerfSoakRoutine());
        }

        private void LateUpdate()
        {
            if (_controller == null)
            {
                return;
            }

            // Re-enforce rendering toggles that BywaterBiomeAtmosphere may refresh during transitions.
            if (_noDof || _noBloom || _noShadows)
            {
                ApplyAtmosphereAndLightToggles();
            }
        }

        private void OnDestroy()
        {
            if (_soakRoutine != null)
            {
                StopCoroutine(_soakRoutine);
                _soakRoutine = null;
            }

            DisposeRecorders();
        }

        public static PerfSoakSummary ComputeSummaryFromSamples(
            float durationSeconds,
            IReadOnlyList<float> frameTimesMs,
            IReadOnlyList<long> drawCalls,
            IReadOnlyList<long> batches,
            long startMemoryBytes,
            long endMemoryBytes,
            string[] activeFlags,
            IReadOnlyList<bool> transitionFrames = null)
        {
            int frameCount = frameTimesMs != null ? frameTimesMs.Count : 0;
            float safeDuration = Mathf.Max(0f, durationSeconds);

            float avgFps = 0f;
            float minFps = 0f;
            float steadyMinFps = 0f;
            float transitionMaxFrameMs = 0f;
            float p50 = 0f;
            float p95 = 0f;
            float p99 = 0f;

            if (frameCount > 0)
            {
                List<float> sorted = new List<float>(frameCount);
                double sumMs = 0.0;
                float maxMs = 0f;
                float steadyMaxMs = 0f;
                bool hasSteadyFrame = false;

                for (int i = 0; i < frameCount; i++)
                {
                    float ms = Mathf.Max(0.001f, frameTimesMs[i]);
                    sorted.Add(ms);
                    sumMs += ms;
                    if (ms > maxMs)
                    {
                        maxMs = ms;
                    }

                    bool isTransition = transitionFrames != null && i < transitionFrames.Count && transitionFrames[i];
                    if (isTransition)
                    {
                        if (ms > transitionMaxFrameMs)
                        {
                            transitionMaxFrameMs = ms;
                        }
                    }
                    else
                    {
                        hasSteadyFrame = true;
                        if (ms > steadyMaxMs)
                        {
                            steadyMaxMs = ms;
                        }
                    }
                }

                sorted.Sort();
                double avgMs = sumMs / frameCount;
                avgFps = avgMs > 0.0001 ? (float)(1000.0 / avgMs) : 0f;
                minFps = maxMs > 0.0001f ? (1000f / maxMs) : 0f;
                steadyMinFps = hasSteadyFrame && steadyMaxMs > 0.0001f ? (1000f / steadyMaxMs) : 0f;
                p50 = EvaluatePercentile(sorted, 0.50f);
                p95 = EvaluatePercentile(sorted, 0.95f);
                p99 = EvaluatePercentile(sorted, 0.99f);
            }

            ComputeCounterStats(drawCalls, out float avgDraws, out long maxDraws);
            ComputeCounterStats(batches, out float avgBatches, out long maxBatches);

            const float bytesPerMb = 1024f * 1024f;
            float startMb = startMemoryBytes / bytesPerMb;
            float endMb = endMemoryBytes / bytesPerMb;

            return new PerfSoakSummary
            {
                durationSeconds = safeDuration,
                frameCount = frameCount,
                avgFps = avgFps,
                minFps = minFps,
                steadyMinFps = steadyMinFps,
                transitionMaxFrameMs = transitionMaxFrameMs,
                p50FrameMs = p50,
                p95FrameMs = p95,
                p99FrameMs = p99,
                avgDrawCalls = avgDraws,
                maxDrawCalls = maxDraws,
                avgBatches = avgBatches,
                maxBatches = maxBatches,
                startMemoryMB = startMb,
                endMemoryMB = endMb,
                memoryDeltaMB = endMb - startMb,
                activeFlags = activeFlags != null ? (string[])activeFlags.Clone() : Array.Empty<string>()
            };
        }

        private static float EvaluatePercentile(IReadOnlyList<float> sortedAscending, float percentile01)
        {
            int count = sortedAscending.Count;
            if (count == 0)
            {
                return 0f;
            }

            if (count == 1)
            {
                return sortedAscending[0];
            }

            float clamped = Mathf.Clamp01(percentile01);
            float pos = clamped * (count - 1);
            int lo = Mathf.FloorToInt(pos);
            int hi = Mathf.Min(lo + 1, count - 1);
            float frac = pos - lo;
            return Mathf.Lerp(sortedAscending[lo], sortedAscending[hi], frac);
        }

        private static void ComputeCounterStats(IReadOnlyList<long> samples, out float avg, out long max)
        {
            if (samples == null || samples.Count == 0)
            {
                avg = 0f;
                max = 0L;
                return;
            }

            long sum = 0L;
            long bestMax = 0L;
            int validCount = 0;

            for (int i = 0; i < samples.Count; i++)
            {
                long val = samples[i];
                if (val < 0L)
                {
                    continue;
                }

                sum += val;
                if (val > bestMax)
                {
                    bestMax = val;
                }
                validCount++;
            }

            avg = validCount > 0 ? (float)(sum / (double)validCount) : 0f;
            max = bestMax;
        }

        private IEnumerator RunPerfSoakRoutine()
        {
            const float warmupMinSeconds = 0.75f;
            const int warmupMinFrames = 10;

            // Allow one frame for initial scene layout before re-applying feature toggles,
            // then warm up shaders and pipelines before recording perf counters.
            yield return null;
            ApplyFeatureToggles();

            float warmupElapsed = 0f;
            int warmupFrames = 0;
            while (warmupElapsed < warmupMinSeconds || warmupFrames < warmupMinFrames)
            {
                yield return null;
                warmupElapsed += Mathf.Max(0.0001f, Time.unscaledDeltaTime);
                warmupFrames++;
            }

            float totalSeconds = ResolveSoakDurationSeconds();
            float exploreEnd = totalSeconds * 0.40f;

            List<float> frameTimesMs = new List<float>(Mathf.CeilToInt(totalSeconds * 120f));
            List<long> drawCalls = new List<long>(frameTimesMs.Capacity);
            List<long> batches = new List<long>(frameTimesMs.Capacity);
            List<bool> transitionFrames = new List<bool>(frameTimesMs.Capacity);

            long startMemoryBytes = ReadCurrentMemoryBytes();
            float elapsed = 0f;
            float nextStepAt = 0.20f;
            int dirIndex = 0;
            int stepsInLeg = 0;
            bool toggledPitch = false;
            bool startedCombat = false;
            int remainingTransitionFrames = 0;

            while (elapsed < totalSeconds)
            {
                yield return null;
                float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
                elapsed += dt;

                frameTimesMs.Add(dt * 1000f);
                drawCalls.Add(_drawCallsRecorder.Valid ? _drawCallsRecorder.LastValue : 0L);
                batches.Add(_batchesRecorder.Valid ? _batchesRecorder.LastValue : 0L);
                if (remainingTransitionFrames > 0)
                {
                    transitionFrames.Add(true);
                    remainingTransitionFrames--;
                }
                else
                {
                    transitionFrames.Add(false);
                }

                if (_gcAllocRecorder.Valid)
                {
                    // Touch GC recorder so the counter stays active for profiler inspection.
                    long _ = _gcAllocRecorder.LastValue;
                }

                if (_controller == null)
                {
                    continue;
                }

                if (elapsed < exploreEnd)
                {
                    if (!toggledPitch && elapsed >= exploreEnd * 0.5f)
                    {
                        toggledPitch = true;
                        _controller.cameraRig?.ToggleTacticalPitch();
                    }

                    if (!_controller.IsInCombat && elapsed >= nextStepAt)
                    {
                        nextStepAt = elapsed + 0.18f;
                        (int dx, int dy) = PatrolDirections[dirIndex];
                        bool moved = _controller.TryExploreStepForSoak(dx, dy);
                        stepsInLeg++;
                        if (!moved || stepsInLeg >= 3)
                        {
                            stepsInLeg = 0;
                            dirIndex = (dirIndex + 1) % PatrolDirections.Length;
                        }
                    }
                }
                else if (!startedCombat)
                {
                    startedCombat = true;
                    if (!_controller.IsInCombat)
                    {
                        _controller.TriggerDemoSkirmish(enterDeployment: false);
                        // Capture the combat-entry frame (whose dt lands on the next yield) + the following frame.
                        remainingTransitionFrames = 2;
                    }
                    _controller.SetAutoCombatForSoak(true);
                }
            }

            long endMemoryBytes = ReadCurrentMemoryBytes();
            PerfSoakSummary summary = ComputeSummaryFromSamples(
                elapsed,
                frameTimesMs,
                drawCalls,
                batches,
                startMemoryBytes,
                endMemoryBytes,
                _activeFlags,
                transitionFrames);

            string outPath = ResolveOutputPath();
            string outDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            string json = JsonUtility.ToJson(summary, true);
            File.WriteAllText(outPath, json);

            Debug.Log(
                $"[PerfSoak] COMPLETE avgFps={summary.avgFps:F1} minFps={summary.minFps:F1} " +
                $"steadyMinFps={summary.steadyMinFps:F1} transitionMaxMs={summary.transitionMaxFrameMs:F2} " +
                $"p95Ms={summary.p95FrameMs:F2} p99Ms={summary.p99FrameMs:F2} " +
                $"avgDraws={summary.avgDrawCalls:F1} avgBatches={summary.avgBatches:F1} " +
                $"memDeltaMB={summary.memoryDeltaMB:F2} out={outPath}");

            if (!Application.isEditor)
            {
                Application.Quit(0);
            }
        }

        private void ParseEnvironmentFlags()
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(args[i]))
                {
                    tokens.Add(args[i].Trim());
                }
            }

            string envFlags = Environment.GetEnvironmentVariable("REALMZ_PERF_FLAGS");
            if (!string.IsNullOrWhiteSpace(envFlags))
            {
                string[] split = envFlags.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < split.Length; i++)
                {
                    tokens.Add(split[i].Trim());
                }
            }

            List<string> active = new List<string>(5);
            _noFoliage = CheckAndRecordFlag(tokens, "--no-foliage", active);
            _noDof = CheckAndRecordFlag(tokens, "--no-dof", active);
            _noBloom = CheckAndRecordFlag(tokens, "--no-bloom", active);
            _noVfx = CheckAndRecordFlag(tokens, "--no-vfx", active);
            _noShadows = CheckAndRecordFlag(tokens, "--no-shadows", active);
            _activeFlags = active.ToArray();
        }

        private static bool CheckAndRecordFlag(HashSet<string> tokens, string flag, List<string> active)
        {
            if (tokens.Contains(flag))
            {
                active.Add(flag);
                return true;
            }
            return false;
        }

        private void ApplyFeatureToggles()
        {
            if (_noFoliage)
            {
                BywaterFoliageScatter[] foliage = FindObjectsByType<BywaterFoliageScatter>(FindObjectsSortMode.None);
                for (int i = 0; i < foliage.Length; i++)
                {
                    if (foliage[i] != null)
                    {
                        foliage[i].enabled = false;
                    }
                }
            }

            if (_noVfx)
            {
                BywaterAtmosphereVfx[] vfx = FindObjectsByType<BywaterAtmosphereVfx>(FindObjectsSortMode.None);
                for (int i = 0; i < vfx.Length; i++)
                {
                    if (vfx[i] == null)
                    {
                        continue;
                    }

                    vfx[i].enabled = false;
                    ParticleSystem[] particles = vfx[i].GetComponentsInChildren<ParticleSystem>(true);
                    for (int p = 0; p < particles.Length; p++)
                    {
                        if (particles[p] != null)
                        {
                            particles[p].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        }
                    }
                }
            }

            ApplyAtmosphereAndLightToggles();
        }

        private void ApplyAtmosphereAndLightToggles()
        {
            BywaterBiomeAtmosphere atmosphere = _controller != null ? _controller.biomeAtmosphere : null;
            if (atmosphere == null)
            {
                atmosphere = FindFirstObjectByType<BywaterBiomeAtmosphere>();
            }

            if (atmosphere == null)
            {
                return;
            }

            if (_noShadows && atmosphere.directionalSun != null)
            {
                atmosphere.directionalSun.shadows = LightShadows.None;
            }

            if ((_noDof || _noBloom) && atmosphere.globalVolume != null)
            {
                DisableVolumeOverrides(atmosphere.globalVolume.profile);
                DisableVolumeOverrides(atmosphere.globalVolume.sharedProfile);
            }
        }

        private void DisableVolumeOverrides(VolumeProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            if (_noDof && profile.TryGet(out DepthOfField dof))
            {
                dof.active = false;
            }

            if (_noBloom && profile.TryGet(out Bloom bloom))
            {
                bloom.active = false;
            }
        }

        private void StartRecorders()
        {
            if (_recordersStarted)
            {
                return;
            }

            _recordersStarted = true;
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _totalMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            _gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        private void DisposeRecorders()
        {
            if (!_recordersStarted)
            {
                return;
            }

            _recordersStarted = false;
            if (_drawCallsRecorder.Valid) _drawCallsRecorder.Dispose();
            if (_batchesRecorder.Valid) _batchesRecorder.Dispose();
            if (_totalMemoryRecorder.Valid) _totalMemoryRecorder.Dispose();
            if (_gcAllocRecorder.Valid) _gcAllocRecorder.Dispose();
        }

        private long ReadCurrentMemoryBytes()
        {
            if (_totalMemoryRecorder.Valid && _totalMemoryRecorder.LastValue > 0L)
            {
                return _totalMemoryRecorder.LastValue;
            }

            return GC.GetTotalMemory(false);
        }

        private static float ResolveSoakDurationSeconds()
        {
            string raw = Environment.GetEnvironmentVariable("REALMZ_PERF_SOAK_SECONDS");
            if (!string.IsNullOrWhiteSpace(raw) && float.TryParse(raw.Trim(), out float parsed))
            {
                return Mathf.Clamp(parsed, 4f, 300f);
            }

            return 12f;
        }

        private static string ResolveOutputPath()
        {
            string envOut = Environment.GetEnvironmentVariable("REALMZ_PERF_OUT");
            if (!string.IsNullOrWhiteSpace(envOut))
            {
                return Path.GetFullPath(envOut.Trim());
            }

            string cursor = Path.GetFullPath(Application.dataPath);
            for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(cursor); depth++)
            {
                string scratchDir = Path.Combine(cursor, ".scratch");
                string remasterDir = Path.Combine(cursor, "remaster");
                if (Directory.Exists(scratchDir) || Directory.Exists(remasterDir))
                {
                    return Path.GetFullPath(Path.Combine(cursor, ".scratch", "runs", "perf_soak_report.json"));
                }

                DirectoryInfo parent = Directory.GetParent(cursor);
                cursor = parent != null ? parent.FullName : null;
            }

            return Path.GetFullPath(Path.Combine(Application.persistentDataPath, "perf_soak_report.json"));
        }
    }
}
