using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using System;

// Holds a 3D grid of "ice density" values (0 = empty, 1 = solid) and shows it as a mesh
// built with Marching Cubes. Attach to an empty GameObject.
public class IceVolume : MonoBehaviour
{
    #region Volume settings
    [Header("Ice volume settings")]
    [SerializeField] private Vector3 size = new Vector3(10f, 6f, 10f); // total volume size in world units
    // Density threshold: values above it are ice, below it are air
    public const float IsoLevel = 0.5f;

    [Tooltip("Size of each voxel (grid cell) in world units")]
    [SerializeField] private float voxelSize = 0.25f;
    [SerializeField, Range(0f, 6f)] float iceHeight = 4.5f; // ice top height used by the Pool and Shaped fills
    [SerializeField] FillMode fillMode = FillMode.Pool;
    private float[] density; // all density values in one flat array (see Index)

    public Vector3Int PointCount { get; private set; } // number of grid points per axis
    public Vector3Int CellCount { get; private set; }  // number of cubes per axis (points - 1)

    [SerializeField] private int gizmoSliceY = 0; // which horizontal layer to draw as debug gizmos

    // Child object that displays and collides with the ice mesh
    /*
    private GameObject meshObject;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;
    */

    private Mesh iceMesh;
    [SerializeField] private Material iceMaterial;
    // Reusable lists that hold the mesh data before sending it to the Mesh
    private List<Vector3> vertices = new List<Vector3>();
    private List<Vector3> normals = new List<Vector3>();
    private List<int> triangles = new List<int>();

    [Header("Chunks")]
    // Cubes per chunk side. Small chunks = cheap rebuilds: the jet rebuilds every frame while melting
    [SerializeField] int chunkCells = 8;
    // Max chunks rebuilt in one frame. It must cover every chunk one melt touches (up to 3 per axis
    // with 2 m chunks = 27): rebuilt in different frames, their shared borders don't match and crack.
    [SerializeField] int maxRebuildsPerFrame = 27;

    IceChunk[] chunks; // all chunks in one flat array
    Vector3Int chunkCount; // chunks per axis (3, 2, 3)
    readonly Queue<IceChunk> dirtyQueue = new Queue<IceChunk>();

    public enum FillMode { Pool, Sphere, Shaped }

    [Header("Shaped mode")]
    [SerializeField] PoolModuleShape shape;
    [SerializeField] bool invert;          // true = rock: the shell around the shape
    [SerializeField, Min(0.25f)] float wall = 1f; // rock thickness
    [SerializeField] bool meltable = true; // rock = false

    #endregion

    public bool Meltable => meltable;

    // Creates the density array from size and voxelSize and fills it with the chosen shape.
    // Returns false (and builds nothing) if the setup is invalid.
    public bool Initialize()
    {
        if (fillMode == FillMode.Shaped && shape == null)
        {
            Debug.LogError($"[{name}] Shaped fill needs a PoolModuleShape asset.", this);
            return false;
        }
        // Cubes per axis = size / voxelSize (e.g. 10/0.25 = 40, 6/0.25 = 24, 40)
        CellCount = new Vector3Int(
            Mathf.RoundToInt(size.x / voxelSize),
            Mathf.RoundToInt(size.y / voxelSize),
            Mathf.RoundToInt(size.z / voxelSize)
        );
        // Always one more point than cubes per axis (41, 25, 41), like fence posts and gaps
        PointCount = CellCount + Vector3Int.one;
        // One flat array holding every point of the grid
        density = new float[PointCount.x * PointCount.y * PointCount.z];
        Debug.Log($"Grid {PointCount.x}x{PointCount.y}x{PointCount.z} = {density.Length} points");
        for (int z = 0; z < PointCount.z; z++)
        {
            for (int y = 0; y < PointCount.y; y++)
            {
                for (int x = 0; x < PointCount.x; x++)
                {
                    // Border = any coordinate is 0 or at its max. Border stays empty (0)
                    // so the mesh is always closed instead of having open holes.
                    bool isBorder = x == 0 || y == 0 || z == 0 || x == PointCount.x - 1 || y == PointCount.y - 1 || z == PointCount.z - 1;
                    density[Index(x, y, z)] = isBorder ? 0f : FillValue(x, y, z);
                }
            }
        }
        return true;
    }

