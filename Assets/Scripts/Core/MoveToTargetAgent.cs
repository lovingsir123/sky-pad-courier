using System;
using SkyPad;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MoveToTargetAgent : Agent
{
    public const string BEHAVIOR_NAME = "MoveToTarget";
    public const int OBSERVATION_SIZE = 5;
    public const int CONTINUOUS_ACTION_COUNT = 2;
    public const int DEFAULT_MAX_STEP = 500;
    public const int DEFAULT_DECISION_PERIOD = 5;

    [SerializeField] private Transform targetTransform;
    [SerializeField] private float moveForce = 15f;
    [SerializeField] private float spawnRange = 4f;
    [SerializeField] private float minSpawnDistance = 2f;
    [SerializeField] private float fallThresholdY = -0.5f;
    [SerializeField] private float maxArenaDistance = 12f;
    [SerializeField] private float targetReward = 1.0f;
    [SerializeField] private float fallPenalty = -1.0f;
    [SerializeField] private float stepPenalty = -0.001f;
    [SerializeField] private float progressShaping = 0f;
    [SerializeField] private string experimentLabel = "ExpA_Baseline";
    [SerializeField] private Transform visualTransform;
    [SerializeField] private float turnSpeed = 720f;

    public event Action OnEpisodeReset;
    public event Action<EpisodeStats> OnEpisodeCompleted;

    private Rigidbody agentRigidbody;
    private BehaviorParameters behaviorParameters;

    private bool episodeStarted;
    private bool episodeEndedExplicitly;
    private int episodeIndex;
    private int currentEpisodeSteps;
    private float currentEpisodePenalty;
    private float episodeStartTime;
    private float previousTargetDistance;
    private float initialAgentLocalY = 0.8f;
    private float initialTargetLocalY = 0.55f;
    private bool initialized;

    public string CurrentModeName
    {
        get
        {
            if (behaviorParameters == null)
                behaviorParameters = GetComponent<BehaviorParameters>();
            return behaviorParameters != null ? behaviorParameters.BehaviorType.ToString() : "Unknown";
        }
    }

    public string ExperimentLabel => experimentLabel;
    public float StepPenalty => stepPenalty;
    public float FallPenalty => fallPenalty;
    public float ProgressShaping => progressShaping;
    public Transform TargetTransform => targetTransform;

    public float HorizontalSpeed
    {
        get
        {
            if (agentRigidbody == null)
                return 0f;
            var velocity = agentRigidbody.linearVelocity;
            velocity.y = 0f;
            return velocity.magnitude;
        }
    }

    public void ConfigureReferences(Transform target)
    {
        targetTransform = target;
    }

    public void ConfigureExperiment(string label, float penalty, int maxStep, float newFallPenalty = -1.0f, float shaping = 0f)
    {
        if (!string.IsNullOrEmpty(label))
            experimentLabel = label;
        stepPenalty = penalty;
        MaxStep = maxStep;
        fallPenalty = newFallPenalty;
        progressShaping = shaping;
    }

    public override void Initialize()
    {
        base.Initialize();
        CacheComponents();
    }

    protected override void Awake()
    {
        base.Awake();
        CacheComponents();
    }

    private void CacheComponents()
    {
        if (initialized)
            return;
        initialized = true;
        agentRigidbody = GetComponent<Rigidbody>();
        behaviorParameters = GetComponent<BehaviorParameters>();
        if (behaviorParameters == null)
            behaviorParameters = gameObject.AddComponent<BehaviorParameters>();
        if (visualTransform == null)
            visualTransform = transform.Find("Visual");
        // Spawn at the collider's resting height so the agent does not visibly drop on reset.
        BoxCollider box = GetComponent<BoxCollider>();
        initialAgentLocalY = box != null ? box.size.y * 0.5f - box.center.y + 0.02f : 0.42f;
        if (targetTransform != null)
            initialTargetLocalY = targetTransform.localPosition.y;
    }

    public override void OnEpisodeBegin()
    {
        if (targetTransform == null)
        {
            Debug.LogError("[SkyPad] MoveToTargetAgent targetTransform is not assigned.");
            return;
        }

        if (episodeStarted && !episodeEndedExplicitly)
        {
            EmitEpisode(EpisodeOutcome.Timeout, currentEpisodeSteps, currentEpisodePenalty);
        }

        episodeIndex++;
        episodeStarted = true;
        episodeEndedExplicitly = false;
        currentEpisodeSteps = 0;
        currentEpisodePenalty = 0f;
        episodeStartTime = Time.time;

        Vector2 agentPoint;
        Vector2 targetPoint;
        int guard = 0;
        do
        {
            agentPoint = RandomPoint();
            targetPoint = RandomPoint();
            guard++;
        } while (Vector2.Distance(agentPoint, targetPoint) < minSpawnDistance && guard < 100);

        transform.localPosition = new Vector3(agentPoint.x, initialAgentLocalY, agentPoint.y);
        targetTransform.localPosition = new Vector3(targetPoint.x, initialTargetLocalY, targetPoint.y);
        previousTargetDistance = HorizontalDistanceToTarget();

        if (agentRigidbody == null)
            agentRigidbody = GetComponent<Rigidbody>();
        if (agentRigidbody != null)
        {
            agentRigidbody.linearVelocity = Vector3.zero;
            agentRigidbody.angularVelocity = Vector3.zero;
        }

        OnEpisodeReset?.Invoke();
    }

    private Vector2 RandomPoint()
    {
        float range = Mathf.Max(0f, spawnRange);
        return new Vector2(UnityEngine.Random.Range(-range, range), UnityEngine.Random.Range(-range, range));
    }

    private float HorizontalDistanceToTarget()
    {
        if (targetTransform == null)
            return 0f;
        Vector3 delta = targetTransform.localPosition - transform.localPosition;
        delta.y = 0f;
        return delta.magnitude;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (targetTransform == null || agentRigidbody == null)
        {
            for (int i = 0; i < OBSERVATION_SIZE; i++)
                sensor.AddObservation(0f);
            return;
        }

        Vector3 delta = targetTransform.localPosition - transform.localPosition;
        delta.y = 0f;
        float distance = delta.magnitude;
        Vector3 direction = distance > 1e-5f ? delta / distance : Vector3.zero;

        sensor.AddObservation(direction.x);
        sensor.AddObservation(direction.z);
        sensor.AddObservation(Mathf.Clamp01(distance / Mathf.Max(0.01f, maxArenaDistance)));
        sensor.AddObservation(agentRigidbody.linearVelocity.x);
        sensor.AddObservation(agentRigidbody.linearVelocity.z);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (episodeEndedExplicitly || targetTransform == null)
            return;

        if (agentRigidbody == null)
            agentRigidbody = GetComponent<Rigidbody>();

        if (transform.localPosition.y < fallThresholdY)
        {
            HandleFall();
            return;
        }

        var continuous = actions.ContinuousActions;
        float moveX = continuous.Length > 0 ? Mathf.Clamp(continuous[0], -1f, 1f) : 0f;
        float moveZ = continuous.Length > 1 ? Mathf.Clamp(continuous[1], -1f, 1f) : 0f;

        agentRigidbody.AddForce(new Vector3(moveX, 0f, moveZ) * moveForce, ForceMode.Force);

        if (progressShaping != 0f)
        {
            float distance = HorizontalDistanceToTarget();
            AddReward(progressShaping * (previousTargetDistance - distance));
            previousTargetDistance = distance;
        }

        currentEpisodeSteps++;
        AddReward(stepPenalty);
        currentEpisodePenalty += stepPenalty;
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var continuous = actionsOut.ContinuousActions;
        if (continuous.Length > 0)
            continuous[0] = Mathf.Clamp(Input.GetAxisRaw("Horizontal"), -1f, 1f);
        if (continuous.Length > 1)
            continuous[1] = Mathf.Clamp(Input.GetAxisRaw("Vertical"), -1f, 1f);
    }

    private void FixedUpdate()
    {
        if (!episodeStarted || episodeEndedExplicitly)
            return;
        if (transform.localPosition.y < fallThresholdY)
            HandleFall();
    }

    private void LateUpdate()
    {
        if (visualTransform == null || episodeEndedExplicitly)
            return;

        Vector3 direction = Vector3.zero;
        if (agentRigidbody != null)
        {
            Vector3 velocity = agentRigidbody.linearVelocity;
            velocity.y = 0f;
            if (velocity.sqrMagnitude > 0.04f)
                direction = velocity;
        }
        if (direction.sqrMagnitude < 0.0001f && targetTransform != null)
        {
            direction = targetTransform.localPosition - transform.localPosition;
            direction.y = 0f;
        }
        if (direction.sqrMagnitude < 0.0001f)
            return;

        // Visor is on local -Z, so point visual -Z toward movement/target.
        Quaternion targetRotation = Quaternion.LookRotation(-direction.normalized, Vector3.up);
        visualTransform.localRotation = Quaternion.RotateTowards(
            visualTransform.localRotation, targetRotation, turnSpeed * Time.deltaTime);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (episodeEndedExplicitly || other == null || !other.CompareTag("Target"))
            return;

        episodeEndedExplicitly = true;
        SetReward(targetReward);
        float finalReward = GetCumulativeReward();
        if (currentEpisodeSteps == 0)
            currentEpisodeSteps = Mathf.Max(1, StepCount);
        EmitEpisode(EpisodeOutcome.Success, currentEpisodeSteps, finalReward);
        EndEpisode();
    }

    private void HandleFall()
    {
        if (episodeEndedExplicitly)
            return;
        episodeEndedExplicitly = true;
        SetReward(fallPenalty);
        float finalReward = GetCumulativeReward();
        if (currentEpisodeSteps == 0)
            currentEpisodeSteps = Mathf.Max(1, StepCount);
        EmitEpisode(EpisodeOutcome.Fall, currentEpisodeSteps, finalReward);
        EndEpisode();
    }

    private void EmitEpisode(EpisodeOutcome outcome, int steps, float cumulativeReward)
    {
        var stats = new EpisodeStats(
            episodeIndex,
            outcome,
            steps,
            cumulativeReward,
            Mathf.Max(0f, Time.time - episodeStartTime),
            experimentLabel,
            CurrentModeName);
        OnEpisodeCompleted?.Invoke(stats);
    }
}
