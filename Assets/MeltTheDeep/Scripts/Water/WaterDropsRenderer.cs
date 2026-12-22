using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeltTheDeep.Water
{
    // Draws all the drops with a single call: the same small sphere once per matrix (GPU instancing).
    [RequireComponent(typeof(WaterDrops))]
    public class WaterDropsRenderer : MonoBehaviour
    {
        [Tooltip("Needs 'Enable GPU Instancing'")]
        [SerializeField] Material material;
        [Tooltip("How much a drop grows per m/s, in radii. 0 = always round")]
        [SerializeField, Min(0f)] float stretchPerSpeed = 0.3f;
        [SerializeField, Min(1f)] float maxStretch = 4f;

        WaterDrops water;
        Mesh mesh;
        NativeArray<Matrix4x4> matrices;

        void Awake()
        {
            water = GetComponent<WaterDrops>();
            mesh = BuildSphere(8, 6);
            matrices = new NativeArray<Matrix4x4>(water.MaxDrops, Allocator.Persistent);
        }

        void OnDestroy()
        {
            Destroy(mesh);
            if (matrices.IsCreated) matrices.Dispose();
        }

        void LateUpdate()
        {
            int count = water.Drops.Length;
            if (count == 0) return;

            new DropMatricesJob
            {
                drops = water.Drops, matrices = matrices, radius = water.Radius,
                stretchPerSpeed = stretchPerSpeed, maxStretch = maxStretch,
                ahead = Time.time - Time.fixedTime
            }.Schedule().Complete();

            var settings = new RenderParams(material)
            {
                worldBounds = new Bounds(water.Pool.center, water.Pool.size + Vector3.one * 20f),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true
            };
            Graphics.RenderMeshInstanced(settings, mesh, 0, matrices, count);
        }

        // Unity's sphere has 768 triangles, too many for something 8 cm wide seen 1000 times. This one has 80
        static Mesh BuildSphere(int sides, int rings)
        {
            var vertices = new Vector3[(sides + 1) * (rings + 1)];
            var triangles = new System.Collections.Generic.List<int>();
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= sides; s++)
                {
                    float down = Mathf.PI * r / rings, around = 2f * Mathf.PI * s / sides;
                    int i = r * (sides + 1) + s;
                    vertices[i] = new Vector3(Mathf.Sin(down) * Mathf.Cos(around), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Sin(around));
                    if (r == rings || s == sides) continue;
                    int below = i + sides + 1;
                    if (r > 0) triangles.AddRange(new[] { i, i + 1, below });                 // the first ring is a point
                    if (r < rings - 1) triangles.AddRange(new[] { i + 1, below + 1, below }); // the last one too
                }
            var mesh = new Mesh { name = "WaterDrop", vertices = vertices, normals = vertices };
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
