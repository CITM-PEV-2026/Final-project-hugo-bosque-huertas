using System;
using UnityEngine;

public class WorldManager : MonoBehaviour
{
    public enum WorldState
    {
        Normal,
        Utopico,
        Distopico,
        Ninguno
    }

    [SerializeField, Range(0f, 100f)] private float initialScore = 50f;
    [SerializeField] private bool reactToScoreChanges;

    public float CurrentScore { get; private set; }
    public WorldState estadoActual { get; private set; }

    public event Action<float> OnWorldStateChanged;
    public event Action<WorldState> OnWorldChanged;

    private void Awake()
    {
        CurrentScore = Mathf.Clamp(initialScore, 0f, 100f);
        estadoActual = GetWorldState(CurrentScore);
    }

    public void ApplyModifier(float modifier)
    {
        if (float.IsNaN(modifier) || float.IsInfinity(modifier))
            return;

        float previousScore = CurrentScore;
        CurrentScore = Mathf.Clamp(previousScore + modifier, 0f, 100f);
        if (CurrentScore == previousScore)
            return;

        WorldState previousState = estadoActual;
        estadoActual = GetWorldState(CurrentScore);

        Debug.Log($"Puntuación del mundo: {previousScore:0.##} → {CurrentScore:0.##}", this);
        OnWorldStateChanged?.Invoke(CurrentScore);

        if (reactToScoreChanges && estadoActual != previousState)
            OnWorldChanged?.Invoke(estadoActual);
    }

    private static WorldState GetWorldState(float score)
    {
        if (score <= 30f)
            return WorldState.Distopico;
        if (score >= 75f)
            return WorldState.Utopico;

        return WorldState.Normal;
    }
}
