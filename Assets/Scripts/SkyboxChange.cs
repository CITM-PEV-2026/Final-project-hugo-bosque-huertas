using UnityEngine;

[RequireComponent(typeof(WorldManager))]
public class SkyboxChange : MonoBehaviour
{
    // Asigno en el Inspector el material de cielo de cada estado.
    [SerializeField] private Material neutralSkybox;
    [SerializeField] private Material utopianSkybox;
    [SerializeField] private Material dystopianSkybox;
    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 35f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 65f;
    private WorldManager worldManager;
    private bool started;

    private void Awake()
    {
        worldManager = GetComponent<WorldManager>();
    }

    private void OnEnable()
    {
        // Escucho la puntuación porque el gestor ya ha calculado el estado cuando envía este evento.
        worldManager.OnWorldStateChanged += OnScoreChanged;
        if (started)
            ApplySkybox();
    }

    private void Start()
    {
        // En Start el WorldManager ya ha leído la puntuación inicial de la escena.
        started = true;
        ApplySkybox();
    }

    private void OnDisable()
    {
        worldManager.OnWorldStateChanged -= OnScoreChanged;
    }

    private void OnScoreChanged(float score)
    {
        ApplySkybox();
    }

    private void ApplySkybox()
    {
        float score = worldManager.CurrentScore;

        Material skybox;

        if (score <= dystopianThreshold)
        {
            skybox = dystopianSkybox;
        }
        else if (score >= utopianThreshold)
        {
            skybox = utopianSkybox;
        }
        else
        {
            skybox = neutralSkybox;
        }

        if (skybox == null || RenderSettings.skybox == skybox)
            return;

        RenderSettings.skybox = skybox;
        DynamicGI.UpdateEnvironment();
    }
}
