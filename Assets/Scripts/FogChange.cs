using UnityEngine;
using System.Collections;

public class FogChange : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 25f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 75f;

    [Header("Colors de la boira")]
    public Color normalColor = new Color(0.75f, 0.8f, 0.85f);
    public Color dystopianColor = new Color(0.35f, 0.4f, 0.45f);

    [Header("Densitat de la boira")]
    public float normalDensity = 0.008f;
    public float dystopianDensity = 0.045f;

    [Header("Transicio")]
    [Min(0f)]
    public float transitionDuration = 3f;

    private Coroutine fogTransition;
    private int currentState = -1;

    private void OnEnable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged += ChangeFog;
    }

    private void Start()
    {
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        if (worldManager != null)
            ChangeFog(worldManager.CurrentScore);
    }

    private void ChangeFog(float score)
    {
        float targetDensity;
        Color targetColor;
        int newState;

        if (score <= dystopianThreshold)
        {
            // Mon distopic: boira densa
            newState = 0;
            targetDensity = dystopianDensity;
            targetColor = dystopianColor;
        }
        else if (score >= utopianThreshold)
        {
            // Mon utopic: sense boira
            newState = 2;
            targetDensity = 0f;
            targetColor = normalColor;
        }
        else
        {
            // Mon normal: boira lleugera
            newState = 1;
            targetDensity = normalDensity;
            targetColor = normalColor;
        }

        // Evitem reiniciar la transicio
        // si l'estat continua sent el mateix
        if (newState == currentState)
            return;

        currentState = newState;

        if (fogTransition != null)
            StopCoroutine(fogTransition);

        fogTransition = StartCoroutine(
            TransitionFog(targetDensity, targetColor)
        );
    }

    private IEnumerator TransitionFog(
        float targetDensity, Color targetColor)
    {
        float initialDensity = RenderSettings.fog
            ? RenderSettings.fogDensity : 0f;

        Color initialColor = RenderSettings.fogColor;

        RenderSettings.fogDensity = initialDensity;
        RenderSettings.fog = true;

        float elapsedTime = 0f;

        while (elapsedTime < transitionDuration)
        {
            elapsedTime += Time.deltaTime;

            float t = Mathf.Clamp01(
                elapsedTime / transitionDuration
            );

            t = Mathf.SmoothStep(0f, 1f, t);

            RenderSettings.fogDensity = Mathf.Lerp(
                initialDensity, targetDensity, t
            );

            RenderSettings.fogColor = Color.Lerp(
                initialColor, targetColor, t
            );

            yield return null;
        }

        RenderSettings.fogDensity = targetDensity;
        RenderSettings.fogColor = targetColor;

        // Desactivem la boira quan desapareix del tot
        RenderSettings.fog = targetDensity > 0f;

        fogTransition = null;
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= ChangeFog;

        if (fogTransition != null)
        {
            StopCoroutine(fogTransition);
            fogTransition = null;
        }

        currentState = -1;
    }
}