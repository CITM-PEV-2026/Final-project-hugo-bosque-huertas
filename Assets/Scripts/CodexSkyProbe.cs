#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class CodexSkyProbe
{
    private const string Request = "Library/CodexSkyProbe.request";
    private const string Log = "Library/CodexSkyProbe.log";
    private static int step;
    private static float next;
    private static WorldManager manager;
    private static SkyboxChange controller;
    private static Material neutral, utopian, dystopian;
    private static Camera renderCamera;
    private static Skybox cameraSky;
    private static RenderTexture target;
    private static Texture2D readback;
    private static Color[] neutralPixels, utopianPixels, dystopianPixels;
    private static bool recording;

    static CodexSkyProbe()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode && File.Exists(Request))
            {
                Write("EXITED_PLAY_MODE");
                File.Delete(Request);
            }
        };
        Application.logMessageReceived += (message, stack, type) =>
        {
            if (recording && (type == LogType.Error || type == LogType.Exception ||
                type == LogType.Assert || (type == LogType.Warning && message.Contains("ky"))))
                Write(type + ": " + message + "\n" + stack);
        };
    }

    private static void Tick()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling)
            return;
        try
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                var scene = SceneManager.GetActiveScene();
                Require(scene.name == "Forest_Road" && !scene.isDirty, "Unexpected or unsaved scene");
                EditorSceneManager.OpenScene(scene.path);
                controller = UnityEngine.Object.FindFirstObjectByType<SkyboxChange>();
                Require(controller != null, "Missing SkyboxChange");
                var shader = (Shader)new SerializedObject(controller).FindProperty("blendShader").objectReferenceValue;
                Require(shader != null && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Shader does not compile");
                Write("ENTERING_PLAY_MODE");
                EditorApplication.isPlaying = true;
                return;
            }

            recording = true;
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            if (Time.time < next)
                return;

            if (manager == null)
            {
                manager = UnityEngine.Object.FindFirstObjectByType<WorldManager>();
                if (manager == null)
                    return;
                controller = manager.GetComponent<SkyboxChange>();
                next = Time.time + 0.6f;
                return;
            }

            switch (step++)
            {
                case 0:
                    PrepareGraphicsTest();
                    CheckSource(utopian);
                    SetScore(64f, 1.4f);
                    break;
                case 1:
                    CheckBlend(new Vector3(1,1,0));
                    next = Time.time + 1.8f;
                    break;
                case 2:
                    CheckSource(neutral);
                    SetScore(36f, 0.2f);
                    break;
                case 3:
                    CheckSource(neutral);
                    SetScore(35f, 1.4f);
                    break;
                case 4:
                    CheckBlend(new Vector3(1,0,1));
                    next = Time.time + 1.8f;
                    break;
                case 5:
                    CheckSource(dystopian);
                    SetScore(65f, 1.4f);
                    break;
                case 6:
                    Vector4 before = CheckBlend(new Vector3(0,1,1));
                    SetScore(50f, 1.4f);
                    Require(RenderSettings.skybox.GetVector("_Weights") == before, "Interrupted blend jumped");
                    Write("RETARGET_CONTINUOUS");
                    break;
                case 7:
                    CheckBlend(Vector3.one);
                    next = Time.time + 1.8f;
                    break;
                case 8:
                    CheckSource(neutral);
                    SetScore(65f, 3.2f);
                    break;
                case 9:
                    CheckSource(utopian);
                    Write("PASS all sky transitions");
                    EditorApplication.isPlaying = false;
                    break;
            }
        }
        catch (Exception e)
        {
            Write("FAIL " + e);
            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
            else
                File.Delete(Request);
        }
    }

    private static void PrepareGraphicsTest()
    {
        var serialized = new SerializedObject(controller);
        neutral = (Material)serialized.FindProperty("neutralSkybox").objectReferenceValue;
        utopian = (Material)serialized.FindProperty("utopianSkybox").objectReferenceValue;
        dystopian = (Material)serialized.FindProperty("dystopianSkybox").objectReferenceValue;

        var gameCamera = Camera.main;
        Require(gameCamera != null && gameCamera.clearFlags == CameraClearFlags.Skybox &&
            gameCamera.GetComponent<Skybox>() == null, "Game camera does not use scene sky");
        var probe = new GameObject("Sky render verification");
        renderCamera = probe.AddComponent<Camera>();
        renderCamera.enabled = false;
        renderCamera.clearFlags = CameraClearFlags.Skybox;
        renderCamera.cullingMask = 0;
        probe.transform.rotation = Quaternion.Euler(-25f, 47f, 0f);
        cameraSky = probe.AddComponent<Skybox>();
        target = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        readback = new Texture2D(64, 64, TextureFormat.RGBAFloat, false, true);
        neutralPixels = Capture(neutral);
        utopianPixels = Capture(utopian);
        dystopianPixels = Capture(dystopian);
        float skyDifference = neutralPixels.Zip(utopianPixels, (a, b) => Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)).Average();
        Require(skyDifference > 0.02f, "Source skies did not differ in the render");
        Write("SOURCE_PIXEL_DIFFERENCE " + skyDifference.ToString("F4"));
    }

    private static Color[] Capture(Material sky)
    {
        cameraSky.material = sky;
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
        Require(RenderPipeline.SupportsRenderRequest(renderCamera, request), "Camera render request unsupported");
        RenderPipeline.SubmitRenderRequest(renderCamera, request);
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        readback.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
        RenderTexture.active = previous;
        return readback.GetPixels();
    }

    private static Vector4 CheckBlend(Vector3 expectedChannels)
    {
        Material sky = RenderSettings.skybox;
        Require(sky.shader.name == "Forest Road/Panoramic Sky Blend", "Expected blending sky at " + manager.CurrentScore);
        Vector4 w = sky.GetVector("_Weights");
        Require(Mathf.Abs(w.x + w.y + w.z - 1f) < 0.001f, "Invalid weights " + w);
        for (int c = 0; c < 3; c++)
            Require(expectedChannels[c] > 0 ? w[c] > 0.02f && w[c] < 0.98f : w[c] < 0.001f, "Wrong channels " + w);
        Color[] pixels = Capture(sky);
        float error = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            Color expected = neutralPixels[i] * w.x + utopianPixels[i] * w.y + dystopianPixels[i] * w.z;
            Color delta = expected - pixels[i];
            error += Mathf.Abs(delta.r) + Mathf.Abs(delta.g) + Mathf.Abs(delta.b);
        }
        error /= pixels.Length * 3;
        Write($"BLEND score={manager.CurrentScore} weights={w} mean_pixel_error={error:F5}");
        Require(error < 0.02f, "Rendered sky did not match the panorama mix");
        return w;
    }

    private static void CheckSource(Material expected)
    {
        Require(RenderSettings.skybox == expected, "Wrong final sky at " + manager.CurrentScore);
        Write("SOURCE score=" + manager.CurrentScore + " " + expected.name);
    }

    private static void SetScore(float score, float wait)
    {
        manager.ApplyModifier(score - manager.CurrentScore);
        next = Time.time + wait;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Write(string line) => File.AppendAllText(Log, line + Environment.NewLine);
}
#endif