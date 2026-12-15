using System.Collections.Generic;
using UnityEngine;

public class WorldElementChange : MonoBehaviour
{
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private GameObject normal;
    [SerializeField] private GameObject utopico;
    [SerializeField] private GameObject distopico;
    [SerializeField, Range(0f, 50f)] private float dystopianThreshold = 30f;
    [SerializeField, Range(50f, 100f)] private float utopianThreshold = 75f;
    [SerializeField, Min(0f)] private float transitionDuration = 3f;

    // Updating the native tree array and its colliders is more expensive than rendering it.
    private const float SampleInterval = 1f / 20f;
    private const int Utopian = 1;

    private Terrain[] terrains;
    private bool[] originalActiveStates;
    private TerrainData originalVisualData;
    private TerrainCollider terrainCollider;
    private TerrainData originalColliderData;
    private TerrainData runtimeData;
    private float originalDetailDensity;
    private float utopianDetailDensity;
    private WorldManager subscribedWorldManager;

    private float[][,,] groundMaps;
    private float[,,] blendedMap;
    private bool normalAndUtopianShareGround;
    private Vector3? appliedGroundWeights;
    private List<PaintedTree> paintedTrees;
    private TreeInstance[] treeBuffer;
    private int treeBufferStates;
    internal int TreeLayoutVersion { get; private set; }

    private bool started;
    private float? pendingScore;
    private Vector3 currentWeights;
    private Vector3 startWeights;
    private Vector3 targetWeights;
    private float transitionStart;
    private float nextSample;

    private void Start()
    {
        started = true;
        Initialize();
    }

    private void OnEnable()
    {
        if (started)
            Initialize();
    }

    private void Initialize()
    {
        if (worldManager == null)
            return;

        if (normal == null || utopico == null || distopico == null ||
            !normal.TryGetComponent(out Terrain normalTerrain) ||
            !utopico.TryGetComponent(out Terrain utopianTerrain) ||
            !distopico.TryGetComponent(out Terrain dystopianTerrain) ||
            normalTerrain.terrainData == null || utopianTerrain.terrainData == null ||
            dystopianTerrain.terrainData == null)
        {
            ApplyVariant(worldManager.CurrentScore);
            Subscribe();
            return;
        }

        terrains = new[] { normalTerrain, utopianTerrain, dystopianTerrain };
        var sources = new[] { normalTerrain.terrainData, utopianTerrain.terrainData,
            dystopianTerrain.terrainData };

        originalActiveStates = new bool[terrains.Length];
        for (int i = 0; i < terrains.Length; i++)
            originalActiveStates[i] = terrains[i].gameObject.activeSelf;

        // Start from the utopian data to retain its painted detail map and scatter settings.
        runtimeData = Instantiate(sources[Utopian]);
        runtimeData.name = sources[Utopian].name + " (Play Mode)";
        PrepareGround(sources);
        PrepareTrees(sources);

        Terrain liveTerrain = terrains[0];
        originalVisualData = liveTerrain.terrainData;
        terrainCollider = liveTerrain.GetComponent<TerrainCollider>();
        originalColliderData = terrainCollider != null ? terrainCollider.terrainData : null;
        originalDetailDensity = liveTerrain.detailObjectDensity;
        utopianDetailDensity = terrains[Utopian].detailObjectDensity;

        currentWeights = targetWeights = GetWeights(worldManager.CurrentScore);
        ApplyGround(currentWeights);
        ApplyTrees(currentWeights);
        liveTerrain.detailObjectDensity = utopianDetailDensity * currentWeights.y;
        liveTerrain.terrainData = runtimeData;
        if (terrainCollider != null)
            terrainCollider.terrainData = runtimeData;

        terrains[1].gameObject.SetActive(false);
        terrains[2].gameObject.SetActive(false);
        liveTerrain.gameObject.SetActive(true);

        Subscribe();
    }

    private void Subscribe()
    {
        subscribedWorldManager = worldManager;
        subscribedWorldManager.OnWorldStateChanged += QueueScore;
    }

    private void QueueScore(float score)
    {
        pendingScore = score;
    }

    private void ApplyVariant(float score)
    {
        Vector3 weights = GetWeights(score);
        if (normal != null)
            normal.SetActive(weights.x > 0f);
        if (utopico != null)
            utopico.SetActive(weights.y > 0f);
        if (distopico != null)
            distopico.SetActive(weights.z > 0f);
    }

