using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

// Espero a que el terreno tenga sus árboles y colliders antes de comprobar los recorridos.
[DefaultExecutionOrder(50)]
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

    // Durante el reparto guardo qué rutas he probado y cuáles ya están ocupadas en cada zona.
    private sealed class Zone
    {
        public Transform parent;
        public Species[] options;
        public Patrol[] candidates;
        public int nextRoute;
        public int normalCount;
        public readonly List<Vector3[]> routes = new();
    }

    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Transform player;
    [SerializeField] private TextAsset spawnMap;
    [SerializeField] private Species[] species;
    [SerializeField, Range(1, 3)] private int maxAnimalsPerZone = 2;
    [Tooltip("Total del mapa en el mundo utópico, incluidos los animales de rescate de la carretera.")]
    [SerializeField, Min(1)] private int utopianPopulation = 100;
    [SerializeField] private int seedOverride;

    private readonly RaycastHit[] groundHits = new RaycastHit[24];
    private readonly Dictionary<Collider, bool> landByCollider = new();
    private readonly List<ForestAnimal> extraAnimals = new();
    private Camera viewCamera;
    private bool inUtopia;
    private bool pendingChange;
    private float nextChange;
    public float PlayerHeight { get; private set; }

    private void OnEnable()
    {
        if (worldManager == null)
            return;

        worldManager.OnWorldChanged += ChangePopulation;
        ChangePopulation(worldManager.estadoActual);
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldChanged -= ChangePopulation;
    }

    private void ChangePopulation(WorldManager.WorldState state)
    {
        // El cambio puede venir de un choque. No toco los colliders dentro de esa llamada.
        inUtopia = state == WorldManager.WorldState.Utopico;
        pendingChange = true;
        nextChange = 0f;
    }

    private void LateUpdate()
    {
        if (!pendingChange || Time.time < nextChange)
            return;

        // Reutilizo los animales en grupos pequeños para acompañar la transición del terreno.
        nextChange = Time.time + 0.1f;
        pendingChange = false;
        int remaining = 3;
        foreach (ForestAnimal animal in extraAnimals)
        {
            if (animal == null || animal.gameObject.activeSelf == inUtopia)
                continue;

            pendingChange = true;
            // No retiro una patrulla herida o a la vista. Al volver a utopía recupero toda la población.
            if (!animal.enabled || (!inUtopia && IsNearOrVisible(animal.transform.position)))
                continue;

            animal.gameObject.SetActive(inUtopia);
            if (--remaining == 0)
                break;
        }
    }

    private bool IsNearOrVisible(Vector3 position)
    {
        // La cámara sigue al personaje y también al coche. Evito que desaparezcan delante de él.
        if (viewCamera == null)
            return false;
        if ((viewCamera.transform.position - position).sqrMagnitude < 20f * 20f)
            return true;

        Vector3 point = viewCamera.WorldToViewportPoint(position);
        return point.z > 0f && point.z < 100f && point.x > -0.1f && point.x < 1.1f &&
            point.y > -0.1f && point.y < 1.1f;
    }

    private void Start()
    {
        if (player == null || spawnMap == null || species == null || species.Length == 0)
            return;

        var map = JsonUtility.FromJson<SpawnMap>(spawnMap.text);
        if (map?.zones == null)
            return;

        // Mido al jugador una vez. Si el campo de semilla está a cero, cada partida hace otro sorteo.
        viewCamera = Camera.main;
        inUtopia = worldManager != null && worldManager.estadoActual == WorldManager.WorldState.Utopico;
        PlayerHeight = FindPlayerHeight();
        var random = seedOverride == 0 ? new Random() : new Random(seedOverride);
        var counts = new Dictionary<Species, int>();
        foreach (var entry in species)
            counts[entry] = 0;
        // Cuento una sola vez los animales de carretera, antes de crear las patrullas.
        int fixedAnimals = 0;
        foreach (var rescue in FindObjectsByType<DeerBehaviour>(FindObjectsSortMode.None))
            if (rescue.gameObject.scene == gameObject.scene && !rescue.TryGetComponent<ForestAnimal>(out _))
                fixedAnimals++;

        var zones = new List<Zone>();
        foreach (var area in map.zones)
        {
            var zone = PrepareZone(area, random);
            if (zone != null)
                zones.Add(zone);
        }

        // Barajo las zonas para que las últimas plazas no sean siempre para el mismo bosque.
        for (int i = 0; i < zones.Count; i++)
        {
            int choice = random.Next(i, zones.Count);
            (zones[i], zones[choice]) = (zones[choice], zones[i]);
        }

        Physics.SyncTransforms();
        int target = worldManager == null ? 0 : Mathf.Max(0, utopianPopulation - fixedAnimals);
        int spawned = 0;
        // Una patrulla por zona en cada vuelta. Si se agotan las rutas seguras, sigo en las demás.
        bool added;
        do
        {
            added = false;
            foreach (var zone in zones)
            {
                if (spawned >= target && zone.routes.Count >= zone.normalCount)
                    continue;
                if (TrySpawn(zone, random, counts))
                {
                    spawned++;
                    added = true;
                }
            }
        } while (added);

        if (spawned < target)
            Debug.LogWarning($"Solo hay rutas seguras para {spawned} de {target} patrullas.", this);
        landByCollider.Clear();
        Physics.SyncTransforms();
    }

    private Zone PrepareZone(SpawnArea area, Random random)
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
            return null;

        var parent = new GameObject(area.name).transform;
        parent.SetParent(transform, false);
        return new Zone
        {
            parent = parent,
            options = localSpecies,
            candidates = area.patrols,
            normalCount = random.Next(1, maxAnimalsPerZone + 1)
        };
    }

    private bool TrySpawn(Zone zone, Random random, Dictionary<Species, int> counts)
    {
        var candidates = zone.candidates;
        while (zone.nextRoute < candidates.Length)
        {
            // Saco una ruta distinta en cada intento, como al barajar una lista.
            int i = zone.nextRoute++;
            int choice = random.Next(i, candidates.Length);
            (candidates[i], candidates[choice]) = (candidates[choice], candidates[i]);
            Species entry = ChooseSpecies(zone.options, counts, random);
            float height = PlayerHeight * entry.playerHeightRatio * (0.96f + 0.08f * (float)random.NextDouble());
            if (!TryRoute(candidates[i], height, zone.routes, out var route))
                continue;

            var forward = route[1] - route[0];
            forward.y = 0f;
            var animal = Instantiate(entry.prefab, route[0], Quaternion.LookRotation(forward), zone.parent);
            animal.name = entry.prefab.name + " " + (zone.routes.Count + 1);
            FitToHeight(animal, height);
            animal.SetPatrol(route, 0.6f + 2.4f * (float)random.NextDouble());
            if (zone.routes.Count >= zone.normalCount)
            {
                extraAnimals.Add(animal);
                animal.gameObject.SetActive(inUtopia);
            }
            zone.routes.Add(route);
            counts[entry]++;
            return true;
        }

        if (zone.routes.Count == 0)
            Debug.LogWarning($"No encontré suelo despejado para animales en {zone.parent.name}.", this);
        return false;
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
            Mathf.Abs(nearest.point.y - estimate.y) > 1.45f)
            return false;

        // Muchos puntos de una ruta caen sobre la misma malla. Solo leo su material una vez.
        if (!landByCollider.TryGetValue(nearest.collider, out bool land))
        {
            land = IsLand(nearest.collider);
            landByCollider.Add(nearest.collider, land);
        }
        if (!land)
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
        {
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null)
                    continue;

                label += " " + material.name.ToLowerInvariant();
                // En las mallas con transición, el nombre de la hierba está en la textura del estado normal.
                if (material.HasProperty("_NormalTexture") && material.GetTexture("_NormalTexture") is Texture texture)
                    label += " " + texture.name.ToLowerInvariant();
            }
        }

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
