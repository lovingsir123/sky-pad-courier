using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace SkyPad.Obstacles
{
    public class ObstacleStatsAggregator : MonoBehaviour
    {
        private readonly HashSet<int> arenaIds = new HashSet<int>();
        private readonly HashSet<MoveToTargetObstacleAgent> registeredAgents = new HashSet<MoveToTargetObstacleAgent>();
        private readonly object writerLock = new object();

        private StreamWriter writer;
        private string currentFilePath;
        private int bufferedSinceFlush;
        private int evalEpisodeLimit;
        private bool autoQuitRequested;
        private int arenaCount;
        private int successSteps;
        private int successSamples;
        private float clearanceSum;
        private int clearanceSamples;

        public int TotalEpisodes { get; private set; }
        public int SuccessCount { get; private set; }
        public int ObstacleHitCount { get; private set; }
        public int FallCount { get; private set; }
        public int TimeoutCount { get; private set; }
        public float LastReward { get; private set; }
        public ObstacleEpisodeOutcome? LastOutcome { get; private set; }
        public int ArenaCount => arenaCount > 0 ? arenaCount : arenaIds.Count;

        public float SuccessRatePercent => TotalEpisodes > 0 ? 100f * SuccessCount / TotalEpisodes : 0f;
        public float ObstacleHitRatePercent => TotalEpisodes > 0 ? 100f * ObstacleHitCount / TotalEpisodes : 0f;
        public float FallRatePercent => TotalEpisodes > 0 ? 100f * FallCount / TotalEpisodes : 0f;
        public float TimeoutRatePercent => TotalEpisodes > 0 ? 100f * TimeoutCount / TotalEpisodes : 0f;
        public float AverageSuccessSteps => successSamples > 0 ? (float)successSteps / successSamples : 0f;
        public float AverageMinClearance => clearanceSamples > 0 ? clearanceSum / clearanceSamples : 0f;

        private void Awake()
        {
            ParseEvalLimit();
        }

        private void Start()
        {
            RegisterAgents();
        }

        private void OnDestroy()
        {
            UnregisterAgents();
            CloseWriter();
        }

        private void OnApplicationQuit()
        {
            CloseWriter();
        }

        private void ParseEvalLimit()
        {
            string[] args = Environment.GetCommandLineArgs();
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

        private void RegisterAgents()
        {
            MoveToTargetObstacleAgent[] agents = FindObjectsByType<MoveToTargetObstacleAgent>();
            arenaCount = agents.Length;
            for (int i = 0; i < agents.Length; i++)
            {
                MoveToTargetObstacleAgent agent = agents[i];
                if (agent == null || registeredAgents.Contains(agent))
                    continue;
                agent.OnEpisodeCompleted += HandleEpisodeCompleted;
                registeredAgents.Add(agent);
            }
        }

        private void UnregisterAgents()
        {
            foreach (MoveToTargetObstacleAgent agent in registeredAgents)
            {
                if (agent != null)
                    agent.OnEpisodeCompleted -= HandleEpisodeCompleted;
            }
            registeredAgents.Clear();
        }

        private void HandleEpisodeCompleted(ObstacleEpisodeStats stats)
        {
            TotalEpisodes++;
            arenaIds.Add(stats.AreaId);
            LastReward = stats.CumulativeReward;
            LastOutcome = stats.Outcome;
            clearanceSum += stats.MinObstacleClearance;
            clearanceSamples++;

            switch (stats.Outcome)
            {
                case ObstacleEpisodeOutcome.Success:
                    SuccessCount++;
                    successSteps += stats.Steps;
                    successSamples++;
                    break;
                case ObstacleEpisodeOutcome.ObstacleHit:
                    ObstacleHitCount++;
                    break;
                case ObstacleEpisodeOutcome.Fall:
                    FallCount++;
                    break;
                case ObstacleEpisodeOutcome.Timeout:
                    TimeoutCount++;
                    break;
            }

            WriteRecord(stats);

            if (TotalEpisodes % 100 == 0)
            {
                Debug.Log($"[SkyPadObs] Episodes={TotalEpisodes} Success={SuccessCount} ObstacleHit={ObstacleHitCount} Fall={FallCount} Timeout={TimeoutCount} SuccessRate={SuccessRatePercent:F1}% AvgSuccessSteps={AverageSuccessSteps:F1}");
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

        private void WriteRecord(ObstacleEpisodeStats stats)
        {
            lock (writerLock)
            {
                string logDirectory = ResolveLogDirectory();
                Directory.CreateDirectory(logDirectory);

                string safeLabel = Sanitize(stats.RunLabel);
                string safeMode = Sanitize(stats.ModeLabel);
                string path = Path.Combine(logDirectory, $"obs_eval_{safeLabel}_{safeMode}.csv");

                if (writer == null || currentFilePath != path)
                {
                    CloseWriterUnlocked();
                    currentFilePath = path;
                    bool writeHeader = !File.Exists(path) || new FileInfo(path).Length == 0;
                    writer = new StreamWriter(path, true, System.Text.Encoding.UTF8);
                    if (writeHeader)
                    {
                        writer.WriteLine("timestamp_iso,run_label,mode,area_id,episode,outcome,steps,cumulative_reward,min_clearance,duration_sec,step_penalty,proximity_enabled");
                    }
                    bufferedSinceFlush = 0;
                }

                string timestamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                string line = string.Join(",",
                    timestamp,
                    Csv(stats.RunLabel),
                    Csv(stats.ModeLabel),
                    stats.AreaId.ToString(CultureInfo.InvariantCulture),
                    stats.EpisodeIndex.ToString(CultureInfo.InvariantCulture),
                    stats.Outcome.ToString(),
                    stats.Steps.ToString(CultureInfo.InvariantCulture),
                    stats.CumulativeReward.ToString("F5", CultureInfo.InvariantCulture),
                    stats.MinObstacleClearance.ToString("F4", CultureInfo.InvariantCulture),
                    stats.DurationSeconds.ToString("F3", CultureInfo.InvariantCulture),
                    stats.StepPenalty.ToString("F5", CultureInfo.InvariantCulture),
                    stats.ProximityEnabled ? "true" : "false");
                writer.WriteLine(line);

                bufferedSinceFlush++;
                if (bufferedSinceFlush >= 10)
                {
                    writer.Flush();
                    bufferedSinceFlush = 0;
                }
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
            lock (writerLock)
            {
                CloseWriterUnlocked();
            }
        }

        private void CloseWriterUnlocked()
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
                Debug.LogWarning($"[SkyPadObs] Failed to close metrics writer: {exception.Message}");
            }
            writer = null;
            currentFilePath = null;
            bufferedSinceFlush = 0;
        }
    }
}
