using UnityEngine;

[RequireComponent(typeof(WorldManager))]
public class SkyboxChange : MonoBehaviour
{
    [SerializeField] private Material neutralSkybox;
    [SerializeField] private Material utopianSkybox;
    [SerializeField] private Material dystopianSkybox;
    [SerializeField] private Shader blendShader;

    [Header("Llindars de puntuacio")]
    [SerializeField, Range(0f, 50f)] private float dystopianThreshold = 35f;
    [SerializeField, Range(50f, 100f)] private float utopianThreshold = 65f;
    [SerializeField, Min(0f)] private float transitionDuration = 3f;

    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int Tint = Shader.PropertyToID("_Tint");
    private static readonly int Exposure = Shader.PropertyToID("_Exposure");
    private static readonly int Rotation = Shader.PropertyToID("_Rotation");
    private static readonly int Weights = Shader.PropertyToID("_Weights");

    private WorldManager worldManager;
    private Material originalSkybox;
    private Material appliedSkybox;
    private Material blendMaterial;
    private bool started;

    private Vector3 currentWeights;
    private Vector3 startWeights;
    private Vector3 targetWeights;
    private float transitionStart;

    private void Awake()
    {
        worldManager = GetComponent<WorldManager>();
    }

    private void OnEnable()
    {
        worldManager.OnWorldStateChanged += OnScoreChanged;
        if (started)
            InitializeSkybox();
    }

    private void Start()
    {
        started = true;
        InitializeSkybox();
    }

    private void InitializeSkybox()
    {
        originalSkybox = RenderSettings.skybox;
        blendMaterial = CreateBlendMaterial();
        currentWeights = targetWeights = GetWeights(worldManager.CurrentScore);
        SetSkybox(GetSource(targetWeights), true);
    }

    private Vector3 GetWeights(float score)
    {
        if (score <= dystopianThreshold)
            return Vector3.forward;
        if (score >= utopianThreshold)
            return Vector3.up;
        return Vector3.right;
    }

    private Material GetSource(Vector3 weights)
    {
        if (weights.z == 1f)
            return dystopianSkybox;
        if (weights.y == 1f)
            return utopianSkybox;
        return neutralSkybox;
    }

    private void OnScoreChanged(float score)
    {
        if (!started)
            return;

        Vector3 target = GetWeights(score);
        if (target == targetWeights)
            return;

        targetWeights = target;
        if (blendMaterial == null || transitionDuration <= 0f || currentWeights == target)
        {
            currentWeights = target;
            SetSkybox(GetSource(target), true);
            return;
        }

        // Retarget from the mix that is already on screen.
        startWeights = currentWeights;
        transitionStart = Time.time;
        blendMaterial.SetVector(Weights, currentWeights);
        SetSkybox(blendMaterial, false);
    }

    private void Update()
    {
        if (appliedSkybox != blendMaterial || blendMaterial == null)
            return;

        float progress = transitionDuration <= 0f ? 1f :
            Mathf.Clamp01((Time.time - transitionStart) / transitionDuration);

        if (progress >= 1f)
        {
            currentWeights = targetWeights;
            SetSkybox(GetSource(targetWeights), true);
            return;
        }

        currentWeights = Vector3.Lerp(startWeights, targetWeights, Mathf.SmoothStep(0f, 1f, progress));
        blendMaterial.SetVector(Weights, currentWeights);
    }

    private void SetSkybox(Material material, bool updateEnvironment)
    {
        if (material == null)
            return;

        appliedSkybox = material;
        if (RenderSettings.skybox == material)
            return;

        RenderSettings.skybox = material;
        if (updateEnvironment)
            DynamicGI.UpdateEnvironment();
    }

    private Material CreateBlendMaterial()
    {
        if (blendShader == null || !blendShader.isSupported ||
            !CanBlend(neutralSkybox) || !CanBlend(utopianSkybox) || !CanBlend(dystopianSkybox))
            return null;

        var material = new Material(blendShader) { name = "Sky blend (Play Mode)" };
        SetPanorama(material, neutralSkybox, "_NeutralTex", "_NeutralTint");
        SetPanorama(material, utopianSkybox, "_UtopianTex", "_UtopianTint");
        SetPanorama(material, dystopianSkybox, "_DystopianTex", "_DystopianTint");
        material.SetVector("_Exposures", new Vector4(neutralSkybox.GetFloat(Exposure),
            utopianSkybox.GetFloat(Exposure), dystopianSkybox.GetFloat(Exposure)));
        material.SetVector("_Turns", new Vector4(neutralSkybox.GetFloat(Rotation),
            utopianSkybox.GetFloat(Rotation), dystopianSkybox.GetFloat(Rotation)) / 360f);
        return material;
    }

    private static bool CanBlend(Material material)
    {
        return material != null && material.shader.name == "Skybox/Panoramic" &&
            material.GetTexture(MainTex) is Texture2D && material.GetFloat("_Mapping") == 1f &&
            material.GetFloat("_ImageType") == 0f && material.GetFloat("_Layout") == 0f;
    }

    private static void SetPanorama(Material blend, Material source, string texture, string tint)
    {
        blend.SetTexture(texture, source.GetTexture(MainTex));
        blend.SetColor(tint, source.GetColor(Tint));
    }

    private void OnDisable()
    {
        worldManager.OnWorldStateChanged -= OnScoreChanged;
        if (appliedSkybox != null && RenderSettings.skybox == appliedSkybox)
        {
            RenderSettings.skybox = originalSkybox;
            DynamicGI.UpdateEnvironment();
        }

        if (blendMaterial != null)
            Destroy(blendMaterial);

        blendMaterial = null;
        appliedSkybox = null;
        originalSkybox = null;
    }
}
