using SkyPad;
using UnityEngine;

public class SkyPadFeedbackController : MonoBehaviour
{
    [SerializeField] private MoveToTargetAgent agent;
    [SerializeField] private TrailRenderer agentTrail;
    [SerializeField] private Renderer[] indicatorRenderers;
    [SerializeField] private AudioSource hoverLoopSource;
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioClip spawnClip;
    [SerializeField] private AudioClip successClip;
    [SerializeField] private AudioClip failureClip;
    [SerializeField] private AudioClip timeoutClip;
    [SerializeField] private float flashDuration = 0.25f;
    [SerializeField] private float hoverBaseVolume = 0.18f;

    private MaterialPropertyBlock propertyBlock;
    private Color[] originalColors;
    private Color flashColor;
    private float flashTimeRemaining;
    private bool flashing;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public bool HasRequiredReferences =>
        agent != null &&
        agentTrail != null &&
        indicatorRenderers != null &&
        indicatorRenderers.Length > 0 &&
        hoverLoopSource != null &&
        sfxSource != null;

    public void ConfigureReferences(
        MoveToTargetAgent targetAgent,
        TrailRenderer trail,
        Renderer[] indicators,
        AudioSource hoverSource,
        AudioSource soundSource,
        AudioClip spawn,
        AudioClip success,
        AudioClip failure,
        AudioClip timeout)
    {
        agent = targetAgent;
        agentTrail = trail;
        indicatorRenderers = indicators;
        hoverLoopSource = hoverSource;
        sfxSource = soundSource;
        spawnClip = spawn;
        successClip = success;
        failureClip = failure;
        timeoutClip = timeout;
    }

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
        CaptureOriginalColors();
    }

    private void OnEnable()
    {
        if (agent == null)
            agent = FindFirstObjectByType<MoveToTargetAgent>();
        if (agent != null)
        {
            agent.OnEpisodeReset += HandleEpisodeReset;
            agent.OnEpisodeCompleted += HandleEpisodeCompleted;
        }
    }

    private void OnDisable()
    {
        if (agent != null)
        {
            agent.OnEpisodeReset -= HandleEpisodeReset;
            agent.OnEpisodeCompleted -= HandleEpisodeCompleted;
        }
    }

    private void CaptureOriginalColors()
    {
        if (indicatorRenderers == null)
            return;
        originalColors = new Color[indicatorRenderers.Length];
        for (int i = 0; i < indicatorRenderers.Length; i++)
        {
            Renderer renderer = indicatorRenderers[i];
            if (renderer == null || renderer.sharedMaterial == null)
                continue;
            Material material = renderer.sharedMaterial;
            if (material.HasProperty(BaseColorId))
                originalColors[i] = material.GetColor(BaseColorId);
            else if (material.HasProperty(ColorId))
                originalColors[i] = material.GetColor(ColorId);
            else
                originalColors[i] = Color.white;
        }
    }

    private void HandleEpisodeReset()
    {
        if (agentTrail != null)
            agentTrail.Clear();

        if (!AudioAllowed())
            return;
        PlayClip(spawnClip);
    }

    private void HandleEpisodeCompleted(EpisodeStats stats)
    {
        Color color;
        AudioClip clip;
        switch (stats.Outcome)
        {
            case EpisodeOutcome.Success:
                color = new Color(0.1f, 1f, 0.35f, 1f);
                clip = successClip;
                break;
            case EpisodeOutcome.Fall:
                color = new Color(1f, 0.15f, 0.1f, 1f);
                clip = failureClip;
                break;
            default:
                color = new Color(1f, 0.85f, 0.1f, 1f);
                clip = timeoutClip;
                break;
        }

        StartFlash(color);
        if (AudioAllowed())
            PlayClip(clip);
    }

    private void StartFlash(Color color)
    {
        flashColor = color;
        flashTimeRemaining = flashDuration;
        flashing = true;
        ApplyIndicatorColor(color);
    }

    private void ApplyIndicatorColor(Color color)
    {
        if (indicatorRenderers == null)
            return;
        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();
        for (int i = 0; i < indicatorRenderers.Length; i++)
        {
            Renderer renderer = indicatorRenderers[i];
            if (renderer == null)
                continue;
            propertyBlock.Clear();
            propertyBlock.SetColor(BaseColorId, color);
            propertyBlock.SetColor(ColorId, color);
            renderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void Update()
    {
        if (flashing)
        {
            flashTimeRemaining -= Time.deltaTime;
            if (flashTimeRemaining <= 0f)
            {
                flashing = false;
                RestoreOriginalColors();
            }
        }

        UpdateHoverLoop();
    }

    private void RestoreOriginalColors()
    {
        if (indicatorRenderers == null || originalColors == null)
            return;
        for (int i = 0; i < indicatorRenderers.Length; i++)
        {
            Renderer renderer = indicatorRenderers[i];
            if (renderer == null)
                continue;
            Color original = originalColors[i];
            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();
            propertyBlock.Clear();
            propertyBlock.SetColor(BaseColorId, original);
            propertyBlock.SetColor(ColorId, original);
            renderer.SetPropertyBlock(propertyBlock);
        }
    }

    private bool AudioAllowed()
    {
        return !Application.isBatchMode && Time.timeScale <= 1.5f;
    }

    private void UpdateHoverLoop()
    {
        if (hoverLoopSource == null)
            return;
        if (!AudioAllowed())
        {
            hoverLoopSource.volume = 0f;
            return;
        }

        float speed = agent != null ? agent.HorizontalSpeed : 0f;
        hoverLoopSource.volume = Mathf.Clamp(hoverBaseVolume + speed * 0.02f, 0f, 0.6f);
        hoverLoopSource.pitch = Mathf.Clamp(0.85f + speed * 0.04f, 0.7f, 1.8f);
        if (hoverLoopSource.clip != null && !hoverLoopSource.isPlaying)
        {
            hoverLoopSource.loop = true;
            hoverLoopSource.Play();
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip == null || sfxSource == null)
            return;
        sfxSource.PlayOneShot(clip);
    }
}
