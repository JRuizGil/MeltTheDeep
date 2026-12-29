using MeltTheDeep.Tools;
using UnityEngine;

namespace MeltTheDeep.World
{
    // How much ice is melted in each module. The pool is one tall block of ice: a module is only a band of heights.
    // It adds up the litres of the jet and of the heaters, so nothing has to count the ice again.
    public class PoolProgress : MonoBehaviour
    {
        [SerializeField] JetTool jetTool;
        [Tooltip("Height of the surface of the pool (world Y)")]
        [SerializeField] float topY = 6f;
        [SerializeField, Min(1f)] float moduleHeight = 6f;
        [Tooltip("Litres to melt in each module to complete it, from top to bottom. A whole module has about 600000")]
        [SerializeField] float[] goals = { 15000f, 30000f, 50000f };

        float[] melted;

        public int Count => goals.Length;
        public event System.Action Changed;
        public event System.Action<int> Completed; // number of the module, only once

        void Awake()
        {
            melted = new float[goals.Length];
            if (jetTool) return;
            Debug.LogError("PoolProgress: assign the jet in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()  { if (jetTool) jetTool.Melted += OnMelted; }
        void OnDisable() { if (jetTool) jetTool.Melted -= OnMelted; }

        // Modules are counted from 1, like floors. Above the surface it is also the first one
        public int ModuleAt(float y) => Mathf.Clamp(Mathf.FloorToInt((topY - y) / moduleHeight) + 1, 1, Count);

        public float Fraction(int module) => Mathf.Clamp01(melted[module - 1] / goals[module - 1]);
        public bool IsComplete(int module) => melted[module - 1] >= goals[module - 1];

        void OnMelted(Vector3 point, Vector3 normal, float litres) => AddLitres(point, litres);

        // Ice melted at a point, by anything
        public void AddLitres(Vector3 point, float litres)
        {
            if (litres <= 0f) return;
            int module = ModuleAt(point.y);
            bool wasComplete = IsComplete(module);
            melted[module - 1] += litres;
            Changed?.Invoke();
            if (!wasComplete && IsComplete(module)) Completed?.Invoke(module);
        }
    }
}
