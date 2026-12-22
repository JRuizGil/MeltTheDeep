using System.Collections.Generic;
using UnityEngine;

namespace MeltTheDeep.Data
{
    // Sides use Unity axes, not the blueprint's: North = -Z, South = +Z, East = -X, West = +X.
    public enum PoolSide { PlusX, MinusX, PlusZ, MinusZ }

    [System.Serializable]
    public class PoolNiche
    {
        public PoolSide side;
        [Min(0.25f)] public float width = 8f;  // along the wall
        [Min(0.25f)] public float depth = 3f;  // outwards from the wall
        public float bottom = 0.5f, top = 5f;  // heights inside the module
    }

    // Data-only description of one pool module. Ice and rock both ask this same function,
    // so they always fit together without gaps.
    [CreateAssetMenu(fileName = "PoolModule", menuName = "MeltTheDeep/Pool Module Shape")]
    public class PoolModuleShape : ScriptableObject
    {
        [Min(0.5f)] public float halfSize = 8f;  // square pool: 16 x 16
        [Min(0f)] public float shaftRadius = 0f; // > 0 = round shaft instead of the square
        public float floor = 0.5f;               // rock left under the ice
        public List<PoolNiche> niches = new List<PoolNiche>();

        // Signed distance to the pool edge: > 0 inside, < 0 outside.
        // Union of shapes = max, cut = min. Pass top = float.PositiveInfinity for no lid.
        public float Distance(Vector3 p, Vector3 center, float top, float voxelSize)
        {
            float x = p.x - center.x, z = p.z - center.z;

            float d = shaftRadius > 0f
                ? shaftRadius - Mathf.Sqrt(x * x + z * z)
                : halfSize - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));

            // Niches start half a voxel inside the wall so no thin rock sheet is left between them
            float wallStart = halfSize - voxelSize * 0.5f;
            foreach (PoolNiche n in niches) // List<T> foreach does not allocate
            {
                bool onX = n.side == PoolSide.PlusX || n.side == PoolSide.MinusX;
                bool plus = n.side == PoolSide.PlusX || n.side == PoolSide.PlusZ;
                float outward = (onX ? x : z) * (plus ? 1f : -1f); // distance from center towards that wall
                float along = onX ? z : x;

                float dOut = n.depth * 0.5f - Mathf.Abs(outward - wallStart - n.depth * 0.5f);
                float dAlong = n.width * 0.5f - Mathf.Abs(along);
                float dUp = (n.top - n.bottom) * 0.5f - Mathf.Abs(p.y - (n.top + n.bottom) * 0.5f);

                d = Mathf.Max(d, Mathf.Min(dOut, Mathf.Min(dAlong, dUp)));
            }

            return Mathf.Min(d, Mathf.Min(p.y - floor, top - p.y));
        }

        void OnValidate()
        {
            foreach (PoolNiche n in niches)
                n.top = Mathf.Max(n.top, n.bottom + 0.25f);
        }
    }
}
