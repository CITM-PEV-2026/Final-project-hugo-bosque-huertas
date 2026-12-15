using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

[DefaultExecutionOrder(100)]
public sealed class ZombieSpawner : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Transform player;
    [SerializeField] private CarInteraction car;
    [SerializeField] private Terrain preferredTerrain;
    [SerializeField] private WorldElementChange terrainTransition;
    [SerializeField] private Transform[] meshGroundRoots = Array.Empty<Transform>();
    [SerializeField] private MeshRenderer[] waterMeshes = Array.Empty<MeshRenderer>();
    [SerializeField] private GameObject zombiePrefab;
    [SerializeField, Min(1f)] private float spawnRadius = 40f;
    [SerializeField, Min(0.5f)] private float separation = 3f;
    [SerializeField, Min(0f)] private float walkSpeed = 0.8f;
    [SerializeField, Min(1)] private int population = 24;
    [SerializeField, Range(1, 16)] private int walkersCheckedPerFrame = 5;
    [SerializeField, Range(1, 16)] private int spawnAttemptsPerFrame = 3;
    [SerializeField, Range(0f, 60f)] private float maximumSlope = 32f;

    private const float SpawnScore = 30f;
    private const float RunOverReward = 15f;
    private const float MinimumDrivingSpeed = 0.25f;
    private const float BodyRadius = 0.38f;
    private const float TurnSpeed = 110f;
    private const float LookAhead = 0.8f;
    private const float GroundStep = 0.34f;
    private const float MinimumSpawnDistance = 5f;
    private const int WaterLayer = 4;
    private const int SolidLayers = Physics.DefaultRaycastLayers & ~(1 << WaterLayer);
    private const float TreeCellSize = 4f;
    private const int TreesIndexedPerFrame = 1024;

    private readonly List<Walker> walkers = new();
    private readonly Stack<Walker> pool = new();
    private readonly List<Collider> waterSurfaces = new();
    private readonly HashSet<MeshCollider> meshGround = new();
    private readonly RaycastHit[] groundHits = new RaycastHit[24];
    private readonly Dictionary<Vector2Int, List<int>> treeCells = new();
    private bool waterPrepared;
    private bool spawning;
    private Rigidbody carBody;
    private Collider[] carColliders;
    private readonly Collider[] runOverHits = new Collider[16];
    private Terrain terrain;
    private TerrainData terrainData;
    private TerrainCollider terrainCollider;
    private Vector3 terrainOrigin;
    private Vector3 terrainSize;
    private int nextWalker;
    private int treeCount = -1;
    private int treeLayoutVersion;
    private int indexedTrees;
    private bool[] treePrototypes;

    private void Awake()
    {
        if (car != null && car.TryGetComponent(out carBody))
            carColliders = car.GetComponentsInChildren<Collider>(true);

        foreach (Transform root in meshGroundRoots)
        {
            if (root == null)
                continue;

            foreach (MeshCollider surface in root.GetComponentsInChildren<MeshCollider>(true))
                meshGround.Add(surface);
        }
    }

    private void OnEnable()
    {
        if (worldManager == null)
            return;

        worldManager.OnWorldStateChanged += OnScoreChanged;
        OnScoreChanged(worldManager.CurrentScore);
    }

    private void OnDisable()
    {
        if (worldManager != null)
            worldManager.OnWorldStateChanged -= OnScoreChanged;

        ClearWalkers();
    }

    private void OnDestroy()
    {
        foreach (Collider surface in waterSurfaces)
        {
            if (surface != null)
                Destroy(surface.gameObject);
        }
    }

    private void OnScoreChanged(float score)
    {
        // The score can change inside a physics callback. Recycle in LateUpdate.
        spawning = score <= SpawnScore;
    }

    private void ScoreRunOvers()
    {
        if (!spawning || walkers.Count == 0 || carBody == null || car == null || !car.IsDriving)
            return;

        Vector3 velocity = carBody.linearVelocity;
        float speedSquared = velocity.x * velocity.x + velocity.z * velocity.z;
        if (speedSquared < MinimumDrivingSpeed * MinimumDrivingSpeed)
            return;

        Bounds? carBounds = null;
        int layers = 0;
        foreach (Collider shape in carColliders)
        {
            if (shape == null || !shape.enabled || !shape.gameObject.activeInHierarchy ||
                shape.isTrigger || shape.attachedRigidbody != carBody)
                continue;

            Bounds combined = carBounds ?? shape.bounds;
            combined.Encapsulate(shape.bounds);
            carBounds = combined;
            layers |= 1 << shape.gameObject.layer;
        }

        if (!carBounds.HasValue)
            return;

        Bounds nearby = carBounds.Value;
        nearby.Expand(3.5f);
        int hitCount = 0;
        foreach (Walker walker in walkers)
        {
            Vector3 feet = walker.Root.position;
            if (walker.ScoredRunOver || !nearby.Contains(feet) || !OverlapsCar(feet, layers))
                continue;

            walker.ScoredRunOver = true;
            hitCount++;
        }

        if (hitCount > 0)
            worldManager.ApplyModifier(hitCount * RunOverReward);
    }

    private bool OverlapsCar(Vector3 feet, int layers)
    {
        // Los zombis son visuales. Consulto su volumen sin añadirles cuerpos ni triggers.
        Vector3 lower = feet + Vector3.up * BodyRadius;
        Vector3 upper = feet + Vector3.up * 1.35f;
        Collider[] hits = runOverHits;
        int count = Physics.OverlapCapsuleNonAlloc(lower, upper, BodyRadius, hits, layers,
            QueryTriggerInteraction.Ignore);

        if (count == hits.Length)
        {
            hits = Physics.OverlapCapsule(lower, upper, BodyRadius, layers, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }

        for (int i = 0; i < count; i++)
        {
            if (hits[i].attachedRigidbody == carBody)
                return true;
        }

        return false;
    }

    private void LateUpdate()
    {
        // La comprobación de ruta puede reciclar un zombi si el coche ya ocupa su espacio.
        ScoreRunOvers();

        if (!spawning || player == null || zombiePrefab == null || !RefreshTerrain())
        {
            ClearWalkers();
            return;
        }

        if (!waterPrepared)
            PrepareWaterSurfaces();

        Vector3 center = player.position;
        if (car != null && car.IsDriving)
        {
            // The imported car's pivot is offset from the body and wheels.
            Transform carCenter = car.carCameraTarget != null ? car.carCameraTarget : car.carController.transform;
            center = carCenter.position;
        }
        float radiusSquared = spawnRadius * spawnRadius;
        for (int i = walkers.Count - 1; i >= 0; i--)
        {
            if (DistanceSquared(walkers[i].Root.position, center) > radiusSquared)
                Recycle(i);
        }

        if (!UpdateTreeIndex())
            return;

        int checks = Mathf.Min(walkersCheckedPerFrame, walkers.Count);
        for (int i = 0; i < checks; i++)
        {
            nextWalker %= walkers.Count;
            if (CheckRoute(walkers[nextWalker], center))
                nextWalker++;
            else
                Recycle(nextWalker);
        }

        foreach (Walker walker in walkers)
            Move(walker, center, Time.deltaTime);

        for (int i = 0; i < spawnAttemptsPerFrame && walkers.Count < population; i++)
        {
            // Instantiate at most one model per frame until the pool reaches capacity.
            if (TrySpawn(center))
                break;
        }
    }

    private bool RefreshTerrain()
    {
        Terrain active = preferredTerrain != null && preferredTerrain.isActiveAndEnabled
            ? preferredTerrain : Terrain.activeTerrain;
        TerrainData data = active != null ? active.terrainData : null;
        if (terrain != active || terrainData != data)
        {
            terrain = active;
            terrainCollider = active != null ? active.GetComponent<TerrainCollider>() : null;
            terrainData = data;
            treeCount = -1;
            if (data != null)
            {
                TreePrototype[] prototypes = data.treePrototypes;
                treePrototypes = new bool[prototypes.Length];
                for (int i = 0; i < prototypes.Length; i++)
                {
                    GameObject prefab = prototypes[i].prefab;
                    treePrototypes[i] = prefab != null &&
                        prefab.name.Contains("Tree", StringComparison.OrdinalIgnoreCase);
                }
            }
            foreach (Walker walker in walkers)
                walker.ClearDistance = 0f;
        }

        if (data == null)
            return false;

        terrainOrigin = active.GetPosition();
        terrainSize = data.size;
        return true;
    }

    private bool UpdateTreeIndex()
    {
        int count = terrainData.treeInstanceCount;
        int version = terrainTransition != null ? terrainTransition.TreeLayoutVersion : 0;
        if (count != treeCount || version != treeLayoutVersion)
        {
            treeCells.Clear();
            indexedTrees = 0;
            treeCount = count;
            treeLayoutVersion = version;
            foreach (Walker walker in walkers)
                walker.ClearDistance = 0f;
        }

        int end = Mathf.Min(treeCount, indexedTrees + TreesIndexedPerFrame);
        for (; indexedTrees < end; indexedTrees++)
        {
            TreeInstance tree = terrainData.GetTreeInstance(indexedTrees);
            if (!treePrototypes[tree.prototypeIndex])
                continue;

            Vector3 position = TreePosition(tree);
            Vector2Int cell = TreeCell(position);
            if (!treeCells.TryGetValue(cell, out List<int> trees))
            {
                trees = new List<int>();
                treeCells.Add(cell, trees);
            }
            trees.Add(indexedTrees);
        }

        return indexedTrees == treeCount;
    }

    private bool IsNearTree(Vector3 position)
    {
        Vector2Int cell = TreeCell(position);
        for (int z = -1; z <= 1; z++)
        for (int x = -1; x <= 1; x++)
        {
            if (!treeCells.TryGetValue(cell + new Vector2Int(x, z), out List<int> trees))
                continue;

            foreach (int index in trees)
            {
                TreeInstance tree = terrainData.GetTreeInstance(index);
                // Painted trees can have no collider and change width as the terrain blends.
                float radius = BodyRadius + Mathf.Min(1.65f, tree.widthScale * 0.6f);
                if (tree.widthScale > 0.08f && DistanceSquared(TreePosition(tree), position) < radius * radius)
                {
                    float treeBase = terrainOrigin.y +
                        terrainData.GetInterpolatedHeight(tree.position.x, tree.position.z);
                    if (Mathf.Abs(position.y - treeBase) < 1f)
                        return true;
                }
            }
        }

        return false;
    }

    private Vector3 TreePosition(TreeInstance tree) => terrainOrigin + Vector3.Scale(tree.position, terrainSize);

    private static Vector2Int TreeCell(Vector3 position) =>
        new(Mathf.FloorToInt(position.x / TreeCellSize), Mathf.FloorToInt(position.z / TreeCellSize));

    private bool TrySpawn(Vector3 center)
    {
        Vector2 offset = Random.insideUnitCircle * spawnRadius;
        if (offset.sqrMagnitude < MinimumSpawnDistance * MinimumSpawnDistance)
            return false;

        Vector3 position = center + new Vector3(offset.x, 0f, offset.y);
        if (!TryWalkable(position, spawnRadius, null, out position))
            return false;

        Walker walker = pool.Count > 0 ? pool.Pop() : new Walker(Instantiate(zombiePrefab, transform));
        float heading = Random.Range(0f, 360f);
        walker.Root.SetPositionAndRotation(position, Quaternion.Euler(0f, heading, 0f));
        walker.Heading = heading;
        walker.ClearDistance = 0f;
        walker.GroundBlocked = false;
        walker.ScoredRunOver = false;
        walker.PreferredTurn = 0f;
        walker.NextWander = Time.time + Random.Range(2f, 6f);
        walker.Root.gameObject.SetActive(true);
        walkers.Add(walker);
        return true;
    }

    private bool CheckRoute(Walker walker, Vector3 center)
    {
        Vector3 position = walker.Root.position;
        // A tree can appear in the same spot during a terrain transition.
        if (!TryWalkable(position, GroundStep, walker, out Vector3 grounded, checkSeparation: false))
            return false;

        walker.Root.position = grounded;
        if (Time.time >= walker.NextWander)
        {
            walker.Heading += Random.Range(-110f, 110f);
            walker.NextWander = Time.time + Random.Range(2f, 6f);
            walker.PreferredTurn = 0f;
        }

        Vector3 forward = walker.Root.forward;
        Vector3 ahead = grounded + forward * LookAhead;
        float halfLookAhead = LookAhead * 0.5f;
        Vector3 midpoint = grounded + forward * halfLookAhead;
        float radiusSquared = spawnRadius * spawnRadius;
        if (!walker.GroundBlocked && DistanceSquared(midpoint, center) <= radiusSquared &&
            TryWalkable(midpoint, GroundStep, walker, out Vector3 middle))
        {
            // Use the clear part of the route even if the second half reaches a wall or edge.
            walker.ClearDistance = halfLookAhead;
            if (DistanceSquared(ahead, center) <= radiusSquared &&
                TryWalkable(new Vector3(ahead.x, middle.y, ahead.z), GroundStep, walker, out _))
                walker.ClearDistance = LookAhead;
            walker.CheckedForward = forward;
            return true;
        }

        walker.ClearDistance = 0f;
        if (walker.GroundBlocked)
            walker.PreferredTurn = 0f;
        walker.GroundBlocked = false;
        if (walker.PreferredTurn == 0f || Mathf.Abs(Mathf.DeltaAngle(walker.Root.eulerAngles.y, walker.Heading)) < 5f)
        {
            walker.PreferredTurn = Random.value < 0.5f ? -1f : 1f;
            walker.Heading = walker.Root.eulerAngles.y + walker.PreferredTurn * Random.Range(90f, 150f);
        }
        return true;
    }

    private void Move(Walker walker, Vector3 center, float deltaTime)
    {
        Transform root = walker.Root;
        Quaternion facing = Quaternion.Euler(0f, walker.Heading, 0f);
        root.rotation = Quaternion.RotateTowards(root.rotation, facing, TurnSpeed * deltaTime);
        float distance = Mathf.Min(walkSpeed * deltaTime, walker.ClearDistance);
        if (distance <= 0f)
            return;

        Vector3 next = root.position + walker.CheckedForward * distance;
        if (DistanceSquared(next, center) > spawnRadius * spawnRadius || !HasSeparation(next, walker))
        {
            walker.ClearDistance = 0f;
            return;
        }

        // A road lip can sit between the route samples. Reuse the short ground probe
        // for the actual step and leave clearance and water checks on the route budget.
        if (!TrySampleGround(next, GroundStep, out Vector3 grounded))
        {
            walker.ClearDistance = 0f;
            walker.GroundBlocked = true;
            return;
        }

        root.position = grounded;
        walker.ClearDistance -= distance;
    }

    private bool TrySampleGround(Vector3 position, float verticalRange, out Vector3 grounded)
    {
        grounded = position;
        Vector3 origin = position + Vector3.up * verticalRange;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, verticalRange * 2f,
            SolidLayers, QueryTriggerInteraction.Ignore);
        if (count == groundHits.Length)
            return false;

        // Evaluate the topmost floor first so a steep mesh cannot expose the terrain underneath.
        RaycastHit floor = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.distance >= nearest ||
                (hit.collider != terrainCollider && !(hit.collider is MeshCollider mesh && meshGround.Contains(mesh))))
                continue;

            nearest = hit.distance;
            floor = hit;
        }

        if (floor.collider == null || floor.normal.y < Mathf.Cos(maximumSlope * Mathf.Deg2Rad))
            return false;

        grounded = floor.point;
        return true;
    }

    private bool TryWalkable(Vector3 position, float verticalRange, Walker walker, out Vector3 grounded,
        bool checkSeparation = true)
    {
        if (!TrySampleGround(position, verticalRange, out grounded) ||
            (checkSeparation && !HasSeparation(grounded, walker)) || IsNearTree(grounded) || IsWater(grounded))
            return false;

        Vector3 lower = grounded + Vector3.up * (BodyRadius + 0.27f);
        Vector3 upper = grounded + Vector3.up * 1.35f;
        return !Physics.CheckCapsule(lower, upper, BodyRadius, SolidLayers, QueryTriggerInteraction.Ignore);
    }

    private void PrepareWaterSurfaces()
    {
        foreach (MeshRenderer renderer in waterMeshes)
        {
            if (renderer == null || !renderer.TryGetComponent(out MeshFilter mesh) || mesh.sharedMesh == null)
                continue;

            // A render-only water mesh still needs a surface query. Keep it out of collision pairs.
            var surface = new GameObject("Zombie water query");
            surface.layer = WaterLayer;
            surface.transform.SetParent(renderer.transform, false);
            var query = surface.AddComponent<MeshCollider>();
            query.sharedMesh = mesh.sharedMesh;
            query.excludeLayers = ~0;
            query.layerOverridePriority = 1;
            waterSurfaces.Add(query);
        }

        waterPrepared = true;
    }

    private bool IsWater(Vector3 point)
    {
        foreach (Collider surface in waterSurfaces)
        {
            if (surface == null || !surface.gameObject.activeInHierarchy)
                continue;

            Bounds bounds = surface.bounds;
            if (point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z ||
                point.z > bounds.max.z || point.y > bounds.max.y + 0.15f)
                continue;

            Vector3 origin = new Vector3(point.x, bounds.max.y + 1f, point.z);
            if (surface.Raycast(new Ray(origin, Vector3.down), out _, origin.y - point.y + 0.15f))
                return true;
        }

        return false;
    }

    private bool HasSeparation(Vector3 point, Walker self)
    {
        float minimum = separation * separation;
        foreach (Walker other in walkers)
        {
            if (other != self && DistanceSquared(point, other.Root.position) < minimum)
                return false;
        }

        return true;
    }

    private static float DistanceSquared(Vector3 first, Vector3 second)
    {
        float x = first.x - second.x;
        float z = first.z - second.z;
        return x * x + z * z;
    }

    private void ClearWalkers()
    {
        while (walkers.Count > 0)
            Recycle(walkers.Count - 1);
        nextWalker = 0;
    }

    private void Recycle(int index)
    {
        Walker walker = walkers[index];
        walker.Root.gameObject.SetActive(false);
        pool.Push(walker);
        walkers.RemoveAt(index);
    }

    private sealed class Walker
    {
        public readonly Transform Root;
        public float Heading;
        public float NextWander;
        public float PreferredTurn;
        public float ClearDistance;
        public Vector3 CheckedForward;
        public bool GroundBlocked;
        public bool ScoredRunOver;

        public Walker(GameObject instance) => Root = instance.transform;
    }
}
