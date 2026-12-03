// <<hecho por IA>> 2026-12-03 · migración de Built-in a URP
// Migración de Built-in a URP: crea los Pipeline Assets, los asigna, convierte los materiales y comprueba SandBox_Base.
// Uso: menú Tools > Melt the Deep > Migrate to URP (o -executeMethod URPMigration.Run). Se puede borrar después.
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class URPMigration
{
    const string SettingsDir = "Assets/MeltTheDeep/Settings/URP";
    static readonly StringBuilder Log = new StringBuilder();

    [MenuItem("Tools/Melt the Deep/Migrate to URP")]
    public static void Run()
    {
        try
        {
            CreateAndAssignAssets();
            ConvertMaterials();
            CheckScene("Assets/MeltTheDeep/Scenes/SandBox_Base.unity");
        }
        catch (System.Exception e) { Log.AppendLine("ERROR " + e); }
        Debug.Log("URPMIGRATION\n" + Log);
        File.WriteAllText(Path.Combine(Application.dataPath, "../Logs/URPMigration.log"), Log.ToString());
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    // Tres perfiles: Performance (VeryLow, Low), Balanced (Medium), HighFidelity (High, VeryHigh, Ultra)
    static void CreateAndAssignAssets()
    {
        Directory.CreateDirectory(SettingsDir);
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"{SettingsDir}/URP_Renderer.asset");
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, $"{SettingsDir}/URP_Renderer.asset");
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
        }
        renderer.renderingMode = RenderingMode.ForwardPlus; // muchas luces en una pasada
        EditorUtility.SetDirty(renderer);

        var perf = MakeAsset("URP_Performance", renderer, shadowDist: 25, cascades: 1, shadowRes: 1024, msaa: 1, hdr: false, renderScale: 0.85f, softShadows: false);
        var bal = MakeAsset("URP_Balanced", renderer, shadowDist: 40, cascades: 2, shadowRes: 1024, msaa: 1, hdr: false, renderScale: 1f, softShadows: false);
        var high = MakeAsset("URP_HighFidelity", renderer, shadowDist: 50, cascades: 2, shadowRes: 2048, msaa: 2, hdr: true, renderScale: 1f, softShadows: true);
        AssetDatabase.SaveAssets();

        GraphicsSettings.defaultRenderPipeline = bal;
        int current = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            var n = QualitySettings.names[i];
            var k = n.Replace(" ", "");
            QualitySettings.renderPipeline = (k == "VeryLow" || k == "Low") ? perf : k == "Medium" ? bal : high;
            Log.AppendLine($"Quality {n} -> {QualitySettings.renderPipeline.name}");
        }
        QualitySettings.SetQualityLevel(current, false);
        AssetDatabase.SaveAssets();
    }

    static UniversalRenderPipelineAsset MakeAsset(string name, UniversalRendererData renderer, float shadowDist, int cascades, int shadowRes, int msaa, bool hdr, float renderScale, bool softShadows)
    {
        var path = $"{SettingsDir}/{name}.asset";
        var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        if (a == null) { a = UniversalRenderPipelineAsset.Create(renderer); AssetDatabase.CreateAsset(a, path); }
        a.shadowDistance = shadowDist;
        a.shadowCascadeCount = cascades;
        a.msaaSampleCount = msaa;
        a.supportsHDR = hdr;
        a.renderScale = renderScale;
        // Opaque y Depth texture cuestan una copia por frame: se activan solo cuando algo las use (refracción del hielo, SSAO)
        a.supportsCameraOpaqueTexture = false;
        a.supportsCameraDepthTexture = false;
        var so = new SerializedObject(a);
        Set(so, "m_MainLightShadowmapResolution", shadowRes);
        Set(so, "m_SoftShadowsSupported", softShadows);
        Set(so, "m_AdditionalLightShadowsSupported", true);
        Set(so, "m_AdditionalLightsRenderingMode", 1); // per pixel
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(a);
        return a;
    }

    static void Set(SerializedObject so, string prop, object v)
    {
        var p = so.FindProperty(prop);
        if (p == null) { Log.AppendLine($"  (property {prop} not found, left default)"); return; }
        switch (v)
        {
            case int i when p.propertyType == SerializedPropertyType.Enum: p.intValue = i; break;
            case int i: p.intValue = i; break;
            case bool b: p.boolValue = b; break;
            case float f: p.floatValue = f; break;
        }
    }

    // Standard y MeltTheDeep/IceDoubleSided -> URP Lit, conservando color, suavidad, metálico, texturas y emisión
    static void ConvertMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || m.shader == null) continue;
            var src = m.shader.name;
            if (src != "Standard" && src != "MeltTheDeep/IceDoubleSided") continue;

            Color col = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            float gloss = m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.5f;
            float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
            Texture main = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            Color emis = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
            bool emissive = m.IsKeywordEnabled("_EMISSION");
            float mode = m.HasProperty("_Mode") ? m.GetFloat("_Mode") : 0;

            m.shader = lit;
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Smoothness", gloss);
            m.SetFloat("_Metallic", metal);
            if (main) m.SetTexture("_BaseMap", main);
            if (bump) { m.SetTexture("_BumpMap", bump); m.EnableKeyword("_NORMALMAP"); }
            if (emissive) { m.SetColor("_EmissionColor", emis); m.EnableKeyword("_EMISSION"); }
            if (src == "MeltTheDeep/IceDoubleSided") m.SetFloat("_Cull", (float)CullMode.Off); // Render Face: Both
            if (mode >= 2) SetTransparent(m);
            EditorUtility.SetDirty(m);
            Log.AppendLine($"Material {path}: {src} -> URP Lit{(src.StartsWith("MeltTheDeep") ? " (Render Face Both)" : "")}{(mode >= 2 ? " transparent" : "")}");
        }
        AssetDatabase.SaveAssets();
    }

    public static void SetTransparent(Material m)
    {
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent; m.SetOverrideTag("RenderType", "Transparent");
    }

    // Abre la escena, busca materiales que URP no puede dibujar (saldrían en rosa) y saca una captura desde la cámara principal
    static void CheckScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath);
        var bad = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
            .SelectMany(r => r.sharedMaterials.Select(m => (r, m)))
            .Where(x => x.m == null || !x.m.shader.isSupported || x.m.shader.name.Contains("InternalError") ||
                        (x.m.shader.name == "Standard") || x.m.shader.name.StartsWith("MeltTheDeep/"))
            .Select(x => $"{x.r.name}:{(x.m ? x.m.shader.name : "null")}").ToArray();
        Log.AppendLine($"{scene.name}: unsupported materials: " + (bad.Length == 0 ? "none" : string.Join(", ", bad)));
        // El hielo se genera en Awake (modo Play). Para verlo en la captura lo genero aquí sin guardar la escena.
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b.GetType().Name == "IceVolume"))
        {
            var awake = mb.GetType().GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            try { awake?.Invoke(mb, null); Log.AppendLine("IceVolume generated for the capture"); }
            catch (System.Exception e) { Log.AppendLine("IceVolume generation failed: " + e.InnerException?.Message); }
        }
        var iceRends = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterial && r.sharedMaterial.name == "M_Ice").ToArray();
        Log.AppendLine($"Ice renderers: {iceRends.Length}, shader {(iceRends.Length > 0 ? iceRends[0].sharedMaterial.shader.name : "-")}, cull {(iceRends.Length > 0 ? iceRends[0].sharedMaterial.GetFloat("_Cull") : -1)}");
        if (iceRends.Length > 0)
        {
            var b = iceRends[0].bounds; foreach (var r in iceRends) b.Encapsulate(r.bounds);
            var go = new GameObject("IceCaptureCam"); var c = go.AddComponent<Camera>();
            go.transform.position = b.center + new Vector3(-b.size.x * 0.9f, b.size.y * 1.6f, -b.size.z * 0.9f);
            go.transform.LookAt(b.center); c.fieldOfView = 55;
            Capture(c, "URP_SandBox_Ice.png");
            Object.DestroyImmediate(go);
        }
        var cam = Camera.main;
        if (cam == null) { Log.AppendLine("No main camera to capture"); return; }
        Capture(cam, "URP_SandBox_Base.png");
    }

    static void Capture(Camera cam, string file)
    {
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var t = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
        var outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Arte/DeepDiveCongelado/Capturas/Unity/" + file));
        File.WriteAllBytes(outPath, t.EncodeToPNG());
        cam.targetTexture = null; RenderTexture.active = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(t);
        Log.AppendLine("Capture: " + outPath);
    }
}
