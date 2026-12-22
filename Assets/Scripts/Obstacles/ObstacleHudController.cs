using UnityEngine;
using UnityEngine.UI;

namespace SkyPad.Obstacles
{
    public class ObstacleHudController : MonoBehaviour
    {
        [SerializeField] private ObstacleStatsAggregator metricsAggregator;
        [SerializeField] private MoveToTargetObstacleAgent agent;
        [SerializeField] private Text statusText;

        public bool HasRequiredReferences => metricsAggregator != null && agent != null && statusText != null;

        public void ConfigureReferences(ObstacleStatsAggregator aggregator, MoveToTargetObstacleAgent targetAgent, Text label)
        {
            metricsAggregator = aggregator;
            agent = targetAgent;
            statusText = label;
        }

        public void SetAgent(MoveToTargetObstacleAgent targetAgent)
        {
            agent = targetAgent;
        }

        private void Awake()
        {
            if (Application.isBatchMode)
            {
                enabled = false;
                return;
            }
        }

        private void OnEnable()
        {
            if (Application.isBatchMode)
                return;
            if (metricsAggregator == null)
                metricsAggregator = FindAnyObjectByType<ObstacleStatsAggregator>();
            if (agent == null)
                agent = FindAnyObjectByType<MoveToTargetObstacleAgent>();
        }

        private void Update()
        {
            if (Application.isBatchMode || statusText == null || metricsAggregator == null)
                return;

            string mode = agent != null ? agent.CurrentModeName : "-";
            string experiment = agent != null ? agent.ExperimentLabel : "-";
            string lastOutcome = metricsAggregator.LastOutcome.HasValue
                ? metricsAggregator.LastOutcome.Value.ToString()
                : "-";
            statusText.text =
                $"Mode: {mode}\n" +
                $"Experiment: {experiment}\n" +
                $"Arenas: {metricsAggregator.ArenaCount}\n" +
                $"Episodes: {metricsAggregator.TotalEpisodes}\n" +
                $"Success: {metricsAggregator.SuccessRatePercent:F1}%\n" +
                $"Hit Obstacle: {metricsAggregator.ObstacleHitRatePercent:F1}%\n" +
                $"Fall: {metricsAggregator.FallRatePercent:F1}%\n" +
                $"Timeout: {metricsAggregator.TimeoutRatePercent:F1}%\n" +
                $"Avg Steps: {metricsAggregator.AverageSuccessSteps:F1}\n" +
                $"Avg Min Clearance: {metricsAggregator.AverageMinClearance:F2}\n" +
                $"Last Reward: {metricsAggregator.LastReward:F4}\n" +
                $"Last Outcome: {lastOutcome}";
        }
    }
}
