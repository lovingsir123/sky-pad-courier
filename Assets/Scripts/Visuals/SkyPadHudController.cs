using UnityEngine;
using UnityEngine.UI;

public class SkyPadHudController : MonoBehaviour
{
    [SerializeField] private EpisodeMetricsLogger metricsLogger;
    [SerializeField] private MoveToTargetAgent agent;
    [SerializeField] private Text statusText;

    public bool HasRequiredReferences => metricsLogger != null && agent != null && statusText != null;

    public void ConfigureReferences(EpisodeMetricsLogger logger, MoveToTargetAgent targetAgent, Text label)
    {
        metricsLogger = logger;
        agent = targetAgent;
        statusText = label;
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
        if (metricsLogger == null)
            metricsLogger = FindFirstObjectByType<EpisodeMetricsLogger>();
        if (agent == null)
            agent = FindFirstObjectByType<MoveToTargetAgent>();
    }

    private void Update()
    {
        if (Application.isBatchMode || statusText == null || metricsLogger == null || agent == null)
            return;

        string lastOutcome = metricsLogger.LastOutcome.HasValue ? metricsLogger.LastOutcome.Value.ToString() : "-";
        statusText.text =
            $"Mode: {agent.CurrentModeName}\n" +
            $"Experiment: {agent.ExperimentLabel}\n" +
            $"Step Penalty: {agent.StepPenalty:F4}\n" +
            $"Episode: {metricsLogger.TotalEpisodes}\n" +
            $"Success Rate: {metricsLogger.SuccessRatePercent:F1}%\n" +
            $"Avg Steps: {metricsLogger.AverageSteps:F1}\n" +
            $"Last Reward: {metricsLogger.LastReward:F4}\n" +
            $"Last Outcome: {lastOutcome}";
    }
}
