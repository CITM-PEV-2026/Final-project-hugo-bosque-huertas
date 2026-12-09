using System.Collections.Generic;
using UnityEngine;

public class RoadChange : MonoBehaviour
{
    [Header("Referencies")]
    public WorldManager worldManager;

    [SerializeField] private Material roadMaterial;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)]
    private float dystopianThreshold = 45f;

    [SerializeField, Range(50f, 100f)]
    private float utopianThreshold = 55f;

    [Header("Transicio")]
    [Min(0f)]
    public float transitionDuration = 3f;

    private static readonly int BlendUtopian = Shader.PropertyToID("_BlendUtopian");
    private static readonly int BlendDystopian = Shader.PropertyToID("_BlendDystopian");

    // Diversos trams poden referenciar el mateix material.
    private static readonly Dictionary<(int, Material), RoadMaterialInstance> instances = new();

    private bool started;
    private (int Scene, Material Source) instanceKey;
    private RoadMaterialInstance instance;
    private WorldManager subscribedWorldManager;

    private void Start()
    {
        started = true;
        BindMaterial();
    }

    private void OnEnable()
    {
        if (started)
            BindMaterial();
    }

    private void BindMaterial()
    {
        if (worldManager == null || roadMaterial == null ||
            !roadMaterial.HasProperty(BlendUtopian) || !roadMaterial.HasProperty(BlendDystopian))
            return;

        var scene = gameObject.scene;
        instanceKey = (scene.handle, roadMaterial);
        if (!instances.TryGetValue(instanceKey, out instance))
        {
            instance = new RoadMaterialInstance(roadMaterial);
            instance.Target = GetBlend(worldManager.CurrentScore);
            instance.ApplyBlend(instance.Target);

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (ReplaceMaterial(renderer, roadMaterial, instance.Material))
                        instance.Renderers.Add(renderer);
                }
            }

            instances.Add(instanceKey, instance);
        }

        instance.Users++;
        subscribedWorldManager = worldManager;
        subscribedWorldManager.OnWorldStateChanged += ChangeRoad;
    }

    private Vector2 GetBlend(float score)
    {
        if (score <= dystopianThreshold)
            return Vector2.up;
        if (score >= utopianThreshold)
            return Vector2.right;

        return Vector2.zero;
    }

    private void ChangeRoad(float score)
    {
        Vector2 target = GetBlend(score);
        if (target == instance.Target)
            return;

        instance.StartBlend = instance.CurrentBlend;
        instance.Target = target;
        instance.StartTime = Time.time;
        instance.Duration = transitionDuration;

        if (transitionDuration <= 0f)
            instance.ApplyBlend(target);
    }

    private void Update()
    {
        if (instance == null || instance.CurrentBlend.Equals(instance.Target))
            return;

        float progress = Mathf.Clamp01((Time.time - instance.StartTime) / instance.Duration);
        float blend = Mathf.SmoothStep(0f, 1f, progress);
        instance.ApplyBlend(progress >= 1f
            ? instance.Target
            : Vector2.Lerp(instance.StartBlend, instance.Target, blend));
    }

    private void OnDisable()
    {
        if (subscribedWorldManager != null)
            subscribedWorldManager.OnWorldStateChanged -= ChangeRoad;
        subscribedWorldManager = null;

        if (instance == null)
            return;

        instance.Users--;
        if (instance.Users == 0)
        {
            foreach (Renderer renderer in instance.Renderers)
            {
                if (renderer != null)
                    ReplaceMaterial(renderer, instance.Material, instanceKey.Source);
            }

            instances.Remove(instanceKey);
            Destroy(instance.Material);
        }

        instance = null;
    }

    private static bool ReplaceMaterial(Renderer renderer, Material source, Material replacement)
    {
        Material[] materials = renderer.sharedMaterials;
        bool replaced = false;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != source)
                continue;

            materials[i] = replacement;
            replaced = true;
        }

        if (replaced)
            renderer.sharedMaterials = materials;

        return replaced;
    }

    private sealed class RoadMaterialInstance
    {
        public readonly Material Material;
        public readonly List<Renderer> Renderers = new();
        public int Users;
        public Vector2 CurrentBlend;
        public Vector2 Target;
        public Vector2 StartBlend;
        public float StartTime;
        public float Duration;

        private bool hasBlend;

        public RoadMaterialInstance(Material source)
        {
            Material = new Material(source);
        }

        public void ApplyBlend(Vector2 blend)
        {
            if (hasBlend && CurrentBlend.Equals(blend))
                return;

            hasBlend = true;
            CurrentBlend = blend;
            Material.SetFloat(BlendUtopian, blend.x);
            Material.SetFloat(BlendDystopian, blend.y);
        }
    }
}