    // Right-click the component in the Inspector > "Generate Ice" to fill the grid without Play
    [ContextMenu("Generate Ice")]
    void GenerateIce() => Initialize();
    /*
    #region Tests (use with size = 0.25 -> 1 cell, 2x2x2 points, Play mode only)
    // Right-click menu tests: one cube with few corners active, to check each Marching Cubes case
    [ContextMenu("Test: one corner")]
    public void TestCorner()
    {
        TestPoints(new Vector3Int(0, 0, 0));
    }

    [ContextMenu("Test: two adjacent corners")]
    public void TestTwoCorners()
    {
        TestPoints(new Vector3Int(0, 0, 0), new Vector3Int(1, 0, 0));
    }

    [ContextMenu("Test: all eight")]
    public void TestEightCorners()
    {
        var points = new List<Vector3Int>();
        for (int z = 0; z < 2; z++)
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                    points.Add(new Vector3Int(x, y, z));
        TestPoints(points.ToArray());
    }

    // Runs Initialize, sets the 8 densities to 0, turns on only the given points, then rebuilds the mesh
    void TestPoints(params Vector3Int[] active)
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Run the tests in Play mode: iceMesh and the collider are created in Awake.");
            return;
        }
        Initialize();
        // Clear the 2x2x2 corners first (Initialize may have filled some of them)
        for (int z = 0; z < 2; z++)
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                    SetDensity(x, y, z, 0f);
        foreach (var p in active)
            SetDensity(p.x, p.y, p.z, 1f);
        RebuildMesh();
    }
    #endregion
    */
    // Signed distance (metres, > 0 = solid) to density, with a smooth 1-voxel edge for marching cubes
    float ToDensity(float d) => Mathf.Clamp01(0.5f + d / voxelSize);

    // Returns the starting density (0..1) of the point (x, y, z) for the chosen fill shape
    float FillValue(int x, int y, int z)
    {
        Vector3 p = GetLocalPosition(x, y, z);
        switch (fillMode)
        {
            case FillMode.Pool:
                return ToDensity(iceHeight - p.y);

            case FillMode.Sphere:
                // Radius = half the smallest side minus 2 voxels, so it never touches the border
                float radius = Mathf.Min(size.x, size.y, size.z) * 0.5f - 2f * voxelSize;
                return ToDensity(radius - Vector3.Distance(p, size * 0.5f));

            case FillMode.Shaped:
                Vector3 c = new Vector3(size.x, 0f, size.z) * 0.5f;
                if (!invert) return ToDensity(shape.Distance(p, c, iceHeight, voxelSize));
                // Rock: shape without lid (else it fills the air above), pushed out half a voxel
                // (no z-fighting with the ice), kept only as a 'wall'-thick shell
                float d = shape.Distance(p, c, float.PositiveInfinity, voxelSize) + voxelSize * 0.5f;
                return ToDensity(Mathf.Min(-d, d + wall));

            default:
                return 1f;
        }
    }

    void Awake()
    {
        // Build the data, create the mesh object, and draw the first mesh
        if (!Initialize())
        {
            enabled = false; // one clear error instead of a NullReference on every GetDensity / Melt
            return;
        }
        CreateChunks();// divides the cube in 18 chunks
        RebuildAllImmediate();// build them all intantly in initialization
    }
    #region Ice generation Methods
    // Converts 3D grid coordinates into the position inside the flat density array
    public int Index(int x, int y, int z)
    {
        return x + PointCount.x * (y + PointCount.y * z);
    }
    // True if the coordinates are inside the grid (prevents reading outside the array)
    public bool InBounds(int x, int y, int z)
    {
        return x >= 0 && x < PointCount.x && y >= 0 && y < PointCount.y && z >= 0 && z < PointCount.z;
    }
    // Converts grid coordinates into a position in local space (in world units)
    public Vector3 GetLocalPosition(int x, int y, int z)
    {
        return new Vector3(x, y, z) * voxelSize;
    }
    // Same as above but taking a Vector3Int
    public Vector3 GetLocalPosition(Vector3Int point)
    {
        return new Vector3(point.x, point.y, point.z) * voxelSize;
    }
    // Returns the grid point nearest to a local position (the opposite of GetLocalPosition)
    public Vector3Int GetClosestPoint(Vector3 localPosition)
    {
        return new Vector3Int(
            Mathf.RoundToInt(localPosition.x / voxelSize),
            Mathf.RoundToInt(localPosition.y / voxelSize),
            Mathf.RoundToInt(localPosition.z / voxelSize)
        );
    }

