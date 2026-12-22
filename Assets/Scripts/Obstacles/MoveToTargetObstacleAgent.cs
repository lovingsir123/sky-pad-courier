using System;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace SkyPad.Obstacles
{
    [RequireComponent(typeof(Rigidbody))]
    public class MoveToTargetObstacleAgent : Agent
    {
        public const string BEHAVIOR_NAME = "MoveToTargetObstacles";
        public const int VECTOR_OBS_SIZE = 7;
        public const int ACTION_COUNT = 2;
        public const int DEFAULT_MAX_STEP = 600;
        public const int DEFAULT_DECISION_PERIOD = 5;

        [SerializeField] private ObstacleArenaSpawner arenaSpawner;
        [SerializeField] private Transform targetTransform;
        [SerializeField] private float moveForce = 16f;
        [SerializeField] private float fallThresholdY = -0.5f;
        [SerializeField] private float targetReward = 1.0f;
        [SerializeField] private float obstaclePenalty = -1.0f;
        [SerializeField] private float fallPenalty = -1.0f;
        [SerializeField] private float stepPenalty = -0.001f;
        [SerializeField] private float progressShaping = 0f;
        [SerializeField] private bool enableProximityPenalty = false;
        [SerializeField] private float proximityThreshold = 0.55f;
        [SerializeField] private float proximityPenaltyPerStep = -0.002f;
        [SerializeField] private string experimentLabel = "ObsA_Sparse";
        [SerializeField] private int areaId = 0;
        [SerializeField] private Transform visualTransform;
        [SerializeField] private float turnSpeed = 720f;

        public event Action OnEpisodeReset;
        public event Action<ObstacleEpisodeStats> OnEpisodeCompleted;

        private Rigidbody agentRigidbody;
        private BehaviorParameters behaviorParameters;
        private bool episodeStarted;
        private bool episodeEndedExplicitly;
        private int episodeIndex;
        private int currentEpisodeSteps;
        private float currentEpisodeReward;
        private float episodeStartTime;
        private float minClearanceThisEpisode = float.MaxValue;
        private float previousTargetDistance;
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
        public float TargetReward => targetReward;
        public float ObstaclePenalty => obstaclePenalty;
        public float FallPenalty => fallPenalty;
        public float ProgressShaping => progressShaping;
        public bool ProximityEnabled => enableProximityPenalty;
        public int AreaId => areaId;
        public Transform TargetTransform => targetTransform;
        public ObstacleArenaSpawner ArenaSpawner => arenaSpawner;

        public bool HasRequiredReferences => arenaSpawner != null && targetTransform != null;

        public float HorizontalSpeed
        {
            get
            {
                if (agentRigidbody == null)
                    agentRigidbody = GetComponent<Rigidbody>();
                if (agentRigidbody == null)
                    return 0f;
                Vector3 velocity = agentRigidbody.linearVelocity;
                velocity.y = 0f;
                return velocity.magnitude;
            }
        }

        public void ConfigureReferences(ObstacleArenaSpawner spawner, Transform target, int id)
        {
            arenaSpawner = spawner;
            targetTransform = target;
            areaId = id;
        }

        public void ConfigureAreaId(int id)
        {
            areaId = id;
        }

        public void ConfigureExperiment(string label, float penalty, int maxStep, bool proximityEnabled, bool staticObstacles,
            int obstacleCount = 3, float fallPenaltyValue = -1f, float shaping = 0f)
        {
            if (!string.IsNullOrEmpty(label))
                experimentLabel = label;
            stepPenalty = penalty;
            fallPenalty = fallPenaltyValue;
            progressShaping = shaping;
            MaxStep = maxStep;
            enableProximityPenalty = proximityEnabled;
            if (arenaSpawner != null)
            {
                arenaSpawner.SetStaticObstacles(staticObstacles);
                arenaSpawner.SetObstacleCount(obstacleCount);
            }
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
            if (arenaSpawner == null)
                arenaSpawner = GetComponentInParent<ObstacleArenaSpawner>();
            if (targetTransform == null && arenaSpawner != null)
                targetTransform = arenaSpawner.TargetTransform;
            if (visualTransform == null)
                visualTransform = transform.Find("Visual");
        }

        public override void OnEpisodeBegin()
        {
            if (targetTransform == null || arenaSpawner == null)
            {
                Debug.LogError("[SkyPad] MoveToTargetObstacleAgent references are not assigned.");
                return;
            }

            if (episodeStarted && !episodeEndedExplicitly)
            {
                EmitEpisode(ObstacleEpisodeOutcome.Timeout, currentEpisodeSteps, currentEpisodeReward);
            }

            episodeIndex++;
            episodeStarted = true;
            episodeEndedExplicitly = false;
            currentEpisodeSteps = 0;
            currentEpisodeReward = 0f;
            episodeStartTime = Time.time;

            arenaSpawner.RandomizeLayout();

            if (agentRigidbody == null)
                agentRigidbody = GetComponent<Rigidbody>();
            if (agentRigidbody != null)
            {
                agentRigidbody.linearVelocity = Vector3.zero;
                agentRigidbody.angularVelocity = Vector3.zero;
            }
            transform.localRotation = Quaternion.identity;

            minClearanceThisEpisode = arenaSpawner.GetMinSurfaceDistanceToObstacles(transform.localPosition);
            previousTargetDistance = HorizontalDistanceToTarget();
            OnEpisodeReset?.Invoke();
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            if (targetTransform == null || agentRigidbody == null)
            {
                for (int i = 0; i < VECTOR_OBS_SIZE; i++)
                    sensor.AddObservation(0f);
                return;
            }

            Vector3 delta = targetTransform.localPosition - transform.localPosition;
            delta.y = 0f;
            float distance = delta.magnitude;
            Vector3 direction = distance > 1e-5f ? delta / distance : Vector3.zero;
            Vector3 localPos = transform.localPosition;
            Vector3 velocity = agentRigidbody.linearVelocity;

            sensor.AddObservation(direction.x);
            sensor.AddObservation(direction.z);
            sensor.AddObservation(Mathf.Clamp01(distance / 12f));
            sensor.AddObservation(velocity.x);
            sensor.AddObservation(velocity.z);
            sensor.AddObservation(Mathf.Clamp(localPos.x / 5f, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localPos.z / 5f, -1f, 1f));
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

            if (agentRigidbody != null)
                agentRigidbody.AddForce(new Vector3(moveX, 0f, moveZ) * moveForce, ForceMode.Force);

            if (progressShaping != 0f)
            {
                float distance = HorizontalDistanceToTarget();
                float shapingReward = progressShaping * (previousTargetDistance - distance);
                AddReward(shapingReward);
                currentEpisodeReward += shapingReward;
                previousTargetDistance = distance;
            }

            UpdateClearance();

            currentEpisodeSteps++;
            AddReward(stepPenalty);
            currentEpisodeReward += stepPenalty;

            if (enableProximityPenalty && arenaSpawner != null)
            {
                float surfaceDist = arenaSpawner.GetMinSurfaceDistanceToObstacles(transform.localPosition);
                if (surfaceDist < proximityThreshold)
                {
                    AddReward(proximityPenaltyPerStep);
                    currentEpisodeReward += proximityPenaltyPerStep;
                }
            }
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
            {
                HandleFall();
                return;
            }
            UpdateClearance();
        }

        private float HorizontalDistanceToTarget()
        {
            if (targetTransform == null)
                return 0f;
            Vector3 delta = targetTransform.localPosition - transform.localPosition;
            delta.y = 0f;
            return delta.magnitude;
        }

        private void UpdateClearance()
        {
            if (arenaSpawner == null)
                return;
            float clearance = arenaSpawner.GetMinSurfaceDistanceToObstacles(transform.localPosition);
            if (clearance < minClearanceThisEpisode)
                minClearanceThisEpisode = clearance;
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

            Quaternion targetRotation = Quaternion.LookRotation(-direction.normalized, Vector3.up);
            visualTransform.localRotation = Quaternion.RotateTowards(
                visualTransform.localRotation, targetRotation, turnSpeed * Time.deltaTime);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (episodeEndedExplicitly || collision == null || collision.collider == null)
                return;
            if (!collision.collider.CompareTag("Obstacle"))
                return;

            episodeEndedExplicitly = true;
            SetReward(obstaclePenalty);
            float finalReward = GetCumulativeReward();
            if (currentEpisodeSteps == 0)
                currentEpisodeSteps = Mathf.Max(1, StepCount);
            EmitEpisode(ObstacleEpisodeOutcome.ObstacleHit, currentEpisodeSteps, finalReward);
            EndEpisode();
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
            EmitEpisode(ObstacleEpisodeOutcome.Success, currentEpisodeSteps, finalReward);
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
            EmitEpisode(ObstacleEpisodeOutcome.Fall, currentEpisodeSteps, finalReward);
            EndEpisode();
        }

        private void EmitEpisode(ObstacleEpisodeOutcome outcome, int steps, float cumulativeReward)
        {
            float clearance = minClearanceThisEpisode == float.MaxValue ? 0f : minClearanceThisEpisode;
            var stats = new ObstacleEpisodeStats(
                episodeIndex,
                outcome,
                steps,
                cumulativeReward,
                clearance,
                Mathf.Max(0f, Time.time - episodeStartTime),
                experimentLabel,
                CurrentModeName,
                areaId,
                stepPenalty,
                enableProximityPenalty);
            OnEpisodeCompleted?.Invoke(stats);
        }
    }
}
