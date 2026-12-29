using System.Collections.Generic;
using MeltTheDeep.Data;
using Unity.Collections;
using UnityEngine;

namespace MeltTheDeep.Ice
{
    // A block of ice or rock: a 3D grid of densities (0 = air, 1 = solid). The surface is drawn where they cross
    // IsoLevel, split in chunks. Nobody else touches the array: melting and reading go through these methods.
    public class IceVolume : MonoBehaviour
    {
        public const float IsoLevel = 0.5f;

        [Header("Grid")]
        [Tooltip("Metres")]
        [SerializeField] Vector3 size = new Vector3(10f, 6f, 10f);
        [Tooltip("Metres between two points of the grid. Smaller = more detail, much slower")]
        [SerializeField, Min(0.05f)] float voxelSize = 0.25f;

        [Header("Shape")]
        [SerializeField] PoolModuleShape shape;
        [SerializeField, Min(0f)] float iceHeight = 4.5f;
        [Tooltip("Rock: only a shell around the shape")]
        [SerializeField] bool invert;
        [Tooltip("Thickness of the rock (m)")]
        [SerializeField, Min(0.25f)] float wall = 1f;
        [SerializeField] bool meltable = true;

        [Header("Chunks")]
        [SerializeField] Material iceMaterial;
        [Tooltip("Cubes per side. Bigger = fewer objects, but each rebuild costs more")]
        [SerializeField, Min(1)] int chunkCells = 8;
        [Tooltip("It must cover all the chunks one melt touches (4 x 4 x 4 with a heater). Neighbours rebuilt in different frames show cracks")]
        [SerializeField, Min(1)] int maxRebuildsPerFrame = 64;

        [Header("Debug")]
        [Tooltip("Layer of points drawn when the object is selected")]
        [SerializeField] int gizmoSliceY;

        float[] density; // the 3D grid in one flat array, see Index
        readonly int[] cornerSteps = new int[8]; // from the first corner of any cube to each of the 8, in the array
        IceChunk[] chunks;
        Vector3Int chunkCount;
        readonly Queue<IceChunk> dirtyChunks = new Queue<IceChunk>();
        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<int> triangles = new List<int>();

        public Vector3Int CellCount { get; private set; }  // cubes per axis
        public Vector3Int PointCount { get; private set; } // one more than cubes, like fence posts
        public float VoxelSize => voxelSize;
        public bool Meltable => meltable;
        public bool HasData => density != null;
        public int Version { get; private set; } // grows when the ice changes, so the water knows its copy is old

        void Awake()
        {
            if (shape == null)
            {
                Debug.LogError($"[{name}] IceVolume needs a PoolModuleShape asset.", this);
                enabled = false;
                return;
            }
            Fill();
            CreateChunks();
        }

        // After every Update, so all the changes of the frame are already in the queue
        void LateUpdate()
        {
            for (int i = 0; i < maxRebuildsPerFrame && dirtyChunks.Count > 0; i++) Rebuild(dirtyChunks.Dequeue());
        }

        #region Grid
        int Index(int x, int y, int z) => x + PointCount.x * (y + PointCount.y * z);

        // Outside the grid there is air
        public float GetDensity(Vector3Int p) =>
            p.x >= 0 && p.x < PointCount.x && p.y >= 0 && p.y < PointCount.y && p.z >= 0 && p.z < PointCount.z
                ? density[Index(p.x, p.y, p.z)] : 0f;

        // The 8 corners of a cube, straight from the array: marching cubes asks for this thousands of times per frame
        public void GetCorners(Vector3Int cube, float[] corners)
        {
            int first = Index(cube.x, cube.y, cube.z);
            for (int i = 0; i < 8; i++) corners[i] = density[first + cornerSteps[i]];
        }

        public Vector3 GetLocalPosition(Vector3Int point) => (Vector3)point * voxelSize;

        // The water reads the densities from another thread, so it needs its own copy
        public void CopyDensityTo(NativeArray<float> target, int start) =>
            NativeArray<float>.Copy(density, 0, target, start, density.Length);

        // Right click on the component to see the shape without Play
        [ContextMenu("Generate Ice")]
        void Fill()
        {
            CellCount = Vector3Int.RoundToInt(size / voxelSize);
            PointCount = CellCount + Vector3Int.one;
            density = new float[PointCount.x * PointCount.y * PointCount.z];
            for (int i = 0; i < 8; i++)
            {
                Vector3Int corner = MarchingCubesTables.CornerOffsets[i];
                cornerSteps[i] = Index(corner.x, corner.y, corner.z);
            }

            // The outer layer stays at 0 (air), so the mesh is always closed
            for (int z = 1; z < CellCount.z; z++)
            for (int y = 1; y < CellCount.y; y++)
            for (int x = 1; x < CellCount.x; x++)
                density[Index(x, y, z)] = StartDensity(GetLocalPosition(new Vector3Int(x, y, z)));
            Version++;
        }

        float StartDensity(Vector3 point)
        {
            Vector3 center = new Vector3(size.x, 0f, size.z) * 0.5f;
            float distance;
            if (invert)
            {
                // Without lid, or the rock would fill the air above the ice. Half a voxel away from the ice, or both flicker
                distance = shape.Distance(point, center, float.PositiveInfinity, voxelSize) + voxelSize * 0.5f;
                distance = Mathf.Min(-distance, distance + wall);
            }
            else distance = shape.Distance(point, center, iceHeight, voxelSize);

            return Mathf.Clamp01(IsoLevel + distance / voxelSize); // soft edge, one voxel wide
        }
        #endregion

        #region Chunks
        int ChunkIndex(int x, int y, int z) => x + chunkCount.x * (y + chunkCount.y * z);