    // Overload: lets you read the density with a Vector3Int instead of 3 separate ints
    public float GetDensity(Vector3Int point)
    {
        return GetDensity(point.x, point.y, point.z);
    }

    // Reads the density at a point; anything outside the grid counts as empty (0)
    public float GetDensity(int x, int y, int z)
    {
        if (InBounds(x, y, z))
        {
            return density[Index(x, y, z)];
        }
        return 0f;
    }
    // Writes a density value (kept between 0 and 1); ignored if the point is outside the grid
    public void SetDensity(int x, int y, int z, float value)
    {
        value = Mathf.Clamp01(value);
        if (InBounds(x, y, z))
        {
            density[Index(x, y, z)] = value;
        }
    }
    #endregion
    // Debug only: when the object is selected in the editor, draws the volume box and one density layer
    void OnDrawGizmosSelected()
    {
        // Cyan wireframe box showing the volume limits
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(transform.TransformPoint(size * 0.5f), size);
        GizmoSliceY(gizmoSliceY);

        if(chunks == null) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        for (int z = 0; z < chunkCount.z; z++)
        {
            for (int y = 0; y < chunkCount.y; y++)
            {
                for (int x = 0; x < chunkCount.x; x++)
                {
                    GetChunkCubeRange(new Vector3Int(x,y,z), out Vector3Int min, out Vector3Int max);
                    Vector3 boxCenter = (Vector3)(min + max) * 0.5f * voxelSize;
                    Vector3 boxSize = (Vector3)(max - min) * voxelSize;
                    Gizmos.color = chunks[ChunkIndex(x,y,z)].IsQueued ? Color.red : Color.green;
                    Gizmos.DrawWireCube(boxCenter, boxSize);
                }
            }
        }
        Gizmos.matrix = Matrix4x4.identity;

    }
    // Draws a small cube for every point at height y: blue = empty, red = solid
    void GizmoSliceY(int y)
    {
        for (int x = 0; x < PointCount.x; x++)
        {
            for (int z = 0; z < PointCount.z; z++)
            {
                float densityValue = GetDensity(x, y, z);
                Color color = Color.Lerp(Color.blue, Color.red, Mathf.Clamp01(densityValue));
                Gizmos.color = color;
                Vector3 pointPosition = transform.TransformPoint(new Vector3(x * voxelSize, y * voxelSize, z * voxelSize));
                Gizmos.DrawCube(pointPosition, Vector3.one * voxelSize * 0.5f);
            }
        }
    }
/*
    // Creates a child object "IceMesh" with MeshFilter (holds the mesh), MeshRenderer (draws it)
    // and MeshCollider (so the player can walk on it)
    void CreateMeshObject()
    {
        meshObject = new GameObject("IceMesh");
        meshObject.transform.SetParent(transform);
        meshObject.transform.localPosition = Vector3.zero;
        meshFilter = meshObject.AddComponent<MeshFilter>();
        meshRenderer = meshObject.AddComponent<MeshRenderer>();
        meshCollider = meshObject.AddComponent<MeshCollider>();

        // Material is assigned in the Inspector (ice look: light blue, high smoothness, opaque)
        if (iceMaterial != null)
        {
            meshRenderer.material = iceMaterial;
        }
        else
        {
            Debug.LogWarning("Ice material is not assigned in the Inspector.");
        }

        // UInt32 indices allow more than 65535 vertices in one mesh
        iceMesh = new Mesh
        {
            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
        };
        meshFilter.sharedMesh = iceMesh;

    }
    // Recomputes the whole mesh from the density grid and updates the collider
    void RebuildMesh()
    {
        // 1. Empty the lists from the previous build
        vertices.Clear();
        normals.Clear();
        triangles.Clear();
        // 2. Let Marching Cubes fill them for the whole grid
        MarchingCubesMesher.Build(this, Vector3Int.zero, CellCount, vertices, normals, triangles, IsoLevel);
        // 3. Send the new data to the Mesh
        iceMesh.Clear();
        iceMesh.SetVertices(vertices);
        iceMesh.SetNormals(normals);
        iceMesh.SetTriangles(triangles, 0);
        // 4. Set the collider to null first, then to the mesh, to force it to refresh;
        //    without a valid collider the player would fall through the ice
        meshCollider.sharedMesh = null;
        meshCollider.sharedMesh = iceMesh;
        Debug.Log($"[{name}] mesh ({fillMode}): {vertices.Count} vertices, {triangles.Count / 3} triangles");
    }
*/
    #region GenerateChunks
    int ChunkIndex(int x, int y, int z)
    {
        return x + chunkCount.x * (y + chunkCount.y * z);
    }

