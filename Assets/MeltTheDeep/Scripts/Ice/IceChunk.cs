using System.Collections.Generic;
using System.Numerics;
using UnityEditor.SceneManagement;
using UnityEngine;

// One piece (chunk) of the ice volume: 16x16x16 cubes with its own mesh and collider.
// Only chunks that change get rebuilt, instead of the whole ice.
public class IceChunk : MonoBehaviour
{
    private Vector3Int coord;      // chunk position in the chunk grid (not in world units)
    IceVolume volume;              // the volume that owns the density data
    Mesh mesh;                     // this chunk's mesh, created once and reused
    MeshFilter filter;             // holds the mesh
    MeshCollider meshCollider;     // makes the mesh solid
    public bool IsQueued{get ;set;} // true while waiting in the rebuild queue (avoids adding it twice)

    // Sets up the chunk: saves its data, names it, and adds the components it needs
    public void Initialize(IceVolume volume, Vector3Int coord, Material material)
    {
        // Save the parameters in the fields so Rebuild can use them later
        // (this.x = field, x = parameter; they share the same name)
        this.volume = volume;
        this.coord = coord;

        // Readable name in the Hierarchy, e.g. "IceChunk_2_0_1"
        gameObject.name = $"IceChunk_{coord.x}_{coord.y}_{coord.z}_";
        // Put the chunk on the "Ice" layer so raycasts can target only ice
        gameObject.layer = LayerMask.NameToLayer("Ice");

        // MeshFilter holds the mesh, MeshRenderer draws it, MeshCollider makes it solid
        filter=gameObject.AddComponent<MeshFilter>();
        MeshRenderer renderer= gameObject.AddComponent<MeshRenderer>();
        meshCollider = gameObject.AddComponent<MeshCollider>();

        // Create the mesh ONCE; Rebuild only clears and refills it.
        // UInt32 indices allow more than 65535 vertices
        mesh = new Mesh{indexFormat = UnityEngine.Rendering.IndexFormat.UInt32};
        filter.sharedMesh = mesh;
    }
    // Recomputes this chunk's mesh from the density data (lists are shared to save memory)
    public void Rebuild(List<Vector3Int> vertices, List<int> triangles)
    {

    }
    void CreateChunks()
    {

    }


}