        public void GetChunkCubeRange(Vector3Int coord, out Vector3Int min, out Vector3Int max)
        {
            min = coord * chunkCells;
            max = Vector3Int.Min(min + Vector3Int.one * chunkCells, CellCount);
        }

        void CreateChunks()
        {
            chunkCount = Vector3Int.CeilToInt((Vector3)CellCount / chunkCells); // up: the last ones can be smaller
            chunks = new IceChunk[chunkCount.x * chunkCount.y * chunkCount.z];
            for (int z = 0; z < chunkCount.z; z++)
            for (int y = 0; y < chunkCount.y; y++)
            for (int x = 0; x < chunkCount.x; x++)
            {
                var chunk = new GameObject().AddComponent<IceChunk>();
                chunk.transform.SetParent(transform, false); // all at (0,0,0): the vertices are in the space of the volume
                chunk.Initialize(this, new Vector3Int(x, y, z), iceMaterial);
                chunks[ChunkIndex(x, y, z)] = chunk;
                Rebuild(chunk);
            }
        }

        void Rebuild(IceChunk chunk)
        {
            chunk.IsQueued = false;
            chunk.Rebuild(vertices, normals, triangles);
        }

        // Queues the chunks that read any point of the box (both ends included)
        void MarkDirtyPoints(Vector3Int minPoint, Vector3Int maxPoint)
        {
            // Point p is read by the cubes p-1 and p
            Vector3Int min = Vector3Int.Max(minPoint - Vector3Int.one, Vector3Int.zero) / chunkCells;
            Vector3Int max = Vector3Int.Min(maxPoint, CellCount - Vector3Int.one) / chunkCells;
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                IceChunk chunk = chunks[ChunkIndex(x, y, z)];
                if (chunk.IsQueued) continue;
                chunk.IsQueued = true;
                dirtyChunks.Enqueue(chunk);
            }
        }
        #endregion

        #region Melting
        // Lowers the density inside a sphere, more in the centre. 'amount' is the loss there in this frame.
        // Returns the ice that disappeared, in voxels
        public float Melt(Vector3 worldCenter, float radius, float amount)
        {
            if (!meltable || amount <= 0f || radius < 0.01f) return 0f;

            // Only the box around the sphere, from metres to grid points
            Vector3 center = transform.InverseTransformPoint(worldCenter);
            Vector3Int min = Vector3Int.Max(Vector3Int.FloorToInt((center - Vector3.one * radius) / voxelSize), Vector3Int.zero);
            Vector3Int max = Vector3Int.Min(Vector3Int.CeilToInt((center + Vector3.one * radius) / voxelSize), CellCount);

            float removed = 0f;
            bool changed = false;
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                // (1 - t*t)^2 with t = distance / radius: 1 in the centre, 0 at the edge, no steps. sqrMagnitude avoids the root
                float falloff = 1f - (GetLocalPosition(new Vector3Int(x, y, z)) - center).sqrMagnitude / (radius * radius);
                int i = Index(x, y, z);
                float before = density[i];
                if (falloff < 0f || before <= 0f) continue;

                density[i] = Mathf.Max(0f, before - amount * falloff * falloff);
                removed += SolidPart(before) - SolidPart(density[i]);
                changed = true;
            }
            if (!changed) return 0f;

            // The neighbours of the box changed too
            min = Vector3Int.Max(min - Vector3Int.one, Vector3Int.one);
            max = Vector3Int.Min(max + Vector3Int.one, CellCount - Vector3Int.one);
            removed += RemoveThinIce(min, max);

            Version++;
            MarkDirtyPoints(min, max); // once per melt, not once per point
            return removed;
        }

        // Marching cubes can't draw ice one voxel thin: it shows floating flakes. It melts too, and counts as water
        float RemoveThinIce(Vector3Int min, Vector3Int max)
        {
            int stepY = PointCount.x, stepZ = PointCount.x * PointCount.y; // to the next point in Y and Z, see Index
            float removed = 0f;
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                int i = Index(x, y, z);
                if (density[i] < IsoLevel || !(AirOnBothSides(i, 1) || AirOnBothSides(i, stepY) || AirOnBothSides(i, stepZ))) continue;
                removed += SolidPart(density[i]);
                density[i] = 0f;
            }
            return removed;
        }

        bool AirOnBothSides(int i, int step) => density[i - step] < IsoLevel && density[i + step] < IsoLevel;

        // How much of a voxel looks solid, 0..1. The surface is at IsoLevel, so the change happens around it:
        // counting the density itself gave almost twice the litres of the hole you see
        static float SolidPart(float density) => Mathf.Clamp01((density - IsoLevel) * 2f + 0.5f);

        public float DensityToLitres(float amount) => amount * voxelSize * voxelSize * voxelSize * 1000f;
        #endregion

        // Limits of the volume, its chunks (red = waiting to be rebuilt) and one layer of points (red = solid)
        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(size * 0.5f, size);

            for (int x = 0; x < PointCount.x; x++)
            for (int z = 0; z < PointCount.z; z++)
            {
                var point = new Vector3Int(x, gizmoSliceY, z);
                Gizmos.color = Color.Lerp(Color.blue, Color.red, GetDensity(point));
                Gizmos.DrawCube(GetLocalPosition(point), Vector3.one * voxelSize * 0.5f);
            }

            for (int i = 0; chunks != null && i < chunks.Length; i++)
            {
                if (!chunks[i]) continue;
                GetChunkCubeRange(chunks[i].Coord, out Vector3Int min, out Vector3Int max);
                Gizmos.color = chunks[i].IsQueued ? Color.red : Color.green;
                Gizmos.DrawWireCube((Vector3)(min + max) * 0.5f * voxelSize, (Vector3)(max - min) * voxelSize);
            }
        }
    }
}