    public void GetChunkCubeRange(Vector3Int coord, out Vector3Int cubeMin, out Vector3Int cubeMaxExclusive)
    {
        cubeMin = coord * chunkCells;
        cubeMaxExclusive = Vector3Int.Min(cubeMin + Vector3Int.one * chunkCells, CellCount);
    }

    //create all chunks objects as chilren of this volume
    void CreateChunks()
    {
        // round up: 40/16 = 2.5 , three chunks( with plain int division the last one is lost)
        chunkCount = new Vector3Int(
            Mathf.CeilToInt(CellCount.x / (float)chunkCells),
            Mathf.CeilToInt(CellCount.y / (float)chunkCells),
            Mathf.CeilToInt(CellCount.z / (float)chunkCells)
        );
        chunks = new IceChunk[chunkCount.x * chunkCount.y * chunkCount.z];
        //for chunkcount de z y x, todos los chunks van en (0,0,0) por que sus vertices ya vienen en su espacio de IceVolume.
        for (int z = 0; z < chunkCount.z; z++)
        {
            for (int y = 0; y < chunkCount.y; y++)
            {
                for (int x = 0; x < chunkCount.x; x++)
                {
                    GameObject go = new GameObject();
                    //false = keep local position at (0,0,0) : vertices are already in volume space
                    go.transform.SetParent(transform,false);
                    IceChunk chunk = go.AddComponent<IceChunk>();
                    chunk.Initialize(this,new Vector3Int(x, y, z),iceMaterial);
                    chunks[ChunkIndex(x,y,z)] = chunk;
                }
            }
        }
    }
    //call once after changing densities in a box of points (min..max, inclusive) 
    public void MarkDirtyPoints(Vector3Int minPoint, Vector3Int maxPoint)
    {
        //A point p is read by cubes p-1 and p, so the cube range is [min-1, max], clamped to the grid
        Vector3Int cubeMin = Vector3Int.Max(minPoint - Vector3Int.one, Vector3Int.zero);
        Vector3Int cubeMax = Vector3Int.Min(maxPoint,CellCount- Vector3Int.one);

        //Box completely outside the box, nothing to do
        if(cubeMin.x > cubeMax.x || cubeMin.y > cubeMax.y || cubeMin.z > cubeMax.z) return;

        //integer division: witch chunks contain those cubes
        Vector3Int chunkMin = new Vector3Int(cubeMin.x / chunkCells, cubeMin.y / chunkCells, cubeMin.z / chunkCells);
        Vector3Int chunkMax = new Vector3Int(cubeMax.x / chunkCells, cubeMax.y / chunkCells, cubeMax.z / chunkCells);

        for (int z = chunkMin.z ; z <= chunkMax.z; z++)
        {
            for (int y = chunkMin.y ; y <= chunkMax.y; y++)
            {
                for (int x = chunkMin.x ; x <= chunkMax.x; x++)
                {
                    IceChunk chunk = chunks[ChunkIndex(x,y,z)];
                    //only add it if it isnt already waiting(no duplicates)

                    if (!chunk.IsQueued)
                    {
                        chunk.IsQueued = true;
                        dirtyQueue.Enqueue(chunk);
                    }
                }
            }
        }
    }
    // rebuilds all chunks inmediatelly, only used in initializing
    public void RebuildAllImmediate()
    {
        dirtyQueue.Clear();
        foreach (IceChunk chunk in chunks)
        {
            chunk.IsQueued = false;
            chunk.Rebuild(vertices, normals, triangles);
        }
    }

    //after all updates, update a little chunks per frame

