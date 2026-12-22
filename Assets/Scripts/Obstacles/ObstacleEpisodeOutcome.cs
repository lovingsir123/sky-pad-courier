using System;

namespace SkyPad.Obstacles
{
    public enum ObstacleEpisodeOutcome
    {
        Success,
        ObstacleHit,
        Fall,
        Timeout
    }

    public readonly struct ObstacleEpisodeStats
    {
        public readonly int EpisodeIndex;
        public readonly ObstacleEpisodeOutcome Outcome;
        public readonly int Steps;
        public readonly float CumulativeReward;
        public readonly float MinObstacleClearance;
        public readonly float DurationSeconds;
        public readonly string RunLabel;
        public readonly string ModeLabel;
        public readonly int AreaId;
        public readonly float StepPenalty;
        public readonly bool ProximityEnabled;

        public ObstacleEpisodeStats(
            int episodeIndex,
            ObstacleEpisodeOutcome outcome,
            int steps,
            float cumulativeReward,
            float minObstacleClearance,
            float durationSeconds,
            string runLabel,
            string modeLabel,
            int areaId,
            float stepPenalty,
            bool proximityEnabled)
        {
            EpisodeIndex = episodeIndex;
            Outcome = outcome;
            Steps = steps;
            CumulativeReward = cumulativeReward;
            MinObstacleClearance = minObstacleClearance;
            DurationSeconds = durationSeconds;
            RunLabel = runLabel;
            ModeLabel = modeLabel;
            AreaId = areaId;
            StepPenalty = stepPenalty;
            ProximityEnabled = proximityEnabled;
        }
    }
}
