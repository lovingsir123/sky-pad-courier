using UnityEngine;

namespace SkyPad.Obstacles
{
    public class ObstacleArenaSpawner : MonoBehaviour
    {
        [SerializeField] private int obstacleCount = 3;
        [SerializeField] private float agentTargetMinDist = 3.5f;
        [SerializeField] private float obstacleAgentMinDist = 2.0f;
        [SerializeField] private float obstacleTargetMinDist = 2.0f;
        [SerializeField] private float obstaclePairMinDist = 2.4f;
        [SerializeField] private float agentTargetSpawnRange = 4.0f;
        [SerializeField] private float obstacleSpawnRange = 3.2f;
        [SerializeField] private float spawnY = 0.5f;
        [SerializeField] private float obstacleHeight = 1.6f;
        [SerializeField] private bool useForcedInterposition = true;
        [SerializeField] private float interpositionProbability = 0.5f;
        [SerializeField] private bool useStaticObstacles = false;
        [SerializeField] private int maxSampleAttempts = 40;

        [SerializeField] private Transform agentTransform;
        [SerializeField] private Transform targetTransform;
        [SerializeField] private Transform[] obstacleTransforms;

        private static readonly Vector2[] FallbackObstacles =
        {
            new Vector2(-0.8f, -0.8f),
            new Vector2(1.2f, 1.2f),
            new Vector2(-1.8f, 1.8f)
        };

        public Transform AgentTransform => agentTransform;
        public Transform TargetTransform => targetTransform;
        public Transform[] ObstacleTransforms => obstacleTransforms;
        public bool UseStaticObstacles => useStaticObstacles;
        public int ConfiguredObstacleCount => obstacleCount;
        public float SpawnY => spawnY;
        public float ObstacleHeight => obstacleHeight;

        public void ConfigureReferences(Transform agent, Transform target, Transform[] obstacles)
        {
            agentTransform = agent;
            targetTransform = target;
            obstacleTransforms = obstacles;
        }

        public void SetStaticObstacles(bool staticObstacles)
        {
            useStaticObstacles = staticObstacles;
        }

        public void SetObstacleCount(int count)
        {
            int max = obstacleTransforms != null && obstacleTransforms.Length > 0 ? obstacleTransforms.Length : 1;
            obstacleCount = Mathf.Clamp(count, 1, max);
        }

        public void RandomizeLayout()
        {
            if (agentTransform == null || targetTransform == null || obstacleTransforms == null || obstacleTransforms.Length == 0)
                return;

            int count = Mathf.Clamp(obstacleCount, 1, obstacleTransforms.Length);
            Vector2 agentPoint = Vector2.zero;
            Vector2 targetPoint = Vector2.zero;
            Vector2[] obstaclePoints = new Vector2[count];
            bool found = false;

            if (useStaticObstacles)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = obstacleTransforms[i].localPosition;
                    obstaclePoints[i] = new Vector2(p.x, p.z);
                }

                for (int attempt = 0; attempt < maxSampleAttempts; attempt++)
                {
                    if (!TrySampleAgentTarget(out agentPoint, out targetPoint))
                        continue;
                    if (!PointsClearOfObstacles(agentPoint, targetPoint, obstaclePoints))
                        continue;
                    found = true;
                    break;
                }
            }
            else
            {
                bool forceInterposition = useForcedInterposition && Random.value < Mathf.Clamp01(interpositionProbability);
                for (int attempt = 0; attempt < maxSampleAttempts; attempt++)
                {
                    if (!TrySampleAgentTarget(out agentPoint, out targetPoint))
                        continue;
                    if (!TrySampleObstacles(agentPoint, targetPoint, obstaclePoints, count, forceInterposition))
                        continue;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                agentPoint = new Vector2(-3f, -3f);
                targetPoint = new Vector2(3f, 3f);
                if (!useStaticObstacles)
                {
                    for (int i = 0; i < count; i++)
                    {
                        obstaclePoints[i] = FallbackObstacles[Mathf.Min(i, FallbackObstacles.Length - 1)];
                    }
                }
                else
                {
                    // Keep pillars fixed, but fall back to a preset if the existing static layout is unusable.
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 existing = new Vector2(obstacleTransforms[i].localPosition.x, obstacleTransforms[i].localPosition.z);
                        if (PointInsideObstacleRange(existing))
                            obstaclePoints[i] = existing;
                        else
                            obstaclePoints[i] = FallbackObstacles[Mathf.Min(i, FallbackObstacles.Length - 1)];
                    }
                }
            }

