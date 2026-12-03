using UnityEngine;
using System.Collections.Generic;

// Marching Cubes: turns the density grid of an IceVolume into a triangle mesh.
// Idea: cut the volume into small cubes; for each cube, look at which of its 8 corners
// are "inside" the ice and use lookup tables to decide which triangles to draw.
public static class MarchingCubesMesher
{
    // Reusable buffers (static = no memory allocated per cube)
    static float[] density = new float[8];                         // density at the 8 corners of the current cube
    static Vector3[] EdgeVertexPositions = new Vector3[12];        // vertex position on each of the 12 cube edges
    static Vector3[] EdgeVertexNormals = new Vector3[12];          // vertex normal on each of the 12 cube edges

    // Fills vertices/normals/triangles for all cubes from cubeMin up to (but not including) cubeMaxExclusive.
    // iso = density threshold that separates "inside" from "outside".
    public static void Build(IceVolume volume, Vector3Int cubeMin, Vector3Int cubeMaxExclusive, List<Vector3> vertices, List<Vector3> normals, List<int> triangles, float iso)
    {
        // Visit every cube in the range
        for (int z = cubeMin.z; z < cubeMaxExclusive.z; z++)
        {
            for (int y = cubeMin.y; y < cubeMaxExclusive.y; y++)
            {
                for (int x = cubeMin.x; x < cubeMaxExclusive.x; x++)
                {
                    // c = lowest corner of this cube; read the density of its 8 corners
                    Vector3Int c = new Vector3Int(x, y, z);
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3Int corner = c + MarchingCubesTables.CornerOffsets[i];
                        density[i] = volume.GetDensity(corner);
                    }

                    // Build the cube index (0-255): bit i = 1 if corner i is below iso
                    int idx = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        if (density[i] < iso)
                        {
                            idx |= 1 << i;
                        }
                    }

                    // EdgeTable tells which of the 12 edges the surface crosses (one bit per edge)
                    int mask = MarchingCubesTables.EdgeTable[idx];
                    if (mask == 0)
                    {
                        continue; // cube fully inside or outside: no surface, go to the next cube
                    }

                    // For each crossed edge, compute where the surface cuts it (position + normal)
                    for (int edge = 0; edge < 12; edge++)
                    {
                        if ((mask & (1 << edge)) != 0)
                        {
                            // The two cube corners that form this edge
                            Vector3Int cornerA = c + MarchingCubesTables.CornerOffsets[MarchingCubesTables.EdgeCorners[edge, 0]];
                            Vector3Int cornerB = c + MarchingCubesTables.CornerOffsets[MarchingCubesTables.EdgeCorners[edge, 1]];
                            float dA = density[MarchingCubesTables.EdgeCorners[edge, 0]];
                            float dB = density[MarchingCubesTables.EdgeCorners[edge, 1]];
                            InterpolateEdge(volume, cornerA, cornerB, dA, dB, iso, out Vector3 vertexPos, out Vector3 vertexNormal);
                            // Save in the buffers so the triangles below can reuse them
                            EdgeVertexPositions[edge] = vertexPos;
                            EdgeVertexNormals[edge] = vertexNormal;
                        }
                    }

                    // TriTable[idx] lists edge numbers in groups of 3 (one triangle each), ended by -1
                    for (int k = 0; MarchingCubesTables.TriTable[idx, k] != -1; k += 3)
                    {
                        int e0 = MarchingCubesTables.TriTable[idx, k];
                        int e1 = MarchingCubesTables.TriTable[idx, k + 1];
                        int e2 = MarchingCubesTables.TriTable[idx, k + 2];

                        // Skip zero-area triangles (corner exactly on iso): they add useless vertices
                        // and degenerate faces that the MeshCollider can choke on
                        Vector3 a = EdgeVertexPositions[e0];
                        if (Vector3.Cross(EdgeVertexPositions[e1] - a, EdgeVertexPositions[e2] - a).sqrMagnitude < 1e-10f)
                            continue;

                        // b = index of the first new vertex; the 3 new vertices get indices b, b+1, b+2
                        int b = vertices.Count;
                        triangles.Add(b);
                        triangles.Add(b + 1);
                        triangles.Add(b + 2);

                        // Add the 3 vertices of this triangle (taken from the edge buffers)
                        for (int i = 0; i < 3; i++)
                        {
                            int edgeIndex = MarchingCubesTables.TriTable[idx, k + i];
                            vertices.Add(EdgeVertexPositions[edgeIndex]);
                            normals.Add(EdgeVertexNormals[edgeIndex]);
                        }
                    }
                }
            }
        }
    }

    // Finds the point on edge a-b where density equals iso, plus the surface normal there.
    static void InterpolateEdge(IceVolume volume, Vector3Int a, Vector3Int b, float dA, float dB, float iso, out Vector3 vertex, out Vector3 normal)
    {
        // Neighbour cubes walk a shared edge in opposite directions (edge 0 goes +x, edge 2 goes -x).
        // Always start from the lower corner so both cubes get the exact same float vertex: no pinholes.
        if (b.x + b.y + b.z < a.x + a.y + a.z)
        {
            (a, b) = (b, a);
            (dA, dB) = (dB, dA);
        }

        // t = how far from a to b the surface is (0 = at a, 1 = at b).
        // If both densities are almost equal, avoid dividing by ~0 and use the middle.
        float t = Mathf.Abs(dB - dA) < 1e-5f ? 0.5f : (iso - dA) / (dB - dA);
        // Lerp between the two corners' real (local, scaled by voxelSize) positions
        vertex = Vector3.Lerp(volume.GetLocalPosition(a), volume.GetLocalPosition(b), t);
        // Blend the density gradient of both ends; the gradient points to denser ice,
        // so we negate it to make the normal point outwards (away from the ice)
        Vector3 gradA = ComputeGradient(a, volume);
        Vector3 gradB = ComputeGradient(b, volume);
        normal = -(Vector3.Lerp(gradA, gradB, t).normalized);
    }

    // Gradient = direction in which density grows fastest, using neighbors on each axis:
    // (d(x+1) - d(x-1), d(y+1) - d(y-1), d(z+1) - d(z-1))
    static Vector3 ComputeGradient(Vector3Int p, IceVolume volume)
    {
        float dx = volume.GetDensity(p + new Vector3Int(1, 0, 0)) - volume.GetDensity(p + new Vector3Int(-1, 0, 0));
        float dy = volume.GetDensity(p + new Vector3Int(0, 1, 0)) - volume.GetDensity(p + new Vector3Int(0, -1, 0));
        float dz = volume.GetDensity(p + new Vector3Int(0, 0, 1)) - volume.GetDensity(p + new Vector3Int(0, 0, -1));
        return new Vector3(dx, dy, dz).normalized;
    }

}
