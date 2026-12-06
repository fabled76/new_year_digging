using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Snowball
{
    internal sealed class SnowVolume : IDisposable
    {
        public const float Radius = 13f;
        private const float SpawnPocketRadius = 2.45f;
        private const int PocketCount = 9;
        private const float PocketSeparation = 1.1f;
        private const float OuterShell = 1.4f;
        private const float Step = 0.6f;
        private const int ChunkSize = 8;
        private const int ChunkCount = 6;
        private const int Cells = ChunkSize * ChunkCount;
        private const int Samples = Cells + 1;
        private const int CachedCells = ChunkSize + 1;
        private const float HalfExtent = Cells * Step * 0.5f;
        private const float IsoValue = -0.0001f;
        private static readonly Vector3 Origin = -Vector3.one * HalfExtent;
        private static readonly Vector3Int[] Axes = { Vector3Int.right, Vector3Int.up, new(0, 0, 1) };

        private static readonly Vector3Int[] Corners =
        {
            new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0),
            new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)
        };

        private static readonly (int A, int B)[] CellEdges =
        {
            (0, 1), (1, 2), (2, 3), (3, 0),
            (4, 5), (5, 6), (6, 7), (7, 4),
            (0, 4), (1, 5), (2, 6), (3, 7)
        };

        private readonly float[,,] field = new float[Samples, Samples, Samples];
        private readonly Mesh[,,] meshes = new Mesh[ChunkCount, ChunkCount, ChunkCount];
        private readonly GameObject root = new("Snow volume");
        private readonly Material material;
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector3> normals = new();
        private readonly List<int> triangles = new();
        private readonly float[] density = new float[8];
        private readonly int[] cellVertices = new int[CachedCells * CachedCells * CachedCells];
        private readonly List<Pocket> pockets = GeneratePockets();

        private readonly struct Pocket
        {
            public readonly Vector3 Center;
            public readonly Vector3 HalfAxis;
            public readonly float Radius;

            public Pocket(Vector3 center, Vector3 halfAxis, float radius)
            {
                Center = center;
                HalfAxis = halfAxis;
                Radius = radius;
            }

            public float Extent => HalfAxis.magnitude + Radius;
        }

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
                field[x, y, z] = Mathf.Max(radius - Radius - ripple * 0.19f, SpawnPocketRadius - radius);
            }

            foreach (Pocket pocket in pockets)
                CutSnow(pocket.Center - pocket.HalfAxis, pocket.Center + pocket.HalfAxis, pocket.Radius, out _, out _);

            Rebuild(Vector3Int.zero, Vector3Int.one * (ChunkCount - 1));
        }

        private static List<Pocket> GeneratePockets()
        {
            // Put one pocket within a short dig from the initial view.
            Vector2 offset = Random.insideUnitCircle * 0.65f;
            var result = new List<Pocket>(PocketCount)
            {
                new(new Vector3(offset.x, offset.y, Random.Range(5.8f, 6.2f)),
                    Random.onUnitSphere * 0.4f, Random.Range(1.4f, 1.65f))
            };

            for (int attempt = 0; result.Count < PocketCount && attempt < 160; attempt++)
            {
                float radius = Random.Range(1.25f, 1.85f);
                float halfLength = Random.Range(0.15f, 0.85f);
                float extent = radius + halfLength;
                Vector3 center = Random.insideUnitSphere * (Radius - OuterShell - extent);
                if (center.magnitude < SpawnPocketRadius + PocketSeparation + extent)
                    continue;

                bool overlaps = false;
                foreach (Pocket other in result)
                {
                    if (Vector3.Distance(center, other.Center) < extent + other.Extent + PocketSeparation)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                    result.Add(new Pocket(center, Random.onUnitSphere * halfLength, radius));
            }

            return result;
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

        public bool FindObstruction(Vector3 start, Vector3 direction, float reach, float clearance, out Vector3 hit)
        {
            // A tunnel can open into a pocket before the opening is wide enough for the player.
            const float stride = 0.1f;
            int steps = Mathf.CeilToInt(reach / stride);
            for (int i = 1; i <= steps; i++)
            {
                float distance = Mathf.Min(reach, i * stride);
                hit = start + direction * distance;
                if (Sample(hit) >= clearance)
                    continue;

                float near = (i - 1) * stride;
                for (int refine = 0; refine < 5; refine++)
                {
                    float middle = (near + distance) * 0.5f;
                    if (Sample(start + direction * middle) < clearance)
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
            CutSnow(start, end, radius, out Vector3Int firstChange, out Vector3Int lastChange);
            if (lastChange.x < 0)
                return;

            // A face can use cells on either side of a chunk boundary, including their gradient samples.
            Vector3Int halo = Vector3Int.one * 2;
            Vector3Int firstChunk = Vector3Int.Max(Vector3Int.zero, (firstChange - halo) / ChunkSize);
            Vector3Int lastChunk = Vector3Int.Min(Vector3Int.one * (ChunkCount - 1), (lastChange + halo) / ChunkSize);
            Rebuild(firstChunk, lastChunk);
        }

        private void CutSnow(Vector3 start, Vector3 end, float radius, out Vector3Int firstChange, out Vector3Int lastChange)
        {
            Vector3 padding = Vector3.one * radius;
            Vector3Int min = Vector3Int.Max(Vector3Int.zero,
                Vector3Int.FloorToInt((Vector3.Min(start, end) - padding - Origin) / Step));
            Vector3Int max = Vector3Int.Min(Vector3Int.one * Cells,
                Vector3Int.CeilToInt((Vector3.Max(start, end) + padding - Origin) / Step));
            Vector3 segment = end - start;
            float inverseLengthSquared = 1f / Mathf.Max(segment.sqrMagnitude, 0.0001f);
            firstChange = Vector3Int.one * Cells;
            lastChange = Vector3Int.one * -1;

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
            Array.Clear(cellVertices, 0, cellVertices.Length);
            Vector3Int first = new Vector3Int(chunkX, chunkY, chunkZ) * ChunkSize;
            Vector3Int cacheOrigin = first - Vector3Int.one;

            for (int z = first.z; z < first.z + ChunkSize; z++)
            for (int y = first.y; y < first.y + ChunkSize; y++)
            for (int x = first.x; x < first.x + ChunkSize; x++)
                AddSurfaceFaces(new Vector3Int(x, y, z), cacheOrigin);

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

        private void AddSurfaceFaces(Vector3Int point, Vector3Int cacheOrigin)
        {
            bool solid = At(point) < IsoValue;
            for (int direction = 0; direction < Axes.Length; direction++)
            {
                if ((At(point + Axes[direction]) < IsoValue) == solid)
                    continue;

                // Each crossed lattice edge owns one quad formed by its four incident cells.
                Vector3Int across = Axes[(direction + 1) % Axes.Length];
                Vector3Int along = Axes[(direction + 2) % Axes.Length];
                int a = CellVertex(point, cacheOrigin);
                int b = CellVertex(point - across, cacheOrigin);
                int c = CellVertex(point - across - along, cacheOrigin);
                int d = CellVertex(point - along, cacheOrigin);
                if (!solid)
                    (b, d) = (d, b);

                if ((vertices[a] - vertices[c]).sqrMagnitude <= (vertices[b] - vertices[d]).sqrMagnitude)
                {
                    AddTriangle(a, b, c);
                    AddTriangle(a, c, d);
                }
                else
                {
                    AddTriangle(a, b, d);
                    AddTriangle(b, c, d);
                }
            }
        }

        private int CellVertex(Vector3Int cell, Vector3Int cacheOrigin)
        {
            Vector3Int local = cell - cacheOrigin;
            int cacheIndex = local.x + CachedCells * (local.y + CachedCells * local.z);
            int cached = cellVertices[cacheIndex];
            if (cached != 0)
                return cached - 1;

            for (int i = 0; i < Corners.Length; i++)
                density[i] = At(cell + Corners[i]);

            Vector3 position = Vector3.zero;
            Vector3 normal = Vector3.zero;
            int crossings = 0;
            foreach (var (a, b) in CellEdges)
            {
                if ((density[a] < IsoValue) == (density[b] < IsoValue))
                    continue;

                float t = (density[a] - IsoValue) / (density[a] - density[b]);
                position += Vector3.LerpUnclamped(Corners[a], Corners[b], t);
                normal += Vector3.LerpUnclamped(Gradient(cell + Corners[a]), Gradient(cell + Corners[b]), t);
                crossings++;
            }

            // Averaging crossings rounds the surface with one vertex per cell.
            int index = vertices.Count;
            vertices.Add(Position(cell) + position * (Step / crossings));
            normals.Add(normal.normalized);
            cellVertices[cacheIndex] = index + 1;
            return index;
        }

        private void AddTriangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private Vector3 Gradient(Vector3Int p) => new(
            At(p + Vector3Int.right) - At(p - Vector3Int.right),
            At(p + Vector3Int.up) - At(p - Vector3Int.up),
            At(p + Axes[2]) - At(p - Axes[2]));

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
