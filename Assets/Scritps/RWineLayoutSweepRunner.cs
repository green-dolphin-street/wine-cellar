using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public class RWineLayoutSweepRunner : MonoBehaviour
{
    [Header("Headless / Background")]
    public bool forceRunInBackground = true;

    [Tooltip("If true, reduces rendering frequency heavily (URP/HDRP). Useful for speed-up when visuals are not needed.")]
    public bool disableRendering = true;

    [Tooltip("Higher value = render less often. 999999 means almost never render.")]
    public int renderFrameInterval = 999999;

    [Tooltip("If true and launched with --quitOnDone, the process exits when sweep finishes (useful for batchmode).")]
    public bool quitWhenDone = false;

    [Header("References")]
    public THzLinkManager linkManager;

    [Tooltip("Applies layout parameters and regenerates room/racks/IRS/transceivers")]
    public LayoutApplierBase layoutApplier;

    [Header("Sweep Grid")]
    public float[] aisleWidths = new float[] { 1.0f, 1.5f, 2.0f, 2.5f, 3.0f, 3.5f, 4.0f };
    public float[] ceilingHeights = new float[] { 3.0f, 4.0f, 5.0f };

    [Min(1)] public int repeatsPerPoint = 1;

    [Header("Warm-up / Stabilization")]
    [Tooltip("Warm-up runs executed and discarded at each (H_z, S_x) grid point.")]
    [Min(0)] public int warmupRunsPerGridPoint = 1;

    [Tooltip("If true, the first repeat at each grid point is marked as Rep=-1 (discarded from mean by default).")]
    public bool discardFirstRepeat = true;

    [Tooltip("If true, raw CSV also contains Rep=-1 rows (discarded repeats).")]
    public bool includeDiscardedInRawCsv = true;

    [Header("Stabilization waits (tune for speed)")]
    [Tooltip("Wait N frames after applying layout (Destroy/Instantiate settle).")]
    [Min(0)] public int stabilizeFramesAfterLayout = 2;

    [Tooltip("Wait N fixed steps after syncing transforms (physics broadphase / mesh cooking settle).")]
    [Min(0)] public int stabilizeFixedStepsAfterSync = 2;

    [Header("Seeds")]
    public int baseSeed = 123;
    public int seedStepPerRepeat = 1000;

    [Header("Output")]
    public string rawCsvName = "rwine_sweep_raw.csv";
    public string meanCsvName = "rwine_sweep_mean.csv";

    [Header("Run Control")]
    public bool autoRunOnPlay = false;

    [Header("Logging")]
    [Tooltip("If true, logs every repeat result. In Editor this can cause severe stalls.")]
    public bool verbosePerRepLog = false;

    [Tooltip("Logs progress once per grid point.")]
    public bool logPerGridPoint = true;

    private bool _isRunning = false;
    private Coroutine _co;

    void Start()
    {
        // 1) Command-line args first (avoid double-start paths)
        var args = Environment.GetCommandLineArgs();
        bool runFromCmd = Array.Exists(args, a => a == "--runSweep");
        quitWhenDone = Array.Exists(args, a => a == "--quitOnDone");

        // 2) Background / timing
        if (forceRunInBackground) Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        // 3) Rendering throttling (optional)
        if (disableRendering)
        {
            OnDemandRendering.renderFrameInterval = renderFrameInterval;

            // If visuals are not needed, disabling cameras reduces overhead in Editor/Player.
            var cams = FindObjectsByType<Camera>(FindObjectsSortMode.None);
            foreach (var c in cams) c.enabled = false;
        }

        // 4) Auto-run selection: one unified path
        bool shouldRun = runFromCmd || autoRunOnPlay;
        if (shouldRun) StartSweep();
    }

    [ContextMenu("Start Sweep")]
    public void StartSweep()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("Run in Play Mode.");
            return;
        }
        if (_isRunning) return;

        if (linkManager == null || layoutApplier == null)
        {
            Debug.LogError("Missing refs: linkManager/layoutApplier");
            return;
        }

        _isRunning = true;
        _co = StartCoroutine(SweepCoroutine());
    }

    [ContextMenu("Stop Sweep")]
    public void StopSweep()
    {
        if (!_isRunning) return;
        if (_co != null) StopCoroutine(_co);
        _co = null;
        _isRunning = false;
        Debug.Log("[Sweep] Stopped.");
    }

    private struct Row
    {
        public float Hz;
        public float Aisle;
        public int Rep;
        public int Total;
        public int Interfered;
        public float InterferedRatio;
        public float FreeRatio;
    }

    private IEnumerator SweepCoroutine()
    {
        // Reduce logging inside link manager (avoid Editor stalls)
        linkManager.logInterferedLinks = false;
        linkManager.logTopKInterferers = 0;
        linkManager.logSummary = false;

        var rows = new List<Row>(ceilingHeights.Length * aisleWidths.Length * repeatsPerPoint);

        for (int ih = 0; ih < ceilingHeights.Length; ih++)
        {
            float hz = ceilingHeights[ih];

            for (int ia = 0; ia < aisleWidths.Length; ia++)
            {
                float aw = aisleWidths[ia];

                linkManager.CleanupGeneratedObjects();
                yield return null;  // Destroy 반영
                yield return null;

                // 1) Apply layout
                yield return layoutApplier.ApplyLayout(hz, aw);

                // 2) Stabilization waits (tunable)
                for (int i = 0; i < stabilizeFramesAfterLayout; i++)
                    yield return null;

                Physics.SyncTransforms();

                for (int i = 0; i < stabilizeFixedStepsAfterSync; i++)
                    yield return new WaitForFixedUpdate();

                // 3) Warm-up runs (discarded)
                for (int w = 0; w < warmupRunsPerGridPoint; w++)
                {
                    linkManager.seed = baseSeed - 1000000 + w;

                    bool warmDone = false;
                    yield return linkManager.RunOnce(r => warmDone = true);
                    while (!warmDone) yield return null;
                }

                if (logPerGridPoint)
                    Debug.Log($"[Sweep] GridPoint start: Hz={hz:F2}, Aisle={aw:F2}");

                // 4) Repeats
                for (int rep = 0; rep < repeatsPerPoint; rep++)
                {
                    linkManager.seed = baseSeed + rep * seedStepPerRepeat;

                    bool done = false;
                    THzLinkManager.ExperimentResult result = default;

                    yield return linkManager.RunOnce(r =>
                    {
                        result = r;
                        done = true;
                    });
                    while (!done) yield return null;

                    int repId = rep;
                    if (discardFirstRepeat && repeatsPerPoint > 1 && rep == 0)
                        repId = -1;

                    float interferedRatio = (result.totalLinks > 0)
                        ? (float)result.interferedLinks / result.totalLinks
                        : 0f;

                    float freeRatio = 1f - interferedRatio;

                    rows.Add(new Row
                    {
                        Hz = hz,
                        Aisle = aw,
                        Rep = repId,
                        Total = result.totalLinks,
                        Interfered = result.interferedLinks,
                        InterferedRatio = interferedRatio,
                        FreeRatio = freeRatio
                    });

                    if (verbosePerRepLog)
                        Debug.Log($"[Sweep] Hz={hz:F2}, Aisle={aw:F2}, rep={rep} => free={freeRatio:P2} (total={result.totalLinks})");
                }
            }
        }

        // Save to project root
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        string rawPath = Path.Combine(projectRoot, rawCsvName);
        WriteRawCsv(rawPath, rows, includeDiscardedInRawCsv);
        Debug.Log($"[Sweep] Raw CSV saved: {rawPath}");

        string meanPath = Path.Combine(projectRoot, meanCsvName);
        WriteMeanCsv(meanPath, rows);
        Debug.Log($"[Sweep] Mean CSV saved: {meanPath}");

        Debug.Log("[Sweep] Done.");

        _isRunning = false;
        _co = null;

        if (quitWhenDone)
            Application.Quit(0);
    }

    private static void WriteRawCsv(string path, List<Row> rows, bool includeDiscarded)
    {
        var ci = CultureInfo.InvariantCulture;
        using (var sw = new StreamWriter(path, false))
        {
            sw.WriteLine("Hz,aisle_width,rep,total,interfered,interfered_ratio,free_ratio");
            foreach (var r in rows)
            {
                if (r.Rep < 0) continue; // discard 제외

                if (!includeDiscarded && r.Rep < 0) continue;

                sw.WriteLine(
                    $"{r.Hz.ToString(ci)}," +
                    $"{r.Aisle.ToString(ci)}," +
                    $"{r.Rep}," +
                    $"{r.Total}," +
                    $"{r.Interfered}," +
                    $"{r.InterferedRatio.ToString(ci)}," +
                    $"{r.FreeRatio.ToString(ci)}"
                );
            }
        }
    }

    private static void WriteMeanCsv(string path, List<Row> rows)
    {
        var ci = CultureInfo.InvariantCulture;

        // key = (Hz, Aisle)
        var sum = new Dictionary<(float, float), (float s, float s2, int n)>();

        foreach (var r in rows)
        {
            if (r.Rep < 0) continue; // discardFirstRepeat 반영

            var key = (r.Hz, r.Aisle);
            if (!sum.TryGetValue(key, out var acc))
                acc = (0f, 0f, 0);

            acc.s += r.FreeRatio;
            acc.s2 += r.FreeRatio * r.FreeRatio;
            acc.n += 1;
            sum[key] = acc;
        }

        using (var sw = new StreamWriter(path, false))
        {
            sw.WriteLine("Hz,aisle_width,free_mean,free_std,n");
            foreach (var kv in sum)
            {
                float hz = kv.Key.Item1;
                float aw = kv.Key.Item2;

                float mean = kv.Value.s / Mathf.Max(1, kv.Value.n);
                float var = kv.Value.s2 / Mathf.Max(1, kv.Value.n) - mean * mean;
                float std = Mathf.Sqrt(Mathf.Max(0f, var));

                sw.WriteLine(
                    $"{hz.ToString(ci)}," +
                    $"{aw.ToString(ci)}," +
                    $"{mean.ToString(ci)}," +
                    $"{std.ToString(ci)}," +
                    $"{kv.Value.n}"
                );
            }
        }
    }
}
