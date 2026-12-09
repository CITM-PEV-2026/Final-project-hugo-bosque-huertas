using UnityEngine;

public class RoadChange : MonoBehaviour
{
    public WorldManager worldManager;

    public Texture texturaNormal;
    public Texture texturaUtopica;
    public Texture texturaDistopica;

    [Header("Llindars de puntuacio")]
    [Range(0f, 50f)]
    public float dystopianThreshold = 45f;

    [Range(50f, 100f)]
    public float utopianThreshold = 55f;

    private Renderer objetoRenderer;

    private void Awake()
    {
        objetoRenderer = GetComponent<Renderer>();
    }

    private void OnEnable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged += CambiarTextura;
    }

    private void Start()
    {
        if (worldManager != null)
            CambiarTextura(worldManager.CurrentScore);
    }

    private void CambiarTextura(float score)
    {
        if (score <= dystopianThreshold)
        {
            objetoRenderer.material.mainTexture = texturaDistopica;
        }
        else if (score >= utopianThreshold)
        {
            objetoRenderer.material.mainTexture = texturaUtopica;
        }
        else
        {
            objetoRenderer.material.mainTexture = texturaNormal;
        }
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= CambiarTextura;
    }
}