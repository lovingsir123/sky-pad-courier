using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SkyPad.Obstacles;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class SkyPadObstacleBuilder
{
    public const string ScenePath = "Assets/Scenes/MLAgents_SkyPad_Obstacles.unity";
    public const string PrefabPath = "Assets/Prefabs/SkyPadObstacleArea.prefab";
    public const string TrainerOutputDir = "Builds/SkyPadObstaclesTrainer";
    public const string TrainerExeName = "SkyPadObstaclesTrainer.exe";
    public const string AgentPhysicsMaterialPath = "Assets/Materials/SkyPadAgentFrictionless.physicMaterial";
    public const float GridSpacing = 18.0f;

    [MenuItem("SkyPad/Build Obstacles Scene")]
    public static void BuildObstaclesScene()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Models");
        EnsureFolder("Assets/Prefabs");
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/ThirdParty/Audio");
        EnsureFolder("Assets/ThirdParty/Models");
        EnsureFolder("Assets/ThirdParty/Textures");

        EnsureTag("Target");
        EnsureTag("Obstacle");
        EnsureTag("Agent");
        EnsureLayer("Ground");
        EnsureLayer("Agent");
        EnsureLayer("Target");
        EnsureLayer("Obstacle");
        EnsureQueriesHitTriggers();

        int groundLayer = RequireLayer("Ground");
        int agentLayer = RequireLayer("Agent");
        int targetLayer = RequireLayer("Target");
        int obstacleLayer = RequireLayer("Obstacle");

        Color groundColor = new Color(0.07f, 0.10f, 0.16f, 1f);
        Color borderColor = new Color(0.95f, 0.45f, 0.08f, 1f);
        Color agentColor = new Color(0f, 0.75f, 1f, 1f);
        Color agentDark = new Color(0.03f, 0.12f, 0.22f, 1f);
        Color targetColor = new Color(0f, 1f, 0.5f, 1f);
        Color beamColor = new Color(0f, 1f, 0.5f, 0.25f);
        Color hazardColor = new Color(1f, 0.23f, 0.19f, 1f);
        Color hazardWarningColor = new Color(1f, 0.7f, 0.05f, 1f);

        Material groundMaterial = CreateOrUpdateMaterial("SkyPadObstacleGround", groundColor, false, null, false);
        Material borderMaterial = CreateOrUpdateMaterial("SkyPadObstacleBorder", borderColor, true, borderColor, false);
        Material agentMaterial = CreateOrUpdateMaterial("SkyPadObstacleAgent", agentColor, true, agentColor * 0.4f, false);
        Material agentDarkMaterial = CreateOrUpdateMaterial("SkyPadObstacleAgentVisor", agentDark, false, null, false);
        Material targetMaterial = CreateOrUpdateMaterial("SkyPadObstacleTarget", targetColor, true, targetColor, false);
        Material beamMaterial = CreateOrUpdateMaterial("SkyPadObstacleBeam", beamColor, true, beamColor, true);
        Material hazardMaterial = CreateOrUpdateMaterial("SkyPadObstacleHazard", hazardColor, true, hazardColor * 0.45f, false);
        Material hazardWarningMaterial = CreateOrUpdateMaterial("SkyPadObstacleHazardWarning", hazardWarningColor, true, hazardWarningColor * 0.6f, false);
        Material skyMaterial = CreateSkyboxMaterial();

        if (skyMaterial != null)
            RenderSettings.skybox = skyMaterial;

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject arenaRoot = new GameObject("SkyPadObstacleArea");
        ObstacleArenaSpawner spawner = arenaRoot.AddComponent<ObstacleArenaSpawner>();
        ObstacleFeedbackController feedback = arenaRoot.AddComponent<ObstacleFeedbackController>();

        GameObject ground = CreatePrimitive(PrimitiveType.Plane, "Ground", arenaRoot.transform,
            Vector3.zero, Vector3.one, groundMaterial, false);
        ground.layer = groundLayer;
        ground.isStatic = true;

        Renderer[] indicators = new Renderer[5];
        indicators[0] = ground.GetComponent<Renderer>();
        indicators[1] = CreateBorder("BorderNorth", arenaRoot.transform, new Vector3(0f, 0.03f, 4.925f), new Vector3(10f, 0.04f, 0.15f), borderMaterial, groundLayer).GetComponent<Renderer>();
        indicators[2] = CreateBorder("BorderSouth", arenaRoot.transform, new Vector3(0f, 0.03f, -4.925f), new Vector3(10f, 0.04f, 0.15f), borderMaterial, groundLayer).GetComponent<Renderer>();
        indicators[3] = CreateBorder("BorderEast", arenaRoot.transform, new Vector3(4.925f, 0.03f, 0f), new Vector3(0.15f, 0.04f, 10f), borderMaterial, groundLayer).GetComponent<Renderer>();
        indicators[4] = CreateBorder("BorderWest", arenaRoot.transform, new Vector3(-4.925f, 0.03f, 0f), new Vector3(0.15f, 0.04f, 10f), borderMaterial, groundLayer).GetComponent<Renderer>();

        GameObject agentGo = new GameObject("Agent");
        agentGo.transform.SetParent(arenaRoot.transform, false);
        agentGo.transform.localPosition = new Vector3(-3f, 0.5f, -3f);
        agentGo.tag = "Agent";
        agentGo.layer = agentLayer;

        Rigidbody agentRigidbody = agentGo.AddComponent<Rigidbody>();
        agentRigidbody.mass = 1f;
        agentRigidbody.useGravity = true;
        agentRigidbody.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
        agentRigidbody.linearDamping = 0.5f;
        agentRigidbody.angularDamping = 0.5f;

        BoxCollider agentCollider = agentGo.AddComponent<BoxCollider>();
        agentCollider.size = new Vector3(0.8f, 0.8f, 0.8f);
        agentCollider.center = Vector3.zero;
        agentCollider.sharedMaterial = CreateOrUpdateFrictionlessMaterial();

        MoveToTargetObstacleAgent agent = agentGo.AddComponent<MoveToTargetObstacleAgent>();
        BehaviorParameters behaviorParameters = agentGo.GetComponent<BehaviorParameters>();
        if (behaviorParameters == null)
            behaviorParameters = agentGo.AddComponent<BehaviorParameters>();
        ConfigureBehavior(behaviorParameters, MoveToTargetObstacleAgent.BEHAVIOR_NAME,
            MoveToTargetObstacleAgent.VECTOR_OBS_SIZE, MoveToTargetObstacleAgent.ACTION_COUNT, BehaviorType.Default);

        DecisionRequester decisionRequester = agentGo.AddComponent<DecisionRequester>();
        decisionRequester.DecisionPeriod = MoveToTargetObstacleAgent.DEFAULT_DECISION_PERIOD;
        decisionRequester.DecisionStep = 0;
        decisionRequester.TakeActionsBetweenDecisions = true;
        agent.MaxStep = MoveToTargetObstacleAgent.DEFAULT_MAX_STEP;

        RayPerceptionSensorComponent3D raySensor = agentGo.AddComponent<RayPerceptionSensorComponent3D>();
        raySensor.DetectableTags = new List<string> { "Target", "Obstacle" };
        raySensor.RaysPerDirection = 6;
        raySensor.MaxRayDegrees = 180f;
        raySensor.RayLength = 5.5f;
        raySensor.SphereCastRadius = 0.2f;
        raySensor.StartVerticalOffset = 0f;
        raySensor.EndVerticalOffset = 0f;
        raySensor.ObservationStacks = 1;
        raySensor.UseBatchedRaycasts = true;
        raySensor.RayLayerMask = (1 << targetLayer) | (1 << obstacleLayer);

        GameObject agentVisual = new GameObject("Visual");
        agentVisual.transform.SetParent(agentGo.transform, false);
        if (!TryInstantiateThirdPartyModel(new[] { "drone", "agent" }, agentVisual.transform, "Assets/ThirdParty/Models"))
        {
            CreatePrimitive(PrimitiveType.Cylinder, "Body", agentVisual.transform, Vector3.zero,
                new Vector3(0.7f, 0.3f, 0.7f), agentMaterial, true);
            CreatePrimitive(PrimitiveType.Sphere, "Visor", agentVisual.transform, new Vector3(0f, 0.12f, -0.32f),
                new Vector3(0.48f, 0.16f, 0.14f), agentDarkMaterial, true);
            CreatePrimitive(PrimitiveType.Cylinder, "Ring", agentVisual.transform, new Vector3(0f, -0.18f, 0f),
                new Vector3(0.92f, 0.035f, 0.92f), agentMaterial, true);
        }

        TrailRenderer trail = agentGo.AddComponent<TrailRenderer>();
        trail.time = 1.5f;
        trail.startWidth = 0.22f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.material = agentMaterial;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = true;

        AudioClip hoverClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "hover", "hum", "loop");
        AudioClip spawnClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "drop", "reset", "spawn");
        AudioClip successClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "confirm", "success");
        AudioClip obstacleHitClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "error", "zap", "laser");
        AudioClip fallClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "fall", "fail", "error");
        AudioClip timeoutClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "timeout", "time_up", "times_up");

        AudioSource hoverSource = agentGo.AddComponent<AudioSource>();
        hoverSource.loop = true;
        hoverSource.playOnAwake = false;
        hoverSource.spatialBlend = 0.4f;
        hoverSource.volume = 0.18f;
        hoverSource.clip = hoverClip;

        AudioSource sfxSource = agentGo.AddComponent<AudioSource>();
        sfxSource.loop = false;
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0.3f;

        GameObject targetGo = new GameObject("Target");
        targetGo.transform.SetParent(arenaRoot.transform, false);
        targetGo.transform.localPosition = new Vector3(3f, 0.5f, 3f);
        targetGo.tag = "Target";
        targetGo.layer = targetLayer;

        SphereCollider targetCollider = targetGo.AddComponent<SphereCollider>();
        targetCollider.radius = 0.7f;
        targetCollider.center = new Vector3(0f, 0.4f, 0f);
        targetCollider.isTrigger = true;

        GameObject targetVisual = new GameObject("Visual");
        targetVisual.transform.SetParent(targetGo.transform, false);
        if (!TryInstantiateThirdPartyModel(new[] { "beacon", "target" }, targetVisual.transform, "Assets/ThirdParty/Models"))
        {
            CreatePrimitive(PrimitiveType.Cylinder, "Beacon", targetVisual.transform, Vector3.zero,
                new Vector3(0.5f, 0.5f, 0.5f), targetMaterial, true);
            GameObject beam = CreatePrimitive(PrimitiveType.Cylinder, "Beam", targetVisual.transform,
                new Vector3(0f, 2.2f, 0f), new Vector3(0.18f, 2.2f, 0.18f), beamMaterial, true);
            Renderer beamRenderer = beam.GetComponent<Renderer>();
            if (beamRenderer != null)
                beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        Vector2[] initialObstaclePositions =
        {
            new Vector2(-0.8f, -0.8f),
            new Vector2(1.2f, 1.2f),
            new Vector2(-1.8f, 1.8f)
        };
        Transform[] obstacleTransforms = new Transform[3];
        Renderer[] obstacleRenderers = new Renderer[3];
        for (int i = 0; i < 3; i++)
        {
            GameObject obstacleGo = new GameObject($"Obstacle_{i}");
            obstacleGo.transform.SetParent(arenaRoot.transform, false);
            obstacleGo.transform.localPosition = new Vector3(initialObstaclePositions[i].x, 0.8f, initialObstaclePositions[i].y);
            obstacleGo.tag = "Obstacle";
            obstacleGo.layer = obstacleLayer;
            BoxCollider obstacleCollider = obstacleGo.AddComponent<BoxCollider>();
            obstacleCollider.size = new Vector3(1.0f, 1.6f, 1.0f);
            obstacleCollider.center = Vector3.zero;
            obstacleCollider.isTrigger = false;

            GameObject obstacleVisual = new GameObject("Visual");
            obstacleVisual.transform.SetParent(obstacleGo.transform, false);
            if (!TryInstantiateThirdPartyModel(new[] { "pillar", "obstacle", "barrel" }, obstacleVisual.transform, "Assets/ThirdParty/Models"))
            {
                GameObject pillar = CreatePrimitive(PrimitiveType.Cube, "Pillar", obstacleVisual.transform,
                    Vector3.zero, new Vector3(1.0f, 1.6f, 1.0f), hazardMaterial, true);
                CreatePrimitive(PrimitiveType.Cube, "WarningBase", obstacleVisual.transform,
                    new Vector3(0f, -0.75f, 0f), new Vector3(1.12f, 0.1f, 1.12f), hazardWarningMaterial, true);
                obstacleRenderers[i] = pillar.GetComponent<Renderer>();
            }
            else
            {
                obstacleRenderers[i] = obstacleVisual.GetComponentInChildren<Renderer>();
            }
            obstacleTransforms[i] = obstacleGo.transform;
        }

        spawner.ConfigureReferences(agentGo.transform, targetGo.transform, obstacleTransforms);
        agent.ConfigureReferences(spawner, targetGo.transform, 0);
        agent.ConfigureExperiment("ObsA_Sparse", -0.001f, MoveToTargetObstacleAgent.DEFAULT_MAX_STEP, false, false, 3);
        feedback.ConfigureReferences(agent, trail, indicators, obstacleRenderers, hoverSource, sfxSource,
            spawnClip, successClip, obstacleHitClip, fallClip, timeoutClip);

        EditorUtility.SetDirty(spawner);
        EditorUtility.SetDirty(agent);
        EditorUtility.SetDirty(behaviorParameters);
        EditorUtility.SetDirty(decisionRequester);
        EditorUtility.SetDirty(raySensor);
        EditorUtility.SetDirty(feedback);
        AssetDatabase.SaveAssets();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(arenaRoot, PrefabPath);
        if (prefab == null)
            throw new Exception($"Failed to save obstacle arena prefab: {PrefabPath}");
        Object.DestroyImmediate(arenaRoot);

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject gridRoot = new GameObject("ObstacleGrid");

        MoveToTargetObstacleAgent firstAgent = null;
        int areaId = 0;
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                float x = (col - 1) * GridSpacing;
                float z = (row - 1) * GridSpacing;
                GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (instance == null)
                    throw new Exception("Failed to instantiate obstacle arena prefab.");
                instance.name = $"SkyPadObstacleArea_{areaId}";
                instance.transform.SetParent(gridRoot.transform, false);
                instance.transform.localPosition = new Vector3(x, 0f, z);
                instance.transform.localRotation = Quaternion.identity;

                MoveToTargetObstacleAgent instanceAgent = instance.GetComponentInChildren<MoveToTargetObstacleAgent>(true);
                if (instanceAgent != null)
                {
                    instanceAgent.ConfigureAreaId(areaId);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instanceAgent);
                    if (firstAgent == null)
                        firstAgent = instanceAgent;
                }
                areaId++;
            }
        }

        GameObject aggregatorGo = new GameObject("ObstacleStatsAggregator");
        ObstacleStatsAggregator aggregator = aggregatorGo.AddComponent<ObstacleStatsAggregator>();

        GameObject cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        Camera camera = cameraGo.AddComponent<Camera>();
        cameraGo.transform.position = new Vector3(0f, 15f, -12f);
        cameraGo.transform.LookAt(new Vector3(0f, 0.5f, 0f));
        camera.fieldOfView = 55f;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.backgroundColor = new Color(0.03f, 0.05f, 0.10f, 1f);
        cameraGo.AddComponent<AudioListener>();

        GameObject lightGo = new GameObject("Directional Light");
        Light directionalLight = lightGo.AddComponent<Light>();
        directionalLight.type = LightType.Directional;
        directionalLight.intensity = 1.3f;
        directionalLight.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        GameObject canvasGo = new GameObject("HUD Canvas");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasGo.AddComponent<GraphicRaycaster>();

        GameObject textGo = new GameObject("StatusText");
        textGo.transform.SetParent(canvasGo.transform, false);
        Text statusText = textGo.AddComponent<Text>();
        statusText.font = LoadBuiltinFont();
        statusText.fontSize = 20;
        statusText.color = Color.white;
        statusText.alignment = TextAnchor.UpperLeft;
        statusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        statusText.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(0f, 1f);
        textRect.pivot = new Vector2(0f, 1f);
        textRect.anchoredPosition = new Vector2(24f, -24f);
        textRect.sizeDelta = new Vector2(700f, 380f);
        ObstacleHudController hud = canvasGo.AddComponent<ObstacleHudController>();
        hud.ConfigureReferences(aggregator, firstAgent, statusText);

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new Exception($"Failed to save scene at {ScenePath}");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[SkyPadObs] Built obstacles scene: {ScenePath} (9 arenas, spacing {GridSpacing})");
    }

    [MenuItem("SkyPad/Configure Obstacles From CLI")]
    public static void ConfigureObstaclesFromCli()
    {
        ConfigureObstacles(Environment.GetCommandLineArgs());
    }

    public static void ConfigureObstacles(string[] args)
    {
        string runLabelArg = GetArg(args, "-runLabel");
        string obstacleCountArg = GetArg(args, "-obstacleCount");
        string stepPenaltyArg = GetArg(args, "-stepPenalty");
        string fallPenaltyArg = GetArg(args, "-fallPenalty");
        string progressShapingArg = GetArg(args, "-progressShaping");
        string maxStepArg = GetArg(args, "-maxStep");
        string decisionArg = GetArg(args, "-decisionPeriod");
        string behaviorArg = GetArg(args, "-behaviorType");
        string modelPath = GetArg(args, "-modelPath");

        if (!File.Exists(ScenePath))
            throw new FileNotFoundException($"Scene not found: {ScenePath}. Run BuildObstaclesScene first.");

        bool singleArea = ParseBoolArg(args, "-singleArea", false);
        if (!singleArea)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int existingArenas = Object.FindObjectsByType<ObstacleArenaSpawner>(FindObjectsInactive.Include).Length;
            if (existingArenas < 9)
            {
                BuildObstaclesScene();
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        MoveToTargetObstacleAgent[] agents = Object.FindObjectsByType<MoveToTargetObstacleAgent>(
                FindObjectsInactive.Include)
            .OrderBy(a => a.AreaId)
            .ToArray();
        if (agents.Length == 0)
            throw new Exception("No MoveToTargetObstacleAgent found in obstacles scene.");

        MoveToTargetObstacleAgent firstAgent = agents[0];
        ObstacleArenaSpawner firstSpawner = firstAgent.ArenaSpawner != null
            ? firstAgent.ArenaSpawner
            : firstAgent.GetComponentInParent<ObstacleArenaSpawner>();

        string runLabel = string.IsNullOrEmpty(runLabelArg) ? firstAgent.ExperimentLabel : runLabelArg;
        float stepPenalty = firstAgent.StepPenalty;
        if (!string.IsNullOrEmpty(stepPenaltyArg) &&
            !float.TryParse(stepPenaltyArg, NumberStyles.Float, CultureInfo.InvariantCulture, out stepPenalty))
            throw new ArgumentException($"Invalid -stepPenalty value: {stepPenaltyArg}");

        float fallPenalty = firstAgent.FallPenalty;
        if (!string.IsNullOrEmpty(fallPenaltyArg) &&
            !float.TryParse(fallPenaltyArg, NumberStyles.Float, CultureInfo.InvariantCulture, out fallPenalty))
            throw new ArgumentException($"Invalid -fallPenalty value: {fallPenaltyArg}");

        float progressShaping = firstAgent.ProgressShaping;
        if (!string.IsNullOrEmpty(progressShapingArg) &&
            !float.TryParse(progressShapingArg, NumberStyles.Float, CultureInfo.InvariantCulture, out progressShaping))
            throw new ArgumentException($"Invalid -progressShaping value: {progressShapingArg}");

        int maxStep = firstAgent.MaxStep;
        if (!string.IsNullOrEmpty(maxStepArg) &&
            (!int.TryParse(maxStepArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxStep) || maxStep < 1))
            throw new ArgumentException($"Invalid -maxStep value: {maxStepArg}");

        int decisionPeriod = MoveToTargetObstacleAgent.DEFAULT_DECISION_PERIOD;
        if (!string.IsNullOrEmpty(decisionArg) &&
            (!int.TryParse(decisionArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out decisionPeriod) || decisionPeriod < 1))
            throw new ArgumentException($"Invalid -decisionPeriod value: {decisionArg}");

        int obstacleCount = firstSpawner != null ? firstSpawner.ConfiguredObstacleCount : 3;
        if (!string.IsNullOrEmpty(obstacleCountArg) &&
            (!int.TryParse(obstacleCountArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out obstacleCount) || obstacleCount < 1))
            throw new ArgumentException($"Invalid -obstacleCount value: {obstacleCountArg}");

        bool proximityPenalty = ParseBoolArg(args, "-proximityPenalty", firstAgent.ProximityEnabled);
        bool staticObstacles = ParseBoolArg(args, "-staticObstacles",
            firstSpawner != null && firstSpawner.UseStaticObstacles);

        BehaviorType behaviorType = BehaviorType.Default;
        if (!string.IsNullOrEmpty(behaviorArg) &&
            !Enum.TryParse(behaviorArg, true, out behaviorType))
            throw new ArgumentException($"Invalid -behaviorType value: {behaviorArg}");

        ModelAsset model = null;
        if (!string.IsNullOrEmpty(modelPath))
        {
            string normalized = modelPath.Replace('\\', '/');
            model = AssetDatabase.LoadAssetAtPath<ModelAsset>(normalized);
            if (model == null)
            {
                AssetDatabase.ImportAsset(normalized, ImportAssetOptions.ForceSynchronousImport);
                model = AssetDatabase.LoadAssetAtPath<ModelAsset>(normalized);
            }
            if (model == null)
                throw new FileNotFoundException($"Model asset not found: {normalized}");
        }

        ObstacleHudController hud = Object.FindAnyObjectByType<ObstacleHudController>();
        MoveToTargetObstacleAgent centerAgent = agents[agents.Length / 2];
        int centerAreaId = centerAgent.AreaId;

        foreach (MoveToTargetObstacleAgent agent in agents)
        {
            ObstacleArenaSpawner spawner = agent.ArenaSpawner != null
                ? agent.ArenaSpawner
                : agent.GetComponentInParent<ObstacleArenaSpawner>();
            agent.ConfigureExperiment(runLabel, stepPenalty, maxStep, proximityPenalty, staticObstacles, obstacleCount,
                fallPenalty, progressShaping);

            DecisionRequester requester = agent.GetComponent<DecisionRequester>();
            if (requester == null)
                throw new Exception("DecisionRequester not found on obstacle Agent.");
            requester.DecisionPeriod = decisionPeriod;
            requester.DecisionStep = 0;
            requester.TakeActionsBetweenDecisions = true;

            BehaviorParameters behaviorParameters = agent.GetComponent<BehaviorParameters>();
            if (behaviorParameters == null)
                throw new Exception("BehaviorParameters not found on obstacle Agent.");
            if (model != null)
                behaviorParameters.Model = model;
            else if (behaviorType == BehaviorType.Default || behaviorType == BehaviorType.HeuristicOnly)
                behaviorParameters.Model = null;
            behaviorParameters.BehaviorType = behaviorType;
            behaviorParameters.DeterministicInference = true;
            if (behaviorType == BehaviorType.InferenceOnly && behaviorParameters.Model == null)
                throw new Exception("InferenceOnly requires -modelPath or an existing assigned model.");

            bool active = !singleArea || agent.AreaId == centerAreaId;
            if (spawner != null)
            {
                if (!active)
                {
                    Object.DestroyImmediate(spawner.gameObject);
                    continue;
                }
                spawner.gameObject.SetActive(true);
                EditorUtility.SetDirty(spawner);
                PrefabUtility.RecordPrefabInstancePropertyModifications(spawner);
                PrefabUtility.RecordPrefabInstancePropertyModifications(spawner.gameObject);
            }

            EditorUtility.SetDirty(agent);
            EditorUtility.SetDirty(requester);
            EditorUtility.SetDirty(behaviorParameters);
            PrefabUtility.RecordPrefabInstancePropertyModifications(agent);
            PrefabUtility.RecordPrefabInstancePropertyModifications(requester);
            PrefabUtility.RecordPrefabInstancePropertyModifications(behaviorParameters);
        }

        MoveToTargetObstacleAgent hudAgent = singleArea ? centerAgent : firstAgent;

        if (hud != null)
        {
            hud.SetAgent(hudAgent);
            EditorUtility.SetDirty(hud);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new Exception($"Failed to save configured scene: {ScenePath}");
        AssetDatabase.SaveAssets();

        string modelInfo = model != null ? AssetDatabase.GetAssetPath(model) : "none";
        Debug.Log($"[SkyPadObs] Configured runLabel={runLabel} stepPenalty={stepPenalty.ToString("F5", CultureInfo.InvariantCulture)} fallPenalty={fallPenalty.ToString("F3", CultureInfo.InvariantCulture)} shaping={progressShaping.ToString("F3", CultureInfo.InvariantCulture)} proximity={proximityPenalty} staticObstacles={staticObstacles} obstacleCount={obstacleCount} decisionPeriod={decisionPeriod} maxStep={maxStep} singleArea={singleArea} behaviorType={behaviorType} model={modelInfo} arenas={agents.Length}");
    }

    [MenuItem("SkyPad/Build Obstacles Trainer Executable")]
    public static void BuildObstaclesTrainerExecutable()
    {
        if (!File.Exists(ScenePath))
            throw new FileNotFoundException($"Scene not found: {ScenePath}");

        string outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", TrainerOutputDir));
        Directory.CreateDirectory(outputDir);
        string outputPath = Path.Combine(outputDir, TrainerExeName);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception($"Obstacles build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
        Debug.Log($"[SkyPadObs] Built obstacles trainer executable: {outputPath}");
    }

    private static void ConfigureBehavior(BehaviorParameters behaviorParameters, string behaviorName, int observationSize,
        int continuousActions, BehaviorType behaviorType)
    {
        behaviorParameters.BehaviorName = behaviorName;
        behaviorParameters.BrainParameters.VectorObservationSize = observationSize;
        behaviorParameters.BrainParameters.NumStackedVectorObservations = 1;
        behaviorParameters.BrainParameters.ActionSpec = ActionSpec.MakeContinuous(continuousActions);
        behaviorParameters.BrainParameters.VectorActionDescriptions = new[] { "MoveX", "MoveZ" };
        behaviorParameters.BehaviorType = behaviorType;
        behaviorParameters.DeterministicInference = true;
        EditorUtility.SetDirty(behaviorParameters);
    }

    private static void EnsureTag(string tag)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
            throw new Exception("TagManager.asset not found.");
        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty tags = tagManager.FindProperty("tags");
        if (tags == null)
            throw new Exception("tags property not found in TagManager.asset.");
        for (int i = 0; i < tags.arraySize; i++)
        {
            if (tags.GetArrayElementAtIndex(i).stringValue == tag)
                return;
        }
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(assets[0]);
        AssetDatabase.SaveAssets();
    }

    private static void EnsureLayer(string layerName)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
            throw new Exception("TagManager.asset not found.");
        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null)
            throw new Exception("layers property not found in TagManager.asset.");
        for (int i = 0; i < layers.arraySize; i++)
        {
            if (layers.GetArrayElementAtIndex(i).stringValue == layerName)
                return;
        }
        int start = Mathf.Min(8, layers.arraySize);
        for (int i = start; i < layers.arraySize && i < 32; i++)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(slot.stringValue))
            {
                slot.stringValue = layerName;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(assets[0]);
                AssetDatabase.SaveAssets();
                return;
            }
        }
        throw new Exception($"No free user layer slot (8-31) for layer '{layerName}'.");
    }

    private static int RequireLayer(string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        if (layer < 0)
            throw new Exception($"Required layer '{layerName}' not found after registration.");
        return layer;
    }

    private static void EnsureQueriesHitTriggers()
    {
        Physics.queriesHitTriggers = true;
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
        if (assets != null && assets.Length > 0)
        {
            SerializedObject physicsManager = new SerializedObject(assets[0]);
            SerializedProperty property = physicsManager.FindProperty("m_QueriesHitTriggers");
            if (property != null)
            {
                property.boolValue = true;
                physicsManager.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(assets[0]);
            }
        }
        AssetDatabase.SaveAssets();
    }

    private static bool ParseBoolArg(string[] args, string flag, bool defaultValue)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                continue;
            if (i + 1 < args.Length)
            {
                string next = args[i + 1];
                if (bool.TryParse(next, out bool parsed))
                    return parsed;
                if (!next.StartsWith("-", StringComparison.Ordinal))
                    throw new ArgumentException($"Invalid {flag} value: {next}");
            }
            return true;
        }
        return defaultValue;
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
            return;
        string normalized = assetPath.Replace('\\', '/');
        int lastSlash = normalized.LastIndexOf('/');
        if (lastSlash <= 0)
            return;
        string parent = normalized.Substring(0, lastSlash);
        string leaf = normalized.Substring(lastSlash + 1);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static Material CreateOrUpdateMaterial(string name, Color color, bool emissive, Color? emissionColor, bool transparent)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");
        if (shader == null)
            throw new Exception("No lit shader found (URP Lit / Standard).");

        string path = $"Assets/Materials/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.35f);
        if (material.HasProperty("_Glossiness"))
            material.SetFloat("_Glossiness", 0.35f);

        if (emissive)
        {
            Color emission = emissionColor ?? color;
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", emission * 1.5f);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
        }

        if (transparent)
        {
            if (shader.name.Contains("Universal"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            else
            {
                material.SetFloat("_Mode", 3f);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.EnableKeyword("_ALPHABLEND_ON");
            }
            material.renderQueue = 3000;
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    private static PhysicsMaterial CreateOrUpdateFrictionlessMaterial()
    {
        PhysicsMaterial material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(AgentPhysicsMaterialPath);
        if (material == null)
        {
            material = new PhysicsMaterial("SkyPadAgentFrictionless");
            AssetDatabase.CreateAsset(material, AgentPhysicsMaterialPath);
        }
        material.dynamicFriction = 0f;
        material.staticFriction = 0f;
        material.bounciness = 0f;
        material.frictionCombine = PhysicsMaterialCombine.Minimum;
        material.bounceCombine = PhysicsMaterialCombine.Minimum;
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static Material CreateSkyboxMaterial()
    {
        Shader shader = Shader.Find("Skybox/Procedural");
        if (shader == null)
            return null;
        string path = "Assets/Materials/SkyPadObstacleSkybox.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_SkyTint", new Color(0.16f, 0.25f, 0.42f, 1f));
        material.SetColor("_GroundColor", new Color(0.05f, 0.07f, 0.12f, 1f));
        material.SetFloat("_AtmosphereThickness", 0.85f);
        material.SetFloat("_Exposure", 1.1f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static GameObject CreatePrimitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition,
        Vector3 localScale, Material material, bool removeCollider)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = localScale;
        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null && material != null)
            renderer.sharedMaterial = material;
        if (removeCollider)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);
        }
        return go;
    }

    private static GameObject CreateBorder(string name, Transform parent, Vector3 localPosition, Vector3 localScale,
        Material material, int layer)
    {
        GameObject go = CreatePrimitive(PrimitiveType.Cube, name, parent, localPosition, localScale, material, true);
        go.layer = layer;
        return go;
    }

    private static Font LoadBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return font;
    }

    private static T FindAsset<T>(string folder, params string[] keywords) where T : Object
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return null;
        string typeName = typeof(T) == typeof(GameObject) ? "Prefab" : typeof(T).Name;
        string[] guids = AssetDatabase.FindAssets($"t:{typeName}", new[] { folder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (keywords.Any(keyword => fileName.Contains(keyword)))
            {
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null)
                    return asset;
            }
        }
        return null;
    }

    private static bool TryInstantiateThirdPartyModel(string[] keywords, Transform parent, string folder)
    {
        GameObject prefab = FindAsset<GameObject>(folder, keywords);
        if (prefab == null)
            return false;
        GameObject instance = Object.Instantiate(prefab, parent);
        instance.name = prefab.name;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(collider);
        foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true))
            Object.DestroyImmediate(body);
        return true;
    }

    private static string GetArg(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
