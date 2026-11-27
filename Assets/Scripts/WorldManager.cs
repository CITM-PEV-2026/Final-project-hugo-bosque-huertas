
using UnityEngine;
using System;

public class WorldManager : MonoBehaviour
{
    public int controler;

    public enum WorldState
    {
        Normal,
        Utopico,
        Distopico,
        Ninguno
    }

    public WorldState estadoActual;

    public event Action<WorldState> OnWorldChanged;

    void Awake()
    {
        estadoActual = ObtenerEstado();
    }

    void Update()
    {
        WorldState nuevoEstado = ObtenerEstado();

        if (nuevoEstado != estadoActual)
        {
            estadoActual = nuevoEstado;

            OnWorldChanged?.Invoke(estadoActual);

            Debug.Log("El mundo ha cambiado a: " + estadoActual);
        }
    }

    WorldState ObtenerEstado()
    {
        if (controler >= 0 && controler <= 10)
            return WorldState.Normal;

        if (controler >= 11 && controler <= 20)
            return WorldState.Utopico;

        if (controler >= -10 && controler <= -1)
            return WorldState.Distopico;

        return WorldState.Ninguno;
    }
}
