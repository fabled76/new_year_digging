using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Snowball
{
    internal sealed class SnowVolume : IDisposable
    {
        private const float Step = 0.4f;
        private const int ChunkSize = 8;
        private const int CachedCells = ChunkSize + 1;
        private const float IsoValue = -0.0001f;
        private const float FieldBand = Step * 4f;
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

        private readonly float[,,] field;
        private readonly float[,,] initialField;
        private readonly Mesh[,,] meshes;
        private readonly MeshCollider[,,] colliders;
        private readonly Collider[] nearby = new Collider[48];
        private readonly RaycastHit[] solidHits = new RaycastHit[48];
        private readonly Collider[] ice;
        private readonly Transform geometry;
        private readonly GameObject root;
        private readonly Material material;
        private readonly Vector3 origin;
        private readonly List<Sphere> snowSpheres = new();
        private readonly Vector3Int cells;
        private readonly Vector3Int lastChunk;
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector3> normals = new();
        private readonly List<int> triangles = new();
        private readonly float[] density = new float[8];
        private readonly int[] cellVertices = new int[CachedCells * CachedCells * CachedCells];

        private readonly struct Block
        {
            private readonly Vector3 center;
            private readonly Vector3 halfSize;
            private readonly Quaternion rotationInverse;

            public readonly Bounds Bounds;

            public Block(BoxCollider collider)
            {
                Transform transform = collider.transform;
                center = transform.TransformPoint(collider.center);
                halfSize = Vector3.Scale(collider.size, Abs(transform.lossyScale)) * 0.5f;
                Quaternion rotation = transform.rotation;
                rotationInverse = Quaternion.Inverse(rotation);
                // Use the authored transform even before Unity syncs its physics bounds.
                Vector3 extent = Abs(rotation * (Vector3.right * halfSize.x))
                    + Abs(rotation * (Vector3.up * halfSize.y))
                    + Abs(rotation * (Vector3.forward * halfSize.z));
                Bounds = new Bounds(center, extent * 2f);
            }

            public float Sample(Vector3 position)
            {
                Vector3 local = rotationInverse * (position - center);
                Vector3 offset = Abs(local) - halfSize;
                float outside = Vector3.Max(offset, Vector3.zero).magnitude;
                float inside = Mathf.Min(Mathf.Max(offset.x, Mathf.Max(offset.y, offset.z)), 0f);
                return outside + inside;
            }

            private static Vector3 Abs(Vector3 value) =>
                new(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        private readonly struct Sphere
        {
            private readonly Vector3 center;
            private readonly float radius;

            public Bounds Bounds => new(center, Vector3.one * (radius * 2f));

            public Sphere(SphereCollider collider)
            {
                Transform transform = collider.transform;
                center = transform.TransformPoint(collider.center);
                Vector3 scale = transform.lossyScale;
                radius = collider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            }

            public float Sample(Vector3 position) => Vector3.Distance(position, center) - radius;
        }

        public SnowVolume(Transform geometry, Transform cavities, Material material, Collider[] ice,
            HashSet<Collider> movingCutouts = null)
        {
            this.geometry = geometry;
            this.material = material;
            this.ice = ice;
            root = new GameObject("Carved snow");
            root.SetActive(false);

            var boxes = new List<Block>();
            var hollowBoxes = new List<Block>();
            var solids = snowSpheres;
            var voids = new List<Sphere>();
            Bounds? solidBounds = null;
            foreach (BoxCollider collider in geometry.GetComponentsInChildren<BoxCollider>())
            {
                if (!collider.enabled || movingCutouts?.Contains(collider) == true)
                    continue;

                var shape = new Block(collider);
                if (collider.transform.IsChildOf(cavities))
                {
                    hollowBoxes.Add(shape);
                    continue;
                }
                IncludeSolid(shape.Bounds);
                boxes.Add(shape);
            }

            foreach (SphereCollider collider in geometry.GetComponentsInChildren<SphereCollider>())
            {
                if (!collider.enabled || movingCutouts?.Contains(collider) == true)
                    continue;

                var shape = new Sphere(collider);
                if (collider.transform.IsChildOf(cavities))
                {
                    voids.Add(shape);
                    continue;
                }

                IncludeSolid(shape.Bounds);
                solids.Add(shape);
            }

            // Leave room for the neighboring samples used by the mesher at the edge.
            Bounds bounds = solidBounds ?? new Bounds(geometry.position, Vector3.zero);
            bounds.Expand(Step * 6f);
            origin = bounds.min;
            Vector3Int chunks = Vector3Int.Max(Vector3Int.one,
                Vector3Int.CeilToInt(bounds.size / (Step * ChunkSize)));
            lastChunk = chunks - Vector3Int.one;
            cells = chunks * ChunkSize;
            meshes = new Mesh[chunks.x, chunks.y, chunks.z];
            colliders = new MeshCollider[chunks.x, chunks.y, chunks.z];
            field = new float[cells.x + 1, cells.y + 1, cells.z + 1];
            initialField = new float[cells.x + 1, cells.y + 1, cells.z + 1];

            Bounds[] sphereBands = voids.ConvertAll(cavity => ExpandedBand(cavity.Bounds)).ToArray();
            Bounds[] boxBands = hollowBoxes.ConvertAll(cavity => ExpandedBand(cavity.Bounds)).ToArray();
            for (int z = 0; z <= cells.z; z++)
            for (int y = 0; y <= cells.y; y++)
            for (int x = 0; x <= cells.x; x++)
            {
                Vector3 position = Position(new Vector3Int(x, y, z));
                float distance = FieldBand;
                foreach (Block shape in boxes)
                    distance = Mathf.Min(distance, shape.Sample(position));
                foreach (Sphere shape in solids)
                    distance = Mathf.Min(distance, shape.Sample(position));
                distance = Mathf.Max(distance, -FieldBand);
                for (int i = 0; i < voids.Count; i++)
                    if (sphereBands[i].Contains(position))
                        distance = Mathf.Max(distance, -voids[i].Sample(position));
                for (int i = 0; i < hollowBoxes.Count; i++)
                    if (boxBands[i].Contains(position))
                        distance = Mathf.Max(distance, -hollowBoxes[i].Sample(position));
                initialField[x, y, z] = distance;
            }
            Reset();

            void IncludeSolid(Bounds shape)
            {
                Bounds combined = solidBounds ?? shape;
                combined.Encapsulate(shape);
                solidBounds = combined;
            }
        }

        private static Bounds ExpandedBand(Bounds bounds)
        {
            bounds.Expand(FieldBand * 2f);
            return bounds;
        }

        public void Reset()
        {
            Array.Copy(initialField, field, initialField.Length);
            geometry.gameObject.SetActive(false);
            Rebuild(Vector3Int.zero, lastChunk);
            root.SetActive(true);
        }

        // Follow existing air from the tree, including tunnels dug during this round.
        // A separate lantern pocket and the air outside the ice shell are not exits.
        internal Vector3 FindConnectedExit(Vector3 tree, Vector3 feet)
        {
            Vector3Int seed = Vector3Int.RoundToInt((tree - origin) / Step);
            var open = new Queue<Vector3Int>();
            var visited = new HashSet<Vector3Int>();
            open.Enqueue(seed);
            visited.Add(seed);
            Vector3 best = tree - Vector3.up * .8f;
            float distance = float.PositiveInfinity;
            while (open.Count != 0)
            {
                Vector3Int cell = open.Dequeue();
                Vector3 point = Position(cell);
                Vector3 floor = point - Vector3.up * Step;
                float score = (floor - feet).sqrMagnitude;
                if (score < distance && At(cell) >= .31f && Sample(point + Vector3.up * .8f) >= .31f &&
                    Sample(floor) < .24f && !Blocked(point, .29f) && !Blocked(point + Vector3.up * .8f, .29f))
                {
                    best = floor;
                    distance = score;
                }

                foreach (Vector3Int axis in Axes)
                {
                    Visit(cell + axis);
                    Visit(cell - axis);
                }
            }
            return best;

            void Visit(Vector3Int cell)
            {
                if (cell.x <= 0 || cell.y <= 0 || cell.z <= 0 ||
                    cell.x >= cells.x || cell.y >= cells.y || cell.z >= cells.z ||
                    At(cell) < .19f || !visited.Add(cell))
                    return;
                Vector3 p = Position(cell);
                if (snowSpheres.Count == 1 && snowSpheres[0].Sample(p) > -.25f)
                    return;
                if (!Blocked(p, .16f))
                    open.Enqueue(cell);
            }

            bool Blocked(Vector3 p, float radius)
            {
                int count = Physics.OverlapSphereNonAlloc(p, radius, nearby, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!OwnsCollider(nearby[i]) && nearby[i] is not CharacterController &&
                        nearby[i].attachedRigidbody == null)
                        return true;
                return false;
            }
        }

        internal bool InsideGlobe(Vector3 point, float margin) =>
            snowSpheres.Count != 1 || snowSpheres[0].Sample(point) <= -margin;

        internal bool WasDug(Vector3 point)
        {
            Vector3Int cell = Vector3Int.RoundToInt((point - origin) / Step);
            return cell.x >= 0 && cell.y >= 0 && cell.z >= 0 &&
                cell.x <= cells.x && cell.y <= cells.y && cell.z <= cells.z &&
                initialField[cell.x, cell.y, cell.z] < 0f && At(cell) > 0f;
        }

        public float Sample(Vector3 p)
        {
            Vector3 grid = (p - origin) / Step;
            Vector3Int cell = Vector3Int.FloorToInt(grid);
            if (cell.x < 0 || cell.y < 0 || cell.z < 0 ||
                cell.x >= cells.x || cell.y >= cells.y || cell.z >= cells.z)
                return Step * 4f;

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

        public bool FindDiggableObstruction(Vector3 start, Vector3 direction, float reach, float clearance, out Vector3 hit)
        {
            float iceDistance = IceDistance(start, direction, reach);
            // Clearance can detect snow beside the ray. Before ice, require solid snow on the ray as well.
            if (iceDistance < reach && !FindObstruction(start, direction, iceDistance, 0f, out _))
            {
                hit = default;
                return false;
            }

            return FindObstruction(start, direction, iceDistance, clearance, out hit);
        }

        internal bool FindPlayerDig(Ray ray, float reach, float clearance, Transform owner, out Vector3 hit)
        {
            if (RaycastSolid(ray.origin, ray.direction, reach, owner, out RaycastHit obstacle))
            {
                reach = obstacle.distance;
                // A margin beside the ray must not select snow hidden by the object.
                if (!FindObstruction(ray.origin, ray.direction, reach, 0f, out _))
                {
                    hit = default;
                    return false;
                }
            }
            return FindDiggableObstruction(ray.origin, ray.direction, reach, clearance, out hit);
        }

        internal bool RaycastSolid(Vector3 origin, Vector3 direction, float reach, Transform owner, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            int count = Physics.RaycastNonAlloc(origin, direction, solidHits, reach, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = solidHits[i];
                if (OwnsCollider(hit.collider) || (owner != null && hit.transform.IsChildOf(owner)) ||
                    (found && hit.distance >= nearest.distance))
                    continue;
                nearest = hit;
                found = true;
            }
            return found;
        }

        public bool HitsIce(Vector3 start, Vector3 direction, float reach) => IceDistance(start, direction, reach) < reach;

        internal bool OwnsCollider(Collider collider) => collider.transform.parent == root.transform;

        public bool MovesIntoIce(Vector3 position, Vector3 next, float radius)
        {
            foreach (Collider surface in ice)
            {
                if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy ||
                    surface is MeshCollider { convex: false })
                    continue;

                float nextDistance = (surface.ClosestPoint(next) - next).sqrMagnitude;
                if (nextDistance < radius * radius && nextDistance < (surface.ClosestPoint(position) - position).sqrMagnitude)
                    return true;
            }
            return false;
        }

        private float IceDistance(Vector3 start, Vector3 direction, float reach)
        {
            var ray = new Ray(start, direction);
            foreach (Collider surface in ice)
            {
                if (surface != null && surface.enabled && surface.gameObject.activeInHierarchy
                    && surface.Raycast(ray, out RaycastHit hit, reach))
                    reach = Mathf.Min(reach, hit.distance);
            }
            return reach;
        }

        public void Carve(Vector3 start, Vector3 end, float radius) =>
            ApplyCarve(start, end, radius, null, null);

        internal void CarveTreePassage(Vector3 start, Vector3 end, Quaternion rotation)
        {
            // Sweep the lower branches and the narrower crown together.
            Vector3 branches = rotation * new Vector3(0f, .9f, -.4f);
            Vector3 crown = rotation * new Vector3(0f, 2.08f, -.24f);
            CutSnow(start + branches, end + branches, 1.36f, null, null, out Vector3Int first, out Vector3Int last);
            CutSnow(start + crown, end + crown, 1.01f, null, null, out Vector3Int crownFirst, out Vector3Int crownLast);
            RebuildCut(Vector3Int.Min(first, crownFirst), Vector3Int.Max(last, crownLast));
        }

        internal void CarveMine(Transform cave)
        {
            // Rounded headroom above the timber deck, with solid snow left beneath it.
            Vector3 Near(float height) => cave.TransformPoint(new Vector3(0f, height, -1.65f));
            Vector3 Far(float height) => cave.TransformPoint(new Vector3(0f, height, 1.65f));

            CutSnow(Near(1.02f), Far(1.02f), 1.21f, null, null, out Vector3Int first, out Vector3Int last);
            CutSnow(Near(1.49f), Far(1.49f), 1.11f, null, null, out Vector3Int capFirst, out Vector3Int capLast);
            RebuildCut(Vector3Int.Min(first, capFirst), Vector3Int.Max(last, capLast));
        }

        internal void CarveLocation(Collider[] cutouts)
        {
            Vector3Int first = cells;
            Vector3Int last = Vector3Int.one * -1;
            foreach (Collider cutout in cutouts)
            {
                if (cutout is BoxCollider box)
                {
                    var shape = new Block(box);
                    Cut(shape.Bounds, shape.Sample);
                }
                else if (cutout is SphereCollider sphere)
                {
                    var shape = new Sphere(sphere);
                    Cut(shape.Bounds, shape.Sample);
                }
            }
            RebuildCut(first, last);

            void Cut(Bounds bounds, Func<Vector3, float> sample)
            {
                bounds = ExpandedBand(bounds);
                Vector3Int min = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((bounds.min - origin) / Step));
                Vector3Int max = Vector3Int.Min(cells, Vector3Int.CeilToInt((bounds.max - origin) / Step));
                for (int z = min.z; z <= max.z; z++)
                for (int y = min.y; y <= max.y; y++)
                for (int x = min.x; x <= max.x; x++)
                {
                    Vector3Int cell = new(x, y, z);
                    float clearance = -sample(Position(cell));
                    if (clearance <= field[x, y, z])
                        continue;
                    field[x, y, z] = clearance;
                    first = Vector3Int.Min(first, cell);
                    last = Vector3Int.Max(last, cell);
                }
            }
        }

        internal void CarveNutcrackerPassage(Vector3 start, Vector3 mid, Vector3 end)
        {
            Vector3Int first = cells;
            Vector3Int last = Vector3Int.one * -1;
            Sweep(start, mid);
            Sweep(mid, end);
            RebuildCut(first, last);

            void Sweep(Vector3 from, Vector3 to)
            {
                Cut(Vector3.up * .64f, .61f);
                Cut(Vector3.up * 1.27f, .64f);

                void Cut(Vector3 offset, float radius)
                {
                    CutSnow(from + offset, to + offset, radius, null, null, out Vector3Int low, out Vector3Int high);
                    first = Vector3Int.Min(first, low);
                    last = Vector3Int.Max(last, high);
                }
            }
        }

        internal void CarveFromView(Vector3 start, Vector3 end, float radius, Vector3 view, Transform owner) =>
            ApplyCarve(start, end, radius, view, owner);

        private void ApplyCarve(Vector3 start, Vector3 end, float radius, Vector3? view, Transform owner)
        {
            CutSnow(start, end, radius, view, owner, out Vector3Int firstChange, out Vector3Int lastChange);
            if (!RebuildCut(firstChange, lastChange))
                return;

            int count = Physics.OverlapCapsuleNonAlloc(start, end, radius + .5f, nearby,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = nearby[i].attachedRigidbody;
                if (body != null && !body.isKinematic)
                    body.WakeUp();
            }
        }

        private bool RebuildCut(Vector3Int first, Vector3Int last)
        {
            if (last.x < 0) return false;
            // Include the gradient samples used by the neighboring chunk.
            Vector3Int halo = Vector3Int.one * 2;
            Vector3Int firstChunk = Vector3Int.Max(Vector3Int.zero, (first - halo) / ChunkSize);
            Vector3Int endChunk = Vector3Int.Min(lastChunk, (last + halo) / ChunkSize);
            Rebuild(firstChunk, endChunk);
            return true;
        }

        private void CutSnow(Vector3 start, Vector3 end, float radius, Vector3? view, Transform owner,
            out Vector3Int firstChange, out Vector3Int lastChange)
        {
            Vector3 padding = Vector3.one * radius;
            Vector3Int min = Vector3Int.Max(Vector3Int.zero,
                Vector3Int.FloorToInt((Vector3.Min(start, end) - padding - origin) / Step));
            Vector3Int max = Vector3Int.Min(cells,
                Vector3Int.CeilToInt((Vector3.Max(start, end) + padding - origin) / Step));
            Vector3 segment = end - start;
            float inverseLengthSquared = 1f / Mathf.Max(segment.sqrMagnitude, 0.0001f);
            firstChange = cells;
            lastChange = Vector3Int.one * -1;

            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                Vector3Int index = new(x, y, z);
                Vector3 point = Position(index);
                Vector3 offset = point - start;
                float along = Mathf.Clamp01(Vector3.Dot(offset, segment) * inverseLengthSquared);
                float clearance = radius - (offset - segment * along).magnitude;
                if (clearance < -Step || clearance <= field[x, y, z])
                    continue;

                if (view.HasValue)
                {
                    Vector3 ray = point - view.Value;
                    float distance = ray.magnitude;
                    if (distance > .01f && RaycastSolid(view.Value, ray / distance, distance, owner, out _))
                        continue;
                }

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
            MeshCollider collider = colliders[chunkX, chunkY, chunkZ];
            if (mesh != null)
            {
                collider.sharedMesh = null;
                mesh.Clear();
            }
            else if (triangles.Count != 0)
            {
                var part = new GameObject($"Snow {chunkX},{chunkY},{chunkZ}");
                part.transform.SetParent(root.transform, false);
                mesh = new Mesh { name = part.name, indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                // Unity automatically adopts an existing MeshFilter mesh when a collider is added.
                collider = part.AddComponent<MeshCollider>();
                collider.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = material;
                meshes[chunkX, chunkY, chunkZ] = mesh;
                colliders[chunkX, chunkY, chunkZ] = collider;
            }

            if (triangles.Count == 0)
                return;

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            collider.sharedMesh = mesh;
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
        private Vector3 Position(Vector3Int p) => origin + (Vector3)p * Step;

        public void Dispose()
        {
            foreach (Mesh mesh in meshes)
                if (mesh != null)
                    UnityEngine.Object.Destroy(mesh);

            if (geometry != null)
                geometry.gameObject.SetActive(true);
            UnityEngine.Object.Destroy(root);
        }
    }
}
