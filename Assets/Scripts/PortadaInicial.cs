
using UnityEngine;
using System.Collections;

public class PortadaInicial : MonoBehaviour
{
    public GameObject portada;
    public float durada = 4f;

    void Start()
    {
        StartCoroutine(MostrarPortada());
    }

    IEnumerator MostrarPortada()
    {
        portada.SetActive(true);

        yield return new WaitForSeconds(durada);

        portada.SetActive(false);
    }
}
