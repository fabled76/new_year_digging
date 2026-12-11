using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed class NutcrackerPatrol
    {
        private const float Stride = .32f;
        private const float ReturnInterval = 22f;
        private const float ReturnStallLimit = 12f;
        private const float TreeVisitRadius = 2.25f;
        private const int SearchBudget = 32;
        private const int MaxNodes = 2400;
        private const int PatrolDepth = 28;
        private readonly List<(Vector3 feet, int parent, int depth)> nodes = new();
        private readonly HashSet<Vector3Int> visited = new();
        private readonly Queue<Vector3> blockedWaypoints = new();
        private readonly List<Vector3> route = new();
        private readonly List<Vector3> trail = new();
        private readonly Queue<Vector3> recent = new();
        private int cursor, best;
        private float bestScore, pause, untilReturn, returnTime, returnBest, stalled, closest;
        private bool returning, leavingTree;
        private Vector3 origin, home;
        internal bool NeedsTreeApproach { get; private set; }
        internal bool LeavingTree => leavingTree;

        internal void Reset(Vector3 spawn)
        {
            Interrupt();
            trail.Clear();
            recent.Clear();
            blockedWaypoints.Clear();
            home = spawn;
            returning = false;
            leavingTree = false;
            untilReturn = 0f;
        }

        internal void Interrupt()
        {
            nodes.Clear();
            route.Clear();
            pause = stalled = 0f;
            closest = float.PositiveInfinity;
            NeedsTreeApproach = false;
        }

        internal Vector3 Tick(SnowVolume snow, NutcrackerMovement motion, Vector3 feet, Vector3 tree, float delta)
        {
            NeedsTreeApproach = false;
            if (!returning)
            {
                // Remember actual footsteps through tight bends and remove loops.
                if (trail.Count > 0 && Vector3.Distance(feet, trail[^1]) > 1f)
                    trail.Clear();
                if (trail.Count == 0 || Vector3.Distance(feet, trail[^1]) > .36f)
                {
                    int i = 0;
                    while (i < trail.Count && Vector3.Distance(trail[i], feet) > .44f) i++;
                    if (i < trail.Count - 1) trail.RemoveRange(i + 1, trail.Count - i - 1);
                    else if (i == trail.Count) trail.Add(feet);
                }
            }
            float treeDistance = Vector3.Distance(feet, tree);
            if (returning)
            {
                returnTime -= delta;
                if (treeDistance < returnBest - .75f)
                {
                    returnBest = treeDistance;
                    returnTime = ReturnStallLimit;
                }
            }
            else if (!leavingTree)
                untilReturn -= delta;
            if (!returning && untilReturn <= 0f)
            {
                returning = true;
                returnTime = ReturnStallLimit;
                returnBest = treeDistance;
                Interrupt();
                if (trail.Count > 0 && Vector3.Distance(trail[0], tree) < treeDistance)
                    route.AddRange(trail);
                trail.Clear();
            }
            if (returning && ReachedTree(feet, tree))
            {
                Interrupt();
                returning = false;
                leavingTree = true;
                blockedWaypoints.Clear();
                untilReturn = ReturnInterval;
                pause = .35f;
            }
            else if (returning && returnTime <= 0f)
            {
                // Give the movement controller a chance to cross a ledge when walking stalls.
                Interrupt();
                returnTime = ReturnStallLimit;
                NeedsTreeApproach = true;
                return Vector3.zero;
            }
            if (leavingTree && !OutsideHomeTunnel(feet, tree))
                return Vector3.zero;
            leavingTree = false;
            pause -= delta;
            if (pause > 0f)
                return Vector3.zero;

            if (route.Count == 0)
            {
                Search(snow, motion, feet, tree);
                return Vector3.zero;
            }

            Vector3 next = route[^1];
            Vector3 flat = Vector3.ProjectOnPlane(next - feet, Vector3.up);
            float distance = flat.magnitude;
            if (distance < .18f && Mathf.Abs(next.y - feet.y) < .55f)
            {
                route.RemoveAt(route.Count - 1);
                closest = float.PositiveInfinity;
                stalled = 0f;
                if (route.Count == 0)
                {
                    if (!returning)
                    {
                        if (recent.Count == 4) recent.Dequeue();
                        recent.Enqueue(feet);
                    }
                    pause = .8f;
                    return Vector3.zero;
                }
                flat = Vector3.ProjectOnPlane(route[^1] - feet, Vector3.up);
                distance = flat.magnitude;
            }

            if (distance < closest - .04f)
            {
                closest = distance;
                stalled = 0f;
            }
            stalled += delta;
            // A shovel can remove the floor after this route was planned.
            if (stalled > .95f || !motion.HasFooting(snow, route[^1]))
            {
                if (blockedWaypoints.Count == 8) blockedWaypoints.Dequeue();
                blockedWaypoints.Enqueue(route[^1]);
                Interrupt();
                pause = .25f;
                return Vector3.zero;
            }
            return flat.normalized;
        }

        // Spread the walkable-floor search across frames. Height is part of the key
        // so an upper tunnel can cross another one without joining it.
        private void Search(SnowVolume snow, NutcrackerMovement motion, Vector3 feet, Vector3 tree)
        {
            if (nodes.Count == 0)
            {
                origin = feet;
                visited.Clear();
                visited.Add(Vector3Int.zero);
                nodes.Add((feet, -1, 0));
                cursor = best = 0;
                bestScore = returning ? -Vector3.Distance(feet, tree) + .11f : float.NegativeInfinity;
            }
            int limit = cursor + SearchBudget;
            bool found = false;
            while (cursor < nodes.Count && cursor < limit && cursor < MaxNodes)
            {
                var current = nodes[cursor];
                for (int x = -1; x <= 1 && !found; x++)
                for (int z = -1; z <= 1 && !found; z++)
                {
                    if (x == 0 && z == 0) continue;
                    Vector3 probe = current.feet + new Vector3(x, 0, z) * Stride;
                    if (!motion.PatrolStep(snow, current.feet, probe, out Vector3 next) ||
                        WasBlocked(next) ||
                        !visited.Add(Vector3Int.RoundToInt((next - origin) / Stride)))
                        continue;
                    int depth = current.depth + 1;
                    float score = -Vector3.Distance(next, tree);
                    if (!returning)
                    {
                        score = Vector3.Distance(origin, next);
                        // Leave the tree chamber after a visit if a usable tunnel leads out.
                        score += Mathf.Clamp(Vector3.Distance(next, tree) - TreeVisitRadius, 0f, 4f);
                        if (snow.WasDug(next + Vector3.up * .8f)) score += 4f;
                        foreach (Vector3 previous in recent)
                            score -= Mathf.Max(0f, 9f - Vector3.Distance(previous, next));
                    }
                    bool atTree = returning && ReachedTree(next, tree);
                    if (atTree || score > bestScore)
                    {
                        bestScore = score;
                        best = nodes.Count;
                    }
                    nodes.Add((next, cursor, depth));
                    found |= atTree;
                }
                cursor++;
                found |= !returning && current.depth >= PatrolDepth;
                if (found)
                    break;
            }
            if (!found && cursor < nodes.Count && cursor < MaxNodes)
                return;
            for (int i = best; i > 0; i = nodes[i].parent)
                route.Add(nodes[i].feet);
            nodes.Clear();
            if (route.Count == 0)
            {
                if (returning)
                {
                    NeedsTreeApproach = true;
                    blockedWaypoints.Clear();
                    return;
                }
                pause = 1f;
            }
        }

        private static bool ReachedTree(Vector3 feet, Vector3 tree)
        {
            Vector3 offset = feet - tree;
            return Mathf.Abs(offset.y) < 1.35f && offset.x * offset.x + offset.z * offset.z < TreeVisitRadius * TreeVisitRadius;
        }

        private bool WasBlocked(Vector3 point)
        {
            foreach (Vector3 waypoint in blockedWaypoints)
                if ((point - waypoint).sqrMagnitude < .12f)
                    return true;
            return false;
        }

        private float HomeAlignment(Vector3 feet, Vector3 tree)
        {
            Vector3 homeDirection = Vector3.ProjectOnPlane(home - tree, Vector3.up).normalized;
            return Vector3.Dot(Vector3.ProjectOnPlane(feet - tree, Vector3.up).normalized, homeDirection);
        }

        private bool OutsideHomeTunnel(Vector3 feet, Vector3 tree) =>
            Vector3.ProjectOnPlane(feet - tree, Vector3.up).sqrMagnitude > 36f && HomeAlignment(feet, tree) < .67f;
    }
}
