using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SkyPad.Obstacles;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public class SkyPadObstacleValidator
{
    private int failureCount;
    private readonly HashSet<string> tags = new HashSet<string>();
    private readonly Dictionary<string, int> layers = new Dictionary<string, int>();
    private bool obstacleTagExists;
    private bool targetTagExists;
    private bool agentTagExists;

    [MenuItem("SkyPad/Validate Obstacles Scene")]
    public static void ValidateObstaclesScene()
    {
        new SkyPadObstacleValidator().Run();
    }

    private void Run()
    {
        failureCount = 0;
        LoadTagAndLayerSettings();
        CheckBaselineScene();
        CheckSceneAndSettings();
        CheckArenas();
        CheckGridSpacing();
        CheckHudAndAggregator();
        CheckSpawnerStress();
        CheckInputHandling();
        Finish();
    }

    private void LoadTagAndLayerSettings()
    {
        tags.Clear();
        layers.Clear();
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
            return;
        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty tagProperty = tagManager.FindProperty("tags");
        if (tagProperty != null)
        {
            for (int i = 0; i < tagProperty.arraySize; i++)
                tags.Add(tagProperty.GetArrayElementAtIndex(i).stringValue);
        }
        SerializedProperty layerProperty = tagManager.FindProperty("layers");
        if (layerProperty != null)
        {
            for (int i = 0; i < layerProperty.arraySize; i++)
            {
                string name = layerProperty.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrEmpty(name) && !layers.ContainsKey(name))
                    layers[name] = i;
            }
        }
        obstacleTagExists = tags.Contains("Obstacle");
        targetTagExists = tags.Contains("Target");
        agentTagExists = tags.Contains("Agent");
    }

    private void CheckBaselineScene()
    {
        const string baselinePath = "Assets/Scenes/MLAgents_MoveToTarget.unity";
        bool exists = File.Exists(baselinePath);
        Check("Baseline scene exists", exists, baselinePath);
        if (!exists)
            return;
        string text = File.ReadAllText(baselinePath);
        Check("Baseline scene keeps MoveToTarget behavior", text.Contains("m_BehaviorName: MoveToTarget") && !text.Contains("MoveToTargetObstacles"),
            "Baseline scene behavior name changed");
        Check("Baseline scene keeps 5 vector observations", text.Contains("VectorObservationSize: 5"),
            "Baseline VectorObservationSize changed");
        Check("Baseline scene keeps MaxStep 500", text.Contains("MaxStep: 500"),
            "Baseline MaxStep changed");
    }

    private void CheckSceneAndSettings()
    {
        Check("Target tag exists", tags.Contains("Target"), "Target tag missing from TagManager.asset");
        Check("Obstacle tag exists", tags.Contains("Obstacle"), "Obstacle tag missing from TagManager.asset");
        Check("Agent tag exists", tags.Contains("Agent"), "Agent tag missing from TagManager.asset");

        CheckUserLayer("Ground");
        CheckUserLayer("Agent");
        CheckUserLayer("Target");
        CheckUserLayer("Obstacle");
        Check("Physics.queriesHitTriggers true", Physics.queriesHitTriggers, "Physics.queriesHitTriggers is false");

        if (!File.Exists(SkyPadObstacleBuilder.ScenePath))
        {
            Check("Obstacles scene exists", false, SkyPadObstacleBuilder.ScenePath);
            return;
        }
        Scene scene = EditorSceneManager.OpenScene(SkyPadObstacleBuilder.ScenePath, OpenSceneMode.Single);
        Check("Obstacles scene loaded", scene.IsValid() && scene.isLoaded, SkyPadObstacleBuilder.ScenePath);
    }

    private void CheckUserLayer(string name)
    {
        int index;
        bool exists = layers.TryGetValue(name, out index);
        Check($"{name} layer exists", exists, $"{name} layer missing from TagManager.asset");
        Check($"{name} layer in user slots 8-31", exists && index >= 8 && index < 32,
            exists ? $"{name} layer is slot {index}" : "layer missing");
        Check($"{name} layer resolves", LayerMask.NameToLayer(name) >= 0, $"NameToLayer('{name}') returned -1");
    }

    private void CheckArenas()
    {
        ObstacleArenaSpawner[] arenas = Object.FindObjectsByType<ObstacleArenaSpawner>(
                FindObjectsInactive.Include)
            .OrderBy(a => GetArenaId(a))
            .ToArray();
        if (arenas.Length == 1)
        {
            Check("Single center obstacle arena exists",
                GetArenaId(arenas[0]) == 4 && arenas[0].gameObject.activeInHierarchy,
                $"area={GetArenaId(arenas[0])} active={arenas[0].gameObject.activeInHierarchy}");
        }
        else
        {
            Check("Nine obstacle arenas exist", arenas.Length == 9, $"{arenas.Length} arena(s) found");
        }
        if (arenas.Length == 0)
            return;

        int feedbackFailures = 0;
        for (int i = 0; i < arenas.Length; i++)
        {
            ObstacleArenaSpawner arena = arenas[i];
            string prefix = $"Arena[{GetArenaId(arena)}]";
            CheckObstacles(arena, prefix);
            CheckTarget(arena, prefix);
            CheckAgent(arena, prefix);
            ObstacleFeedbackController feedback = arena.GetComponent<ObstacleFeedbackController>();
            if (feedback == null || !feedback.HasRequiredReferences)
                feedbackFailures++;
        }
        Check("Every arena has valid ObstacleFeedbackController", feedbackFailures == 0,
            $"{feedbackFailures} arena(s) missing feedback references");
    }

    private static int GetArenaId(ObstacleArenaSpawner arena)
    {
        MoveToTargetObstacleAgent agent = arena.GetComponentInChildren<MoveToTargetObstacleAgent>(true);
        return agent != null ? agent.AreaId : 999;
    }

    private void CheckObstacles(ObstacleArenaSpawner arena, string prefix)
    {
        if (!obstacleTagExists)
        {
            Check($"{prefix} obstacles tagged Obstacle", false, "Obstacle tag missing");
            return;
        }

        Transform[] children = arena.GetComponentsInChildren<Transform>(true)
            .Where(t => t != null && t.parent == arena.transform && t.CompareTag("Obstacle"))
            .ToArray();
        Check($"{prefix} has >= 3 Obstacle pillars", children.Length >= 3, $"{children.Length} pillar(s) found");

        int badCollider = 0;
        int badLayer = 0;
        int badVisual = 0;
        int badRigidbody = 0;
        foreach (Transform obstacle in children)
        {
            Collider collider = obstacle.GetComponent<Collider>();
            if (collider == null || collider.isTrigger)
                badCollider++;
            if (LayerMask.LayerToName(obstacle.gameObject.layer) != "Obstacle")
                badLayer++;
            if (obstacle.GetComponent<Rigidbody>() != null)
                badRigidbody++;
            Transform visual = obstacle.Find("Visual");
            if (visual == null || visual.GetComponentsInChildren<Collider>(true).Length != 0)
                badVisual++;
        }
        Check($"{prefix} pillars have solid non-trigger root colliders", badCollider == 0, $"{badCollider} invalid collider(s)");
        Check($"{prefix} pillars are on Obstacle layer", badLayer == 0, $"{badLayer} wrong layer(s)");
        Check($"{prefix} pillars have no Rigidbody", badRigidbody == 0, $"{badRigidbody} Rigidbody(s) found");
        Check($"{prefix} pillar Visual children have zero colliders", badVisual == 0, $"{badVisual} invalid Visual child(ren)");
    }

    private void CheckTarget(ObstacleArenaSpawner arena, string prefix)
    {
        Transform target = arena.transform.Find("Target");
        Check($"{prefix} Target exists", target != null, "Target child missing");
        if (target == null)
            return;
        bool tagOk = targetTagExists && target.CompareTag("Target");
        Check($"{prefix} Target has Target tag", tagOk, $"tag is '{target.tag}'");
        Check($"{prefix} Target on Target layer", LayerMask.LayerToName(target.gameObject.layer) == "Target",
            $"layer is '{LayerMask.LayerToName(target.gameObject.layer)}'");
        Collider collider = target.GetComponent<Collider>();
        Check($"{prefix} Target has trigger collider", collider != null && collider.isTrigger,
            collider == null ? "No Collider on Target root" : "Collider.isTrigger is false");
        Transform visual = target.Find("Visual");
        Check($"{prefix} Target Visual has zero colliders",
            visual != null && visual.GetComponentsInChildren<Collider>(true).Length == 0,
            visual == null ? "Target/Visual missing" : "Target Visual has collider(s)");
    }

    private void CheckAgent(ObstacleArenaSpawner arena, string prefix)
    {
        MoveToTargetObstacleAgent agent = arena.GetComponentInChildren<MoveToTargetObstacleAgent>(true);
        Check($"{prefix} Agent exists", agent != null, "MoveToTargetObstacleAgent missing");
        if (agent == null)
            return;

        GameObject agentGo = agent.gameObject;
        bool layerOk = LayerMask.LayerToName(agentGo.layer) == "Agent";
        Check($"{prefix} Agent on Agent layer", layerOk, $"layer is '{LayerMask.LayerToName(agentGo.layer)}'");
        bool tagOk = agentTagExists && agentGo.CompareTag("Agent");
        Check($"{prefix} Agent has Agent tag", tagOk, $"tag is '{agentGo.tag}'");
        Check($"{prefix} Agent references assigned", agent.HasRequiredReferences, "arenaSpawner or targetTransform is null");

        Rigidbody body = agentGo.GetComponent<Rigidbody>();
        Check($"{prefix} Agent Rigidbody gravity", body != null && body.useGravity, "Rigidbody missing or useGravity false");
        if (body != null)
        {
            RigidbodyConstraints expected = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
            Check($"{prefix} Agent rotation frozen", (body.constraints & expected) == expected, $"Constraints are {body.constraints}");
        }

        Transform visual = agentGo.transform.Find("Visual");
        Check($"{prefix} Agent Visual has zero colliders",
            visual != null && visual.GetComponentsInChildren<Collider>(true).Length == 0,
            visual == null ? "Agent/Visual missing" : "Agent Visual has collider(s)");

        Check($"{prefix} MaxStep 600", agent.MaxStep == MoveToTargetObstacleAgent.DEFAULT_MAX_STEP, $"MaxStep is {agent.MaxStep}");

        BehaviorParameters behavior = agentGo.GetComponent<BehaviorParameters>();
        Check($"{prefix} Agent has BehaviorParameters", behavior != null, "BehaviorParameters missing");
        if (behavior != null)
        {
            Check($"{prefix} BehaviorName MoveToTargetObstacles", behavior.BehaviorName == MoveToTargetObstacleAgent.BEHAVIOR_NAME,
                $"BehaviorName is '{behavior.BehaviorName}'");
            Check($"{prefix} VectorObservationSize 7", behavior.BrainParameters.VectorObservationSize == MoveToTargetObstacleAgent.VECTOR_OBS_SIZE,
                $"VectorObservationSize is {behavior.BrainParameters.VectorObservationSize}");
            Check($"{prefix} NumStackedVectorObservations 1", behavior.BrainParameters.NumStackedVectorObservations == 1,
                $"NumStackedVectorObservations is {behavior.BrainParameters.NumStackedVectorObservations}");
            ActionSpec actionSpec = behavior.BrainParameters.ActionSpec;
            Check($"{prefix} NumContinuousActions 2", actionSpec.NumContinuousActions == MoveToTargetObstacleAgent.ACTION_COUNT,
                $"NumContinuousActions is {actionSpec.NumContinuousActions}");
            Check($"{prefix} NumDiscreteActions 0", actionSpec.NumDiscreteActions == 0,
                $"NumDiscreteActions is {actionSpec.NumDiscreteActions}");
            if (behavior.BehaviorType == BehaviorType.InferenceOnly)
                Check($"{prefix} InferenceOnly model assigned", behavior.Model != null, "BehaviorParameters.Model is null");
        }

        DecisionRequester requester = agentGo.GetComponent<DecisionRequester>();
        Check($"{prefix} Agent has DecisionRequester", requester != null, "DecisionRequester missing");
        if (requester != null)
        {
            Check($"{prefix} DecisionPeriod 5", requester.DecisionPeriod == MoveToTargetObstacleAgent.DEFAULT_DECISION_PERIOD,
                $"DecisionPeriod is {requester.DecisionPeriod}");
            Check($"{prefix} TakeActionsBetweenDecisions true", requester.TakeActionsBetweenDecisions,
                "TakeActionsBetweenDecisions is false");
        }

        RayPerceptionSensorComponent3D ray = agentGo.GetComponentInChildren<RayPerceptionSensorComponent3D>(true);
        Check($"{prefix} RayPerceptionSensorComponent3D exists", ray != null, "Ray perception sensor missing");
        if (ray != null)
        {
            bool tagsOk = ray.DetectableTags != null &&
                          ray.DetectableTags.Contains("Target") &&
                          ray.DetectableTags.Contains("Obstacle");
            Check($"{prefix} Ray detectable tags include Target and Obstacle", tagsOk, "Missing Target/Obstacle tag");
            Check($"{prefix} Ray rays per direction 6", ray.RaysPerDirection == 6, $"RaysPerDirection is {ray.RaysPerDirection}");
            Check($"{prefix} Ray max degrees 180", Mathf.Abs(ray.MaxRayDegrees - 180f) < 0.001f, $"MaxRayDegrees is {ray.MaxRayDegrees}");
            Check($"{prefix} Ray length 5.5", Mathf.Abs(ray.RayLength - 5.5f) < 0.001f, $"RayLength is {ray.RayLength}");
            Check($"{prefix} Ray sphere cast radius 0.2", Mathf.Abs(ray.SphereCastRadius - 0.2f) < 0.001f, $"SphereCastRadius is {ray.SphereCastRadius}");
            Check($"{prefix} Ray vertical offsets 0", Mathf.Abs(ray.StartVerticalOffset) < 0.001f && Mathf.Abs(ray.EndVerticalOffset) < 0.001f,
                $"Offsets are {ray.StartVerticalOffset}/{ray.EndVerticalOffset}");
            Check($"{prefix} Ray observation stacks 1", ray.ObservationStacks == 1, $"ObservationStacks is {ray.ObservationStacks}");
            Check($"{prefix} Ray batched raycasts true", ray.UseBatchedRaycasts, "UseBatchedRaycasts is false");

            int targetLayer = LayerMask.NameToLayer("Target");
            int obstacleLayer = LayerMask.NameToLayer("Obstacle");
            int agentLayer = LayerMask.NameToLayer("Agent");
            int groundLayer = LayerMask.NameToLayer("Ground");
            int mask = ray.RayLayerMask.value;
            bool includes = targetLayer >= 0 && obstacleLayer >= 0 &&
                            (mask & (1 << targetLayer)) != 0 && (mask & (1 << obstacleLayer)) != 0;
            bool excludes = (agentLayer < 0 || (mask & (1 << agentLayer)) == 0) &&
                            (groundLayer < 0 || (mask & (1 << groundLayer)) == 0);
            Check($"{prefix} RayLayerMask includes Target|Obstacle and excludes Agent|Ground", includes && excludes,
                $"RayLayerMask is {mask}");
        }
    }

    private void CheckGridSpacing()
    {
        ObstacleArenaSpawner[] arenas = Object.FindObjectsByType<ObstacleArenaSpawner>(
            FindObjectsInactive.Include);
        if (arenas.Length == 1)
        {
            Vector3 position = arenas[0].transform.position;
            Check("Single arena centered at origin",
                Mathf.Abs(position.x) < 0.01f && Mathf.Abs(position.z) < 0.01f,
                $"position={position}");
            return;
        }
        if (arenas.Length < 2)
        {
            Check("Grid spacing >= 18.0", false, "Not enough arenas");
            return;
        }
        List<float> xs = UniqueAxis(arenas.Select(a => a.transform.position.x));
        List<float> zs = UniqueAxis(arenas.Select(a => a.transform.position.z));
        float minSpacing = float.MaxValue;
        for (int i = 1; i < xs.Count; i++)
            minSpacing = Mathf.Min(minSpacing, xs[i] - xs[i - 1]);
        for (int i = 1; i < zs.Count; i++)
            minSpacing = Mathf.Min(minSpacing, zs[i] - zs[i - 1]);
        Check("Grid is 3x3 unique axes", xs.Count == 3 && zs.Count == 3, $"Unique X={xs.Count}, Z={zs.Count}");
        Check("Grid spacing >= 18.0", minSpacing >= SkyPadObstacleBuilder.GridSpacing - 0.001f,
            $"Minimum spacing is {minSpacing:F2}");
        const float rayLength = 5.5f;
        Check("Grid spacing > 2*RayLength+5.0 (16.0)", minSpacing > 2f * rayLength + 5f,
            $"Minimum spacing is {minSpacing:F2}");
    }

    private static List<float> UniqueAxis(IEnumerable<float> values)
    {
        List<float> sorted = values.OrderBy(v => v).ToList();
        List<float> unique = new List<float>();
        foreach (float value in sorted)
        {
            if (unique.Count == 0 || Mathf.Abs(value - unique[unique.Count - 1]) > 0.01f)
                unique.Add(value);
        }
        return unique;
    }

    private void CheckHudAndAggregator()
    {
        ObstacleStatsAggregator aggregator = Object.FindAnyObjectByType<ObstacleStatsAggregator>();
        Check("ObstacleStatsAggregator exists", aggregator != null, "Aggregator component missing");
        ObstacleHudController hud = Object.FindAnyObjectByType<ObstacleHudController>();
        Check("ObstacleHudController exists", hud != null, "HUD controller missing");
        if (hud != null)
            Check("ObstacleHudController references assigned", hud.HasRequiredReferences, "HUD missing aggregator/agent/Text");
    }

    private void CheckSpawnerStress()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SkyPadObstacleBuilder.PrefabPath);
        Check("Obstacle arena prefab exists", prefab != null, SkyPadObstacleBuilder.PrefabPath);
        if (prefab == null)
            return;

        GameObject temp = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (temp == null)
        {
            Check("Spawner stress test setup", false, "Failed to instantiate prefab");
            return;
        }
        try
        {
            ObstacleArenaSpawner spawner = temp.GetComponent<ObstacleArenaSpawner>();
            if (spawner == null || spawner.AgentTransform == null || spawner.TargetTransform == null || spawner.ObstacleTransforms == null)
            {
                Check("Spawner stress test setup", false, "Spawner references missing");
                return;
            }

            int violations = 0;
            string firstViolation = string.Empty;
            UnityEngine.Random.InitState(4242);
            for (int iteration = 0; iteration < 100; iteration++)
            {
                spawner.RandomizeLayout();
                Vector3 agentPos = spawner.AgentTransform.localPosition;
                Vector3 targetPos = spawner.TargetTransform.localPosition;
                Vector2 agent = new Vector2(agentPos.x, agentPos.z);
                Vector2 target = new Vector2(targetPos.x, targetPos.z);
                if (Vector2.Distance(agent, target) < 3.5f - 0.001f)
                {
                    violations++;
                    if (string.IsNullOrEmpty(firstViolation))
                        firstViolation = $"iter {iteration}: agent-target={Vector2.Distance(agent, target):F3}";
                }

                int count = Mathf.Min(spawner.ConfiguredObstacleCount, spawner.ObstacleTransforms.Length);
                for (int i = 0; i < count; i++)
                {
                    Transform obstacle = spawner.ObstacleTransforms[i];
                    if (obstacle == null)
                    {
                        violations++;
                        continue;
                    }
                    Vector3 op = obstacle.localPosition;
                    Vector2 obstaclePoint = new Vector2(op.x, op.z);
                    if (Mathf.Abs(op.x) > 3.2f + 0.001f || Mathf.Abs(op.z) > 3.2f + 0.001f)
                    {
                        violations++;
                        if (string.IsNullOrEmpty(firstViolation))
                            firstViolation = $"iter {iteration}: obstacle {i} out of range ({op.x:F3},{op.z:F3})";
                    }
                    if (Vector2.Distance(obstaclePoint, agent) < 2.0f - 0.001f)
                    {
                        violations++;
                        if (string.IsNullOrEmpty(firstViolation))
                            firstViolation = $"iter {iteration}: obstacle-agent={Vector2.Distance(obstaclePoint, agent):F3}";
                    }
                    if (Vector2.Distance(obstaclePoint, target) < 2.0f - 0.001f)
                    {
                        violations++;
                        if (string.IsNullOrEmpty(firstViolation))
                            firstViolation = $"iter {iteration}: obstacle-target={Vector2.Distance(obstaclePoint, target):F3}";
                    }
                    for (int j = i + 1; j < count; j++)
                    {
                        Transform other = spawner.ObstacleTransforms[j];
                        if (other == null)
                            continue;
                        Vector3 opj = other.localPosition;
                        Vector2 otherPoint = new Vector2(opj.x, opj.z);
                        if (Vector2.Distance(obstaclePoint, otherPoint) < 2.4f - 0.001f)
                        {
                            violations++;
                            if (string.IsNullOrEmpty(firstViolation))
                                firstViolation = $"iter {iteration}: obstacle-pair={Vector2.Distance(obstaclePoint, otherPoint):F3}";
                        }
                    }
                }
            }
            Check("Spawner 100-iteration stress test zero violations", violations == 0,
                $"violations={violations}; {firstViolation}");
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }

    private void CheckInputHandling()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ProjectSettings", "ProjectSettings.asset"));
        bool compatible = false;
        if (File.Exists(path))
        {
            string text = File.ReadAllText(path);
            Match match = Regex.Match(text, @"activeInputHandler:\s*(\d+)");
            if (match.Success)
                compatible = match.Groups[1].Value == "2";
        }
        Check("Active Input Handling Both (2)", compatible, $"Expected activeInputHandler: 2 in {path}");
    }

    private void Check(string name, bool condition, string detail)
    {
        if (condition)
        {
            Debug.Log($"[PASS] {name}");
        }
        else
        {
            failureCount++;
            Debug.Log($"[FAIL] {name}: {detail}");
        }
    }

    private void Finish()
    {
        if (failureCount == 0)
        {
            Debug.Log("[SkyPadObs] Validation PASSED (0 failures)");
            return;
        }
        Debug.LogError($"[SkyPadObs] Validation FAILED ({failureCount} failure(s))");
        if (Application.isBatchMode)
            EditorApplication.Exit(1);
    }
}
