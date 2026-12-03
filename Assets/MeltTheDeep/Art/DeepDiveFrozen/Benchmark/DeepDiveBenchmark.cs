// <<hecho por IA>> 2026-12-03 · recorrido de cámara que mide los FPS del entorno
// Recorrido de cámara por el entorno que mide los tiempos de frame y escribe el resultado en un archivo.
// Solo se usa en la build de prueba (escena DeepDiveFrozen_Test).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class DeepDiveBenchmark : MonoBehaviour
{
    [System.Serializable] public struct Stop { public string name; public Vector3 pos; public Vector3 look; }

    public float secondsPerStop = 6f;
    public Stop[] stops = {
        new Stop { name = "exterior",       pos = new Vector3(30, 9, 62),        look = new Vector3(0, 6, 0) },
        new Stop { name = "entrada",        pos = new Vector3(-7.5f, 1.7f, 30),  look = new Vector3(-7.5f, 1.7f, 20) },
        new Stop { name = "sala",           pos = new Vector3(0, 1.7f, 16),      look = new Vector3(0, 2, -10) },
        new Stop { name = "pasarela",       pos = new Vector3(14.3f, 7.6f, 10),  look = new Vector3(0, 2, -10) },
        new Stop { name = "sala_tecnica",   pos = new Vector3(-13.5f, -3.3f, -14), look = new Vector3(10, -3.5f, -20) },
        new Stop { name = "pasillo",        pos = new Vector3(13.5f, -3.3f, -11), look = new Vector3(13.5f, -3.5f, 10) },
        new Stop { name = "aerea",          pos = new Vector3(-45, 45, 60),      look = Vector3.zero } };

    readonly Dictionary<string, List<float>> times = new Dictionary<string, List<float>>();
    float t;
    int idx;
    Camera cam;

    void Start()
    {
        var q = System.Environment.GetCommandLineArgs().SkipWhile(a => a != "-quality").Skip(1).FirstOrDefault();
        if (q != null)
        {
            int qi = System.Array.IndexOf(QualitySettings.names, q);
            if (qi >= 0) QualitySettings.SetQualityLevel(qi, true);
        }
        Application.runInBackground = true; // que no se pause si la ventana pierde el foco
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        cam = Camera.main;
        foreach (var s in stops) times[s.name] = new List<float>();
    }

    void Update()
    {
        if (idx >= stops.Length) return;
        var s = stops[idx];
        var next = stops[Mathf.Min(idx + 1, stops.Length - 1)];
        float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - secondsPerStop * 0.6f) / (secondsPerStop * 0.4f)));
        // Primero se queda quieto en la parada (60 %) y luego gira un poco hacia la siguiente, sin teletransportes raros
        cam.transform.position = s.pos;
        cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(s.look - s.pos), Quaternion.LookRotation(next.look - s.pos), k * 0.5f);
        if (t > 1f) times[s.name].Add(Time.unscaledDeltaTime); // descarta el primer segundo de cada parada
        t += Time.unscaledDeltaTime;
        if (t >= secondsPerStop) { t = 0; idx++; if (idx >= stops.Length) Finish(); }
    }

    void Finish()
    {
        var lines = new List<string> {
            $"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB)",
            $"CPU: {SystemInfo.processorType}",
            $"Screen: {Screen.width}x{Screen.height}, quality: {QualitySettings.names[QualitySettings.GetQualityLevel()]}" };
        var all = new List<float>();
        foreach (var s in stops)
        {
            var l = times[s.name]; if (l.Count == 0) continue; all.AddRange(l);
            lines.Add(Line(s.name, l));
        }
        lines.Add(Line("TOTAL", all));
        var outPath = System.Environment.GetCommandLineArgs().SkipWhile(a => a != "-benchOut").Skip(1).FirstOrDefault()
                      ?? Path.Combine(Application.persistentDataPath, "deepdive_bench.txt");
        File.WriteAllLines(outPath, lines);
        Application.Quit();
    }

    static string Line(string name, List<float> l)
    {
        var sorted = l.OrderBy(x => x).ToList();
        float avg = l.Average();
        float p99 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
        return $"{name,-13} avg {1f / avg,7:F1} fps ({avg * 1000:F2} ms) | 1% low {1f / p99,7:F1} fps | worst {sorted.Last() * 1000:F1} ms | frames {l.Count}";
    }
}
