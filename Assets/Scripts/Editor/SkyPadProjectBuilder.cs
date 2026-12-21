using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class SkyPadProjectBuilder
{
    public const string ScenePath = "Assets/Scenes/MLAgents_MoveToTarget.unity";

    [MenuItem("SkyPad/Build Baseline Scene")]
    public static void BuildBaselineScene()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Models");
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/ThirdParty/Audio");
        EnsureFolder("Assets/ThirdParty/Models");
        EnsureFolder("Assets/ThirdParty/Textures");
        EnsureTag("Target");

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Color groundColor = new Color(0.07f, 0.10f, 0.16f, 1f);
        Color borderColor = new Color(0.95f, 0.45f, 0.08f, 1f);
        Color agentColor = new Color(0f, 0.75f, 1f, 1f);
        Color agentDark = new Color(0.03f, 0.12f, 0.22f, 1f);
        Color targetColor = new Color(0f, 1f, 0.5f, 1f);
        Color beamColor = new Color(0f, 1f, 0.5f, 0.25f);

        Material groundMaterial = CreateOrUpdateMaterial("SkyPadGround", groundColor, false, null, false);
        Material borderMaterial = CreateOrUpdateMaterial("SkyPadBorder", borderColor, true, borderColor, false);
        Material agentMaterial = CreateOrUpdateMaterial("SkyPadAgent", agentColor, true, agentColor * 0.4f, false);
        Material agentDarkMaterial = CreateOrUpdateMaterial("SkyPadAgentVisor", agentDark, false, null, false);
        Material targetMaterial = CreateOrUpdateMaterial("SkyPadTarget", targetColor, true, targetColor, false);
        Material beamMaterial = CreateOrUpdateMaterial("SkyPadBeam", beamColor, true, beamColor, true);
        Material skyMaterial = CreateSkyboxMaterial();

        TryApplyTexture(groundMaterial, new[] { "grid", "ground", "floor" }, "Assets/ThirdParty/Textures");

        if (skyMaterial != null)
            RenderSettings.skybox = skyMaterial;

        GameObject trainingArea = new GameObject("TrainingArea");

        GameObject ground = CreatePrimitive(PrimitiveType.Plane, "Ground", trainingArea.transform,
            Vector3.zero, Vector3.one, groundMaterial, false);
        ground.isStatic = true;

        Renderer[] indicators = new Renderer[5];
        indicators[0] = ground.GetComponent<Renderer>();
        indicators[1] = CreateBorder("BorderNorth", trainingArea.transform, new Vector3(0f, 0.03f, 4.925f), new Vector3(10f, 0.04f, 0.15f), borderMaterial).GetComponent<Renderer>();
        indicators[2] = CreateBorder("BorderSouth", trainingArea.transform, new Vector3(0f, 0.03f, -4.925f), new Vector3(10f, 0.04f, 0.15f), borderMaterial).GetComponent<Renderer>();
        indicators[3] = CreateBorder("BorderEast", trainingArea.transform, new Vector3(4.925f, 0.03f, 0f), new Vector3(0.15f, 0.04f, 10f), borderMaterial).GetComponent<Renderer>();
        indicators[4] = CreateBorder("BorderWest", trainingArea.transform, new Vector3(-4.925f, 0.03f, 0f), new Vector3(0.15f, 0.04f, 10f), borderMaterial).GetComponent<Renderer>();

        GameObject agentGo = new GameObject("Agent");
        agentGo.transform.SetParent(trainingArea.transform, false);
        agentGo.transform.localPosition = new Vector3(0f, 0.42f, 0f);

        Rigidbody agentRigidbody = agentGo.AddComponent<Rigidbody>();
        agentRigidbody.mass = 1f;
        agentRigidbody.useGravity = true;
        agentRigidbody.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
        agentRigidbody.linearDamping = 0.5f;
        agentRigidbody.angularDamping = 0.5f;

        BoxCollider agentCollider = agentGo.AddComponent<BoxCollider>();
        agentCollider.size = new Vector3(0.8f, 0.8f, 0.8f);
        agentCollider.center = Vector3.zero;

        MoveToTargetAgent agent = agentGo.AddComponent<MoveToTargetAgent>();
        BehaviorParameters behaviorParameters = agentGo.GetComponent<BehaviorParameters>();
        if (behaviorParameters == null)
            behaviorParameters = agentGo.AddComponent<BehaviorParameters>();
        ConfigureBehavior(behaviorParameters, MoveToTargetAgent.BEHAVIOR_NAME, MoveToTargetAgent.OBSERVATION_SIZE,
            MoveToTargetAgent.CONTINUOUS_ACTION_COUNT, BehaviorType.Default);
        DecisionRequester decisionRequester = agentGo.AddComponent<DecisionRequester>();
        decisionRequester.DecisionPeriod = MoveToTargetAgent.DEFAULT_DECISION_PERIOD;
        decisionRequester.DecisionStep = 0;
        decisionRequester.TakeActionsBetweenDecisions = true;
        agent.MaxStep = MoveToTargetAgent.DEFAULT_MAX_STEP;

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
        AudioClip failureClip = FindAsset<AudioClip>("Assets/ThirdParty/Audio", "error", "fall", "fail");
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
        targetGo.transform.SetParent(trainingArea.transform, false);
        targetGo.transform.localPosition = new Vector3(3f, 0.55f, 0f);
        targetGo.tag = "Target";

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

        GameObject cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        Camera camera = cameraGo.AddComponent<Camera>();
        cameraGo.transform.position = new Vector3(0f, 9.5f, -10.5f);
        cameraGo.transform.rotation = Quaternion.Euler(42f, 0f, 0f);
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
        textRect.sizeDelta = new Vector2(650f, 320f);
        SkyPadHudController hud = canvasGo.AddComponent<SkyPadHudController>();

        EpisodeMetricsLogger logger = trainingArea.AddComponent<EpisodeMetricsLogger>();
        SkyPadFeedbackController feedback = trainingArea.AddComponent<SkyPadFeedbackController>();

        agent.ConfigureReferences(targetGo.transform);
        logger.ConfigureReferences(agent);
        feedback.ConfigureReferences(agent, trail, indicators, hoverSource, sfxSource,
            spawnClip, successClip, failureClip, timeoutClip);
        hud.ConfigureReferences(logger, agent, statusText);

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new Exception($"Failed to save scene at {ScenePath}");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[SkyPad] Built baseline scene: {ScenePath}");
    }

    [MenuItem("SkyPad/Configure Experiment From CLI")]
    public static void ConfigureExperimentFromCli()
    {
        string[] args = Environment.GetCommandLineArgs();
        string runLabel = GetArg(args, "-runLabel");
        string penaltyArg = GetArg(args, "-stepPenalty");
        string fallPenaltyArg = GetArg(args, "-fallPenalty");
        string shapingArg = GetArg(args, "-progressShaping");
        string decisionArg = GetArg(args, "-decisionPeriod");
        string maxStepArg = GetArg(args, "-maxStep");
        string behaviorArg = GetArg(args, "-behaviorType");
        string modelPath = GetArg(args, "-modelPath");

        if (!File.Exists(ScenePath))
            throw new FileNotFoundException($"Scene not found: {ScenePath}. Run BuildBaselineScene first.");

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        MoveToTargetAgent agent = Object.FindAnyObjectByType<MoveToTargetAgent>();
        if (agent == null)
            throw new Exception("MoveToTargetAgent not found in scene.");

        BehaviorParameters behaviorParameters = agent.GetComponent<BehaviorParameters>();
        if (behaviorParameters == null)
            throw new Exception("BehaviorParameters not found on Agent.");
        DecisionRequester decisionRequester = agent.GetComponent<DecisionRequester>();
        if (decisionRequester == null)
            throw new Exception("DecisionRequester not found on Agent.");

        float stepPenalty = agent.StepPenalty;
        if (!string.IsNullOrEmpty(penaltyArg) &&
            !float.TryParse(penaltyArg, NumberStyles.Float, CultureInfo.InvariantCulture, out stepPenalty))
            throw new ArgumentException($"Invalid -stepPenalty value: {penaltyArg}");

        float fallPenalty = agent.FallPenalty;
        if (!string.IsNullOrEmpty(fallPenaltyArg) &&
            !float.TryParse(fallPenaltyArg, NumberStyles.Float, CultureInfo.InvariantCulture, out fallPenalty))
            throw new ArgumentException($"Invalid -fallPenalty value: {fallPenaltyArg}");

        float progressShaping = agent.ProgressShaping;
        if (!string.IsNullOrEmpty(shapingArg) &&
            !float.TryParse(shapingArg, NumberStyles.Float, CultureInfo.InvariantCulture, out progressShaping))
            throw new ArgumentException($"Invalid -progressShaping value: {shapingArg}");

        int decisionPeriod = MoveToTargetAgent.DEFAULT_DECISION_PERIOD;
        if (!string.IsNullOrEmpty(decisionArg) &&
            (!int.TryParse(decisionArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out decisionPeriod) || decisionPeriod < 1))
            throw new ArgumentException($"Invalid -decisionPeriod value: {decisionArg}");

        int maxStep = MoveToTargetAgent.DEFAULT_MAX_STEP;
        if (!string.IsNullOrEmpty(maxStepArg) &&
            (!int.TryParse(maxStepArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxStep) || maxStep < 1))
            throw new ArgumentException($"Invalid -maxStep value: {maxStepArg}");

        BehaviorType behaviorType = BehaviorType.Default;
        if (!string.IsNullOrEmpty(behaviorArg) &&
            !Enum.TryParse(behaviorArg, true, out behaviorType))
            throw new ArgumentException($"Invalid -behaviorType value: {behaviorArg}");

        agent.ConfigureExperiment(string.IsNullOrEmpty(runLabel) ? agent.ExperimentLabel : runLabel, stepPenalty, maxStep, fallPenalty, progressShaping);
        decisionRequester.DecisionPeriod = decisionPeriod;
        decisionRequester.DecisionStep = 0;
        decisionRequester.TakeActionsBetweenDecisions = true;

        if (!string.IsNullOrEmpty(modelPath))
        {
            string normalized = modelPath.Replace('\\', '/');
            ModelAsset model = AssetDatabase.LoadAssetAtPath<ModelAsset>(normalized);
            if (model == null)
                throw new FileNotFoundException($"Model asset not found: {normalized}");
            behaviorParameters.Model = model;
        }
        else if (behaviorType == BehaviorType.Default || behaviorType == BehaviorType.HeuristicOnly)
        {
            behaviorParameters.Model = null;
        }

        behaviorParameters.BehaviorType = behaviorType;
        behaviorParameters.DeterministicInference = true;
        if (behaviorType == BehaviorType.InferenceOnly && behaviorParameters.Model == null)
            throw new Exception("InferenceOnly requires -modelPath or an existing assigned model.");

        EditorUtility.SetDirty(agent);
        EditorUtility.SetDirty(decisionRequester);
        EditorUtility.SetDirty(behaviorParameters);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new Exception($"Failed to save configured scene: {ScenePath}");
        AssetDatabase.SaveAssets();

        string modelInfo = behaviorParameters.Model != null ? AssetDatabase.GetAssetPath(behaviorParameters.Model) : "none";
        Debug.Log($"[SkyPad] Configured runLabel={agent.ExperimentLabel} stepPenalty={agent.StepPenalty.ToString("F5", CultureInfo.InvariantCulture)} fallPenalty={agent.FallPenalty.ToString("F3", CultureInfo.InvariantCulture)} shaping={agent.ProgressShaping.ToString("F3", CultureInfo.InvariantCulture)} decisionPeriod={decisionRequester.DecisionPeriod} maxStep={agent.MaxStep} behaviorType={behaviorParameters.BehaviorType} model={modelInfo}");
    }

    [MenuItem("SkyPad/Build Trainer Executable")]
    public static void BuildTrainerExecutable()
    {
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0)
            scenes = new[] { ScenePath };
        if (!File.Exists(scenes[0]))
            throw new FileNotFoundException($"Scene not found: {scenes[0]}");

        string outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "SkyPadTrainer"));
        Directory.CreateDirectory(outputDir);
        string outputPath = Path.Combine(outputDir, "SkyPadTrainer.exe");

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception($"Build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
        Debug.Log($"[SkyPad] Built trainer executable: {outputPath}");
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
        AssetDatabase.SaveAssets();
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

    private static Material CreateSkyboxMaterial()
    {
        Shader shader = Shader.Find("Skybox/Procedural");
        if (shader == null)
            return null;
        string path = "Assets/Materials/SkyPadSkybox.mat";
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

    private static GameObject CreateBorder(string name, Transform parent, Vector3 localPosition, Vector3 localScale, Material material)
    {
        return CreatePrimitive(PrimitiveType.Cube, name, parent, localPosition, localScale, material, true);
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

    private static void TryApplyTexture(Material material, string[] keywords, string folder)
    {
        Texture2D texture = FindAsset<Texture2D>(folder, keywords);
        if (texture == null)
            return;
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);
        EditorUtility.SetDirty(material);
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
