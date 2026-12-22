using UnityEngine;

namespace SkyPad.Obstacles
{
    public class ObstacleFeedbackController : MonoBehaviour
    {
        [SerializeField] private MoveToTargetObstacleAgent agent;
        [SerializeField] private TrailRenderer agentTrail;
        [SerializeField] private Renderer[] indicatorRenderers;
        [SerializeField] private Renderer[] obstacleRenderers;
        [SerializeField] private AudioSource hoverLoopSource;
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip spawnClip;
        [SerializeField] private AudioClip successClip;
        [SerializeField] private AudioClip obstacleHitClip;
        [SerializeField] private AudioClip fallClip;
        [SerializeField] private AudioClip timeoutClip;
        [SerializeField] private float flashDuration = 0.25f;
        [SerializeField] private float hoverBaseVolume = 0.18f;

        private MaterialPropertyBlock propertyBlock;
        private Color[] originalIndicatorColors;
        private Color[] originalObstacleColors;
        private Color flashColor;
        private float flashTimeRemaining;
        private bool flashing;
        private int flashedObstacleIndex = -1;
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
            MoveToTargetObstacleAgent targetAgent,
            TrailRenderer trail,
            Renderer[] indicators,
            Renderer[] obstacles,
            AudioSource hoverSource,
            AudioSource soundSource,
            AudioClip spawn,
            AudioClip success,
            AudioClip obstacleHit,
            AudioClip fall,
            AudioClip timeout)
        {
            agent = targetAgent;
            agentTrail = trail;
            indicatorRenderers = indicators;
            obstacleRenderers = obstacles;
            hoverLoopSource = hoverSource;
            sfxSource = soundSource;
            spawnClip = spawn;
            successClip = success;
            obstacleHitClip = obstacleHit;
            fallClip = fall;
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
                agent = GetComponentInParent<MoveToTargetObstacleAgent>();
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
            originalIndicatorColors = CaptureColors(indicatorRenderers);
            originalObstacleColors = CaptureColors(obstacleRenderers);
        }

        private static Color[] CaptureColors(Renderer[] renderers)
        {
            if (renderers == null)
                return new Color[0];
            Color[] colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.sharedMaterial == null)
                {
                    colors[i] = Color.white;
                    continue;
                }
                Material material = renderer.sharedMaterial;
                if (material.HasProperty(BaseColorId))
                    colors[i] = material.GetColor(BaseColorId);
                else if (material.HasProperty(ColorId))
                    colors[i] = material.GetColor(ColorId);
                else
                    colors[i] = Color.white;
            }
            return colors;
        }

        private void HandleEpisodeReset()
        {
            if (agentTrail != null)
                agentTrail.Clear();

            if (!AudioAllowed())
                return;
            PlayClip(spawnClip);
        }

        private void HandleEpisodeCompleted(ObstacleEpisodeStats stats)
        {
            Color color;
            AudioClip clip;
            bool hitObstacle = false;
            switch (stats.Outcome)
            {
                case ObstacleEpisodeOutcome.Success:
                    color = new Color(0.1f, 1f, 0.35f, 1f);
                    clip = successClip;
                    break;
                case ObstacleEpisodeOutcome.ObstacleHit:
                    color = new Color(1f, 0.3f, 0.05f, 1f);
                    clip = obstacleHitClip;
                    hitObstacle = true;
                    break;
                case ObstacleEpisodeOutcome.Fall:
                    color = new Color(0.55f, 0.05f, 0.03f, 1f);
                    clip = fallClip;
                    break;
                default:
                    color = new Color(1f, 0.85f, 0.1f, 1f);
                    clip = timeoutClip;
                    break;
            }

            StartFlash(color, hitObstacle);
            if (AudioAllowed())
                PlayClip(clip);
        }

        private void StartFlash(Color color, bool hitObstacle)
        {
            flashColor = color;
            flashTimeRemaining = flashDuration;
            flashing = true;
            flashedObstacleIndex = hitObstacle ? FindNearestObstacleIndex() : -1;
            ApplyIndicatorColor(color);
            ApplyObstacleColor(flashedObstacleIndex, color);
        }

        private int FindNearestObstacleIndex()
        {
            if (obstacleRenderers == null || obstacleRenderers.Length == 0 || agent == null)
                return -1;
            int best = -1;
            float bestDistance = float.MaxValue;
            Vector3 origin = agent.transform.position;
            for (int i = 0; i < obstacleRenderers.Length; i++)
            {
                Renderer renderer = obstacleRenderers[i];
                if (renderer == null)
                    continue;
                float distance = (renderer.transform.position - origin).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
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

        private void ApplyObstacleColor(int index, Color color)
        {
            if (index < 0 || obstacleRenderers == null || index >= obstacleRenderers.Length)
                return;
            Renderer renderer = obstacleRenderers[index];
            if (renderer == null)
                return;
            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();
            propertyBlock.Clear();
            propertyBlock.SetColor(BaseColorId, color);
            propertyBlock.SetColor(ColorId, color);
            renderer.SetPropertyBlock(propertyBlock);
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
            if (indicatorRenderers != null && originalIndicatorColors != null)
            {
                if (propertyBlock == null)
                    propertyBlock = new MaterialPropertyBlock();
                for (int i = 0; i < indicatorRenderers.Length; i++)
                {
                    Renderer renderer = indicatorRenderers[i];
                    if (renderer == null)
                        continue;
                    Color original = i < originalIndicatorColors.Length ? originalIndicatorColors[i] : Color.white;
                    propertyBlock.Clear();
                    propertyBlock.SetColor(BaseColorId, original);
                    propertyBlock.SetColor(ColorId, original);
                    renderer.SetPropertyBlock(propertyBlock);
                }
            }

            if (flashedObstacleIndex >= 0 && obstacleRenderers != null && originalObstacleColors != null &&
                flashedObstacleIndex < obstacleRenderers.Length)
            {
                Renderer renderer = obstacleRenderers[flashedObstacleIndex];
                if (renderer != null)
                {
                    if (propertyBlock == null)
                        propertyBlock = new MaterialPropertyBlock();
                    Color original = flashedObstacleIndex < originalObstacleColors.Length
                        ? originalObstacleColors[flashedObstacleIndex]
                        : Color.white;
                    propertyBlock.Clear();
                    propertyBlock.SetColor(BaseColorId, original);
                    propertyBlock.SetColor(ColorId, original);
                    renderer.SetPropertyBlock(propertyBlock);
                }
            }
            flashedObstacleIndex = -1;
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
}
