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

    private void OnEnable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged += ChangeLighting;
    }

    private void Start()
    {
        if (worldManager != null)
            ChangeLighting(worldManager.CurrentScore);
    }

    private void ChangeLighting(float score)
    {
        if (directionalLight == null)
            return;

        if (score <= dystopianThreshold)
        {
            directionalLight.color = dystopianColor;
            directionalLight.intensity = dystopianIntensity;
        }
        else if (score >= utopianThreshold)
        {
            directionalLight.color = utopianColor;
            directionalLight.intensity = utopianIntensity;
        }
        else
        {
            directionalLight.color = normalColor;
            directionalLight.intensity = normalIntensity;
        }
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= ChangeLighting;
    }
}