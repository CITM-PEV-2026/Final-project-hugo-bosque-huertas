using UnityEngine;

public class WorldElementChange : MonoBehaviour
{
    [Header("World Manager")]
    [SerializeField] private WorldManager worldManager;

    [Header("Versions de l'element")]
    [SerializeField] private GameObject normal;
    [SerializeField] private GameObject utopico;
    [SerializeField] private GameObject distopico;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 30f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 75f;

    private float? pendingScore;

    private void OnEnable()
    {
        if (worldManager == null)
            return;

        worldManager.OnWorldStateChanged += QueueElementChange;
    }

    private void Start()
    {
        if (worldManager != null)
            ChangeElement(worldManager.CurrentScore);
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= QueueElementChange;

        pendingScore = null;
    }

    private void QueueElementChange(float score)
    {
        pendingScore = score;
    }

    private void LateUpdate()
    {
        // El terreno tiene colliders. Hay que esperar a que termine el paso de física.
        if (!pendingScore.HasValue)
            return;

        float score = pendingScore.Value;
        pendingScore = null;
        ChangeElement(score);
    }

    private void ChangeElement(float score)
    {
        bool isDystopian = score <= dystopianThreshold;
        bool isUtopian = !isDystopian &&
                         score >= utopianThreshold;

        if (normal != null)
            normal.SetActive(!isDystopian && !isUtopian);

        if (utopico != null)
            utopico.SetActive(isUtopian);

        if (distopico != null)
            distopico.SetActive(isDystopian);
    }
}
