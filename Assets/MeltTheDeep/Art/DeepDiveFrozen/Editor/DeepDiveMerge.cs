// <<hecho por IA>> 2026-12-03 · junta la escena de pruebas de la piscina con la del entorno Deep Dive
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DeepDiveMerge
{
    // Lista los objetos de SandBox_Base con su posición, escala, tamaño y componentes (solo lectura)
    public static void Dump()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene("Assets/MeltTheDeep/Scenes/SandBox_Base.unity");
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var r = t.GetComponent<Renderer>();
                var comps = string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name));
                sb.AppendLine($"{Path(t)} | pos {t.position} rot {t.eulerAngles} scale {t.lossyScale} | {(r ? "bounds " + r.bounds.min + ".." + r.bounds.max : "")} | {comps}");
                foreach (var mb in t.GetComponents<MonoBehaviour>())
                {
                    if (mb == null) continue;
                    var so = new SerializedObject(mb); var it = so.GetIterator(); it.NextVisible(true);
                    while (it.NextVisible(false))
                        if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue)
                            sb.AppendLine($"    {mb.GetType().Name}.{it.name} = {Value(it)}");
                }
            }
        File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../Logs/SandBoxDump.log"), sb.ToString());
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    const string MergedPath = "Assets/MeltTheDeep/Scenes/DeepDive_Piscina.unity";

    // Crea DeepDive_Piscina.unity: copia de la escena del entorno + objetos de SandBox_Base, con la piscina ajustada al hueco de 16x16.
    // SandBox_Base y DeepDiveFrozen_Test no se modifican.
    [MenuItem("Tools/Deep Dive Frozen/Merge pool sandbox into environment")]
    public static void Merge()
    {
        var log = new StringBuilder();
        try
        {
            var env = EditorSceneManager.OpenScene("Assets/MeltTheDeep/Art/DeepDiveFrozen/DeepDiveFrozen_Test.unity", OpenSceneMode.Single);
            EditorSceneManager.SaveScene(env, MergedPath, true);
            var merged = EditorSceneManager.OpenScene(MergedPath, OpenSceneMode.Single);
            Lightmapping.lightingDataAsset = null; // la escena nueva tendrá su propio bakeo

            // la cámara fija de la escena de arte sobra: manda la del jugador
            foreach (var go in merged.GetRootGameObjects().Where(g => g.name == "Main Camera").ToArray()) Object.DestroyImmediate(go);

            var sand = EditorSceneManager.OpenScene("Assets/MeltTheDeep/Scenes/SandBox_Base.unity", OpenSceneMode.Additive);
            var roots = sand.GetRootGameObjects();
            EditorSceneManager.MergeScenes(sand, merged); // mueve los objetos; SandBox_Base no se guarda

            foreach (var go in roots.Where(g => g && g.name == "Directional Light").ToArray()) Object.DestroyImmediate(go); // ya hay sol en el entorno

            // Piscina: módulo de 16 x 6 x 16 con la parte de arriba a ras del suelo de la sala (y = 0), centrado en el hueco
            const float W = 16f, H = 6f;
            var pool = roots.First(g => g && g.name == "Pool").transform;
            pool.position = new Vector3(-W / 2, -H, -W / 2);
            foreach (Transform c in pool)
            {
                var p = c.localPosition;
                if (c.name == "Floor") { c.localPosition = new Vector3(W / 2, -0.5f, W / 2); c.localScale = new Vector3(W + 2, 1, W + 2); continue; }
                // paredes: hasta y = -0.3 para que la losa del suelo de la sala las tape sin solaparse
                float wallH = H - 0.3f;
                if (Mathf.Abs(p.x - 5) < 0.01f) // pared a lo largo de X
                    { c.localPosition = new Vector3(W / 2, wallH / 2, p.z < 5 ? -0.5f : W + 0.5f); c.localScale = new Vector3(W + 2, wallH, 1); }
                else
                    { c.localPosition = new Vector3(p.x < 5 ? -0.5f : W + 0.5f, wallH / 2, W / 2); c.localScale = new Vector3(1, wallH, W + 2); }
            }

            var ice = roots.First(g => g && g.name == "IceVolume");
            ice.transform.position = new Vector3(-W / 2, -H, -W / 2);
            foreach (var mb in ice.GetComponents<MonoBehaviour>())
            {
                var so = new SerializedObject(mb);
                var size = so.FindProperty("size");
                if (size != null) { size.vector3Value = new Vector3(W, H, W); so.ApplyModifiedPropertiesWithoutUndo(); log.AppendLine("IceVolume size -> " + size.vector3Value); }
            }

            // Jugador: en el andén norte, junto al hueco de la barandilla (zona del ascensor), mirando a la piscina
            var player = roots.First(g => g && g.name == "Player").transform;
            player.position = new Vector3(0, 1.1f, -12.5f);
            player.rotation = Quaternion.identity;

            EditorSceneManager.SaveScene(merged);
            log.AppendLine("Merged scene saved: " + MergedPath);
            log.AppendLine("Roots: " + string.Join(", ", merged.GetRootGameObjects().Select(g => g.name)));
        }
        catch (System.Exception e) { log.AppendLine("ERROR " + e); }
        File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../Logs/DeepDiveMerge.log"), log.ToString());
        Debug.Log("DEEPDIVEMERGE\n" + log);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;

    static string Value(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Float: return p.floatValue.ToString();
            case SerializedPropertyType.Integer: return p.intValue.ToString();
            case SerializedPropertyType.Boolean: return p.boolValue.ToString();
            case SerializedPropertyType.Vector3: return p.vector3Value.ToString();
            case SerializedPropertyType.Enum: return p.enumDisplayNames.ElementAtOrDefault(p.enumValueIndex);
            case SerializedPropertyType.ObjectReference: return p.objectReferenceValue.name;
            default: return p.propertyType.ToString();
        }
    }
}
