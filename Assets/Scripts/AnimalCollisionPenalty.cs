using System.Collections.Generic;
using UnityEngine;

// Resto puntos si el jugador atropella a un animal mientras conduce.
[DisallowMultipleComponent]
[RequireComponent(typeof(CarInteraction), typeof(Rigidbody))]
public class AnimalCollisionPenalty : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;

    private const float PenaltyPoints = 15f;
    private const float MinimumDrivingSpeed = 0.25f;
    private const float SeparationTime = 0.15f;

    // Un animal puede tocar el chasis y más de una rueda en el mismo golpe.
    private sealed class AnimalContact
    {
        public readonly HashSet<(Collider Car, Collider Animal)> Pairs = new();
        public float RearmAt;
    }

    private readonly Dictionary<Rigidbody, AnimalContact> contacts = new();
    private readonly List<Rigidbody> separatedAnimals = new();
    private CarInteraction driver;
    private Rigidbody vehicle;
    private bool vehicleWasMoving;
    private string feedback;
    private float feedbackUntil;
    private GUIStyle feedbackStyle;

    private void Awake()
    {
        driver = GetComponent<CarInteraction>();
        vehicle = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        // Mido la velocidad antes del paso de física. El golpe puede frenar el coche.
        Vector3 velocity = vehicle.linearVelocity;
        float speedSquared = velocity.x * velocity.x + velocity.z * velocity.z;
        vehicleWasMoving = speedSquared >= MinimumDrivingSpeed * MinimumDrivingSpeed;

        foreach (var entry in contacts)
        {
            Rigidbody animal = entry.Key;
            AnimalContact contact = entry.Value;
            if (animal == null || !animal.gameObject.activeInHierarchy)
            {
                separatedAnimals.Add(animal);
                continue;
            }

            // Si desactivan un collider durante un toque, Unity puede omitir el evento de salida.
            if (contact.Pairs.RemoveWhere(pair => !IsActive(pair.Car) || !IsActive(pair.Animal)) > 0 &&
                contact.Pairs.Count == 0)
                contact.RearmAt = Time.fixedTime + SeparationTime;

            if (contact.Pairs.Count == 0 && Time.fixedTime >= contact.RearmAt)
                separatedAnimals.Add(animal);
        }

        foreach (Rigidbody animal in separatedAnimals)
            contacts.Remove(animal);
        separatedAnimals.Clear();
    }

    private void OnCollisionEnter(Collision collision)
    {
        Rigidbody animal = collision.rigidbody;
        if (!isActiveAndEnabled || animal == null)
            return;

        bool firstContact = !contacts.TryGetValue(animal, out AnimalContact contact);
        if (firstContact)
        {
            // Identifico el animal por su Rigidbody, tanto si es salvaje como si está en una misión.
            if (!animal.TryGetComponent<ForestAnimal>(out _) && !animal.TryGetComponent<DeerBehaviour>(out _))
                return;

            contact = new AnimalContact();
            contacts.Add(animal, contact);
        }

        contact.Pairs.Add((collision.thisCollider, collision.collider));
        // Valoro solo el inicio del golpe. Una rueda que toca después sigue siendo el mismo choque.
        if (!firstContact || !driver.IsDriving || !vehicleWasMoving || worldManager == null)
            return;

        float scoreBefore = worldManager.CurrentScore;
        worldManager.ApplyModifier(-PenaltyPoints);
        float pointsLost = scoreBefore - worldManager.CurrentScore;

        // Los animales de carretera ya tienen el rescate. A los salvajes se lo añado al primer golpe.
        if (!animal.TryGetComponent(out DeerBehaviour rescue))
            rescue = animal.gameObject.AddComponent<DeerBehaviour>();
        rescue.KnockDown(worldManager, driver.playerObject, pointsLost);

        if (pointsLost > 0f)
        {
            feedback = $"Atropello de un animal · −{pointsLost:0.##} puntos";
            feedbackUntil = Time.time + 3f;
        }
    }

    private void OnCollisionExit(Collision collision)
    {
        Rigidbody animal = collision.rigidbody;
        if (animal == null || !contacts.TryGetValue(animal, out AnimalContact contact))
            return;

        // Solo vuelvo a contar otro golpe cuando el animal lleva un momento separado de todo el coche.
        if (contact.Pairs.Remove((collision.thisCollider, collision.collider)) && contact.Pairs.Count == 0)
            contact.RearmAt = Time.fixedTime + SeparationTime;
    }

    private static bool IsActive(Collider collider) =>
        collider != null && collider.enabled && collider.gameObject.activeInHierarchy;

    private void OnDisable()
    {
        contacts.Clear();
        feedbackUntil = 0f;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Time.time >= feedbackUntil)
            return;

        // Pongo este aviso debajo del aviso del semáforo por si ocurren los dos seguidos.
        float scale = Mathf.Clamp(Screen.width / 1280f, 0.75f, 2f);
        float width = 340f * scale;
        feedbackStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        feedbackStyle.fontSize = Mathf.RoundToInt(17f * scale);
        GUI.Box(new Rect((Screen.width - width) / 2f, WorldScoreHud.NotificationOffset + 64f * scale, width, 34f * scale), feedback, feedbackStyle);
    }
}
