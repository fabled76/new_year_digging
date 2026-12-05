using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Snowball
{
    internal sealed class SnowVolume : IDisposable
    {
        public const float Radius = 13f;
        public const float PocketRadius = 2.45f;
        private const float Step = 0.4f;
        private const int ChunkSize = 12;
        private const int ChunkCount = 6;
        private const int Cells = ChunkSize * ChunkCount;
        private const int Samples = Cells + 1;
        private const float HalfExtent = Cells * Step * 0.5f;
        private static readonly Vector3 Origin = -Vector3.one * HalfExtent;

        private static readonly Vector3Int[] Corners =
        {
            new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0),
            new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)
        };

        // The same diagonal on shared cube faces keeps neighboring chunks watertight.
        private static readonly int[,] Tetrahedra =
        {
            { 0, 5, 1, 6 }, { 0, 1, 2, 6 }, { 0, 2, 3, 6 },
            { 0, 3, 7, 6 }, { 0, 7, 4, 6 }, { 0, 4, 5, 6 }
        };

        private readonly float[,,] field = new float[Samples, Samples, Samples];
        private readonly Mesh[,,] meshes = new Mesh[ChunkCount, ChunkCount, ChunkCount];
        private readonly GameObject root = new("Snow volume");
        private readonly Material material;
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector3> normals = new();
        private readonly List<int> triangles = new();
        private readonly Vector3Int[] cube = new Vector3Int[8];
        private readonly float[] density = new float[8];
        private readonly int[] inside = new int[4];
        private readonly int[] outside = new int[4];
        private readonly int[,] edgeVertices = new int[8, 8];

        public SnowVolume(Shader shader)
        {
            material = new Material(shader) { name = "Packed snow" };
            Reset();
        }

        public void Reset()
        {
            for (int z = 0; z < Samples; z++)
            for (int y = 0; y < Samples; y++)
            for (int x = 0; x < Samples; x++)
            {
                Vector3 p = Position(new Vector3Int(x, y, z));
                float radius = p.magnitude;
                float ripple = Mathf.Sin(p.x * 0.83f) * Mathf.Sin(p.y * 1.07f) * Mathf.Sin(p.z * 0.91f);
                field[x, y, z] = Mathf.Max(radius - Radius - ripple * 0.19f, PocketRadius - radius);
            }

            Rebuild(Vector3Int.zero, Vector3Int.one * (ChunkCount - 1));
        }

        public float Sample(Vector3 p)
        {
            Vector3 grid = (p - Origin) / Step;
            Vector3Int cell = Vector3Int.FloorToInt(grid);
            if (cell.x < 0 || cell.y < 0 || cell.z < 0 ||
                cell.x >= Cells || cell.y >= Cells || cell.z >= Cells)
                return p.magnitude - Radius;

            int x = cell.x, y = cell.y, z = cell.z;
            Vector3 t = grid - cell;
            float front = Mathf.Lerp(
                Mathf.Lerp(field[x, y, z], field[x + 1, y, z], t.x),
                Mathf.Lerp(field[x, y + 1, z], field[x + 1, y + 1, z], t.x), t.y);
            float back = Mathf.Lerp(
                Mathf.Lerp(field[x, y, z + 1], field[x + 1, y, z + 1], t.x),
                Mathf.Lerp(field[x, y + 1, z + 1], field[x + 1, y + 1, z + 1], t.x), t.y);
            return Mathf.Lerp(front, back, t.z);
        }

        public bool FindSnow(Vector3 start, Vector3 direction, float reach, out Vector3 hit)
        {
            const float stride = Step / 4f;
            int steps = Mathf.CeilToInt(reach / stride);
            for (int i = 1; i <= steps; i++)
            {
                float distance = Mathf.Min(reach, i * stride);
                hit = start + direction * distance;
                if (Sample(hit) >= 0f)
                    continue;

                float near = (i - 1) * stride;
                for (int refine = 0; refine < 5; refine++)
                {
                    float middle = (near + distance) * 0.5f;
                    if (Sample(start + direction * middle) < 0f)
                        distance = middle;
                    else
                        near = middle;
                }

                hit = start + direction * distance;
                return true;
            }

            hit = default;
            return false;
        }

        public void Carve(Vector3 start, Vector3 end, float radius)
        {
            Vector3 padding = Vector3.one * radius;
            Vector3Int min = Vector3Int.Max(Vector3Int.zero,
                Vector3Int.FloorToInt((Vector3.Min(start, end) - padding - Origin) / Step));
            Vector3Int max = Vector3Int.Min(Vector3Int.one * Cells,
                Vector3Int.CeilToInt((Vector3.Max(start, end) + padding - Origin) / Step));
            Vector3 segment = end - start;
            float inverseLengthSquared = 1f / Mathf.Max(segment.sqrMagnitude, 0.0001f);
            Vector3Int firstChange = Vector3Int.one * Cells;
            Vector3Int lastChange = Vector3Int.one * -1;

            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                Vector3Int index = new(x, y, z);
                Vector3 offset = Position(index) - start;
                float along = Mathf.Clamp01(Vector3.Dot(offset, segment) * inverseLengthSquared);
                float clearance = radius - (offset - segment * along).magnitude;
                if (clearance < -Step || clearance <= field[x, y, z])
                    continue;

                field[x, y, z] = clearance;
                firstChange = Vector3Int.Min(firstChange, index);
                lastChange = Vector3Int.Max(lastChange, index);
            }

            if (lastChange.x < 0)
                return;

            // Include the adjacent cells and the samples used by their normal gradients.
            Vector3Int firstChunk = Vector3Int.Max(Vector3Int.zero, (firstChange - Vector3Int.one * 2) / ChunkSize);
            Vector3Int lastChunk = Vector3Int.Min(Vector3Int.one * (ChunkCount - 1), (lastChange + Vector3Int.one) / ChunkSize);
            Rebuild(firstChunk, lastChunk);
        }

        private void Rebuild(Vector3Int min, Vector3Int max)
        {
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
                BuildChunk(x, y, z);
        }

        private void BuildChunk(int chunkX, int chunkY, int chunkZ)
        {
            vertices.Clear();
            normals.Clear();
            triangles.Clear();
            Vector3Int first = new Vector3Int(chunkX, chunkY, chunkZ) * ChunkSize;

            for (int z = first.z; z < first.z + ChunkSize; z++)
            for (int y = first.y; y < first.y + ChunkSize; y++)
            for (int x = first.x; x < first.x + ChunkSize; x++)
                Polygonize(new Vector3Int(x, y, z));

            Mesh mesh = meshes[chunkX, chunkY, chunkZ];
            if (mesh != null)
                mesh.Clear();
            else if (triangles.Count != 0)
            {
                var part = new GameObject($"Snow {chunkX},{chunkY},{chunkZ}");
                part.transform.SetParent(root.transform, false);
                mesh = new Mesh { name = part.name, indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = material;
                meshes[chunkX, chunkY, chunkZ] = mesh;
            }

            if (triangles.Count == 0)
                return;

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
        }

        private void Polygonize(Vector3Int cell)
        {
            int solid = 0;
            for (int i = 0; i < Corners.Length; i++)
            {
                cube[i] = cell + Corners[i];
                // Offset exact zero slightly so the surface cannot collapse onto a grid vertex.
                density[i] = At(cube[i]) + 0.0001f;
                if (density[i] < 0f)
                    solid++;
            }

            if (solid == 0 || solid == Corners.Length)
                return;

            for (int a = 0; a < 8; a++)
            for (int b = a + 1; b < 8; b++)
                edgeVertices[a, b] = -1;

            for (int tetra = 0; tetra < Tetrahedra.GetLength(0); tetra++)
            {
                int solidCount = 0, airCount = 0;
                for (int i = 0; i < 4; i++)
                {
                    int corner = Tetrahedra[tetra, i];
                    if (density[corner] < 0f)
                        inside[solidCount++] = corner;
                    else
                        outside[airCount++] = corner;
                }

                if (solidCount == 0 || airCount == 0)
                    continue;

                // This edge always points into air, even where smoothed normals cross a sharp bend.
                Vector3 outward = cube[outside[0]] - cube[inside[0]];
                if (solidCount == 1)
                    AddTriangle(Edge(inside[0], outside[0]), Edge(inside[0], outside[1]), Edge(inside[0], outside[2]), outward);
                else if (solidCount == 3)
                    AddTriangle(Edge(outside[0], inside[0]), Edge(outside[0], inside[1]), Edge(outside[0], inside[2]), outward);
                else
                {
                    int a = Edge(inside[0], outside[0]);
                    int b = Edge(inside[0], outside[1]);
                    int c = Edge(inside[1], outside[0]);
                    int d = Edge(inside[1], outside[1]);
                    AddTriangle(a, b, c, outward);
                    AddTriangle(b, d, c, outward);
                }
            }
        }

        private int Edge(int a, int b)
        {
            if (a > b)
                (a, b) = (b, a);
            int existing = edgeVertices[a, b];
            if (existing >= 0)
                return existing;

            float t = density[a] / (density[a] - density[b]);
            int index = vertices.Count;
            vertices.Add(Vector3.LerpUnclamped(Position(cube[a]), Position(cube[b]), t));
            normals.Add(Vector3.LerpUnclamped(Gradient(cube[a]), Gradient(cube[b]), t).normalized);
            edgeVertices[a, b] = index;
            return index;
        }

        private void AddTriangle(int a, int b, int c, Vector3 outward)
        {
            Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (Vector3.Dot(cross, outward) < 0f)
                (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private Vector3 Gradient(Vector3Int p) => new(
            At(p + Vector3Int.right) - At(p - Vector3Int.right),
            At(p + Vector3Int.up) - At(p - Vector3Int.up),
            At(p + new Vector3Int(0, 0, 1)) - At(p + new Vector3Int(0, 0, -1)));

        private float At(Vector3Int p) => field[p.x, p.y, p.z];
        private static Vector3 Position(Vector3Int p) => Origin + (Vector3)p * Step;

        public void Dispose()
        {
            foreach (Mesh mesh in meshes)
                if (mesh != null)
                    UnityEngine.Object.Destroy(mesh);

            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(root);
        }
    }
}