    void LateUpdate()
    {
        int done = 0;
        while (dirtyQueue.Count> 0 && done < maxRebuildsPerFrame)
        {
            IceChunk chunk = dirtyQueue.Dequeue();
            chunk.IsQueued = false;
            chunk.Rebuild(vertices, normals,triangles);
            done++;
        }
    }
    
    [ContextMenu("Test : dig at chunk corner")]
    void TestDig()
    {
        if(!Application.isPlaying){Debug.LogWarning("Run in play mode"); return;}

        int r = 2;
        // Point 16 on x and z = border between chunks; y 18= near the surface
        Vector3Int center = new Vector3Int(chunkCells,18, chunkCells);

        for(int dz = -r; dz <= r ; dz++)
        {
            for(int dy = -r; dy <= r; dy++)
            {
                for(int dx = -r; dx <= r; dx++)
                {
                    if(dx * dx + dy * dy + dz * dz <= r * r)
                    {
                        SetDensity(center.x + dx, center.y + dy, center.z + dz, 0f);
                    }
                }
            }
        }
        MarkDirtyPoints(center - Vector3Int.one * r, center + Vector3Int.one * r);
        Debug.Log($"Chuns queued for rebuild{dirtyQueue.Count}");
    }

    #endregion

    #region  MeltIce    // Lowers density inside a sphere with a smooth falloff and returns the density actually removed.
    // 'amount' is the loss at the center for this frame: the caller already multiplied by deltaTime.
    public float Melt(Vector3 worldCenter, float radius, float amount)
    {
        if (!meltable || amount <= 0f || radius < 0.01f) return 0f;

        Vector3 center = transform.InverseTransformPoint(worldCenter);

        // Bounding box in point space: metres / voxelSize, Floor for the min and Ceil for the max
        Vector3Int min = Vector3Int.Max(Vector3Int.FloorToInt((center - Vector3.one * radius) / voxelSize), Vector3Int.zero);
        Vector3Int max = Vector3Int.Min(Vector3Int.CeilToInt((center + Vector3.one * radius) / voxelSize), PointCount - Vector3Int.one);

        float r2 = radius * radius;
        float removed = 0f;

        for (int z = min.z; z <= max.z; z++)
        {
            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    // Distance in metres, squared: no sqrt needed
                    float d2 = (GetLocalPosition(x, y, z) - center).sqrMagnitude;
                    if (d2 > r2) continue;

                    int i = Index(x, y, z);
                    float old = density[i];
                    if (old <= 0f) continue; // air (and the closed border) stays untouched

                    // (1 - t²)² with t = d / r: 1 at the center, 0 at the edge, smooth slope
                    float k = 1f - d2 / r2;
                    float now = Mathf.Max(0f, old - amount * k * k);
                    density[i] = now;
                    removed += old - now; // count what really left, not what we asked for
                }
            }
        }

        if (removed <= 0f) return 0f;

        // Ice one voxel thin can't be drawn by marching cubes: it shows as floating flakes full of holes.
        // Melt every solid point that has air on both sides along any axis (box grown by 1: neighbours changed too).
        min = Vector3Int.Max(min - Vector3Int.one, Vector3Int.one);
        max = Vector3Int.Min(max + Vector3Int.one, PointCount - Vector3Int.one * 2);
        for (int z = min.z; z <= max.z; z++)
        {
            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    int i = Index(x, y, z);
                    float d = density[i];
                    if (d < IsoLevel) continue;

                    bool thin = (density[Index(x - 1, y, z)] < IsoLevel && density[Index(x + 1, y, z)] < IsoLevel)
                             || (density[Index(x, y - 1, z)] < IsoLevel && density[Index(x, y + 1, z)] < IsoLevel)
                             || (density[Index(x, y, z - 1)] < IsoLevel && density[Index(x, y, z + 1)] < IsoLevel);
                    if (!thin) continue;

                    density[i] = 0f;
                    removed += d; // it melts, so it counts as water too
                }
            }
        }

        // One dirty call per melt, never one per point
        MarkDirtyPoints(min, max);
        return removed;
    }

    // The only density -> litres conversion: one unit fills one voxel (0.25³ m³ = 15.625 L)
    public float DensityToLitres(float amount)
    {
        return amount * voxelSize * voxelSize * voxelSize * 1000f;
    }

    #endregion

}