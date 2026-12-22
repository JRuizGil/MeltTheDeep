using System.Collections.Generic;
using UnityEngine;
using static MeltTheDeep.Ice.MarchingCubesTables;

namespace MeltTheDeep.Ice
{
    // Turns densities into triangles, cube by cube: which of its 8 corners are ice -> number from 0 to 255
    // -> the tables say which edges the surface cuts and how to join the cuts.
    public static class MarchingCubesMesher
    {
        // Reused by every cube: no memory is allocated
        static readonly float[] cornerDensity = new float[8];
        static readonly Vector3[] edgePosition = new Vector3[12], edgeNormal = new Vector3[12];

        // Adds the triangles of the cubes from 'min' to 'max' (max is not included)
        public static void Build(IceVolume volume, Vector3Int min, Vector3Int max,
            List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            for (int z = min.z; z < max.z; z++)
            for (int y = min.y; y < max.y; y++)
            for (int x = min.x; x < max.x; x++)
            {
                var cube = new Vector3Int(x, y, z);

                // Bit i is 1 when corner i is air
                volume.GetCorners(cube, cornerDensity);
                int index = 0;
                for (int i = 0; i < 8; i++)
                    if (cornerDensity[i] < IceVolume.IsoLevel) index |= 1 << i;

                int cutEdges = EdgeTable[index]; // one bit per edge
                if (cutEdges == 0) continue;     // all ice or all air
                for (int edge = 0; edge < 12; edge++)
                    if ((cutEdges & (1 << edge)) != 0) CutEdge(volume, cube, edge);

                // Groups of 3 edges, one triangle each, until -1
                for (int k = 0; TriTable[index, k] != -1; k += 3)
                {
                    int a = TriTable[index, k], b = TriTable[index, k + 1], c = TriTable[index, k + 2];

                    // No area (a corner exactly at IsoLevel): it draws nothing and the physics engine rejects it
                    Vector3 cross = Vector3.Cross(edgePosition[b] - edgePosition[a], edgePosition[c] - edgePosition[a]);
                    if (cross.sqrMagnitude < 1e-10f) continue;

                    AddVertex(a, vertices, normals, triangles);
                    AddVertex(b, vertices, normals, triangles);
                    AddVertex(c, vertices, normals, triangles);
                }
            }
        }

        static void AddVertex(int edge, List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            triangles.Add(vertices.Count);
            vertices.Add(edgePosition[edge]);
            normals.Add(edgeNormal[edge]);
        }

        // Finds the point of the edge where the density is exactly IsoLevel, and which way the surface faces there
        static void CutEdge(IceVolume volume, Vector3Int cube, int edge)
        {
            int cornerA = EdgeCorners[edge, 0], cornerB = EdgeCorners[edge, 1];
            Vector3Int a = cube + CornerOffsets[cornerA], b = cube + CornerOffsets[cornerB];
            float densityA = cornerDensity[cornerA], densityB = cornerDensity[cornerB];

            // Two cubes that share an edge can walk it in opposite ways. Starting always at the lowest corner,
            // both get exactly the same point and there are no pinholes
            if (b.x + b.y + b.z < a.x + a.y + a.z)
            {
                (a, b) = (b, a);
                (densityA, densityB) = (densityB, densityA);
            }

            float difference = densityB - densityA;
            float t = Mathf.Abs(difference) < 1e-5f ? 0.5f : (IceVolume.IsoLevel - densityA) / difference;
            edgePosition[edge] = Vector3.Lerp(volume.GetLocalPosition(a), volume.GetLocalPosition(b), t);
            // The gradient points to denser ice: the surface faces the other way
            edgeNormal[edge] = -Vector3.Lerp(Gradient(volume, a), Gradient(volume, b), t).normalized;
        }

        // Direction in which the density grows: what is on one side minus what is on the other, in each axis
        static Vector3 Gradient(IceVolume volume, Vector3Int p) => new Vector3(
            volume.GetDensity(p + Vector3Int.right) - volume.GetDensity(p + Vector3Int.left),
            volume.GetDensity(p + Vector3Int.up) - volume.GetDensity(p + Vector3Int.down),
            volume.GetDensity(p + Vector3Int.forward) - volume.GetDensity(p + Vector3Int.back)).normalized;
    }
}
