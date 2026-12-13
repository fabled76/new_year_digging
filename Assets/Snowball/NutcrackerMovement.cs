using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed class NutcrackerMovement
    {
        private const float SafeDrop = .41f;
        private const float MaxJumpDown = 1.65f;
        private const float MaxRaisedDrop = 3.45f;
        private const float SnowDescentNormal = .44f;
        private const float GrabHeight = 1.08f;
        private const float RaisedFloorReach = 3.10f;
        private const float TakeoffDelay = .24f;
        private const float GrabDelay = .46f;
        private const float ClimbSpeed = 2.15f;
        private const float BreakRadius = .54f;
        private const float BreakCooldown = .24f;
        private const float BreachReach = 1.16f;
        private const float ShoveReach = .62f;
        private enum Phase { Ground, Takeoff, Jump, Grab, Climb }

        private readonly CharacterController body;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Phase phase;
        private float verticalSpeed;
        private float lastGroundHeight;
        private float jumpCooldown;
        private float snowBreakCooldown;
        private float phaseTime;
        private float launchSpeed;
        private float flightTime;
        private bool grounded;
        private bool grabLedge;
        private Vector3 landing;
        private Vector3 hang;
        private Vector3 ledgeDirection;
        private Collider raisedLedge;
        private Vector3 jumpVelocity;
        private Vector3 footingBeforeFall;
        private Vector3 pushDirection;
        private float pushDelta;
        private Rigidbody pushedBody;
        private Rigidbody shoveTarget;
        private int shoveSide;

        private readonly struct RouteStep
        {
            public readonly Vector2Int Cell;
            public readonly Vector3 Footing;
            public readonly int Parent;
            public readonly int Distance;

            public RouteStep(Vector2Int cell, Vector3 footing, int parent, int distance)
            {
                Cell = cell;
                Footing = footing;
                Parent = parent;
                Distance = distance;
            }
        }

        private static readonly Vector2Int[] RouteNeighbors =
            { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        public NutcrackerMovement(CharacterController body) => this.body = body;

        private Vector3 Feet => body.transform.position;
        public bool IsTraversing => phase != Phase.Ground;
        public Vector3 JumpHeading => phase == Phase.Takeoff || phase == Phase.Jump
            ? grabLedge ? ledgeDirection : jumpVelocity
            : Vector3.zero;
        public bool CanPlan => grounded || body.isGrounded;
        public bool FellIntoPit { get; private set; }
        public bool NeedsEscape { get; private set; }
        public bool ShovingProp => pushedBody != null;
        public Vector3 GrabPoint { get; private set; }
        public string Animation => phase switch
        {
            Phase.Takeoff => "JumpStart",
            Phase.Jump => "Jump",
            Phase.Grab => "LedgeGrab",
            Phase.Climb => "Climb",
            _ => "Idle"
        };
        public float AnimationTime => phase switch
        {
            Phase.Takeoff => TakeoffDelay,
            Phase.Jump => flightTime,
            Phase.Grab => GrabDelay,
            Phase.Climb => (landing.y + .11f - hang.y + Vector3.ProjectOnPlane(landing - hang, Vector3.up).magnitude) / ClimbSpeed,
            _ => 1f
        };
        public bool HoldingEdge => phase == Phase.Grab || (phase == Phase.Climb && phaseTime < .24f);

        public void Reset()
        {
            phase = Phase.Ground;
            verticalSpeed = 0f;
            jumpCooldown = 0f;
            snowBreakCooldown = 0f;
            grounded = false;
            FellIntoPit = false;
            NeedsEscape = false;
            pushedBody = null;
            shoveTarget = null;
            lastGroundHeight = Feet.y;
            footingBeforeFall = Feet;
        }

        public bool HasFooting(SnowVolume snow, Vector3 next)
        {
            return TryFloor(next, .24f, SafeDrop, out _) || TryContinuousSnow(snow, next, out _) ||
                TrySnowAscent(snow, Feet, next, out _);
        }

        // Sample the incline in short sections so a vertical step still needs a jump.
        public bool TrySnowAscent(SnowVolume snow, Vector3 from, Vector3 next, out Vector3 floor)
        {
            floor = default;
            float limit = Mathf.Min(body.slopeLimit, 70f) * Mathf.Deg2Rad;
            float spacing = Vector3.Distance(from, next) / 4f;
            float rise = spacing * Mathf.Tan(limit) + .035f;
            float height = from.y;
            for (int i = 1; i <= 4; i++)
            {
                Vector3 probe = Vector3.Lerp(from, next, i * .25f);
                probe.y = height;
                if (!TrySnowBelow(snow, probe, i == 1 ? .35f : .12f, out height, Mathf.Cos(limit), rise))
                    return false;
            }
            floor = new Vector3(next.x, height, next.z);
            return height > from.y + .05f && WalkClearance(snow, floor + Vector3.up * .12f);
        }

        private bool TryContinuousSnow(SnowVolume snow, Vector3 next, out Vector3 floor)
        {
            Vector3 feet = Feet;
            Vector3 midpoint = Vector3.Lerp(feet, next, .48f);
            Vector3 side = Vector3.Cross(Vector3.up, next - feet).normalized * (body.radius * .68f);
            return Probe(Vector3.zero, out floor) || Probe(side, out floor) || Probe(-side, out floor);

            bool Probe(Vector3 offset, out Vector3 footing)
            {
                footing = default;
                if (!(TryFloorSurface(feet + offset, .24f, SafeDrop, .36f, out RaycastHit near) &&
                    TryFloorSurface(midpoint + offset, .29f, .60f, .36f, out RaycastHit middle) &&
                    TryFloorSurface(next + offset, .26f, .92f, .36f, out RaycastHit far) &&
                    (snow.OwnsCollider(near.collider) || snow.OwnsCollider(middle.collider) || snow.OwnsCollider(far.collider)) &&
                    middle.point.y <= feet.y + .16f && Mathf.Abs(near.point.y - middle.point.y) <= .34f &&
                    Mathf.Abs(middle.point.y - far.point.y) <= .34f))
                    return false;

                footing = far.point;
                return true;
            }
        }

        private bool TrySnowBelow(SnowVolume snow, Vector3 feet, float drop, out float height,
            float normal = SnowDescentNormal, float rise = .11f)
        {
            height = 0f;
            if (!TryFloorSurface(feet, rise, drop, normal, out RaycastHit hit) ||
                !snow.OwnsCollider(hit.collider))
                return false;

            height = hit.point.y;
            return true;
        }

        public bool TryHopOverSnow(SnowVolume snow, Vector3 direction)
        {
            if (IsTraversing || !CanPlan || jumpCooldown > 0f || direction.sqrMagnitude < .01f)
                return false;

            for (int i = 0; i < 2; i++)
            {
                Vector3 ahead = Feet + direction * (.64f + .18f * i);
                if (!TrySnowBelow(snow, ahead, .53f, out float height, .38f, .26f))
                    continue;

                ahead.y = height + .075f;
                if (HasRoom(snow, ahead) && StartJump(ahead, 3.55f, false))
                {
                    landing = ahead;
                    return true;
                }
            }
            return false;
        }

        internal bool TryJumpUpSnow(SnowVolume snow, Vector3 targetFeet)
        {
            if (IsTraversing || !CanPlan || jumpCooldown > 0f)
                return false;

            Vector3 offset = targetFeet - Feet;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            float distance = flat.magnitude;
            if (offset.y < .68f || distance < .52f || distance > 4f)
                return false;

            Vector3 direction = flat / distance;
            float farthest = Mathf.Min(distance, 2.55f);
            for (float reach = farthest; reach >= .78f; reach -= .26f)
            {
                Vector3 probe = Feet + direction * reach + Vector3.up * .55f;
                if (!TryFloorSurface(probe, 1.79f, 0f, .60f, out RaycastHit floor) ||
                    !snow.OwnsCollider(floor.collider) || floor.point.y > targetFeet.y + .28f)
                    continue;

                Vector3 top = floor.point + Vector3.up * .075f;
                if (!HasRoom(snow, top) || !HasContinuousSnowSlope(snow, direction, top))
                    continue;

                float rise = top.y - Feet.y;
                float speed = Mathf.Sqrt(-2f * Physics.gravity.y * (rise + .34f));
                if (StartJump(top, speed, false) || TryClearSnowJump(snow, direction, top, speed))
                {
                    landing = top;
                    return true;
                }
            }
            return false;
        }

        internal bool TryOpenSnowDescent(SnowVolume snow, Vector3 targetFeet, out Vector3 heading)
        {
            heading = Vector3.zero;
            Vector3 feet = Feet;
            Vector3 lateral = Vector3.ProjectOnPlane(targetFeet - feet, Vector3.up);
            float distance = lateral.magnitude;
            float drop = feet.y - targetFeet.y;
            if (!CanPlan || IsTraversing || snowBreakCooldown > 0f || drop < 1.30f ||
                drop > MaxRaisedDrop || distance < 1.65f || distance > 4.60f || drop > distance)
                return false;

            if (!TryFindLowerSnowFooting(snow, targetFeet, out Vector3 end))
                return false;

            Vector3 path = end - feet;
            float length = path.magnitude;
            Vector3 direction = path / length;
            Vector3 low = feet + Vector3.up * .55f;
            Vector3 high = feet + Vector3.up * 1.40f;
            if (snow.HitsIce(low, direction, length) || snow.HitsIce(high, direction, length) ||
                snow.RaycastSolid(low, direction, length - .36f, body.transform, out _) ||
                snow.RaycastSolid(high, direction, length - .36f, body.transform, out _))
                return false;

            bool blocked = false;
            bool continuous = true;
            for (float t = .16f; t <= .84f; t += .12f)
            {
                Vector3 point = Vector3.Lerp(feet, end, t);
                if (!snow.InsideGlobe(point, .85f))
                    return false;
                continuous &= snow.Sample(point - Vector3.up * .25f) <= .10f;
                blocked |= snow.Sample(point + Vector3.up * .8f) < -.10f;
            }

            if (!continuous)
            {
                const float speed = 3.2f;
                if (blocked)
                {
                    float gravity = Physics.gravity.y;
                    float duration = (-speed - Mathf.Sqrt(speed * speed + 2f * gravity * path.y)) / gravity;
                    Vector3 middle = Vector3.Lerp(feet, end, .5f) + Vector3.up * (-.125f * gravity * duration * duration);
                    snow.CarveNutcrackerPassage(feet, middle, end);
                    snowBreakCooldown = 1.1f;
                }
                if (!StartJump(end, speed, false))
                    return false;
                landing = end;
                return true;
            }
            if (!blocked)
                return false;
            snow.CarveNutcrackerPassage(feet, Vector3.Lerp(feet, end, .5f), end);
            snowBreakCooldown = 1.1f;
            heading = Vector3.ProjectOnPlane(path, Vector3.up).normalized;
            return true;
        }

        private bool TryFindLowerSnowFooting(SnowVolume snow, Vector3 target, out Vector3 best)
        {
            best = default;
            float bestDistance = float.PositiveInfinity;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                Vector3 probe = target + new Vector3(x * .36f, 0f, z * .36f);
                if (!TryFloorSurface(probe, .60f, .85f, .40f, out RaycastHit floor) ||
                    !snow.OwnsCollider(floor.collider))
                    continue;

                Vector3 end = floor.point + Vector3.up * .06f;
                float drop = Feet.y - end.y;
                float distance = Vector3.ProjectOnPlane(end - Feet, Vector3.up).magnitude;
                float score = (end - target).sqrMagnitude + distance * .06f;
                if (drop >= .85f && drop <= MaxRaisedDrop && distance <= 4.65f &&
                    score < bestDistance && HasRoom(snow, end))
                {
                    best = end;
                    bestDistance = score;
                }
            }
            return !float.IsPositiveInfinity(bestDistance);
        }

        private bool TryClearSnowJump(SnowVolume snow, Vector3 direction, Vector3 top, float speed)
        {
            if (snowBreakCooldown > 0f)
                return false;

            Vector3 start = Feet;
            Vector3 foot = start + Vector3.up * .65f;
            float distance = Vector3.ProjectOnPlane(top - start, Vector3.up).magnitude;
            if (WalkBlockedBySolid(snow, direction, distance, out _) ||
                snow.MovesIntoIce(foot, top + Vector3.up * .65f, body.radius))
                return false;

            float gravity = Physics.gravity.y;
            float duration = (-speed - Mathf.Sqrt(speed * speed + 2f * gravity * (top.y - start.y))) / gravity;
            Vector3 apex = Vector3.Lerp(start, top, .5f);
            apex.y = start.y + speed * duration * .5f + .125f * gravity * duration * duration;
            snow.CarveNutcrackerPassage(start, apex, top);
            snowBreakCooldown = BreakCooldown;
            return StartJump(top, speed, false);
        }

        private bool HasContinuousSnowSlope(SnowVolume snow, Vector3 direction, Vector3 top)
        {
            Vector3 start = Feet;
            if (!TrySnowBelow(snow, start, .49f, out float height, .29f))
                return false;

            float distance = Vector3.ProjectOnPlane(top - start, Vector3.up).magnitude;
            int samples = Mathf.CeilToInt(distance / .16f);
            float rise = .16f + distance / samples * 4f;
            // Confirm an existing snow passage and continuous footing before clearing the arc.
            for (int i = 1; i <= samples; i++)
            {
                Vector3 point = start + direction * (distance * i / samples);
                point.y = height;
                if (!TrySnowBelow(snow, point, .22f, out height, .17f, rise))
                    return false;
                Vector3 chest = new(point.x, height + .79f, point.z);
                if (snow.Sample(chest) < .02f || !snow.InsideGlobe(chest + Vector3.up * .74f, .35f))
                    return false;
            }

            return true;
        }

        public bool WalkBlockedBySolid(SnowVolume snow, Vector3 direction, float distance, out Vector3 wallNormal)
        {
            float radius = body.radius - .045f;
            int count = Physics.CapsuleCastNonAlloc(Feet + Vector3.up * (radius + .18f),
                Feet + Vector3.up * (body.height - radius), radius, direction, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            wallNormal = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.normal.y >= .60f || hit.distance >= nearest ||
                    !IsTerrain(hit.collider) || snow.OwnsCollider(hit.collider))
                    continue;

                nearest = hit.distance;
                wallNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        public bool WalkClearance(SnowVolume snow, Vector3 feet) =>
            snow.Sample(feet + Vector3.up * .32f) >= .15f &&
            snow.Sample(feet + Vector3.up * .83f) >= .23f &&
            snow.Sample(feet + Vector3.up * (body.height - .32f)) >= .23f;

        public bool CanBreakThinSnow(SnowVolume snow, Vector3 direction)
        {
            if (direction.sqrMagnitude < .01f)
                return false;

            var chest = Feet + Vector3.up * .83f;
            var head = Feet + Vector3.up * (body.height - .30f);
            return !snow.HitsIce(chest, direction, BreachReach) &&
                !snow.HitsIce(head, direction, BreachReach) &&
                OpeningBeyond(snow, chest, direction, .02f) && OpeningBeyond(snow, head, direction, -.29f);
        }

        private static bool OpeningBeyond(SnowVolume snow, Vector3 start, Vector3 direction, float clearance)
        {
            // Authorize a small breach only when a second pocket is already present.
            Vector3 far = start + direction * BreachReach;
            return snow.Sample(far) > clearance &&
                snow.Sample(far - direction * .15f) > clearance;
        }

        public bool MakeWalkingRoom(SnowVolume snow, Vector3 direction)
        {
            if (snowBreakCooldown > 0f || !CanBreakThinSnow(snow, direction))
                return false;

            BreakSnow(snow, Feet + direction * .42f, Feet.y);
            return true;
        }

        private void BreakSnow(SnowVolume snow, Vector3 feet, float protectedFloor)
        {
            // Keep the bottom of the cut above the footing or the ledge being gripped.
            float lower = Mathf.Max(feet.y, protectedFloor) + BreakRadius + .025f;
            float upper = Mathf.Max(lower, feet.y + body.height - .24f);
            snow.CarveNutcracker(new Vector3(feet.x, lower, feet.z),
                new Vector3(feet.x, upper, feet.z), BreakRadius);
            snowBreakCooldown = BreakCooldown;
        }

        private bool ClearClimbSpace(SnowVolume snow, Vector3 from, Vector3 to, float ledgeHeight)
        {
            if (HasRoom(snow, to) && ClearSegment(from, to))
                return true;
            if (snowBreakCooldown > 0f ||
                snow.Sample(to + Vector3.up * .82f) < .02f ||
                snow.Sample(to + Vector3.up * (body.height - .30f)) < -.21f ||
                snow.HitsIce(to + Vector3.up * .55f, Vector3.up, body.height))
                return false;

            BreakSnow(snow, to, ledgeHeight);
            return HasRoom(snow, to) && ClearSegment(from, to);
        }

        public Vector3 EscapeDirection(Vector3 fallback)
        {
            Vector3 direction = footingBeforeFall - Feet;
            direction.y = 0f;
            return direction.sqrMagnitude > .025f ? direction.normalized : fallback;
        }

        internal bool PatrolStep(SnowVolume snow, Vector3 from, Vector3 probe, out Vector3 next)
        {
            next = default;
            if (!TryFloorSurface(probe, .44f, .52f, .46f, out RaycastHit floor))
                return false;
            next = floor.point + Vector3.up * .05f;
            return WalkClearance(snow, next) &&
                ClearSegment(from + Vector3.up * .08f, next + Vector3.up * .08f);
        }

        public bool FindWalkingRoute(SnowVolume snow, Vector3 target, List<Vector3> route)
        {
            const float stride = .50f;
            route.Clear();
            if (!CanPlan)
                return false;

            Vector3 start = Feet;
            Vector3 forward = Vector3.ProjectOnPlane(target - start, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f)
                forward = body.transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            var nodes = new List<RouteStep>(120) { new(Vector2Int.zero, start, -1, 0) };
            var visited = new HashSet<Vector2Int> { Vector2Int.zero };
            int best = 0;
            float bestScore = Vector3.Distance(start, target) - .30f;
            for (int cursor = 0; cursor < nodes.Count && cursor < 120; cursor++)
            {
                RouteStep current = nodes[cursor];
                foreach (Vector2Int neighbor in RouteNeighbors)
                {
                    Vector2Int cell = current.Cell + neighbor;
                    if (Mathf.Abs(cell.x) > 8 || Mathf.Abs(cell.y) > 8 || visited.Contains(cell))
                        continue;

                    Vector3 horizontal = (right * neighbor.x + forward * neighbor.y) * stride;
                    Vector3 probe = current.Footing + horizontal;
                    Vector3 next;
                    if (TrySnowAscent(snow, current.Footing, probe, out Vector3 slope))
                        next = slope + Vector3.up * .14f;
                    else if (TryFloorSurface(probe, .33f, .43f, .53f, out RaycastHit mark))
                        next = mark.point + Vector3.up * .05f;
                    else
                        continue;
                    if (!WalkClearance(snow, next) ||
                        !ClearSegment(current.Footing + Vector3.up * .14f, next + Vector3.up * .14f))
                        continue;

                    visited.Add(cell);
                    int steps = current.Distance + 1;
                    float score = Vector3.Distance(next, target) + steps * .085f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = nodes.Count;
                    }
                    nodes.Add(new RouteStep(cell, next, cursor, steps));
                }
            }

            for (int index = best; nodes[index].Parent >= 0; index = nodes[index].Parent)
                route.Add(nodes[index].Footing);
            route.Reverse();
            return route.Count > 0;
        }

        public bool TryReachRaisedFloor(SnowVolume snow, Vector3 targetFeet, out Vector3 approach)
        {
            approach = Vector3.zero;
            if (targetFeet.y - Feet.y < .86f || targetFeet.y - Feet.y > RaisedFloorReach + .60f ||
                !TryFloorSurface(targetFeet, .18f, .32f, .60f, out RaycastHit target) ||
                target.collider.attachedRigidbody != null)
                return false;

            bool snowLedge = snow.OwnsCollider(target.collider);
            Vector3 outward = Vector3.ProjectOnPlane(Feet - target.point, Vector3.up).normalized;
            if (outward.sqrMagnitude < .01f)
                outward = -body.transform.forward;

            float best = float.PositiveInfinity;
            for (int i = 0; i < 5; i++)
            {
                Vector3 side = SearchDirection(outward, i);
                RaycastHit edge, top = default;
                bool found = snowLedge
                    ? TryFindSnowLedge(snow, target, side, out edge, out top)
                    : TryFindSurfaceEdge(target, side, out edge) &&
                      ProbeRaisedFloor(target.collider, edge.point - side * .36f, out top);
                if (!found)
                    continue;

                Vector3 outside = edge.point + side * (body.radius + .30f);
                Vector3 towardOutside = Vector3.ProjectOnPlane(outside - Feet, Vector3.up);
                outside.y = Feet.y;
                if (!TryFloorSurface(outside, .32f, .80f, .36f, out RaycastHit footing) ||
                    edge.point.y - footing.point.y > RaisedFloorReach ||
                    !HasRoom(snow, footing.point + Vector3.up * .05f) ||
                    !ClearSegment(footing.point + Vector3.up * .055f, new Vector3(outside.x, top.point.y + .16f, outside.z), true))
                    continue;

                float distance = towardOutside.sqrMagnitude;
                if (distance < .063f && CanPlan && jumpCooldown <= 0f)
                {
                    if (TryGrabRaisedLedge(snow, edge, top.point, outside, -side))
                        return true;
                    continue;
                }

                if (distance < best)
                {
                    best = distance;
                    approach = towardOutside;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        private bool TryFindSnowLedge(SnowVolume snow, RaycastHit start, Vector3 outward,
            out RaycastHit edge, out RaycastHit top)
        {
            edge = start;
            top = default;
            for (int step = 1; step <= 20; step++)
            {
                Vector3 probe = edge.point + outward * .12f;
                if (TryFloorSurface(probe, .23f, .29f, .53f, out RaycastHit next) && snow.OwnsCollider(next.collider))
                {
                    edge = next;
                    continue;
                }

                return edge.point.y - Feet.y > .55f &&
                    TryFloorSurface(edge.point - outward * .35f, .34f, .44f, .55f, out top) && snow.OwnsCollider(top.collider);
            }
            return false;
        }

        public bool TryFollowDrop(SnowVolume snow, Vector3 targetFeet, out Vector3 approach)
        {
            approach = Vector3.zero;
            if (Feet.y - targetFeet.y < 1.15f ||
                !TryFloorSurface(Feet, .19f, .43f, .60f, out RaycastHit support) ||
                snow.OwnsCollider(support.collider) || support.collider.attachedRigidbody != null)
                return false;

            Vector3 outward = Vector3.ProjectOnPlane(targetFeet - Feet, Vector3.up).normalized;
            if (outward.sqrMagnitude < .01f)
                outward = body.transform.forward;

            float best = float.PositiveInfinity;
            for (int i = 0; i < 7; i++)
            {
                Vector3 side = SearchDirection(outward, i);
                if (!TryFindSurfaceEdge(support, side, out RaycastHit edge) ||
                    !ProbeRaisedFloor(support.collider, edge.point - side * .48f, out RaycastHit takeoff))
                    continue;

                Vector3 walk = Vector3.ProjectOnPlane(takeoff.point - Feet, Vector3.up);
                if (!HasRoom(snow, takeoff.point + Vector3.up * .05f))
                    continue;

                for (int length = 0; length < 4; length++)
                {
                    Vector3 probe = edge.point + side * (.62f + .29f * length);
                    if (!TryFloor(probe, .25f, MaxRaisedDrop, out Vector3 floor) || floor.y < targetFeet.y - .60f ||
                        edge.point.y - floor.y < .65f || takeoff.point.y - floor.y > MaxRaisedDrop ||
                        !TryFloor(floor + side * .20f, .22f, .29f, out _) || !HasRoom(snow, floor + Vector3.up * .055f))
                        continue;

                    float walkDistance = walk.sqrMagnitude;
                    if (walkDistance < .0625f && CanPlan && jumpCooldown <= 0f)
                    {
                        Vector3 destination = floor + Vector3.up * .055f;
                        if (Feet.y - floor.y > MaxRaisedDrop ||
                            (!StartJump(destination, 3.10f, false) && !StartJump(destination, 1.30f, false)))
                            continue;

                        landing = destination;
                        return true;
                    }

                    float score = walkDistance + .30f * (targetFeet - floor).sqrMagnitude;
                    if (score < best)
                    {
                        best = score;
                        approach = walk;
                    }
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        private static Vector3 SearchDirection(Vector3 outward, int index)
        {
            int turn = (index + 1) / 2 * (index % 2 == 0 ? -1 : 1);
            return Quaternion.Euler(0f, turn * 45f, 0f) * outward;
        }

        private static bool TryFindSurfaceEdge(RaycastHit support, Vector3 outward, out RaycastHit edge)
        {
            edge = support;
            for (int step = 1; step <= 20; step++)
            {
                if (ProbeRaisedFloor(support.collider, support.point + outward * (.12f * step), out RaycastHit next))
                {
                    edge = next;
                    continue;
                }

                for (float refinement = .06f; refinement >= .015f; refinement *= .5f)
                    if (ProbeRaisedFloor(support.collider, edge.point + outward * refinement, out RaycastHit closer))
                        edge = closer;
                return true;
            }
            return false;
        }

        private static bool ProbeRaisedFloor(Collider surface, Vector3 point, out RaycastHit top) =>
            surface.Raycast(new Ray(point + Vector3.up * 1.35f, Vector3.down), out top, 2.7f) && top.normal.y >= .60f;

        private bool TryGrabRaisedLedge(SnowVolume snow, RaycastHit edge, Vector3 top, Vector3 outside, Vector3 direction)
        {
            float hangHeight = Mathf.Max(Feet.y + .04f, edge.point.y - GrabHeight);
            Vector3 hanging = new(outside.x, hangHeight, outside.z);
            Vector3 above = new(outside.x, top.y + .16f, outside.z);
            if (!ClearSegment(Feet, new Vector3(Feet.x, hanging.y + .18f, Feet.z), true) ||
                !HasRoom(snow, hanging) || !ClearClimbSpace(snow, hanging, above, edge.point.y) ||
                !ClearClimbSpace(snow, above, top + Vector3.up * .16f, edge.point.y) || !StartLedgeJump(hanging))
                return false;

            hang = hanging;
            landing = top + Vector3.up * .06f;
            GrabPoint = edge.point;
            ledgeDirection = direction;
            raisedLedge = edge.collider;
            return true;
        }

        private bool StartLedgeJump(Vector3 hanging)
        {
            float speed = Mathf.Max(4.65f, Mathf.Sqrt(-2f * Physics.gravity.y * (hanging.y - Feet.y + .18f)));
            return StartJump(hanging, speed, true);
        }

        public bool TryJump(SnowVolume snow, Vector3 direction, bool upwardOnly = false)
        {
            if (IsTraversing || !CanPlan || jumpCooldown > 0f || direction.sqrMagnitude < .01f)
                return false;

            float reach = upwardOnly && NeedsEscape ? RaisedFloorReach : 1.18f;
            for (int i = 0; i < 6; i++)
            {
                Vector3 ahead = Feet + direction * (.85f + i * .28f);
                if (!TryFloor(ahead, reach, .26f, out Vector3 floor))
                    continue;

                float rise = floor.y - Feet.y;
                if (upwardOnly && rise <= .28f)
                    continue;

                Vector3 final = floor + Vector3.up * .045f;
                if (rise > .55f)
                {
                    if (TryGrabLedge(snow, direction, floor))
                        return true;
                }
                else if (HasRoom(snow, final) && StartJump(final, 3.65f, false))
                {
                    landing = final;
                    return true;
                }
            }
            return !upwardOnly && TryDropJump(snow, direction);
        }

        internal bool TryDropJump(SnowVolume snow, Vector3 direction)
        {
            if (IsTraversing || !CanPlan || jumpCooldown > 0f)
                return false;
            for (int i = 0; i < 5; i++)
            {
                Vector3 ahead = Feet + direction * (.70f + i * .28f);
                if (!TryFloor(ahead, .20f, MaxJumpDown, out Vector3 floor) || Feet.y - floor.y < .24f)
                    continue;

                if (!TryFloor(floor + direction * .22f, .22f, .24f, out _))
                    continue;

                Vector3 target = floor + Vector3.up * .055f;
                if (HasRoom(snow, target) && StartJump(target, 3.10f, false))
                {
                    landing = target;
                    return true;
                }
            }
            return false;
        }

        private bool TryGrabLedge(SnowVolume snow, Vector3 direction, Vector3 ground)
        {
            Vector3 start = new Vector3(Feet.x, ground.y - .15f, Feet.z);
            float range = Vector3.Distance(start, new Vector3(ground.x, start.y, ground.z));
            int count = Physics.RaycastNonAlloc(start, direction, hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = range;
            Vector3 contact = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (!IsTerrain(hit.collider) || hit.distance >= nearest || Mathf.Abs(hit.normal.y) > .52f ||
                    Vector3.Dot(hit.normal, direction) > -.35f)
                    continue;

                nearest = hit.distance;
                contact = hit.point;
                found = true;
            }
            if (!found)
                return false;

            Vector3 edge = new(contact.x, ground.y, contact.z);
            Vector3 hanging = edge - direction * (body.radius + .08f) - Vector3.up * GrabHeight;
            hanging.y = Mathf.Max(hanging.y, Feet.y + .04f);
            Vector3 above = new(hanging.x, ground.y + .16f, hanging.z);
            Vector3 top = new(ground.x, ground.y + .16f, ground.z);
            if (!HasRoom(snow, hanging) || !ClearClimbSpace(snow, hanging, above, ground.y) ||
                !ClearClimbSpace(snow, above, top, ground.y) ||
                !StartLedgeJump(hanging))
                return false;

            hang = hanging;
            landing = ground + Vector3.up * .06f;
            GrabPoint = edge - direction * .01f;
            ledgeDirection = direction;
            raisedLedge = null;
            return true;
        }

        private bool StartJump(Vector3 target, float speed, bool ledge)
        {
            float gravity = Physics.gravity.y;
            float discriminant = speed * speed + 2f * gravity * (target.y - Feet.y);
            if (gravity >= 0f || discriminant <= 0f)
                return false;

            float duration = (-speed - Mathf.Sqrt(discriminant)) / gravity;
            Vector3 planar = Vector3.ProjectOnPlane(target - Feet, Vector3.up);
            if (planar.magnitude > duration * 3.4f)
                return false;

            Vector3 velocity = planar / duration;
            Vector3 previous = Feet;
            for (int i = 1; i <= 8; i++)
            {
                float time = duration * i / 8f;
                Vector3 next = Feet + velocity * time + Vector3.up * (speed * time + .5f * gravity * time * time);
                if (!ClearSegment(previous, next))
                    return false;
                previous = next;
            }

            phase = Phase.Takeoff;
            phaseTime = 0f;
            launchSpeed = speed;
            flightTime = duration;
            jumpVelocity = velocity;
            grabLedge = ledge;
            return true;
        }

        public void Step(SnowVolume snow, Vector3 movement, float delta)
        {
            FellIntoPit = false;
            jumpCooldown -= delta;
            snowBreakCooldown -= delta;
            phaseTime += delta;
            pushedBody = null;
            pushDelta = delta;
            pushDirection = movement.normalized;

            if (phase == Phase.Takeoff && phaseTime >= TakeoffDelay)
            {
                if (!CanPlan)
                    EndTraversal(.25f);
                else
                {
                    phase = Phase.Jump;
                    phaseTime = 0f;
                    verticalSpeed = launchSpeed;
                    grounded = false;
                }
            }

            if (phase == Phase.Grab || phase == Phase.Climb)
            {
                StepClimb(snow, delta);
                return;
            }

            if (phase == Phase.Jump)
            {
                Vector3 target = grabLedge ? hang : landing;
                Vector3 offset = Vector3.ProjectOnPlane(target - Feet, Vector3.up);
                movement = Vector3.ClampMagnitude(offset, jumpVelocity.magnitude * delta);
                if (grabLedge && offset.sqrMagnitude < .035f && verticalSpeed <= 0f &&
                    Mathf.Abs(Feet.y - hang.y) <= .24f && EdgeStillExists())
                {
                    body.Move(hang - Feet);
                    if ((Feet - hang).sqrMagnitude < .025f)
                    {
                        phase = Phase.Grab;
                        phaseTime = 0f;
                        verticalSpeed = 0f;
                        return;
                    }
                }
            }

            if (grounded)
                verticalSpeed = -.8f;
            if (phase == Phase.Ground && pushDirection.sqrMagnitude > .01f)
                ShoveAhead();
            float gravity = Physics.gravity.y;
            float height = verticalSpeed * delta + .5f * gravity * delta * delta;
            verticalSpeed = Mathf.Max(-14f, verticalSpeed + gravity * delta);
            if (phase == Phase.Ground && grounded && movement.sqrMagnitude > .00001f &&
                TrySnowBelow(snow, Feet + movement, .20f, out float groundHeight) && groundHeight < Feet.y)
                height = Mathf.Min(height, groundHeight - Feet.y - .02f);

            CollisionFlags flags = body.Move(movement + Vector3.up * height);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
            {
                verticalSpeed = 0f;
                grabLedge = false;
            }

            if ((flags & CollisionFlags.Below) == 0 || verticalSpeed > 0f)
            {
                grounded = false;
                return;
            }

            bool plannedLanding = phase == Phase.Jump && !grabLedge &&
                Mathf.Abs(Feet.y - landing.y) < .28f &&
                Vector3.ProjectOnPlane(Feet - landing, Vector3.up).sqrMagnitude < .16f;
            if (!grounded && !plannedLanding && lastGroundHeight - Feet.y > .48f &&
                (phase != Phase.Ground || !LandedOnSnowSlope(snow)))
            {
                FellIntoPit = true;
                NeedsEscape = true;
            }
            if (plannedLanding || !NeedsEscape || Feet.y >= footingBeforeFall.y - .27f)
            {
                NeedsEscape = false;
                footingBeforeFall = Feet;
            }
            lastGroundHeight = Feet.y;
            grounded = true;
            if (phase == Phase.Jump)
                EndTraversal(.22f);
        }

        private bool LandedOnSnowSlope(SnowVolume snow)
        {
            Vector3 offset = Vector3.ProjectOnPlane(Feet - footingBeforeFall, Vector3.up);
            if (offset.sqrMagnitude < .04f || offset.sqrMagnitude > 1.44f ||
                !TryFloorSurface(footingBeforeFall, .16f, .52f, .36f, out RaycastHit start) ||
                !TryFloorSurface(Feet, .16f, .42f, .36f, out RaycastHit end) ||
                start.point.y - end.point.y > 2.25f * offset.magnitude)
                return false;

            Vector3 midpoint = Vector3.Lerp(start.point, end.point, .5f);
            return TryFloorSurface(midpoint, .22f, .24f, .36f, out RaycastHit middle) &&
                snow.OwnsCollider(middle.collider);
        }

        private void StepClimb(SnowVolume snow, float delta)
        {
            if (!TryFloor(landing, .17f, .23f, out _) || (HoldingEdge && !EdgeStillExists()) || phaseTime > 2.2f)
            {
                EndTraversal(.25f);
                return;
            }

            if (phase == Phase.Grab)
            {
                if (phaseTime >= GrabDelay)
                {
                    phase = Phase.Climb;
                    phaseTime = 0f;
                }
                return;
            }

            float top = landing.y + .11f;
            Vector3 target = Feet.y < top - .015f
                ? new Vector3(hang.x, top, hang.z)
                : new Vector3(landing.x, top, landing.z);
            Vector3 next = Vector3.MoveTowards(Feet, target, ClimbSpeed * delta);
            if (!HasRoom(snow, next))
                ClearClimbSpace(snow, Feet, next, landing.y - .06f);
            Vector3 step = next - Feet;
            body.Move(step);
            Vector3 offset = Vector3.ProjectOnPlane(landing - Feet, Vector3.up);
            if (Feet.y >= top - .02f && offset.sqrMagnitude < .014f)
            {
                NeedsEscape = false;
                footingBeforeFall = Feet;
                lastGroundHeight = Feet.y;
                EndTraversal(.35f);
            }
        }

        private void EndTraversal(float cooldown)
        {
            phase = Phase.Ground;
            jumpCooldown = cooldown;
            verticalSpeed = 0f;
            grabLedge = false;
        }

        private bool EdgeStillExists()
        {
            if (raisedLedge is not null)
                return raisedLedge != null && raisedLedge.enabled &&
                    raisedLedge.Raycast(new Ray(GrabPoint + Vector3.up * .32f, Vector3.down), out RaycastHit edge, .64f) &&
                    Mathf.Abs(edge.point.y - GrabPoint.y) < .15f;

            Vector3 start = GrabPoint - ledgeDirection * .10f - Vector3.up * .15f;
            int count = Physics.RaycastNonAlloc(start, ledgeDirection, hits, .27f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (IsTerrain(hits[i].collider) && Vector3.Dot(hits[i].normal, ledgeDirection) < -.35f)
                    return true;
            return false;
        }

        public void Push(ControllerColliderHit contact)
        {
            if (phase == Phase.Ground && pushDirection.sqrMagnitude > .01f)
                Shove(contact.collider);
        }

        private void ShoveAhead()
        {
            float radius = body.radius - .025f;
            int count = Physics.CapsuleCastNonAlloc(Feet + Vector3.up * (radius + .035f),
                Feet + Vector3.up * (body.height - radius), radius, pushDirection, hits, ShoveReach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearestSolid = ShoveReach;
            float nearestProp = float.PositiveInfinity;
            Collider candidate = null;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                var prop = hit.collider.attachedRigidbody;
                if (prop != null && !prop.isKinematic && hit.distance < nearestProp)
                {
                    nearestProp = hit.distance;
                    candidate = hit.collider;
                }
                else if (IsTerrain(hit.collider) && hit.normal.y < .60f)
                    nearestSolid = Mathf.Min(nearestSolid, hit.distance);
            }
            if (candidate != null && nearestProp < nearestSolid)
                Shove(candidate);
        }

        private void Shove(Collider collider)
        {
            Rigidbody prop = collider.attachedRigidbody;
            if (prop == null || prop.isKinematic || pushedBody != null ||
                Vector3.Dot(collider.bounds.center - Feet, pushDirection) < .06f)
                return;

            Vector3 right = Vector3.Cross(Vector3.up, pushDirection);
            float leftRoom = SideRoom(collider.bounds, -right);
            float rightRoom = SideRoom(collider.bounds, right);
            if (shoveTarget != prop || (shoveSide > 0 ? rightRoom : leftRoom) < .16f)
            {
                shoveTarget = prop;
                float towardSide = Vector3.Dot(collider.bounds.center - Feet, right);
                shoveSide = Mathf.Abs(leftRoom - rightRoom) > .14f
                    ? (rightRoom >= leftRoom ? 1 : -1)
                    : (towardSide >= 0f ? 1 : -1);
            }

            float sideRoom = shoveSide > 0 ? rightRoom : leftRoom;
            float deflect = Mathf.InverseLerp(.16f, .52f, sideRoom) * .9f;
            Vector3 direction = (pushDirection + right * (shoveSide * deflect)).normalized;
            float speed = Vector3.Dot(prop.linearVelocity, direction);
            float impulse = Mathf.Min(2.40f - speed, 145f * pushDelta / Mathf.Max(prop.mass, 2f));
            if (impulse <= 0f)
                return;
            pushedBody = prop;
            prop.AddForce(direction * impulse, ForceMode.VelocityChange);
        }

        private float SideRoom(Bounds prop, Vector3 direction)
        {
            float extent = Mathf.Abs(direction.x) * prop.extents.x + Mathf.Abs(direction.z) * prop.extents.z;
            float distance = extent + .65f;
            int count = Physics.RaycastNonAlloc(prop.center, direction, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (IsTerrain(hits[i].collider))
                    distance = Mathf.Min(distance, hits[i].distance);
            return distance - extent;
        }

        private bool TryFloor(Vector3 point, float rise, float drop, out Vector3 floor)
        {
            bool found = TryFloorSurface(point, rise, drop, .60f, out RaycastHit hit);
            floor = hit.point;
            return found;
        }

        private bool TryFloorSurface(Vector3 point, float rise, float drop, float minNormal, out RaycastHit floor)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * rise, Vector3.down, hits, rise + drop,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            floor = default;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (IsTerrain(hit.collider) && hit.normal.y >= minNormal && hit.distance < nearest)
                {
                    floor = hit;
                    nearest = hit.distance;
                }
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private bool ClearSegment(Vector3 start, Vector3 end, bool fullBody = false)
        {
            Vector3 offset = end - start;
            float radius = fullBody ? body.radius + body.skinWidth : body.radius - .045f;
            int count = Physics.CapsuleCastNonAlloc(start + Vector3.up * (radius + .08f),
                start + Vector3.up * (body.height - radius), radius, offset.normalized, hits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (IsTerrain(hits[i].collider))
                    return false;
            return true;
        }

        private static bool IsTerrain(Collider collider) =>
            collider is not CharacterController &&
            (collider.attachedRigidbody == null || collider.attachedRigidbody.isKinematic);

        private bool HasRoom(SnowVolume snow, Vector3 feet) =>
            snow.Sample(feet + Vector3.up * .32f) >= .10f &&
            snow.Sample(feet + Vector3.up * (body.height - .32f)) >= .14f;
    }
}
