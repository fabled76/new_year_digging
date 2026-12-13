using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed partial class SnowVolume
    {
        private const float CaveAirClearance = .22f;

        internal int CollapseApproaches(Vector3 hub, Vector3 playerCenter, IReadOnlyList<Vector3> protectedPoints)
        {
            Vector3Int seed = ToCell(hub);
            if (!IsCaveAir(seed))
                return 0;

            var connected = Flood(seed, null);
            Vector3Int? playerCell = ClosestConnectedCell(connected, playerCenter);
            var approaches = new List<Vector3>();
            var candidates = new List<Vector3>();
            foreach (Vector3Int cell in connected)
            {
                Vector3 point = Position(cell);
                Vector3 flat = Vector3.ProjectOnPlane(point - hub, Vector3.up);
                float radiusSquared = flat.sqrMagnitude;
                bool hasHeadroom = Sample(point + Vector3.up * .45f) >= .18f;
                if (radiusSquared >= 9.5f * 9.5f && hasHeadroom)
                    approaches.Add(point);
                if (radiusSquared < 4.6f * 4.6f || radiusSquared > 9.4f * 9.4f ||
                    !WasDug(point) || !hasHeadroom || Sample(point - Vector3.up * .65f) > .10f ||
                    HasFixedObstacle(point, .95f))
                    continue;

                Vector3 heading = flat.normalized;
                Vector3 side = Vector3.Cross(Vector3.up, heading);
                // Skip rooms, dead ends and places where the radial direction crosses a wall.
                if (Sample(point - heading * .62f) < .20f || Sample(point + heading * .62f) < .20f ||
                    (Sample(point + side * .92f) > .20f && Sample(point - side * .92f) > .20f))
                    continue;
                bool clear = true;
                foreach (Vector3 protectedPoint in protectedPoints)
                    if ((point - protectedPoint).sqrMagnitude < 2.40f * 2.40f)
                    {
                        clear = false;
                        break;
                    }
                if (clear)
                    candidates.Add(point);
            }

            if (approaches.Count == 0)
                return 0;

            int caveInCount = Random.Range(1, 3);
            var placed = new List<Vector3>(caveInCount);
            for (int i = 0, attempts = 0; i < candidates.Count && placed.Count < caveInCount && attempts < 10; i++)
            {
                int next = Random.Range(i, candidates.Count);
                (candidates[i], candidates[next]) = (candidates[next], candidates[i]);
                Vector3 point = candidates[i];
                Vector3 outward = Vector3.ProjectOnPlane(point - hub, Vector3.up).normalized;
                if (placed.Exists(existing => (existing - point).sqrMagnitude < 3.6f * 3.6f))
                    continue;

                attempts++;
                if (TryPile(point, outward, out List<(Vector3Int Cell, float Density, SnowSurface Surface)> changes))
                {
                    var remainingAir = Flood(seed, connected);
                    bool keptApproach = approaches.Exists(approach => remainingAir.Contains(ToCell(approach)));
                    if (keptApproach && (!playerCell.HasValue || remainingAir.Contains(playerCell.Value)))
                    {
                        Vector3Int first = cells;
                        Vector3Int last = Vector3Int.one * -1;
                        foreach (var (cell, _, _) in changes)
                        {
                            first = Vector3Int.Min(first, cell);
                            last = Vector3Int.Max(last, cell);
                            if (frostOrder != null)
                                lateSnow.Add(Vector3Int.Min(lastChunk, cell / ChunkSize));
                        }
                        RebuildCut(first, last);
                        placed.Add(point);
                    }
                    else
                        foreach (var (cell, density, surface) in changes)
                        {
                            field[cell.x, cell.y, cell.z] = density;
                            surfaces[cell.x, cell.y, cell.z] = surface;
                        }
                }
            }
            return placed.Count;
        }

        private HashSet<Vector3Int> Flood(Vector3Int seed, HashSet<Vector3Int> connectedBefore)
        {
            var open = new Queue<Vector3Int>();
            var connected = new HashSet<Vector3Int> { seed };
            open.Enqueue(seed);
            while (open.Count != 0)
            {
                Vector3Int cell = open.Dequeue();
                foreach (Vector3Int axis in Axes)
                {
                    Visit(cell + axis);
                    Visit(cell - axis);
                }
            }
            return connected;

            void Visit(Vector3Int cell)
            {
                if (connected.Contains(cell))
                    return;
                bool clear = connectedBefore == null ? IsCaveAir(cell) :
                    connectedBefore.Contains(cell) && At(cell) >= CaveAirClearance;
                if (clear && connected.Add(cell))
                    open.Enqueue(cell);
            }
        }

        private Vector3Int ToCell(Vector3 point) => Vector3Int.RoundToInt((point - origin) / Step);

        private Vector3Int? ClosestConnectedCell(HashSet<Vector3Int> connected, Vector3 point)
        {
            Vector3Int nearest = ToCell(point);
            if (connected.Contains(nearest))
                return nearest;
            Vector3Int? result = null;
            float best = .65f * .65f;
            for (int z = -1; z <= 1; z++)
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                var cell = nearest + new Vector3Int(x, y, z);
                float distance = (Position(cell) - point).sqrMagnitude;
                if (distance < best && connected.Contains(cell))
                {
                    best = distance;
                    result = cell;
                }
            }
            return result;
        }

        private bool IsCaveAir(Vector3Int cell)
        {
            if (cell.x <= 0 || cell.y <= 0 || cell.z <= 0 ||
                cell.x >= cells.x || cell.y >= cells.y || cell.z >= cells.z || At(cell) < CaveAirClearance)
                return false;
            Vector3 point = Position(cell);
            return InsideGlobe(point, .35f) && !HasFixedObstacle(point, .16f);
        }

        private bool TryPile(Vector3 point, Vector3 heading,
            out List<(Vector3Int Cell, float Density, SnowSurface Surface)> changes)
        {
            changes = new();
            Vector3 center = point - Vector3.up * .14f;
            Vector3 extent = new(1.50f, 1.12f, 1.50f);
            Vector3Int min = Vector3Int.Max(Vector3Int.zero, ToCell(center - extent));
            Vector3Int max = Vector3Int.Min(cells, ToCell(center + extent));
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            bool filledAir = false;
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                var cell = new Vector3Int(x, y, z);
                float density = At(cell);
                SnowSurface surface = surfaces[x, y, z];
                if (initialField[x, y, z] > .04f || surface >= SnowSurface.Ice)
                    continue;

                Vector3 position = Position(cell);
                Vector3 offset = position - center;
                Vector3 local = new(Vector3.Dot(offset, side) / 1.17f, offset.y / .90f, Vector3.Dot(offset, heading) / .72f);
                float roughness = (Mathf.PerlinNoise(position.x * 2f + position.y, position.z * 2f) - .5f) * .19f;
                float pile = (local.magnitude - 1f) * .72f + roughness;
                if (pile >= density || pile > Step * .65f)
                    continue;

                changes.Add((cell, density, surface));
                field[x, y, z] = pile;
                if (density > 0f && pile < 0f)
                {
                    surfaces[x, y, z] = SnowSurface.Loose;
                    filledAir = true;
                }
            }
            if (filledAir)
                return true;

            foreach (var (cell, density, _) in changes)
                field[cell.x, cell.y, cell.z] = density;
            return false;
        }
    }
}
