using UnityEngine;

namespace MeltTheDeep.Water
{
    // Knows how much water there is and how much fits. It knows nothing about the mouse, the vacuum or the drops.
    public class WaterTank : MonoBehaviour
    {
        [Tooltip("Litres")]
        [SerializeField, Min(1f)] float capacity = 2000f;

        public float Current { get; private set; }
        public float Capacity => capacity;
        public float Room => capacity - Current;
        public float Fraction => Current / capacity;
        public bool IsFull => Current >= capacity;

        // Only when the amount changes. The HUD will listen to it instead of asking every frame
        public event System.Action Changed;

        // Returns the litres that really went in
        public float Add(float litres)
        {
            float stored = Mathf.Min(litres, Room);
            if (stored <= 0f) return 0f;
            Current += stored;
            Changed?.Invoke();
            return stored;
        }

        public void Empty()
        {
            if (Current <= 0f) return;
            Current = 0f;
            Changed?.Invoke();
        }
    }
}
