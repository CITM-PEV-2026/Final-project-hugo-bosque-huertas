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

    private void OnEnable()
    {
        if (worldManager == null)
            return;

        worldManager.OnWorldStateChanged += ChangeElement;
    }

    private void Start()
    {
        if (worldManager != null)
            ChangeElement(worldManager.CurrentScore);
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= ChangeElement;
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
