using System.Collections;
using UnityEngine;

public class PortadaInicial : MonoBehaviour
{
    public GameObject portada;
    public float durada = 4f;

    internal static bool BlocksGameplay { get; private set; }

    private float previousTimeScale;
    private bool showing;

    private void Awake()
    {
        if (portada == null)
            return;

        previousTimeScale = Time.timeScale;
        showing = true;
        BlocksGameplay = true;
        Time.timeScale = 0f;
        portada.SetActive(true);
    }

    private IEnumerator Start()
    {
        if (!showing)
            yield break;

        yield return new WaitForSecondsRealtime(durada);
        CloseCover();
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        CloseCover();
    }

    private void CloseCover()
    {
        if (!showing)
            return;
        //
        showing = false;
        Time.timeScale = previousTimeScale;
        BlocksGameplay = false;
        if (portada != null)
            portada.SetActive(false);
    }
}
