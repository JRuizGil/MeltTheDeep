using System.Collections.Generic;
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
        // Same layer as its volume: ice and rock are chosen in the Inspector, not hard-coded
        gameObject.layer = volume.gameObject.layer;

        // MeshFilter holds the mesh, MeshRenderer draws it, MeshCollider makes it solid
        filter=gameObject.AddComponent<MeshFilter>();
        MeshRenderer renderer= gameObject.AddComponent<MeshRenderer>();
        meshCollider = gameObject.AddComponent<MeshCollider>();

        // Create the mesh ONCE; Rebuild only clears and refills it.
        // UInt32 indices allow more than 65535 vertices
        mesh = new Mesh{indexFormat = UnityEngine.Rendering.IndexFormat.UInt32};
        filter.sharedMesh = mesh;
        renderer.sharedMaterial = material;
    }
    // Recomputes this chunk's mesh from the density data (lists are shared to save memory)
    public void Rebuild(List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
    {
        //Empty the shared lists: another chunk used them just before
        vertices.Clear();
        normals.Clear();
        triangles.Clear();

        //Ask volumes witch cubes belong to this chunk
        volume.GetChunkCubeRange(coord, out Vector3Int cubeMin, out Vector3Int cubeMaxExclusive);

        //Run marching cubes only on those cubes
        MarchingCubesMesher.Build(volume, cubeMin, cubeMaxExclusive,vertices, normals,triangles,IceVolume.IsoLevel);

        //refill the same mesh
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles,0, true);

        //collider: set the null first to force a refresh
        // if the chunk is empty, leave it null(an empty mesh collider gives an error)
        meshCollider.sharedMesh = null;
        if(triangles.Count > 0)
        {
            meshCollider.sharedMesh = mesh;
        }
    }

    void OnDestroy()
    {
        if(mesh != null)
        {
            Destroy(mesh);
        }
    }
    
}