            agentTransform.localPosition = new Vector3(agentPoint.x, spawnY, agentPoint.y);
            targetTransform.localPosition = new Vector3(targetPoint.x, spawnY, targetPoint.y);
            for (int i = 0; i < count; i++)
            {
                obstacleTransforms[i].localPosition = new Vector3(obstaclePoints[i].x, obstacleHeight * 0.5f, obstaclePoints[i].y);
            }
        }

        public float GetMinSurfaceDistanceToObstacles(Vector3 agentLocalPos, float agentRadius = 0.5f, float obstacleRadius = 0.5f)
        {
            if (obstacleTransforms == null || obstacleTransforms.Length == 0)
                return float.MaxValue;

            int count = Mathf.Clamp(obstacleCount, 1, obstacleTransforms.Length);
            float min = float.MaxValue;
            Vector2 agentXZ = new Vector2(agentLocalPos.x, agentLocalPos.z);
            for (int i = 0; i < count; i++)
            {
                Transform obstacle = obstacleTransforms[i];
                if (obstacle == null || !obstacle.gameObject.activeInHierarchy)
                    continue;
                Vector3 obstaclePos = obstacle.localPosition;
                Vector2 obstacleXZ = new Vector2(obstaclePos.x, obstaclePos.z);
                float surfaceGap = Vector2.Distance(agentXZ, obstacleXZ) - agentRadius - obstacleRadius;
                if (surfaceGap < min)
                    min = surfaceGap;
            }
            return min;
        }

        private bool TrySampleAgentTarget(out Vector2 agentPoint, out Vector2 targetPoint)
        {
            float range = Mathf.Max(0f, agentTargetSpawnRange);
            for (int attempt = 0; attempt < 80; attempt++)
            {
                agentPoint = new Vector2(Random.Range(-range, range), Random.Range(-range, range));
                targetPoint = new Vector2(Random.Range(-range, range), Random.Range(-range, range));
                if (Vector2.Distance(agentPoint, targetPoint) >= agentTargetMinDist)
                    return true;
            }
            agentPoint = new Vector2(-range, -range);
            targetPoint = new Vector2(range, range);
            return Vector2.Distance(agentPoint, targetPoint) >= agentTargetMinDist;
        }

        private bool TrySampleObstacles(Vector2 agentPoint, Vector2 targetPoint, Vector2[] obstaclePoints, int count, bool forceInterposition)
        {
            for (int i = 0; i < count; i++)
            {
                bool forceThis = i == 0 && forceInterposition;
                if (!TrySampleObstacle(agentPoint, targetPoint, obstaclePoints, i, forceThis))
                    return false;
            }
            return true;
        }

        private bool TrySampleObstacle(Vector2 agentPoint, Vector2 targetPoint, Vector2[] obstaclePoints, int index, bool forceInterposition)
        {
            float range = Mathf.Max(0f, obstacleSpawnRange);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                Vector2 point;
                if (forceInterposition)
                {
                    float t = Random.Range(0.25f, 0.75f);
                    Vector2 basePoint = Vector2.Lerp(agentPoint, targetPoint, t);
                    Vector2 line = targetPoint - agentPoint;
                    Vector2 perpendicular = line.sqrMagnitude > 1e-6f
                        ? new Vector2(-line.y, line.x).normalized
                        : Vector2.right;
                    point = basePoint + perpendicular * Random.Range(-0.6f, 0.6f);
                    point.x = Mathf.Clamp(point.x, -range, range);
                    point.y = Mathf.Clamp(point.y, -range, range);
                }
                else
                {
                    point = new Vector2(Random.Range(-range, range), Random.Range(-range, range));
                }

                if (Vector2.Distance(point, agentPoint) < obstacleAgentMinDist)
                    continue;
                if (Vector2.Distance(point, targetPoint) < obstacleTargetMinDist)
                    continue;

                bool pairOk = true;
                for (int other = 0; other < index; other++)
                {
                    if (Vector2.Distance(point, obstaclePoints[other]) < obstaclePairMinDist)
                    {
                        pairOk = false;
                        break;
                    }
                }
                if (!pairOk)
                    continue;

                obstaclePoints[index] = point;
                return true;
            }
            return false;
        }

        private bool PointsClearOfObstacles(Vector2 agentPoint, Vector2 targetPoint, Vector2[] obstaclePoints)
        {
            for (int i = 0; i < obstaclePoints.Length; i++)
            {
                if (Vector2.Distance(agentPoint, obstaclePoints[i]) < obstacleAgentMinDist)
                    return false;
                if (Vector2.Distance(targetPoint, obstaclePoints[i]) < obstacleTargetMinDist)
                    return false;
                for (int j = i + 1; j < obstaclePoints.Length; j++)
                {
                    if (Vector2.Distance(obstaclePoints[i], obstaclePoints[j]) < obstaclePairMinDist)
                        return false;
                }
            }
            return true;
        }

        private bool PointInsideObstacleRange(Vector2 point)
        {
            float range = obstacleSpawnRange + 0.001f;
            return Mathf.Abs(point.x) <= range && Mathf.Abs(point.y) <= range;
        }
    }
}
