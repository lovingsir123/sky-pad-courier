using System;
using System.IO;
using System.Text.RegularExpressions;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public class SkyPadSceneValidator
{
    private int failureCount;

    [MenuItem("SkyPad/Validate Project And Scene")]
    public static void ValidateProjectAndScene()
    {
        new SkyPadSceneValidator().Run();
    }

    private void Run()
    {
        failureCount = 0;
        if (!File.Exists(SkyPadProjectBuilder.ScenePath))
        {
            Check("Scene exists", false, SkyPadProjectBuilder.ScenePath);
            Finish();
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(SkyPadProjectBuilder.ScenePath, OpenSceneMode.Single);
        Check("Scene loaded", scene.IsValid() && scene.isLoaded, SkyPadProjectBuilder.ScenePath);

        CheckTargetTag();
        CheckTarget();
        CheckAgent();
        CheckVisualColliders();
        CheckReferences();
        CheckInputHandling();
        Finish();
    }

    private void CheckTargetTag()
    {
        bool tagExists = false;
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets != null && assets.Length > 0)
        {
            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty tags = tagManager.FindProperty("tags");
            if (tags != null)
            {
                for (int i = 0; i < tags.arraySize; i++)
                {
                    if (tags.GetArrayElementAtIndex(i).stringValue == "Target")
                    {
                        tagExists = true;
                        break;
                    }
                }
            }
        }
        Check("Target tag exists", tagExists, "Target tag missing from TagManager.asset");

        GameObject target = GameObject.Find("Target");
        Check("Target object exists", target != null, "No GameObject named Target");
        if (target != null)
            Check("Target tag assigned", target.CompareTag("Target"), $"Target tag is '{target.tag}'");
    }

    private void CheckTarget()
    {
        GameObject target = GameObject.Find("Target");
        if (target == null)
            return;
        Collider targetCollider = target.GetComponent<Collider>();
        Check("Target has trigger collider", targetCollider != null && targetCollider.isTrigger,
            targetCollider == null ? "No Collider on Target root" : "Collider.isTrigger is false");
        Transform visual = target.transform.Find("Visual");
        Check("Target Visual exists", visual != null, "Target/Visual missing");
    }

    private void CheckAgent()
    {
        GameObject agentGo = GameObject.Find("Agent");
        Check("Agent object exists", agentGo != null, "No GameObject named Agent");
        if (agentGo == null)
            return;

        Rigidbody body = agentGo.GetComponent<Rigidbody>();
        Check("Agent Rigidbody gravity", body != null && body.useGravity, "Rigidbody missing or useGravity false");
        if (body != null)
        {
            RigidbodyConstraints expected = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
            Check("Agent Rigidbody rotation frozen", (body.constraints & expected) == expected, $"Constraints are {body.constraints}");
        }

        MoveToTargetAgent agent = agentGo.GetComponent<MoveToTargetAgent>();
        Check("Agent has MoveToTargetAgent", agent != null, "MoveToTargetAgent missing");
        BehaviorParameters behavior = agentGo.GetComponent<BehaviorParameters>();
        Check("Agent has BehaviorParameters", behavior != null, "BehaviorParameters missing");
        Check("Agent has single BehaviorParameters", agentGo.GetComponents<BehaviorParameters>().Length == 1,
            $"{agentGo.GetComponents<BehaviorParameters>().Length} BehaviorParameters components found");
        DecisionRequester requester = agentGo.GetComponent<DecisionRequester>();
        Check("Agent has DecisionRequester", requester != null, "DecisionRequester missing");

        if (agent != null)
            Check("Agent MaxStep 500", agent.MaxStep == MoveToTargetAgent.DEFAULT_MAX_STEP, $"MaxStep is {agent.MaxStep}");

        if (behavior != null)
        {
            Check("BehaviorName MoveToTarget", behavior.BehaviorName == MoveToTargetAgent.BEHAVIOR_NAME, $"BehaviorName is '{behavior.BehaviorName}'");
            Check("VectorObservationSize 5", behavior.BrainParameters.VectorObservationSize == MoveToTargetAgent.OBSERVATION_SIZE,
                $"VectorObservationSize is {behavior.BrainParameters.VectorObservationSize}");
            Check("NumStackedVectorObservations 1", behavior.BrainParameters.NumStackedVectorObservations == 1,
                $"NumStackedVectorObservations is {behavior.BrainParameters.NumStackedVectorObservations}");
            ActionSpec actionSpec = behavior.BrainParameters.ActionSpec;
            Check("NumContinuousActions 2", actionSpec.NumContinuousActions == MoveToTargetAgent.CONTINUOUS_ACTION_COUNT,
                $"NumContinuousActions is {actionSpec.NumContinuousActions}");
            Check("NumDiscreteActions 0", actionSpec.NumDiscreteActions == 0,
                $"NumDiscreteActions is {actionSpec.NumDiscreteActions}");
            if (behavior.BehaviorType == BehaviorType.InferenceOnly)
                Check("InferenceOnly model assigned", behavior.Model != null, "BehaviorParameters.Model is null");
        }

        if (requester != null)
        {
            Check("DecisionPeriod 5", requester.DecisionPeriod == MoveToTargetAgent.DEFAULT_DECISION_PERIOD,
                $"DecisionPeriod is {requester.DecisionPeriod}");
            Check("TakeActionsBetweenDecisions true", requester.TakeActionsBetweenDecisions,
                "TakeActionsBetweenDecisions is false");
        }

        Transform visual = agentGo.transform.Find("Visual");
        Check("Agent Visual exists", visual != null, "Agent/Visual missing");
    }

    private void CheckVisualColliders()
    {
        GameObject agentGo = GameObject.Find("Agent");
        GameObject targetGo = GameObject.Find("Target");
        if (agentGo != null)
        {
            Transform visual = agentGo.transform.Find("Visual");
            if (visual != null)
            {
                Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
                Check("Agent Visual has zero colliders", colliders.Length == 0, $"{colliders.Length} collider(s) found");
            }
        }
        if (targetGo != null)
        {
            Transform visual = targetGo.transform.Find("Visual");
            if (visual != null)
            {
                Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
                Check("Target Visual has zero colliders", colliders.Length == 0, $"{colliders.Length} collider(s) found");
            }
        }
    }

    private void CheckReferences()
    {
        MoveToTargetAgent agent = Object.FindAnyObjectByType<MoveToTargetAgent>();
        Check("Agent targetTransform assigned", agent != null && agent.TargetTransform != null, "targetTransform is null");
        Check("Agent TrailRenderer assigned", Object.FindAnyObjectByType<TrailRenderer>() != null, "TrailRenderer missing");
        AudioSource[] sources = Object.FindObjectsByType<AudioSource>();
        Check("Agent has two AudioSources", sources != null && sources.Length >= 2, $"{sources?.Length ?? 0} AudioSource(s) found");

        EpisodeMetricsLogger logger = Object.FindAnyObjectByType<EpisodeMetricsLogger>();
        Check("EpisodeMetricsLogger assigned", logger != null && logger.HasRequiredReferences, "Logger missing or agent reference null");
        SkyPadFeedbackController feedback = Object.FindAnyObjectByType<SkyPadFeedbackController>();
        Check("Feedback controller assigned", feedback != null && feedback.HasRequiredReferences, "Feedback missing agent/trail/indicators/audio references");
        SkyPadHudController hud = Object.FindAnyObjectByType<SkyPadHudController>();
        Check("HUD controller assigned", hud != null && hud.HasRequiredReferences, "HUD missing logger/agent/Text references");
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
            Debug.Log($"[SkyPad] Validation PASSED (0 failures)");
            return;
        }
        Debug.LogError($"[SkyPad] Validation FAILED ({failureCount} failure(s))");
        if (Application.isBatchMode)
            EditorApplication.Exit(1);
    }
}
