using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

// Al empezar la partida elijo animales y recorridos al azar en cada zona del mapa.
public class WildlifeSpawner : MonoBehaviour
{
    [Flags]
    private enum Habitat { Woodland = 1, Shore = 2, Alpine = 4 }

    [Serializable]
    private class Species
    {
        public ForestAnimal prefab;
        public Habitat habitats;
        [Range(0.1f, 1.5f)] public float playerHeightRatio;
    }

    [Serializable]
    private class SpawnMap
    {
        public SpawnArea[] zones;
    }

    [Serializable]
    private class SpawnArea
    {
        public string name;
        public string habitat;
        public Patrol[] patrols;
    }

    [Serializable]
    private struct Patrol
    {
        public Vector3 start;
        public Vector3 end;
    }

    [SerializeField] private Transform player;
    [SerializeField] private TextAsset spawnMap;
    [SerializeField] private Species[] species;
    [SerializeField, Range(1, 3)] private int maxAnimalsPerZone = 2;
    [SerializeField] private int seedOverride;

    private readonly RaycastHit[] groundHits = new RaycastHit[24];
    public float PlayerHeight { get; private set; }

    private void Start()
    {
        if (player == null || spawnMap == null || species == null || species.Length == 0)
            return;

        var map = JsonUtility.FromJson<SpawnMap>(spawnMap.text);
        if (map?.zones == null)
            return;

        // Mido al jugador una vez. Si el campo de semilla está a cero, cada partida hace otro sorteo.
        PlayerHeight = FindPlayerHeight();
        var random = seedOverride == 0 ? new Random() : new Random(seedOverride);
        var counts = new Dictionary<Species, int>();
        foreach (var entry in species)
            counts[entry] = 0;
        Physics.SyncTransforms();
        foreach (var area in map.zones)
            SpawnInArea(area, random, counts);
        Physics.SyncTransforms();
    }

    private void SpawnInArea(SpawnArea area, Random random, Dictionary<Species, int> counts)
    {
        // Cada zona tiene sus propios recorridos y especies que encajan con el lugar.
        Habitat habitat = area.habitat switch
        {
            "shore" => Habitat.Shore,
            "alpine" => Habitat.Alpine,
            _ => Habitat.Woodland
        };
        var localSpecies = Array.FindAll(species, entry => entry.prefab != null && (entry.habitats & habitat) != 0);
        if (localSpecies.Length == 0 || area.patrols == null)
            return;

        var parent = new GameObject(area.name).transform;
        parent.SetParent(transform, false);
        var candidates = (Patrol[])area.patrols.Clone();
        var usedRoutes = new List<Vector3[]>();
        int wanted = random.Next(1, maxAnimalsPerZone + 1);
        for (int i = 0; i < candidates.Length && usedRoutes.Count < wanted; i++)
        {
            // Saco una ruta distinta en cada intento, como al barajar una lista.
            int choice = random.Next(i, candidates.Length);
            (candidates[i], candidates[choice]) = (candidates[choice], candidates[i]);
            Species entry = ChooseSpecies(localSpecies, counts, random);
            float height = PlayerHeight * entry.playerHeightRatio * (0.96f + 0.08f * (float)random.NextDouble());
            if (!TryRoute(candidates[i], height, usedRoutes, out var route))
                continue;

            var forward = route[1] - route[0];
            forward.y = 0f;
            var animal = Instantiate(entry.prefab, route[0], Quaternion.LookRotation(forward), parent);
            animal.name = entry.prefab.name + " " + (usedRoutes.Count + 1);
            FitToHeight(animal, height);
            animal.SetPatrol(route, 0.6f + 2.4f * (float)random.NextDouble());
            usedRoutes.Add(route);
            counts[entry]++;
        }

        if (usedRoutes.Count == 0)
            Debug.LogWarning($"No encontré suelo despejado para animales en {area.name}.", this);
    }

    private static Species ChooseSpecies(Species[] options, Dictionary<Species, int> counts, Random random)
    {
        // Entre las especies de esta zona, doy prioridad a las que han salido menos en el mapa.
        int fewest = int.MaxValue;
        foreach (var entry in options)
            fewest = Mathf.Min(fewest, counts[entry]);
        var choices = Array.FindAll(options, entry => counts[entry] == fewest);
        return choices[random.Next(choices.Length)];
    }

