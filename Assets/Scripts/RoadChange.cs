using UnityEngine;
using System.Collections;

public class RoadChange : MonoBehaviour
{
    [Header("Referencies")]
    public WorldManager worldManager;

    [SerializeField] private Material roadMaterial;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 45f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 55f;

    [Header("Transicio")]
    [Min(0f)]
    public float transitionDuration = 3f;

    private Coroutine roadTransition;
    private int currentState = -1;

    private static readonly int BlendUtopian =
        Shader.PropertyToID("_BlendUtopian");

    private static readonly int BlendDystopian =
        Shader.PropertyToID("_BlendDystopian");

    private void OnEnable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged += ChangeRoad;
    }

    private void Start()
    {
        if (worldManager != null)
            ChangeRoad(worldManager.CurrentScore);
    }

    private void ChangeRoad(float score)
    {
        if (roadMaterial == null)
            return;

        float targetUtopian = 0f;
        float targetDystopian = 0f;
        int newState;

        if (score <= dystopianThreshold)
        {
            // Mon distopic
            newState = 0;
            targetDystopian = 1f;
        }
        else if (score >= utopianThreshold)
        {
            // Mon utopic
            newState = 2;
            targetUtopian = 1f;
        }
        else
        {
            // Mon normal
            newState = 1;
        }

        if (newState == currentState)
            return;

        currentState = newState;

        if (roadTransition != null)
            StopCoroutine(roadTransition);

        roadTransition = StartCoroutine(
            TransitionRoad(targetUtopian, targetDystopian)
        );
    }

    private IEnumerator TransitionRoad(
        float targetUtopian, float targetDystopian)
    {
        float initialUtopian =
            roadMaterial.GetFloat(BlendUtopian);

        float initialDystopian =
            roadMaterial.GetFloat(BlendDystopian);

        float elapsedTime = 0f;

        while (elapsedTime < transitionDuration)
        {
            elapsedTime += Time.deltaTime;

            float t = Mathf.Clamp01(
                elapsedTime / transitionDuration
            );

            t = Mathf.SmoothStep(0f, 1f, t);

            roadMaterial.SetFloat(
                BlendUtopian,
                Mathf.Lerp(initialUtopian, targetUtopian, t)
            );

            roadMaterial.SetFloat(
                BlendDystopian,
                Mathf.Lerp(initialDystopian, targetDystopian, t)
            );

            yield return null;
        }

        roadMaterial.SetFloat(
            BlendUtopian, targetUtopian
        );

        roadMaterial.SetFloat(
            BlendDystopian, targetDystopian
        );

        roadTransition = null;
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= ChangeRoad;

        if (roadTransition != null)
        {
            StopCoroutine(roadTransition);
            roadTransition = null;
        }

        currentState = -1;
    }
}