using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// Réglages du projet et du rendu URP, refaits à l'identique à chaque lancement (sans risque).
public static class Setup
{
    public const string PipePath = "Assets/Settings/CantineURP.asset";
    public const string RendPath = "Assets/Settings/CantineRenderer.asset";

    public static void Ping() { Debug.Log("CANTINE projet ouvert : " + Application.unityVersion); }

    [MenuItem("Cantine/Réglages du projet")]
    public static void Run()
    {
        System.IO.Directory.CreateDirectory("Assets/Settings");
        PlayerSettings.companyName = "iomino";
        PlayerSettings.productName = "Délire à la cantine";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true; // la musique et les animations continuent quand la fenêtre perd la main
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.template = "PROJECT:Cantine";
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed;
        PlayerSettings.SplashScreen.show = false; // le jeu ouvre directement sur son écran titre

        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendPath);
        if (rd == null)
        {
            rd = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rd, RendPath);
            ResourceReloader.TryReloadAllNullIn(rd, "Packages/com.unity.render-pipelines.universal");
        }
        // Sans ce fichier, URP saute tous les effets d'image : lissage, tons, éclat.
        rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
        rd.renderingMode = RenderingMode.Forward;
        EditorUtility.SetDirty(rd);

        var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipePath);
        if (pipe == null) { pipe = UniversalRenderPipelineAsset.Create(rd); AssetDatabase.CreateAsset(pipe, PipePath); }
        var so = new SerializedObject(pipe);
        Set(so, "m_RequireDepthTexture", true);
        Set(so, "m_SupportsHDR", true);
        Set(so, "m_MainLightShadowmapResolution", 4096);
        Set(so, "m_ShadowCascadeCount", 1);
        Set(so, "m_SoftShadowsSupported", true);
        Set(so, "m_ShadowDistance", 70f);
        Set(so, "m_ShadowNormalBias", 0.6f); Set(so, "m_ShadowDepthBias", 0.6f);
        Set(so, "m_MSAA", 4);
        Set(so, "m_AdditionalLightsRenderingMode", 1);
        so.ApplyModifiedPropertiesWithoutUndo();

        var ao = AddFeature<ScreenSpaceAmbientOcclusion>(rd, "SSAO");
        var aos = new SerializedObject(ao);
        Set(aos, "m_Settings.Radius", 0.4f); Set(aos, "m_Settings.Intensity", 0.9f); Set(aos, "m_Settings.DirectLightingStrength", 0.2f);
        aos.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rd); EditorUtility.SetDirty(pipe);

        GraphicsSettings.defaultRenderPipeline = pipe;
        for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = pipe; QualitySettings.vSyncCount = 1; }
        // Les shaders du jeu doivent suivre dans les versions construites, même chargés par leur nom.
        AlwaysInclude("Cantine/Overlay", "Cantine/Text", "Cantine/Sprite", "Cantine/Backdrop", "Cantine/Fog");
        AssetDatabase.SaveAssets();
        Debug.Log("CANTINE réglages faits");
    }

    static void AlwaysInclude(params string[] names)
    {
        var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (sh == null) { Debug.LogWarning("CANTINE shader absent : " + n); continue; }
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
            if (has) continue;
            arr.arraySize++;
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Set(SerializedObject so, string path, object v)
    {
        var p = so.FindProperty(path);
        if (p == null) { Debug.LogWarning("CANTINE réglage absent : " + path); return; }
        if (v is bool b) p.boolValue = b;
        else if (v is float f) p.floatValue = f;
        else p.intValue = Convert.ToInt32(v);
    }

    static T AddFeature<T>(UniversalRendererData rd, string name) where T : ScriptableRendererFeature
    {
        foreach (var f in rd.rendererFeatures) if (f is T t) return t;
        var n = ScriptableObject.CreateInstance<T>(); n.name = name;
        AssetDatabase.AddObjectToAsset(n, rd);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(n, out _, out long id);
        rd.rendererFeatures.Add(n);
        var so = new SerializedObject(rd); so.Update();
        var map = so.FindProperty("m_RendererFeatureMap"); map.arraySize = rd.rendererFeatures.Count;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        return n;
    }
}
