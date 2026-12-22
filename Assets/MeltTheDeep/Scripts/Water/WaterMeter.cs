using System.Collections.Generic;
using MeltTheDeep.Tools;
using Unity.Mathematics;
using UnityEngine;

namespace MeltTheDeep.Water
{
    // Checks the rule "volume removed = volume filled". It only reads litres, places and sizes, so it will still
    // work if the water is simulated in another way. In Play: right click on the component > Measure water.
    public class WaterMeter : MonoBehaviour
    {
        [SerializeField] JetTool jetTool;
        [SerializeField] WaterDrops water;
        [Tooltip("Writes a measure in the console every second. It is slow: only for tests")]
        [SerializeField] bool logEverySecond;

        // Ice takes more room than the water it gives (917 kg/m3 against 1000)
        public const float WaterPerIce = 0.917f;
        // Part of the room of a pile of balls that is ball; the rest are gaps
        public const float BallsPerPile = 0.64f;
        const float Cell = 0.025f;

        float nextLog;

        void Update()
        {
            if (!logEverySecond || Time.time < nextLog) return;
            nextLog = Time.time + 1f;
            Measure();
        }

        [ContextMenu("Measure water")]
        public void Measure()
        {
            if (!Application.isPlaying) { Debug.LogWarning("Measure water: only in Play mode.", this); return; }
            float melted = jetTool.LitresTotal, loose = water.TotalLitres, taken = water.TakenLitres;
            float room = OccupiedLitres();
            Debug.Log($"Ice removed {melted:F0} L = loose {loose:F0} + vacuum {taken:F0} (missing {melted - loose - taken:F1}). " +
                      $"The loose water takes {room:F0} L of room, at most {loose * WaterPerIce:F0} L.", this);
        }

        // Counts small cubes inside some drop. A cube inside two drops counts once: that is how squashed water shows
        public float OccupiedLitres()
        {
            var filled = new HashSet<int3>();
            for (int i = 0; i < water.Drops.Length; i++)
            {
                Drop d = water.Drops[i];
                int3 min = (int3)math.floor((d.position - d.radius) / Cell), max = (int3)math.ceil((d.position + d.radius) / Cell);
                for (int x = min.x; x <= max.x; x++)
                    for (int y = min.y; y <= max.y; y++)
                        for (int z = min.z; z <= max.z; z++)
                        {
                            var cube = new int3(x, y, z);
                            if (math.distancesq(((float3)cube + 0.5f) * Cell, d.position) < d.radius * d.radius) filled.Add(cube);
                        }
            }
            return filled.Count * Cell * Cell * Cell * 1000f / BallsPerPile;
        }
    }
}
