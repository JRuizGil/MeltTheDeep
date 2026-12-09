using UnityEngine;
using UnityEngine.Pool;

namespace MeltTheDeep.Water
{
    public class WaterBallPool : MonoBehaviour
    {
        [SerializeField] WaterBall prefab;
        [SerializeField] int maxActive = 150;
        ObjectPool<WaterBall> pool;
        public int ActiveCount => pool.CountActive;

        void Awake()
        {
            pool = new ObjectPool<WaterBall>(
                createFunc: () => Instantiate(prefab, transform),
                actionOnGet: b => b.gameObject.SetActive(true),
                actionOnRelease: b => b.gameObject.SetActive(false),
                actionOnDestroy: b => Destroy(b.gameObject),
                defaultCapacity: 32,
                maxSize: maxActive);
        }

        public bool TrySpawn(Vector3 position, int level)
        {
            if (pool.CountActive >= maxActive)
                return false;

            var ball = pool.Get();
            ball.transform.position = position;
            ball.Init(level);
            return true;
        }

        public void Release(WaterBall ball)
        {
            pool.Release(ball);
        }
    }
}
