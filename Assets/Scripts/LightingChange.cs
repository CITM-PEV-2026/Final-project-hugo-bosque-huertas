using UnityEngine;

public class LightingChange : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Light directionalLight;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 30f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 70f;

    [Header("Colors")]
    public Color normalColor = Color.white;
    public Color utopianColor = new Color(1f, 0.85f, 0.6f);
    public Color dystopianColor = new Color(0.5f, 0.6f, 0.8f);

    [Header("Intensitats")]
    public float normalIntensity = 1f;
    public float utopianIntensity = 1.4f;
    public float dystopianIntensity = 0.4f;

    [Header("Transicio")]
    [SerializeField, Min(0f)] private float transitionDuration = 3f;

    private bool started;
    private bool transitioning;
    private float transitionStart;
    private Color startColor;
    private float startIntensity;
    private (Color Color, float Intensity) target;

    private void OnEnable()
    {
        if (worldManager == null)
            return;

        worldManager.OnWorldStateChanged += ChangeLighting;
        if (started)
            ApplyInitialLighting();
    }

    private void Start()
    {
        started = true;
        ApplyInitialLighting();
    }

    private void ApplyInitialLighting()
    {
        if (worldManager == null || directionalLight == null)
            return;

        target = GetLighting(worldManager.CurrentScore);
        ApplyLighting(target.Color, target.Intensity);
    }

    private (Color Color, float Intensity) GetLighting(float score)
    {
        if (score <= dystopianThreshold)
            return (dystopianColor, dystopianIntensity);
        if (score >= utopianThreshold)
            return (utopianColor, utopianIntensity);

        return (normalColor, normalIntensity);
    }

    private void ChangeLighting(float score)
    {
        if (!started || directionalLight == null)
            return;

        var next = GetLighting(score);
        if (next.Equals(target))
            return;

        target = next;
        startColor = directionalLight.color;
        startIntensity = directionalLight.intensity;
        transitionStart = Time.time;
        transitioning = transitionDuration > 0f;
        if (!transitioning)
            ApplyLighting(target.Color, target.Intensity);
    }

    private void Update()
    {
        if (!transitioning || directionalLight == null)
            return;

        float progress = transitionDuration <= 0f ? 1f :
            Mathf.Clamp01((Time.time - transitionStart) / transitionDuration);

        if (progress >= 1f)
        {
            ApplyLighting(target.Color, target.Intensity);
            transitioning = false;
            return;
        }

        float blend = Mathf.SmoothStep(0f, 1f, progress);
        ApplyLighting(Color.Lerp(startColor, target.Color, blend),
            Mathf.Lerp(startIntensity, target.Intensity, blend));
    }

    private void ApplyLighting(Color color, float intensity)
    {
        directionalLight.color = color;
        directionalLight.intensity = intensity;
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= ChangeLighting;

        transitioning = false;
    }
}
