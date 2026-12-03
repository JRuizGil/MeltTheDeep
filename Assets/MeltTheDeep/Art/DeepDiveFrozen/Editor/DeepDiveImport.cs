// <<hecho por IA>> 2026-12-03 · importa el entorno Deep Dive congelado, bakeo, capturas y build de prueba
// Importa el entorno Deep Dive congelado (URP Lit o Standard según el pipeline) y monta una escena de prueba con capturas.
// Uso: menú Tools > Deep Dive Frozen, o Unity -batchmode -executeMethod DeepDiveImport.Run
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class DeepDiveImport
{
    const string Root = "Assets/MeltTheDeep/Art/DeepDiveFrozen";
    static readonly StringBuilder Log = new StringBuilder();

    [System.Serializable] class LightData { public string name; public string type; public float[] unity_pos; public float[] color; public float blender_energy_W; }
    [System.Serializable] class PlaceData { public string name; public float[] unity_center; public float[] size_unity_xyz; }
    [System.Serializable] class Data { public LightData[] lights; public PlaceData[] placeholders; }

    [MenuItem("Tools/Deep Dive Frozen/Import and build test scene")]
    public static void Run()
    {
        try { Build(); }
        catch (System.Exception e) { Log.AppendLine("ERROR " + e); }
        File.WriteAllText(Path.Combine(Application.dataPath, "../Temp/DeepDiveImport.log"), Log.ToString());
        Debug.Log(Log.ToString());
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    // Bakea las luces fijas (emergencia, salida, lucernarios) en lightmaps y sondas de luz.
    // El sol queda Mixed (sombras dinámicas cerca, sombras bakeadas lejos) para que el jugador y el hielo sigan haciendo sombra.
    [MenuItem("Tools/Deep Dive Frozen/Bake lighting")]
    public static void BakeLighting() => BakeScene($"{Root}/DeepDiveFrozen_Test.unity");

    [MenuItem("Tools/Deep Dive Frozen/Bake lighting (merged pool scene)")]
    public static void BakeMergedScene() => BakeScene("Assets/MeltTheDeep/Scenes/DeepDive_Piscina.unity");

    static void BakeScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath);

        // Luces
        int baked = 0;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional) { l.lightmapBakeType = LightmapBakeType.Mixed; continue; }
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.shadows = LightShadows.Soft; // las sombras de las luces bakeadas salen gratis en el lightmap
            baked++;
        }

        // Qué recibe lightmap y qué recibe sondas
        var root = GameObject.Find("DeepDiveFrozen");
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var path = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(r.gameObject));
            bool noUV2 = path.Contains("Props") || path.Contains("IceSnow") || path.Contains("Colliders");
            bool glass = r.sharedMaterials.Any(m => m && m.name == "M_GlassIce");
            if (noUV2 || glass)
            {
                var f = GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.ContributeGI;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, f);
                r.receiveGI = ReceiveGI.LightProbes;
                // La nieve y el hielo sueltos usan solo la luz ambiente fría: con sondas cogían el ámbar de las luces de emergencia y salían naranjas
                bool snowIce = path.Contains("IceSnow");
                r.lightProbeUsage = snowIce ? LightProbeUsage.Off : LightProbeUsage.BlendProbes;
            }
            else
            {
                r.receiveGI = ReceiveGI.Lightmaps;
                var so = new SerializedObject(r);
                // terreno y concha: menos resolución (mucha superficie, poca variación de luz)
                float scale = r.name.StartsWith("TERRAIN_") ? 0.08f : r.name.StartsWith("STR_OysterShell") ? 0.3f : 1f;
                so.FindProperty("m_ScaleInLightmap").floatValue = scale;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // Rejilla de sondas: sala y entreplanta, sótano técnico, pasillo y cuarentena (sin entrar en la piscina)
        var old = GameObject.Find("LightProbes"); if (old) Object.DestroyImmediate(old);
        var lpg = new GameObject("LightProbes").AddComponent<LightProbeGroup>();
        var pts = new List<Vector3>();
        void Grid(float x0, float x1, float z0, float z1, float[] ys, float step)
        {
            for (float x = x0; x <= x1 + 0.01f; x += step)
                for (float z = z0; z <= z1 + 0.01f; z += step)
                    foreach (var y in ys)
                    {
                        var p = new Vector3(x, y, z);
                        if (Mathf.Abs(x) < 8.2f && Mathf.Abs(z) < 8.2f && y < 0.5f) continue; // nunca dentro de la piscina
                        pts.Add(p);
                    }
        }
        Grid(-14, 14, -26, 26, new[] { 1f, 4f, 8f }, 4);      // planta baja, sala y vestíbulo
        Grid(-14, 14, -25, -19, new[] { 6.5f }, 3);           // entreplanta (Unity z negativa = norte de Blender)
        Grid(-14, 14, -25, -13, new[] { -3.5f, -1.5f }, 3);   // sala técnica
        Grid(12.5f, 14.5f, -11, 9, new[] { -3.5f }, 2);       // pasillo
        Grid(9.5f, 14.5f, 10.5f, 17.5f, new[] { -3.5f }, 2.5f); // cuarentena
        Grid(-50, 50, -50, 50, new[] { 2f, 12f }, 12);        // exterior
        lpg.probePositions = pts.ToArray();

        // Ajustes de iluminación de la escena
        var ls = new LightingSettings
        {
            name = "DeepDiveFrozen_Lighting",
            bakedGI = true, realtimeGI = false,
            mixedBakeMode = MixedLightingMode.Shadowmask,
            lightmapResolution = 4, lightmapPadding = 2, lightmapMaxSize = 1024,
            directionalityMode = LightmapsMode.NonDirectional,
            lightmapCompression = LightmapCompression.NormalQuality,
            maxBounces = 2, directSampleCount = 32, indirectSampleCount = 128, environmentSampleCount = 128,
            ao = true, aoMaxDistance = 1f,
        };
        try { ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU; } catch { ls.lightmapper = LightingSettings.Lightmapper.ProgressiveCPU; }
        var lsPath = scene.name == "DeepDiveFrozen_Test" ? $"{Root}/DeepDiveFrozen_Lighting.lighting" : $"{Path.GetDirectoryName(scenePath).Replace("\\", "/")}/{scene.name}_Lighting.lighting";
        AssetDatabase.DeleteAsset(lsPath);
        AssetDatabase.CreateAsset(ls, lsPath);
        Lightmapping.lightingSettings = ls;

        var t0 = System.DateTime.Now;
        bool ok = Lightmapping.Bake();
        Log.AppendLine($"Bake {(ok ? "OK" : "FAILED")} in {(System.DateTime.Now - t0).TotalSeconds:F0} s, baked lights {baked}, probes {pts.Count}, lightmaps {LightmapSettings.lightmaps.Length}");
        EditorSceneManager.SaveScene(scene);
        File.WriteAllText(Path.Combine(Application.dataPath, "../Logs/DeepDiveBake.log"), Log.ToString());
        Debug.Log("DEEPDIVE " + Log);
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }

    public static void CaptureScene()
    {
        EditorSceneManager.OpenScene($"{Root}/DeepDiveFrozen_Test.unity");
        Shoot("B");
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    // Captura de la escena combinada con el hielo generado (sin guardar la escena)
    public static void CaptureMerged()
    {
        EditorSceneManager.OpenScene("Assets/MeltTheDeep/Scenes/DeepDive_Piscina.unity");
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b.GetType().Name == "IceVolume"))
            mb.GetType().GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(mb, null);
        var cam = Camera.main;
        var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Arte/DeepDiveCongelado/Capturas/Unity"));
        var shots = new (string, Vector3, Vector3, float)[] {
            ("M01_jugador", cam ? cam.transform.position : new Vector3(0, 1.7f, -12.5f), cam ? cam.transform.position + cam.transform.forward * 10 : new Vector3(0, 0, 0), 70),
            ("M02_piscina_desde_pasarela", new Vector3(-14.3f, 7.6f, -14), new Vector3(0, -1, 0), 70),
            ("M03_borde", new Vector3(6, 2.2f, 12), new Vector3(0, -2, 0), 70) };
        var camGo = new GameObject("TmpCam"); var c = camGo.AddComponent<Camera>(); c.nearClipPlane = 0.05f; c.farClipPlane = 400;
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = RenderSettings.fogColor;
        var rt = new RenderTexture(1280, 720, 24); c.targetTexture = rt;
        foreach (var (name, pos, look, fov) in shots)
        {
            camGo.transform.position = pos; camGo.transform.LookAt(look); c.fieldOfView = fov; c.Render();
            RenderTexture.active = rt; var t = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG()); Object.DestroyImmediate(t);
        }
        RenderTexture.active = null; c.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(camGo);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    static void Shoot(string prefix)
    {
        var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Arte/DeepDiveCongelado/Capturas/Unity"));
        Directory.CreateDirectory(outDir);
        var camGo = new GameObject("TestCamera"); var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor;
        var shots = new (string, Vector3, Vector3, float)[] {
            ("01_exterior", new Vector3(30, 9, 62), new Vector3(0, 6, 0), 50),
            ("02_sala_principal", new Vector3(0, 1.7f, 16), new Vector3(0, 2, -10), 75),
            ("03_pasarela", new Vector3(14.3f, 7.6f, 14), new Vector3(0, 2, -10), 75),
            ("04_sala_tecnica", new Vector3(-13.5f, -3, -14), new Vector3(10, -3.5f, -20), 80),
            ("05_pasillo", new Vector3(13.2f, -3.4f, -11), new Vector3(13.2f, -3.6f, 10), 75),
            ("06_aerea", new Vector3(-45, 45, 60), new Vector3(0, 0, 0), 45) };
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        foreach (var (name, pos, look, fov) in shots)
        {
            camGo.transform.position = pos; camGo.transform.LookAt(look); cam.fieldOfView = fov;
            cam.Render();
            RenderTexture.active = rt;
            var tex2 = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex2.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex2.Apply();
            File.WriteAllBytes(Path.Combine(outDir, prefix + name + ".png"), tex2.EncodeToPNG());
            Object.DestroyImmediate(tex2);
        }
        RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo);
    }

    // Build de prueba solo con la escena del entorno y el recorrido de benchmark. No toca la lista de escenas del proyecto.
    public static void BuildBenchmark()
    {
        var outDir = System.Environment.GetCommandLineArgs().SkipWhile(a => a != "-benchBuild").Skip(1).FirstOrDefault() ?? "Builds/DeepDiveBench";
        var scenePath = $"{Root}/DeepDiveFrozen_Test.unity";
        var scene = EditorSceneManager.OpenScene(scenePath);
        var cam = Camera.main != null ? Camera.main.gameObject : GameObject.Find("Main Camera");
        var bench = cam.GetComponent<DeepDiveBenchmark>() ?? cam.AddComponent<DeepDiveBenchmark>();
        EditorSceneManager.SaveScene(scene);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { scenePath },
            locationPathName = Path.Combine(outDir, "DeepDiveBench.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None });
        Debug.Log($"BENCH BUILD {report.summary.result} size {report.summary.totalSize / 1048576} MB errors {report.summary.totalErrors}");
        Object.DestroyImmediate(bench, true);
        EditorSceneManager.SaveScene(scene);
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    static void Build()
    {
        // 1. Texturas: normales como Normal map, rugosidad lineal, 512 px
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            if (path.EndsWith("_Normal.png") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (path.EndsWith("_Roughness.png") && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (ti.maxTextureSize != 512) { ti.maxTextureSize = 512; changed = true; }
            if (changed) ti.SaveAndReimport();
        }

        // 2. Materiales: URP Lit si el proyecto usa URP, Standard si usa Built-in
        bool urp = GraphicsSettings.currentRenderPipeline != null;
        var std = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
        string pMain = urp ? "_BaseMap" : "_MainTex", pCol = urp ? "_BaseColor" : "_Color", pGloss = urp ? "_Smoothness" : "_Glossiness";
        Log.AppendLine("Pipeline: " + (urp ? "URP" : "Built-in"));
        var mats = new Dictionary<string, Material>();
        var tex = new Dictionary<string, string> {
            {"M_Concrete","T_Concrete"},{"M_WhitePanel","T_WhitePanel"},{"M_Membrane","T_Membrane"},{"M_Sandstone","T_Sandstone"},
            {"M_Metal_Steel","T_Metal_Steel"},{"M_Metal_Rust","T_Metal_Rust"},{"M_Metal_Paint","T_Metal_Paint"},{"M_Floor","T_Floor"},
            {"M_Wood","T_Wood"},{"M_Snow","T_Snow"},{"M_Ice","T_Ice"} };
        var metallic = new Dictionary<string, float> { {"M_Metal_Steel",1f},{"M_Metal_Rust",0.6f},{"M_Metal_Paint",0.3f} };
        var smooth = new Dictionary<string, float> {
            {"M_Concrete",0.1f},{"M_WhitePanel",0.45f},{"M_Membrane",0.35f},{"M_Sandstone",0.12f},{"M_Metal_Steel",0.6f},{"M_Metal_Rust",0.25f},
            {"M_Metal_Paint",0.35f},{"M_Floor",0.4f},{"M_Wood",0.15f},{"M_Snow",0.1f},{"M_Ice",0.85f},{"M_GlassIce",0.9f},{"M_Plastic",0.5f} };
        var emis = new Dictionary<string, Color> {
            {"M_Emit_Amber", new Color(1f,0.55f,0.15f)*3f},{"M_Emit_Red", new Color(0.9f,0.08f,0.05f)*3f},{"M_Emit_Cold", new Color(0.75f,0.88f,1f)*1.5f} };
        string[] names = {"M_Concrete","M_WhitePanel","M_Membrane","M_Sandstone","M_Metal_Steel","M_Metal_Rust","M_Metal_Paint","M_Floor","M_Wood",
                          "M_Snow","M_Ice","M_GlassIce","M_Emit_Amber","M_Emit_Red","M_Emit_Cold","M_Plastic"};
        foreach (var n in names)
        {
            var path = $"{Root}/Materials/{n}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(std); AssetDatabase.CreateAsset(m, path); }
            m.shader = std;
            m.SetColor(pCol, Color.white);
            if (tex.TryGetValue(n, out var t))
            {
                m.SetTexture(pMain, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{t}_Albedo.png"));
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{t}_Normal.png"));
                m.EnableKeyword("_NORMALMAP");
            }
            if (n == "M_Plastic") m.SetColor(pCol, new Color(0.15f, 0.35f, 0.55f));
            m.SetFloat("_Metallic", metallic.TryGetValue(n, out var me) ? me : 0f);
            m.SetFloat(pGloss, smooth.TryGetValue(n, out var s) ? s : 0.3f);
            if (emis.TryGetValue(n, out var ec))
            {
                m.SetColor(pCol, ec / 3f);
                m.SetColor("_EmissionColor", ec);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (n == "M_GlassIce")
            {
                m.SetColor(pCol, new Color(0.6f, 0.75f, 0.85f, 0.35f));
                if (urp)
                {
                    m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                else
                {
                    m.SetFloat("_Mode", 3);
                    m.SetInt("_SrcBlend", (int)BlendMode.One); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHABLEND_ON"); m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                }
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetOverrideTag("RenderType", "Transparent");
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            mats[n] = m;
        }
        AssetDatabase.SaveAssets();

        // 3. Ajustes de importación de los FBX y reasignación de materiales
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/FBX" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.globalScale = 1; mi.useFileScale = true; mi.importCameras = false; mi.importLights = false;
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.generateSecondaryUV = !path.Contains("Colliders") && !path.Contains("IceSnow") && !path.Contains("Props");
            foreach (var n in names)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), mats[n]);
            mi.SaveAndReimport();
        }

        // 4. Escena de prueba
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("DeepDiveFrozen");
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/FBX" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
            go.transform.position = Vector3.zero;
            bool colliders = path.Contains("Colliders");
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (colliders) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; if (r) r.enabled = false; continue; }
                if (mf.name.StartsWith("TERRAIN_") || mf.name.StartsWith("EXT_Terraces"))
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                bool glass = r && r.sharedMaterials.Any(x => x && x.name == "M_GlassIce");
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, glass ? 0 : StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }
        }

        // 5. Luces desde el JSON
        var data = JsonUtility.FromJson<Data>(File.ReadAllText($"{Root}/lights_and_placeholders.json"));
        var lroot = new GameObject("Lights");
        foreach (var l in data.lights)
        {
            var go = new GameObject(l.name); go.transform.SetParent(lroot.transform);
            go.transform.position = new Vector3(l.unity_pos[0], l.unity_pos[1], l.unity_pos[2]);
            var li = go.AddComponent<Light>();
            li.color = new Color(l.color[0], l.color[1], l.color[2]);
            switch (l.type)
            {
                case "SUN": li.type = LightType.Directional; li.intensity = 0.6f; go.transform.rotation = Quaternion.Euler(50, 30, 0); li.shadows = LightShadows.Soft; break;
                case "SPOT": li.type = LightType.Spot; li.spotAngle = 60; li.range = 20; li.intensity = 3; go.transform.rotation = Quaternion.Euler(90, 0, 0); break;
                case "AREA": li.type = LightType.Point; li.range = 14; li.intensity = 1.5f; break;
                default: li.type = LightType.Point; li.range = l.name.Contains("Exit") ? 4 : 8; li.intensity = l.name.Contains("Exit") ? 1f : 1.6f; break;
            }
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.32f, 0.37f, 0.45f);
        RenderSettings.ambientEquatorColor = new Color(0.20f, 0.23f, 0.28f);
        RenderSettings.ambientGroundColor = new Color(0.10f, 0.11f, 0.13f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.55f, 0.62f, 0.70f); RenderSettings.fogDensity = 0.012f;

        // 6. Huecos reservados como objetos vacíos (posición de referencia)
        var proot = new GameObject("Placeholders (no geometry)");
        foreach (var p in data.placeholders)
        {
            var go = new GameObject(p.name); go.transform.SetParent(proot.transform);
            go.transform.position = new Vector3(p.unity_center[0], p.unity_center[1], p.unity_center[2]);
            Log.AppendLine($"Placeholder {p.name} centre {go.transform.position} size ({p.size_unity_xyz[0]}, {p.size_unity_xyz[1]}, {p.size_unity_xyz[2]})");
        }

        // 7. Comprobaciones
        var rends = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
        long tris = rends.Sum(r => (long)r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
        int uniqueMeshes = rends.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Distinct().Count();
        int uniqueMats = rends.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().Count();
        int subMeshes = rends.Sum(r => r.sharedMaterials.Length);
        var missing = rends.Where(r => r.sharedMaterials.Any(m => m == null || !m.name.StartsWith("M_"))).Select(r => r.name).Take(10).ToArray();
        Log.AppendLine($"Renderers {rends.Length}, tris {tris}, unique meshes {uniqueMeshes}, unique materials {uniqueMats}, submesh draws before batching {subMeshes}");
        Log.AppendLine("Renderers with wrong/missing material: " + (missing.Length == 0 ? "none" : string.Join(", ", missing)));
        var rotated = root.GetComponentsInChildren<MeshFilter>().Where(t => Quaternion.Angle(t.transform.rotation, Quaternion.identity) > 0.5f && t.name.StartsWith("STR_")).Select(t => t.name).ToArray();
        Log.AppendLine("Structural objects with non-zero world rotation: " + (rotated.Length == 0 ? "none" : string.Join(", ", rotated)));
        var facade = rends.FirstOrDefault(r => r.name == "GLS_SouthCurtainWall_Mullions");
        if (facade) Log.AppendLine($"South facade bounds centre {facade.bounds.center} (expected z ~ +27)");
        var roof = rends.FirstOrDefault(r => r.name == "STR_OysterShell_Roof");
        if (roof) Log.AppendLine($"Roof bounds {roof.bounds.min} .. {roof.bounds.max}");
        var poolBox = new Bounds(new Vector3(0, -30, 0), new Vector3(15.98f, 59.98f, 15.98f));
        var clash = new List<string>();
        foreach (var r in root.GetComponentsInChildren<MeshFilter>())
        {
            var mw = r.transform.localToWorldMatrix;
            if (r.sharedMesh.vertices.Any(v => { var w = mw.MultiplyPoint3x4(v); return poolBox.Contains(w) && w.y < -0.01f; })) clash.Add(r.name);
        }
        Log.AppendLine("Meshes inside pool volume: " + (clash.Count == 0 ? "none" : string.Join(", ", clash)));

        // 8. Capturas
        var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Arte/DeepDiveCongelado/Capturas/Unity"));
        Directory.CreateDirectory(outDir);
        var camGo = new GameObject("TestCamera"); var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f; cam.farClipPlane = 400; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor;
        var shots = new (string, Vector3, Vector3, float)[] {
            ("U01_exterior", new Vector3(30, 9, 62), new Vector3(0, 6, 0), 50),
            ("U02_sala_principal", new Vector3(0, 3, 20), new Vector3(0, 3, -20), 75),
            ("U03_pasarela", new Vector3(14.3f, 7.6f, 14), new Vector3(0, 2, -10), 75),
            ("U04_sala_tecnica", new Vector3(-13.5f, -3, -14), new Vector3(10, -3.5f, -20), 80),
            ("U05_pasillo", new Vector3(13.2f, -3.4f, -11), new Vector3(13.2f, -3.6f, 10), 75),
            ("U06_aerea", new Vector3(-45, 45, 60), new Vector3(0, 0, 0), 45) };
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        foreach (var (name, pos, look, fov) in shots)
        {
            camGo.transform.position = pos; camGo.transform.LookAt(look); cam.fieldOfView = fov;
            cam.Render();
            RenderTexture.active = rt;
            var tex2 = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex2.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex2.Apply();
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex2.EncodeToPNG());
            Object.DestroyImmediate(tex2);
        }
        RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo);
        var cam2 = new GameObject("Main Camera"); cam2.tag = "MainCamera"; var c2 = cam2.AddComponent<Camera>(); c2.nearClipPlane = 0.05f;
        cam2.transform.position = new Vector3(0, 1.7f, 30); cam2.transform.LookAt(new Vector3(0, 1.7f, 0));
        Log.AppendLine("Captures: " + outDir);

        EditorSceneManager.SaveScene(scene, $"{Root}/DeepDiveFrozen_Test.unity");
        Log.AppendLine("Scene saved");
    }
}
