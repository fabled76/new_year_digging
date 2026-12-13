using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed partial class SnowVolume
    {
        private List<Vector3Int> frostOrder;
        private int frozenChunks;
        private readonly HashSet<Vector3Int> lateSnow = new();
        private static readonly Vector3 StarterGrid = new(.85f, .38f, .85f);
        private static readonly Vector2Int[] StarterSteps =
        {
            new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)
        };

        internal void FreezeRemainingSnow(float progress)
        {
            if (progress <= 0f)
                return;
            if (frostOrder == null)
            {
                var fronts = new List<(Vector3Int Chunk, float Priority)>();
                Vector3 center = snowSpheres.Count == 1 ? snowSpheres[0].Bounds.center : Position(cells) * .5f + origin * .5f;
                for (int z = 0; z <= lastChunk.z; z++)
                for (int y = 0; y <= lastChunk.y; y++)
                for (int x = 0; x <= lastChunk.x; x++)
                {
                    var chunk = new Vector3Int(x, y, z);
                    Vector3 middle = Position(chunk * ChunkSize) + Vector3.one * (Step * ChunkSize * .5f);
                    if (!InsideGlobe(middle, -Step * ChunkSize))
                        continue;
                    float disturbance = Mathf.PerlinNoise(x * .57f + y, z * .68f) * 4f;
                    fronts.Add((chunk, -Vector3.Distance(middle, center) + disturbance));
                }
                fronts.Sort((a, b) => a.Priority.CompareTo(b.Priority));
                frostOrder = fronts.ConvertAll(front => front.Chunk);
            }

            int limit = Mathf.FloorToInt(Mathf.Clamp01(progress) * frostOrder.Count);
            if (progress < 1f)
                limit = Mathf.Min(limit, frozenChunks + 4);
            while (frozenChunks < limit)
                FreezeChunk(frostOrder[frozenChunks++]);
            if (progress >= 1f)
            {
                foreach (Vector3Int chunk in lateSnow)
                    FreezeChunk(chunk);
                lateSnow.Clear();
            }

            void FreezeChunk(Vector3Int chunk)
            {
                Vector3Int first = chunk * ChunkSize;
                Vector3Int last = Vector3Int.Min(cells, first + Vector3Int.one * ChunkSize);
                bool changed = false;
                for (int z = first.z; z <= last.z; z++)
                for (int y = first.y; y <= last.y; y++)
                for (int x = first.x; x <= last.x; x++)
                    if (field[x, y, z] <= IsoValue && surfaces[x, y, z] < SnowSurface.Ice)
                    {
                        surfaces[x, y, z] = SnowSurface.Ice;
                        changed = true;
                    }
                if (changed && meshes[chunk.x, chunk.y, chunk.z] != null && meshes[chunk.x, chunk.y, chunk.z].vertexCount > 0)
                    BuildChunk(chunk.x, chunk.y, chunk.z);
            }
        }

        internal bool TryStarterPassage(Vector3 start, Vector3 end, List<Vector3> route)
        {
            route.Clear();
            if (StarterLegClear(start, end))
            {
                route.Add(start);
                route.Add(end);
                return true;
            }

            var costs = new Dictionary<Vector3Int, float> { [Vector3Int.zero] = 0f };
            var previous = new Dictionary<Vector3Int, Vector3Int>();
            var checkedPoints = new HashSet<Vector3Int>();
            var ordering = Comparer<(float Estimate, int Order, Vector3Int Cell)>.Create((a, b) =>
                a.Estimate == b.Estimate ? a.Order.CompareTo(b.Order) : a.Estimate.CompareTo(b.Estimate));
            var open = new SortedSet<(float Estimate, int Order, Vector3Int Cell)>(ordering)
            {
                (Vector3.Distance(start, end), 0, Vector3Int.zero)
            };
            int order = 0;
            Vector3 Point(Vector3Int index) => start + Vector3.Scale((Vector3)index, StarterGrid);
            float range = Vector3.Distance(start, end) + 10f;
            while (open.Count != 0 && checkedPoints.Count < 3200)
            {
                var current = open.Min;
                open.Remove(current);
                Vector3Int cell = current.Cell;
                if (!checkedPoints.Add(cell))
                    continue;
                Vector3 point = Point(cell);
                if (Vector3.Distance(point, end) < 1.7f && StarterLegClear(point, end))
                {
                    route.Add(end);
                    route.Add(point);
                    while (previous.TryGetValue(cell, out Vector3Int parent))
                    {
                        route.Add(Point(parent));
                        cell = parent;
                    }
                    route.Reverse();
                    for (int i = 0; i + 2 < route.Count;)
                    {
                        if (Vector3.Distance(route[i], route[i + 2]) < 4.5f && StarterLegClear(route[i], route[i + 2]))
                            route.RemoveAt(i + 1);
                        else
                            i++;
                    }
                    return true;
                }

                foreach (Vector2Int direction in StarterSteps)
                for (int height = -1; height <= 1; height++)
                {
                    var next = cell + new Vector3Int(direction.x, height, direction.y);
                    if (checkedPoints.Contains(next))
                        continue;
                    Vector3 nextPoint = Point(next);
                    float distance = Vector3.Distance(nextPoint, end);
                    float cost = costs[cell] + Vector3.Distance(point, nextPoint);
                    if (distance + cost > range || (costs.TryGetValue(next, out float known) && cost >= known) ||
                        !StarterLegClear(point, nextPoint))
                        continue;
                    costs[next] = cost;
                    previous[next] = cell;
                    open.Add((cost + distance * 1.15f, ++order, next));
                }
            }
            return false;
        }

        private bool StarterLegClear(Vector3 start, Vector3 end)
        {
            Vector3 offset = end - start;
            float flat = Vector3.ProjectOnPlane(offset, Vector3.up).magnitude;
            if (Mathf.Abs(offset.y) > flat * .65f + .12f)
                return false;
            float distance = offset.magnitude;
            int hitCount = Physics.CapsuleCastNonAlloc(start + Vector3.up * .39f, start + Vector3.up * 1.24f,
                .39f, offset.normalized, solidHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = solidHits[i];
                if (!OwnsCollider(hit.collider) && hit.collider is not CharacterController &&
                    hit.rigidbody == null && hit.normal.y < .65f)
                    return false;
            }
            int steps = Mathf.Max(1, Mathf.CeilToInt(offset.magnitude / .55f));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 feet = Vector3.Lerp(start, end, (float)i / steps);
                Vector3 waist = feet + Vector3.up * .62f;
                Vector3 head = feet + Vector3.up * 1.40f;
                if (!InsideGlobe(waist, 1f) || HasFixedObstacle(waist, .38f) || HasFixedObstacle(head, .34f) ||
                    HasFixedObstacle(feet + Vector3.up * .30f, .24f) ||
                    (SurfaceAt(waist) == SnowSurface.Ice && Sample(waist) < .20f) ||
                    (SurfaceAt(head) == SnowSurface.Ice && Sample(head) < .20f))
                    return false;
            }
            return true;
        }

        internal void CarveStarterPassage(IReadOnlyList<Vector3> route)
        {
            Vector3Int first = cells;
            Vector3Int last = Vector3Int.one * -1;
            for (int i = 1; i < route.Count; i++)
            {
                Sweep(.83f, .91f);
                Sweep(1.38f, .84f);

                void Sweep(float height, float radius)
                {
                    Vector3 offset = Vector3.up * height;
                    CutSnow(route[i - 1] + offset, route[i] + offset, radius, null, null, out Vector3Int low, out Vector3Int high);
                    first = Vector3Int.Min(first, low);
                    last = Vector3Int.Max(last, high);
                }
            }
            for (int i = 1; i < route.Count; i++)
                SupportStarterLeg(route[i - 1], route[i], ref first, ref last);
            RebuildCut(first, last);
        }

        private void SupportStarterLeg(Vector3 from, Vector3 to, ref Vector3Int first, ref Vector3Int last)
        {
            // A route may cross an existing pocket at the height of its ceiling. Keep a
            // continuous snow floor at the planned grade so the player cannot fall below it.
            Vector3 flat = Vector3.ProjectOnPlane(to - from, Vector3.up);
            float inverse = 1f / Mathf.Max(.001f, flat.sqrMagnitude);
            var padding = new Vector3(1.04f, 1.15f, 1.04f);
            Vector3Int min = Vector3Int.Max(Vector3Int.zero, ToCell(Vector3.Min(from, to) - padding));
            Vector3Int max = Vector3Int.Min(cells, ToCell(Vector3.Max(from, to) + padding));
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                var cell = new Vector3Int(x, y, z);
                Vector3 point = Position(cell);
                Vector3 offset = Vector3.ProjectOnPlane(point - from, Vector3.up);
                float t = Mathf.Clamp01(Vector3.Dot(offset, flat) * inverse);
                float top = Mathf.Lerp(from.y, to.y, t) - .07f;
                float edge = (offset - flat * t).magnitude - .86f;
                float density = Mathf.Max(edge, Mathf.Max(point.y - top, top - .80f - point.y));
                if (density > Step * .55f || density >= field[x, y, z] || surfaces[x, y, z] == SnowSurface.FoundationIce)
                    continue;

                if (density < 0f && field[x, y, z] > 0f)
                    surfaces[x, y, z] = SnowSurface.Packed;
                field[x, y, z] = density;
                first = Vector3Int.Min(first, cell);
                last = Vector3Int.Max(last, cell);
            }
        }
    }
}