    private Vector3 GetWeights(float score)
    {
        if (score <= dystopianThreshold)
            return Vector3.forward;
        if (score >= utopianThreshold)
            return Vector3.up;
        return Vector3.right;
    }

    private void ChangeTerrain(float score)
    {
        Vector3 target = GetWeights(score);
        if (target == targetWeights)
            return;

        startWeights = currentWeights;
        targetWeights = target;
        transitionStart = nextSample = Time.time;
    }

    private void LateUpdate()
    {
        // Score events may come from physics callbacks. Update tree colliders after that step.
        if (pendingScore.HasValue)
        {
            float score = pendingScore.Value;
            pendingScore = null;
            if (runtimeData == null)
                ApplyVariant(score);
            else
                ChangeTerrain(score);
        }

        if (runtimeData == null || currentWeights.Equals(targetWeights))
            return;

        float time = Time.time;
        float progress = transitionDuration <= 0f ? 1f :
            Mathf.Clamp01((time - transitionStart) / transitionDuration);

        if (time < nextSample && progress < 1f)
            return;

        Vector3 weights = progress >= 1f ? targetWeights :
            Vector3.Lerp(startWeights, targetWeights, Mathf.SmoothStep(0f, 1f, progress));
        ApplyGround(weights);
        ApplyTrees(weights);
        terrains[0].detailObjectDensity = utopianDetailDensity * weights.y;
        currentWeights = weights;
        nextSample = time + SampleInterval;
    }

