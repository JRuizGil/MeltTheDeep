using UnityEngine;
using System.Collections.Generic;
using System.Linq;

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
    [SerializeField, Range(0f, 6f)] float iceHeight = 4.5f; // water level used by the Pool shape
    public enum FillMode { Pool, Sphere }                    // initial shape of the ice

    [SerializeField] FillMode fillMode = FillMode.Pool;
    private float[] density; // all density values in one flat array (see Index)

    public Vector3Int PointCount { get; private set; } // number of grid points per axis
    public Vector3Int CellCount { get; private set; }  // number of cubes per axis (points - 1)

    [SerializeField] private int gizmoSliceY = 0; // which horizontal layer to draw as debug gizmos

    // Child object that displays and collides with the ice mesh
    private GameObject meshObject;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;
    private Mesh iceMesh;
    [SerializeField] private Material iceMaterial;
    // Reusable lists that hold the mesh data before sending it to the Mesh
    private List<Vector3> vertices = new List<Vector3>();
    private List<Vector3> normals = new List<Vector3>();
    private List<int> triangles = new List<int>();

    #endregion

    // Creates the density array from size and voxelSize and fills it with the chosen shape.
    // Right-click the component in the Inspector > "Generate Ice" to run it manually.
    [ContextMenu("Generate Ice")]
    public void Initialize()
    {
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
    }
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

    // Returns the starting density (0..1) of the point (x, y, z) depending on the fill shape
    float FillValue(int x, int y, int z)
    {
        switch (fillMode)
        {
            case FillMode.Pool:
                // Ice below iceHeight, empty above; the /voxelSize makes a smooth 1-voxel transition
                return Mathf.Clamp01(0.5f + (iceHeight - y * voxelSize) / voxelSize);
            case FillMode.Sphere:
                Vector3 p = new Vector3(x, y, z) * voxelSize;
                // Radius = half the smallest side, minus 2 voxels so the sphere never touches the border
                float radius = Mathf.Min(size.x, size.y, size.z) * 0.5f - 2 * voxelSize;
                // Inside the radius = ice, outside = air (smooth edge), measured from the volume center
                return Mathf.Clamp01(0.5f + (radius - Vector3.Distance(p, size * 0.5f)) / voxelSize);
            default:
                return 1f;
        }
    }

    void Awake()
    {
        // Build the data, create the mesh object, and draw the first mesh
        Initialize();
        CreateMeshObject();
        vertices.Clear();
        normals.Clear();
        triangles.Clear();
        RebuildMesh();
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


}
