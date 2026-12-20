using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using State = WorldManager.WorldState;

// Este grupo solo contiene coches de ambiente. Car.004 sigue siendo el coche del jugador.
public sealed class RoadsideCars : MonoBehaviour
{
    [SerializeField] private WorldManager world;
    [SerializeField] private Material fadeMaterial;
    [SerializeField, Min(0.1f)] private float fadeSeconds = 1.2f;

    // Guardo la plaza y el vuelco de cada coche para poder volver al mismo sitio sin recalcular el terreno.
    private struct Car
    {
        public MeshRenderer renderer;
        public Material paint, fade;
        public Vector3 parkedPosition, wreckPosition;
        public Quaternion parkedRotation, wreckRotation;
        public bool showWreck;
    }

    private Car[] cars;
    private readonly Dictionary<Material, Material> fades = new();
    private State visibleState;
    private float opacity;

    private void Start()
    {
        if (world == null || fadeMaterial == null)
        {
            Debug.LogError("Falta asignar WorldManager o el material de transición.", this);
            enabled = false;
            return;
        }

        // Reparto los huecos por el mapa. De cada siete plazas, una al azar queda vacía en distopía.
        var models = GetComponentsInChildren<MeshRenderer>(true);
        cars = new Car[models.Length];
        var random = new System.Random();
        int empty = -1;
        for (int i = 0; i < cars.Length; i++)
        {
            if (i % 7 == 0)
                empty = i + random.Next(7);

            var model = models[i];
            var paint = model.sharedMaterial;
            // Solo creo una copia para el fundido por cada paleta, nunca una por coche.
            if (!fades.TryGetValue(paint, out Material fade))
            {
                fade = new Material(fadeMaterial);
                fade.SetTextureOffset("_BaseMap", paint.GetTextureOffset("_BaseMap"));
                fades.Add(paint, fade);
            }

            // Los modelos tienen el pivote en el centro. Al tumbarlos, la mitad del ancho
            // sustituye a la mitad de la altura para que el lateral apoye en el suelo.
            var t = model.transform;
            Vector3 half = Vector3.Scale(model.localBounds.extents, t.localScale);
            int roll = 90 * random.Next(1, 4);
            float lift = roll == 180 ? 0f : half.x - half.y;
            float yaw = random.Next(-8, 9);
            cars[i] = new Car
            {
                renderer = model, paint = paint, fade = fade,
                parkedPosition = t.localPosition, parkedRotation = t.localRotation,
                wreckPosition = t.localPosition + t.localRotation * Vector3.up * lift,
                wreckRotation = t.localRotation * Quaternion.Euler(0f, yaw, roll),
                showWreck = i != empty
            };
        }
        Connect();
    }

    private void OnEnable()
    {
        if (cars != null) Connect();
    }

    private void Connect()
    {
        // Start se ejecuta después de Awake del WorldManager, así también funciona al empezar en 100.
        world.OnWorldChanged += Change;
        Place(world.estadoActual);
        UsePaint(false);
        opacity = visibleState == State.Utopico ? 0f : 1f;
    }

    private void Place(State state)
    {
        bool wrecks = state == State.Distopico;
        foreach (var car in cars)
        {
            bool show = state == State.Normal || (wrecks && car.showWreck);
            if (show)
                car.renderer.transform.SetLocalPositionAndRotation(
                    wrecks ? car.wreckPosition : car.parkedPosition,
                    wrecks ? car.wreckRotation : car.parkedRotation);
            car.renderer.gameObject.SetActive(show);
        }
        visibleState = state;
    }

    private void Change(State next)
    {
        // Si el jugador gana o pierde puntos durante un fundido, continúo desde la opacidad actual.
        StopAllCoroutines();
        StartCoroutine(Transition(next));
    }

    private IEnumerator Transition(State next)
    {
        SetOpacity(opacity);
        UsePaint(true);
        if (visibleState != next)
        {
            yield return FadeTo(0f);
            Place(next);
        }
        if (next != State.Utopico)
            yield return FadeTo(1f);

        // Al terminar vuelvo a los materiales opacos con sombras y profundidad normales.
        UsePaint(false);
    }

    private void UsePaint(bool fading)
    {
        foreach (var car in cars)
            car.renderer.sharedMaterial = fading ? car.fade : car.paint;
    }

    private IEnumerator FadeTo(float target)
    {
        while (opacity != target)
        {
            SetOpacity(Mathf.MoveTowards(opacity, target, Time.deltaTime / Mathf.Max(0.1f, fadeSeconds)));
            yield return null;
        }
    }

    // Las tres paletas cambian juntas, sin recorrer todos los vehículos en cada fotograma.
    private void SetOpacity(float value)
    {
        opacity = value;
        float alpha = Mathf.SmoothStep(0f, 1f, value);
        foreach (var fade in fades.Values)
            fade.color = new Color(1f, 1f, 1f, alpha);
    }

    private void OnDisable()
    {
        if (world != null) world.OnWorldChanged -= Change;
        StopAllCoroutines();
    }

    private void OnDestroy()
    {
        foreach (var fade in fades.Values) Destroy(fade);
    }
}