    private void PrepareGround(TerrainData[] sources)
    {
        var layers = new List<TerrainLayer>();
        bool singleLayer = true;
        int resolution = 16;
        foreach (TerrainData source in sources)
        {
            singleLayer &= source.alphamapLayers == 1;
            resolution = Mathf.Max(resolution, source.alphamapResolution);
            foreach (TerrainLayer layer in source.terrainLayers)
            {
                if (!layers.Contains(layer))
                    layers.Add(layer);
            }
        }

        // A single painted layer covers the entire terrain. The control map can be small
        // without lowering the detail of the tiled diffuse textures.
        if (singleLayer)
            resolution = 16;

        normalAndUtopianShareGround = singleLayer &&
            sources[0].terrainLayers[0] == sources[Utopian].terrainLayers[0];
        appliedGroundWeights = null;

        runtimeData.terrainLayers = layers.ToArray();
        runtimeData.alphamapResolution = resolution;
        blendedMap = new float[resolution, resolution, layers.Count];
        groundMaps = new float[sources.Length][,,];
        for (int state = 0; state < sources.Length; state++)
        {
            TerrainData source = sources[state];
            TerrainLayer[] sourceLayers = source.terrainLayers;
            var map = new float[resolution, resolution, layers.Count];
            groundMaps[state] = map;

            int sourceSize = source.alphamapResolution;
            float[,,] sourceMap = singleLayer ? null : source.GetAlphamaps(0, 0, sourceSize, sourceSize);
            for (int channel = 0; channel < sourceLayers.Length; channel++)
            {
                int mappedChannel = layers.IndexOf(sourceLayers[channel]);
                for (int y = 0; y < resolution; y++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        map[y, x, mappedChannel] += singleLayer ? 1f :
                            sourceMap[y * sourceSize / resolution, x * sourceSize / resolution, channel];
                    }
                }
            }
        }
    }

    private void ApplyGround(Vector3 weights)
    {
        // Only the combined weight matters when both states paint the same layer.
        if (normalAndUtopianShareGround)
            weights = new Vector3(1f - weights.z, 0f, weights.z);

        if (appliedGroundWeights.HasValue && appliedGroundWeights.Value.Equals(weights))
            return;

        for (int y = 0; y < blendedMap.GetLength(0); y++)
        {
            for (int x = 0; x < blendedMap.GetLength(1); x++)
            {
                for (int channel = 0; channel < blendedMap.GetLength(2); channel++)
                {
                    blendedMap[y, x, channel] = groundMaps[0][y, x, channel] * weights.x +
                        groundMaps[1][y, x, channel] * weights.y +
                        groundMaps[2][y, x, channel] * weights.z;
                }
            }
        }

        runtimeData.SetAlphamaps(0, 0, blendedMap);
        appliedGroundWeights = weights;
    }

    private void PrepareTrees(TerrainData[] sources)
    {
        var prototypes = new List<TreePrototype>();
        var prototypeIndices = new Dictionary<(GameObject, float, int), int>();
        var indices = new Dictionary<(int, Vector3, int), int>();
        paintedTrees = new List<PaintedTree>();

        runtimeData.SetTreeInstances(System.Array.Empty<TreeInstance>(), false);
        for (int state = 0; state < sources.Length; state++)
        {
            TreePrototype[] sourcePrototypes = sources[state].treePrototypes;
            var remap = new int[sourcePrototypes.Length];
            for (int i = 0; i < remap.Length; i++)
            {
                TreePrototype prototype = sourcePrototypes[i];
                var key = (prototype.prefab, prototype.bendFactor, prototype.navMeshLod);
                if (!prototypeIndices.TryGetValue(key, out int index))
                {
                    index = prototypes.Count;
                    prototypeIndices.Add(key, index);
                    prototypes.Add(prototype);
                }
                remap[i] = index;
            }

            var occurrences = new Dictionary<(int, Vector3), int>();
            foreach (TreeInstance tree in sources[state].treeInstances)
            {
                TreeInstance instance = tree;
                instance.prototypeIndex = remap[tree.prototypeIndex];
                var location = (instance.prototypeIndex, instance.position);
                occurrences.TryGetValue(location, out int occurrence);
                occurrences[location] = occurrence + 1;
                var key = (instance.prototypeIndex, instance.position, occurrence);
                if (!indices.TryGetValue(key, out int index))
                {
                    index = paintedTrees.Count;
                    indices.Add(key, index);
                    paintedTrees.Add(new PaintedTree(instance));
                }

                PaintedTree painted = paintedTrees[index];
                painted.Width[state] = tree.widthScale;
                painted.Height[state] = tree.heightScale;
                painted.States |= 1 << state;
                paintedTrees[index] = painted;
            }
        }

        runtimeData.treePrototypes = prototypes.ToArray();
    }

    private void ApplyTrees(Vector3 weights)
    {
        int states = (weights.x > 0f ? 1 : 0) | (weights.y > 0f ? 2 : 0) | (weights.z > 0f ? 4 : 0);
        if (states != treeBufferStates)
        {
            int count = 0;
            foreach (PaintedTree painted in paintedTrees)
            {
                if ((painted.States & states) != 0)
                    count++;
            }

            treeBuffer = new TreeInstance[count];
            treeBufferStates = states;
            TreeLayoutVersion++;
        }

        int index = 0;
        foreach (PaintedTree painted in paintedTrees)
        {
            if ((painted.States & states) == 0)
                continue;

            TreeInstance instance = painted.Instance;
            instance.widthScale = Mathf.Max(0.001f, Vector3.Dot(painted.Width, weights));
            instance.heightScale = Mathf.Max(0.001f, Vector3.Dot(painted.Height, weights));
            treeBuffer[index++] = instance;
        }

        runtimeData.SetTreeInstances(treeBuffer, false);
    }

    private void OnDisable()
    {
        if (subscribedWorldManager != null)
            subscribedWorldManager.OnWorldStateChanged -= QueueScore;
        subscribedWorldManager = null;
        pendingScore = null;

        if (runtimeData == null)
            return;

        if (terrains[0] != null)
        {
            terrains[0].terrainData = originalVisualData;
            terrains[0].detailObjectDensity = originalDetailDensity;
        }
        if (terrainCollider != null)
            terrainCollider.terrainData = originalColliderData;

        for (int i = 0; i < terrains.Length; i++)
        {
            if (terrains[i] != null)
                terrains[i].gameObject.SetActive(originalActiveStates[i]);
        }

        Destroy(runtimeData);
        runtimeData = null;
        treeBuffer = null;
        treeBufferStates = 0;
    }

    private struct PaintedTree
    {
        public readonly TreeInstance Instance;
        public Vector3 Width;
        public Vector3 Height;
        public int States;

        public PaintedTree(TreeInstance instance)
        {
            Instance = instance;
            Width = Vector3.zero;
            Height = Vector3.zero;
            States = 0;
        }
    }
}
