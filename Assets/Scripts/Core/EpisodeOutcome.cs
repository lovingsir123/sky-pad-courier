namespace SkyPad
{
    public enum EpisodeOutcome
    {
        Success,
        Fall,
        Timeout
    }

    public readonly struct EpisodeStats
    {
        public readonly int EpisodeIndex;
        public readonly EpisodeOutcome Outcome;
        public readonly int Steps;
        public readonly float CumulativeReward;
        public readonly float DurationSeconds;
        public readonly string RunLabel;
        public readonly string ModeLabel;

        public EpisodeStats(
            int episodeIndex,
            EpisodeOutcome outcome,
            int steps,
            float cumulativeReward,
            float durationSeconds,
            string runLabel,
            string modeLabel)
        {
            EpisodeIndex = episodeIndex;
            Outcome = outcome;
            Steps = steps;
            CumulativeReward = cumulativeReward;
            DurationSeconds = durationSeconds;
            RunLabel = runLabel;
            ModeLabel = modeLabel;
        }
    }
}