    private bool TryRoute(Patrol patrol, float height, List<Vector3[]> usedRoutes, out Vector3[] route)
    {
        // Compruebo toda la línea. Tomo varios puntos para seguir las pendientes.
        int segments = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(patrol.start, patrol.end) / 0.5f));
        route = new Vector3[segments + 1];
        float radius = Mathf.Clamp(height * 0.21f, 0.24f, 0.52f);
        for (int i = 0; i <= segments; i++)
        {
            var estimate = Vector3.Lerp(patrol.start, patrol.end, i / (float)segments);
            if (!TryGround(estimate, out route[i]) ||
                (i > 0 && Mathf.Abs(route[i].y - route[i - 1].y) > 0.34f) ||
                IsTooClose(route[i], usedRoutes))
                return false;

            var lower = route[i] + Vector3.up * (radius + 0.12f);
            var upper = route[i] + Vector3.up * Mathf.Max(radius + 0.12f, height * 0.8f);
            if (Physics.CheckCapsule(lower, upper, radius, ~0, QueryTriggerInteraction.Ignore))
                return false;
        }
        return true;
    }

    private bool TryGround(Vector3 estimate, out Vector3 grounded)
    {
        // Busco el suelo real de la escena desde arriba, por si su altura difiere de la del mapa.
        grounded = estimate;
        int count = Physics.RaycastNonAlloc(estimate + Vector3.up * 3f, Vector3.down, groundHits, 7f,
            ~0, QueryTriggerInteraction.Ignore);
        if (count == groundHits.Length)
            return false;

        var nearest = new RaycastHit();
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.distance < distance)
            {
                nearest = hit;
                distance = hit.distance;
            }
        }
        if (nearest.collider == null || nearest.normal.y < 0.78f ||
            Mathf.Abs(nearest.point.y - estimate.y) > 1.45f || !IsLand(nearest.collider))
            return false;

        grounded = nearest.point;
        return true;
    }

    private static bool IsLand(Collider surface)
    {
        // Acepto el Terrain o las mallas del suelo. Las rutas del mapa ya dejan margen al agua y al asfalto.
        if (surface is TerrainCollider)
            return true;

        string label = surface.name.ToLowerInvariant();
        if (surface.TryGetComponent<MeshRenderer>(out var renderer))
            foreach (var material in renderer.sharedMaterials)
                if (material != null)
                    label += " " + material.name.ToLowerInvariant();

        return (label.Contains("grass") || label.Contains("ground") || label.Contains("fill") || label.Contains("snow")) &&
            !label.Contains("asphalt") && !label.Contains("water") && !label.Contains("cliff");
    }

    private static bool IsTooClose(Vector3 point, List<Vector3[]> routes)
    {
        // Dejo algo de espacio entre animales para que no se crucen dos rutas de la misma zona.
        foreach (var route in routes)
        foreach (var other in route)
        {
            var offset = other - point;
            offset.y = 0f;
            if (offset.sqrMagnitude < 3.2f * 3.2f)
                return true;
        }
        return false;
    }

    private float FindPlayerHeight()
    {
        if (TryVisualBounds(player, out var bounds))
            return bounds.size.y;
        if (player.TryGetComponent<CharacterController>(out var capsule))
            return capsule.height * Mathf.Abs(player.lossyScale.y);
        return 1.7f;
    }

    private static void FitToHeight(ForestAnimal animal, float height)
    {
        // Uso el modelo que se ve en pantalla como referencia y escalo también el collider del animal.
        var animator = animal.GetComponentInChildren<Animator>();
        if (animator == null)
            return;
        animator.Update(0f);
        if (!TryVisualBounds(animator.transform, out var bounds))
            return;

        float scale = height / bounds.size.y;
        animal.transform.localScale *= scale;
        var feet = animal.transform.position;
        animator.transform.position += Vector3.up * (0.015f + (feet.y - bounds.min.y) * scale);
    }

    private static bool TryVisualBounds(Transform target, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var renderer in target.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is SkinnedMeshRenderer || renderer is MeshRenderer))
                continue;
            if (found)
                bounds.Encapsulate(renderer.bounds);
            else
                bounds = renderer.bounds;
            found = true;
        }
        return found && float.IsFinite(bounds.size.y) && bounds.size.y > 0.1f;
    }
}
