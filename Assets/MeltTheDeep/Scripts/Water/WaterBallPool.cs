using UnityEngine;
using UnityEngine.Pool;

namespace MeltTheDeep.Water
{
    // Reuses water balls instead of creating and destroying them, and limits how many are alive.
    // Keep this object at scale 1: the balls are its children.
    public class WaterBallPool : MonoBehaviour
    {
        [SerializeField] WaterBall prefab;
        [Tooltip("Balls alive at the same time")]
        [SerializeField, Min(1)] int maxActive = 150;

        ObjectPool<WaterBall> pool;
        public int ActiveCount => pool.CountActive;

        void Awake()
        {
            // maxSize is how many INACTIVE balls are kept. The limit of active ones is in TrySpawn
            pool = new ObjectPool<WaterBall>(
                createFunc: () => Instantiate(prefab, transform),
                actionOnRelease: b => b.gameObject.SetActive(false),
                actionOnDestroy: b => Destroy(b.gameObject),
                defaultCapacity: 32,
                maxSize: maxActive);
        }

        // False when the limit is reached: the caller decides what to do with the water
        public bool TrySpawn(Vector3 position, int level, float litres)
        {
            if (pool.CountActive >= maxActive)
                return false;

            WaterBall ball = pool.Get();
            // Place and resize it before it is active, so physics never sees it in the old spot
            ball.transform.position = position;
            ball.Init(level, litres);
            ball.gameObject.SetActive(true);
            ball.ResetMotion();
            return true;
        }

        public void Release(WaterBall ball) => pool.Release(ball);
    }
}
