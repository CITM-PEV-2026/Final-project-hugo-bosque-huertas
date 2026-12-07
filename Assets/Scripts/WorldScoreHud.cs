using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class WorldScoreHud : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Text scoreText;
    [SerializeField] private RectTransform fill;

    // El Canvas usa 720 píxeles de alto como referencia. Dejo sitio para los avisos debajo.
    internal static float NotificationOffset => Screen.height * (60f / 720f);

    private void OnEnable()
    {
        if (worldManager == null || scoreText == null || fill == null)
        {
            enabled = false;
            return;
        }

        // Escucho el valor numérico para actualizar la barra aunque el mundo siga en el mismo estado.
        worldManager.OnWorldStateChanged += Refresh;
        Refresh(worldManager.CurrentScore);
    }

    private void Start()
    {
        // En Start el WorldManager ya ha cargado la puntuación inicial.
        Refresh(worldManager.CurrentScore);
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= Refresh;
    }

    private void Refresh(float score)
    {
        scoreText.text = $"{score:0.##} / 100";

        // El extremo izquierdo se queda fijo. Al mover el derecho, relleno la barra de 0 a 100.
        Vector2 limit = fill.anchorMax;
        limit.x = Mathf.Clamp01(score / 100f);
        fill.anchorMax = limit;
    }
}
