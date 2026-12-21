using System;
using System.Globalization;
using System.IO;
using SkyPad;
using UnityEngine;

public class EpisodeMetricsLogger : MonoBehaviour
{
    [SerializeField] private MoveToTargetAgent agent;

    private StreamWriter writer;
    private string currentFilePath;
    private int bufferedSinceFlush;
    private int evalEpisodeLimit = 0;
    private bool autoQuitRequested;
    private int totalSteps;
    private int successSteps;
    private int successSamples;

    public int TotalEpisodes { get; private set; }
    public int SuccessCount { get; private set; }
    public int FallCount { get; private set; }
    public int TimeoutCount { get; private set; }
    public float LastReward { get; private set; }
    public EpisodeOutcome? LastOutcome { get; private set; }

    public float SuccessRatePercent => TotalEpisodes > 0 ? 100f * SuccessCount / TotalEpisodes : 0f;
    public float AverageSteps => TotalEpisodes > 0 ? (float)totalSteps / TotalEpisodes : 0f;
    public bool HasRequiredReferences => agent != null;

    public void ConfigureReferences(MoveToTargetAgent targetAgent)
    {
        agent = targetAgent;
    }

    private void Awake()
    {
        ParseEvalLimit();
    }

    private void ParseEvalLimit()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "-evalEpisodes", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                parsed > 0)
            {
                evalEpisodeLimit = parsed;
                break;
            }
        }
    }

    private void OnEnable()
    {
        if (agent == null)
            agent = FindFirstObjectByType<MoveToTargetAgent>();
        if (agent != null)
            agent.OnEpisodeCompleted += HandleEpisodeCompleted;
    }

    private void OnDisable()
    {
        if (agent != null)
            agent.OnEpisodeCompleted -= HandleEpisodeCompleted;
    }

    private void OnDestroy()
    {
        CloseWriter();
    }

    private void OnApplicationQuit()
    {
        CloseWriter();
    }

    private void HandleEpisodeCompleted(EpisodeStats stats)
    {
        TotalEpisodes++;
        totalSteps += stats.Steps;
        LastReward = stats.CumulativeReward;
        LastOutcome = stats.Outcome;

        switch (stats.Outcome)
        {
            case EpisodeOutcome.Success:
                SuccessCount++;
                successSteps += stats.Steps;
                successSamples++;
                break;
            case EpisodeOutcome.Fall:
                FallCount++;
                break;
            case EpisodeOutcome.Timeout:
                TimeoutCount++;
                break;
        }

        WriteRecord(stats);

        if (TotalEpisodes % 20 == 0)
        {
            Debug.Log($"[SkyPad] Episodes={TotalEpisodes} Success={SuccessCount} Fall={FallCount} Timeout={TimeoutCount} SuccessRate={SuccessRatePercent:F1}% AvgSteps={AverageSteps:F1}");
        }

        if (evalEpisodeLimit > 0 && TotalEpisodes >= evalEpisodeLimit && !autoQuitRequested)
        {
            autoQuitRequested = true;
            CloseWriter();
#if UNITY_EDITOR
            if (Application.isPlaying)
                UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(0);
#endif
        }
    }

    private void WriteRecord(EpisodeStats stats)
    {
        string logDirectory = ResolveLogDirectory();
        Directory.CreateDirectory(logDirectory);

        string prefix = Time.timeScale > 1.5f ? "train" : "eval";
        string safeLabel = Sanitize(stats.RunLabel);
        string safeMode = Sanitize(stats.ModeLabel);
        string path = Path.Combine(logDirectory, $"{prefix}_{safeLabel}_{safeMode}.csv");

        if (writer == null || currentFilePath != path)
        {
            CloseWriter();
            currentFilePath = path;
            bool writeHeader = !File.Exists(path) || new FileInfo(path).Length == 0;
            writer = new StreamWriter(path, true, System.Text.Encoding.UTF8);
            if (writeHeader)
            {
                writer.WriteLine("timestamp_iso,run_label,mode,episode,outcome,steps,cumulative_reward,duration_sec,step_penalty");
            }
            bufferedSinceFlush = 0;
        }

        string timestamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        string line = string.Join(",",
            timestamp,
            Csv(stats.RunLabel),
            Csv(stats.ModeLabel),
            stats.EpisodeIndex.ToString(CultureInfo.InvariantCulture),
            stats.Outcome.ToString(),
            stats.Steps.ToString(CultureInfo.InvariantCulture),
            stats.CumulativeReward.ToString("F5", CultureInfo.InvariantCulture),
            stats.DurationSeconds.ToString("F3", CultureInfo.InvariantCulture),
            agent != null ? agent.StepPenalty.ToString("F5", CultureInfo.InvariantCulture) : "0.00000");
        writer.WriteLine(line);

        bufferedSinceFlush++;
        if (bufferedSinceFlush >= 10)
        {
            writer.Flush();
            bufferedSinceFlush = 0;
        }
    }

    private static string ResolveLogDirectory()
    {
        if (Application.isEditor)
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
        return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Logs"));
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "Unknown";
        char[] buffer = value.ToCharArray();
        for (int i = 0; i < buffer.Length; i++)
        {
            char c = buffer[i];
            if (!char.IsLetterOrDigit(c) && c != '_' && c != '-')
                buffer[i] = '_';
        }
        return new string(buffer);
    }

    private static string Csv(string value)
    {
        if (value == null)
            return string.Empty;
        if (value.Contains(",") || value.Contains("\"") || value.Contains("\n"))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    private void CloseWriter()
    {
        if (writer == null)
            return;
        try
        {
            writer.Flush();
            writer.Dispose();
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[SkyPad] Failed to close metrics writer: {exception.Message}");
        }
        writer = null;
        currentFilePath = null;
        bufferedSinceFlush = 0;
    }
}
