using UnityEngine;

namespace MeltTheDeep.Water
{
    // One ball of melted water. WaterBallPool lends it out and takes it back.
    [RequireComponent(typeof(Rigidbody))]
    public class WaterBall : MonoBehaviour
    {
        Rigidbody rb;
        public int Level { get; private set; }

        // Awake runs once per object, so the lookup is not repeated on every reuse
        void Awake() => rb = GetComponent<Rigidbody>();

        // Called every time the ball leaves the pool
        public void Init(int level, float litres)
        {
            Level = level;
            // The sphere mesh is 1 m wide, so the scale is the diameter
            transform.localScale = Vector3.one * (2f * RadiusFromLitres(litres));
        }

        // A reused ball still has the speed of its previous life
        public void ResetMotion()
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // Sphere volume V = 4/3 * PI * r^3, solved for r. 1 litre = 0.001 m3
        public static float RadiusFromLitres(float litres)
        {
            float volume = litres / 1000f;
            return Mathf.Pow(3f * volume / (4f * Mathf.PI), 1f / 3f);
        }
    }
}
