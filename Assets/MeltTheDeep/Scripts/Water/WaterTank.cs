using UnityEngine;

namespace MeltTheDeep.Water
{
    // Knows how much water there is and how much fits. It does not know who fills it or who empties it.
    // The vacuum has one (starts empty) and the jet another (starts full of hot water).
    public class WaterTank : MonoBehaviour
    {
        [Tooltip("Litres")]
        [SerializeField, Min(1f)] float capacity = 2000f;
        [SerializeField] bool startFull;

        public float Current { get; private set; }
        public float Capacity
        {
            get => capacity;
            set { capacity = Mathf.Max(value, 1f); Changed?.Invoke(); } // the upgrades
        }
        public float Room => capacity - Current;
        public float Fraction => Current / capacity;
        public bool IsFull => Current >= capacity;
        public bool IsEmpty => Current <= 0f;

        // Only when the amount changes. The HUD listens to it instead of asking every frame
        public event System.Action Changed;

        // Unity may start the HUD before the tank, and then it has read 0: Add tells it through Changed
        void Awake() { if (startFull) Add(capacity); }

        // Returns the litres that really went in
        public float Add(float litres)
        {
            float stored = Mathf.Min(litres, Room);
            if (stored <= 0f) return 0f;
            Current += stored;
            Changed?.Invoke();
            return stored;
        }

        // Returns the litres that really came out
        public float Remove(float litres)
        {
            float taken = Mathf.Min(litres, Current);
            if (taken <= 0f) return 0f;
            Current -= taken;
            Changed?.Invoke();
            return taken;
        }
    }
}
