using UnityEngine;

[RequireComponent(typeof(WorldManager))]
public class SkyboxChange : MonoBehaviour
{
    // Asigno en el Inspector el material de cielo de cada estado.
    [SerializeField] private Material neutralSkybox;
    [SerializeField] private Material utopianSkybox;
    [SerializeField] private Material dystopianSkybox;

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
        Material skybox = worldManager.estadoActual switch
        {
            WorldManager.WorldState.Normal => neutralSkybox,
            WorldManager.WorldState.Utopico => utopianSkybox,
            WorldManager.WorldState.Distopico => dystopianSkybox,
            _ => null
        };

        // Si el cielo sigue siendo el mismo, no hace falta volver a calcular la luz ambiental.
        if (skybox == null || RenderSettings.skybox == skybox)
            return;

        RenderSettings.skybox = skybox;
        DynamicGI.UpdateEnvironment();
    }
}
