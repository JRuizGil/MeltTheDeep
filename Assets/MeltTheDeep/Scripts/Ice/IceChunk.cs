using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeltTheDeep.Ice
{
    // One piece of an IceVolume, with its own mesh and collider. Only the pieces that change are rebuilt.
    public class IceChunk : MonoBehaviour
    {
        IceVolume volume; // owns the densities
        public Vector3Int Coord { get; private set; } // place in the grid of chunks, not in metres
        Mesh mesh;        // created once and refilled
        MeshCollider meshCollider;

        public bool IsQueued { get; set; } // waiting to be rebuilt: it is not queued twice

        public void Initialize(IceVolume volume, Vector3Int coord, Material material)
        {
            this.volume = volume;
            Coord = coord;
            name = $"IceChunk_{coord.x}_{coord.y}_{coord.z}";
            gameObject.layer = volume.gameObject.layer;

            mesh = new Mesh { indexFormat = IndexFormat.UInt32 }; // more than 65535 vertices
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            meshCollider = gameObject.AddComponent<MeshCollider>();
        }

        // The lists are shared by all the chunks, so rebuilding does not allocate memory
        public void Rebuild(List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            vertices.Clear();
            normals.Clear();
            triangles.Clear();
            volume.GetChunkCubeRange(Coord, out Vector3Int min, out Vector3Int max);
            MarchingCubesMesher.Build(volume, min, max, vertices, normals, triangles);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);

            // null first forces a refresh. An empty mesh is an error for a collider: it stays null
            meshCollider.sharedMesh = null;
            if (triangles.Count > 0) meshCollider.sharedMesh = mesh;
        }

        // Meshes are not cleaned by the garbage collector
        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }
    }
}
