
using UnityEngine;

public class RoadChange : MonoBehaviour
{
    public WorldManager worldManager;
    public Texture texturaNormal;
    public Texture texturaUtopica;
    public Texture texturaDistopica;

    Renderer objetoRenderer;

    void Start()
    {
        objetoRenderer = GetComponent<Renderer>();

        worldManager.OnWorldChanged += CambiarTextura;

        // Aplicar la textura del estado inicial
        CambiarTextura(worldManager.estadoActual);
    }

    void CambiarTextura(WorldManager.WorldState estado)
    {
        switch (estado)
        {
            case WorldManager.WorldState.Normal:
                objetoRenderer.material.mainTexture = texturaNormal;
                break;

            case WorldManager.WorldState.Utopico:
                objetoRenderer.material.mainTexture = texturaUtopica;
                break;

            case WorldManager.WorldState.Distopico:
                objetoRenderer.material.mainTexture = texturaDistopica;
                break;
        }
    }

    void OnDestroy()
    {
        if (worldManager != null)
            worldManager.OnWorldChanged -= CambiarTextura;
    }
}
