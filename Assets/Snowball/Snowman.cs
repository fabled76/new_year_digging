using UnityEngine;

namespace Snowball
{
    internal sealed class Snowman
    {
        private const float PatrolSpeed = 1.05f;
        private const float FleeSpeed = 2.85f;
        private const float Clearance = .22f;
        private const float DigRadius = .52f;
        private const float DigReach = .58f;
        private const float DigInterval = .58f;
        private const float Acceleration = 2.8f;
        private const float Braking = 8.5f;
        private const float TurnRate = 225f;
        private const float Windup = .55f;
        private const float TauntTime = 1.25f;
        private const float RestDuration = 4.5f;
        private const float FinalPhaseRestDuration = 2f;
        private const float BallRadius = .095f;
        private static readonly Vector3 ChestOffset = Vector3.up * .42f;
        private const float BodyRadius = .22f;
        private const float StepUp = .14f;

        private enum Mode { Patrol, Taunt, Aim, Stumble, Flee, Rest }

        private readonly Transform body;
        private readonly Transform ball;
        private readonly CharacterController player;
        private readonly SnowmanRig rig;
        private readonly Vector3 startPosition;
        private readonly Quaternion startRotation;
        private readonly RaycastHit[] sweepHits = new RaycastHit[32];
        private readonly Vector3[] recent = new Vector3[12];
        private int remembered, trailIndex;
        private Vector3 destination, fleeStart, lastProgress, rejected, lookDirection;
        private float stalled, lookTimer, avoidTime;
        private float tunnelLevel, retryIn, exploreIn;
        private int consecutiveCuts;
        private bool hasDestination;
        private Vector3 ballVelocity;
        private Mode mode;
        private float timeInMode;
        private float nextScan;
        private float digCooldown;
        private float flightTime;
        private float movementSpeed;
        private float fallSpeed;
        private int peekSide;
        private bool skippedSighting;
        private bool agitated;
        private Vector3 heardDig;
        private float searchTime;
        private SnowmanPack pack;
        private bool CanBeStruck => mode != Mode.Stumble && rig != null && rig.CanBeStruck;
        internal SnowmanRig Rig => rig;
        internal bool BallInFlight => flightTime > 0f;
        internal Vector3 Position => body.position;
        internal void JoinPack(SnowmanPack group, bool dropsBucket)
        {
            pack = group;
            if (rig != null)
                rig.DropsBucket = dropsBucket;
        }

        internal void DelayFirstAttack(float delay) => nextScan += delay;
        internal void SetActive(bool active)
        {
            if (!active)
                StopBall();
            body.gameObject.SetActive(active);
        }
        internal void Laugh() => GameAudio.Play(SoundCue.SnowmanLaugh, body.gameObject);

        public Snowman(Transform body, Transform ball, CharacterController player)
        {
            this.body = body;
            this.ball = ball;
            this.player = player;
            rig = body.GetComponent<SnowmanRig>();
            body.GetPositionAndRotation(out startPosition, out startRotation);
        }

        public void Reset(Transform spawn = null)
        {
            body.SetPositionAndRotation(spawn != null ? spawn.position : startPosition,
                spawn != null ? spawn.rotation : startRotation);
            StopBall();
            mode = Mode.Patrol;
            skippedSighting = false;
            agitated = false;
            searchTime = 0f;
            remembered = trailIndex = 0;
            hasDestination = false;
            stalled = avoidTime = 0f;
            lookTimer = 7f;
            lookDirection = body.forward;
            tunnelLevel = body.position.y;
            consecutiveCuts = 0;
            retryIn = 0f;
            exploreIn = 6f;
            timeInMode = 1.6f;
            nextScan = 2.4f;
            digCooldown = 0f;
            movementSpeed = 0f;
            fallSpeed = 0f;
            rig?.ResetPose();
        }

        public Collider Tick(SnowVolume snow, float delta)
        {
            Vector3 previousPosition = body.position;
            Collider hit = StepBall(delta);
            timeInMode -= delta;
            digCooldown -= delta;
            avoidTime -= delta;
            retryIn -= delta;
            searchTime = Mathf.Max(0f, searchTime - delta);
            Vector3 target = player.bounds.center;
            switch (mode)
            {
                case Mode.Patrol:
                    Patrol(snow, target, delta);
                    break;
                case Mode.Taunt:
                    Turn(lookDirection, delta);
                    rig.Taunt(peekSide, TauntTime - timeInMode, TauntTime);
                    if (timeInMode <= 0f)
                    {
                        rig.EndTaunt();
                        mode = Mode.Patrol;
                    }
                    break;
                case Mode.Aim:
                    Aim(snow, target, delta);
                    break;
                case Mode.Stumble:
                    Turn(target - body.position, delta);
                    rig.Stumble(target, SnowmanRig.StumbleTime - timeInMode);
                    if (timeInMode <= 0f)
                    {
                        rig.ReattachHead();
                        BeginFlee();
                    }
                    break;
                case Mode.Flee:
                    if (timeInMode <= 0f || Flat(body.position - fleeStart).sqrMagnitude >= 3.5f * 3.5f)
                    {
                        mode = Mode.Rest;
                        timeInMode = agitated ? FinalPhaseRestDuration : RestDuration;
                        movementSpeed = 0f;
                        hasDestination = false;
                    }
                    else
                        Roam(snow, target, true, delta);
                    break;
                case Mode.Rest:
                    if (timeInMode <= 0f)
                    {
                        mode = Mode.Patrol;
                        nextScan = agitated ? .25f : 2f;
                    }
                    break;
            }
            Settle(snow, Mathf.Min(delta, .05f));
            if (mode != Mode.Aim && mode != Mode.Taunt)
                rig?.Roll(body.position - previousPosition, delta);
            else
                rig?.SetRolling(false, delta);
            return hit;
        }

        public void StopBall()
        {
            if (mode == Mode.Aim)
                pack?.Release(this, false);
            flightTime = 0f;
            ball.gameObject.SetActive(false);
        }

        internal void Enrage()
        {
            agitated = true;
            nextScan = Mathf.Min(nextScan, .22f);
            if (mode == Mode.Rest)
                timeInMode = Mathf.Min(timeInMode, FinalPhaseRestDuration);
        }

        internal void HearDig(SnowVolume snow, Vector3 feet, bool quiet)
        {
            if (!agitated || (mode != Mode.Patrol && mode != Mode.Rest))
                return;

            Vector3 ear = body.position + ChestOffset;
            Vector3 offset = feet + Vector3.up * .55f - ear;
            float distance = offset.magnitude;
            if (distance > (quiet ? 3f : 7f) || snow.HitsIce(ear, offset.normalized, distance) ||
                (distance > (quiet ? 1.5f : 3.2f) && snow.FindObstruction(ear, offset.normalized, distance, 0f, out _)))
                return;

            if (searchTime <= 0f || Flat(heardDig - feet).sqrMagnitude > 1f)
            {
                hasDestination = false;
                retryIn = 0f;
            }
            heardDig = feet;
            searchTime = 5f;
            if (mode == Mode.Rest)
                timeInMode = Mathf.Min(timeInMode, .65f);
        }

        public bool TryFindStrike(Ray ray, float reach, out RaycastHit hit)
        {
            hit = default;
            return CanBeStruck && rig.Raycast(ray, reach, out hit);
        }

        public bool Strike(SnowVolume snow, Vector3 attacker)
        {
            if (!CanBeStruck)
                return false;

            StopBall();
            movementSpeed = 0f;
            if (mode == Mode.Taunt)
                rig.EndTaunt();
            rig.BeginStumble(snow, attacker);
            mode = Mode.Stumble;
            timeInMode = SnowmanRig.StumbleTime;
            return true;
        }

        private void Patrol(SnowVolume snow, Vector3 target, float delta)
        {
            nextScan -= delta;
            if (nextScan <= 0f)
            {
                nextScan = agitated ? .22f : .45f;
                Vector3 look = Vector3.ProjectOnPlane(target - body.position, Vector3.up).normalized;
                if (Vector3.Dot(body.forward, look) >= (agitated ? .55f : .78f) && CanSee(snow, target))
                {
                    if (!skippedSighting && Random.value < (agitated ? .12f : .34f))
                    {
                        skippedSighting = true;
                        nextScan = Random.Range(2f, 3.8f);
                        peekSide = FindPeekSide(snow);
                        if (rig != null && (peekSide != 0 || Random.value < .5f))
                        {
                            lookDirection = look;
                            mode = Mode.Taunt;
                            timeInMode = TauntTime;
                            movementSpeed = 0f;
                            Laugh();
                            return;
                        }
                    }
                    else if (pack?.TryAim(this) != false)
                    {
                        skippedSighting = false;
                        mode = Mode.Aim;
                        timeInMode = agitated ? .36f : Windup;
                        movementSpeed = 0f;
                        ShowHeldBall(target, delta);
                        return;
                    }
                }
            }

            if (searchTime > 0f)
            {
                if (Flat(heardDig - body.position).sqrMagnitude > .45f * .45f)
                {
                    Roam(snow, heardDig, false, delta);
                    return;
                }
                searchTime = 0f;
                hasDestination = false;
            }

            if (timeInMode > 0f)
            {
                Turn(lookDirection, delta);
                return;
            }
            lookTimer -= delta;
            exploreIn -= delta;
            if (lookTimer <= 0f)
            {
                lookTimer = Random.Range(7f, 13f);
                lookDirection = Quaternion.Euler(0, Random.value < .5f ? -65f : 65f, 0) * body.forward;
                timeInMode = 1.05f;
                movementSpeed = 0f;
                return;
            }
            Roam(snow, target, false, delta);
        }

        private int FindPeekSide(SnowVolume snow)
        {
            Vector3 head = body.position + Vector3.up * .55f;
            bool leftBlocked = snow.Sample(head - body.right * .44f) < .12f;
            bool rightBlocked = snow.Sample(head + body.right * .44f) < .12f;
            return leftBlocked == rightBlocked ? 0 : leftBlocked ? 1 : -1;
        }

        private void Aim(SnowVolume snow, Vector3 target, float delta)
        {
            if (!CanSee(snow, target))
            {
                StopBall();
                mode = Mode.Patrol;
                timeInMode = .9f;
                lookDirection = body.forward;
                nextScan = 1.5f;
                return;
            }
            ShowHeldBall(target, delta);
            if (timeInMode > 0f)
                return;

            Vector3 throwOffset = target - ball.position;
            ballVelocity = throwOffset.normalized * 8.5f;
            flightTime = Mathf.Max(1.35f, throwOffset.magnitude / 8.5f + .18f);
            pack?.Release(this, true);
            GameAudio.Play(SoundCue.SnowmanThrow, body.gameObject);
            BeginFlee();
        }

        private void BeginFlee()
        {
            fleeStart = body.position;
            retryIn = 0f;
            hasDestination = false;
            avoidTime = 0f;
            mode = Mode.Flee;
            timeInMode = 3.8f;
        }

        private void ShowHeldBall(Vector3 target, float delta)
        {
            Vector3 direction = (target - body.position).normalized;
            Turn(direction, delta);
            rig?.Aim(target, delta);
            ball.position = rig != null ? rig.GripPosition : body.position + direction * .27f;
            ball.gameObject.SetActive(true);
        }

        private bool CanSee(SnowVolume snow, Vector3 target)
        {
            Vector3 origin = rig != null ? body.position + ChestOffset : body.position;
            Vector3 offset = target - origin;
            float distance = offset.magnitude;
            if (distance < .05f)
                return false;
            Vector3 direction = offset / distance;
            if (snow.HitsIce(origin, direction, distance) ||
                snow.FindObstruction(origin, direction, distance, 0f, out _))
                return false;
            return !snow.RaycastSolid(origin, direction, distance, body, out RaycastHit hit) || hit.collider == player;
        }

        private Collider StepBall(float delta)
        {
            if (flightTime <= 0f)
                return null;

            float step = Mathf.Min(flightTime, delta);
            Vector3 travel = ballVelocity * step;
            flightTime -= step;
            int count = Physics.SphereCastNonAlloc(ball.position, BallRadius, travel.normalized, sweepHits,
                travel.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int nearest = -1;
            for (int i = 0; i < count; i++)
                if (!IsOwn(sweepHits[i].collider) && sweepHits[i].collider.GetComponentInParent<SnowmanRig>() == null &&
                    (nearest < 0 || sweepHits[i].distance < sweepHits[nearest].distance))
                    nearest = i;
            if (nearest >= 0)
            {
                Collider hit = sweepHits[nearest].collider;
                StopBall();
                return hit;
            }
            ball.position += travel;
            if (flightTime <= 0f)
                StopBall();
            return null;
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);

        private void Roam(SnowVolume snow, Vector3 playerCenter, bool fleeing, float delta)
        {
            Vector3 position = body.position;
            if (retryIn > 0f) return;
            if (snow.Sample(position + ChestOffset) > .62f)
                consecutiveCuts = 0;
            if (remembered == 0 || Flat(position - recent[(trailIndex + recent.Length - 1) % recent.Length]).sqrMagnitude > 1f)
            {
                recent[trailIndex] = position;
                trailIndex = (trailIndex + 1) % recent.Length;
                remembered = Mathf.Min(remembered + 1, recent.Length);
            }
            if (!hasDestination || Flat(destination - position).sqrMagnitude < .16f)
            {
                lastProgress = position;
                stalled = 0f;
                hasDestination = PickPath(snow, playerCenter, fleeing);
                if (!hasDestination)
                {
                    movementSpeed = 0f;
                    retryIn = .35f;
                    return;
                }
            }
            Vector3 heading = Flat(destination - position).normalized;
            if (Vector3.Dot(heading, body.forward) < .75f)
            {
                Turn(heading, delta);
                movementSpeed = 0f;
                return;
            }
            if (Flat(position - lastProgress).sqrMagnitude > .025f)
            {
                lastProgress = position;
                stalled = 0f;
            }
            stalled += delta;
            float speed = fleeing ? FleeSpeed : searchTime > 0f ? 1.55f : agitated ? 1.42f : PatrolSpeed;
            if (stalled > 1.1f || !Move(snow, destination, speed, delta))
            {
                rejected = heading;
                avoidTime = 2.4f;
                hasDestination = false;
                movementSpeed = 0f;
            }
        }

        private bool PickPath(SnowVolume snow, Vector3 playerCenter, bool fleeing)
        {
            Vector3 start = body.position;
            Vector3 away = Flat(start - playerCenter).normalized;
            bool inside = snow.InsideGlobe(start, 0f);
            bool searching = !fleeing && searchTime > 0f;
            float targetDistance = searching ? Flat(start - playerCenter).magnitude : 0f;
            bool explore = !fleeing && !searching && exploreIn <= 0f;
            if (explore) exploreIn = Random.Range(12f, 20f);
            float best = float.NegativeInfinity;
            // Look past thin snow for another pocket, but prefer an open tunnel.
            for (int i = 0; i < 24; i++)
            {
                Vector3 dir = Quaternion.Euler(0, i * 15f, 0) * body.forward;
                float length = 0f, open = 0f, gap = 0f, connected = 0f, lastOpening = 0f, clearRun = 0f;
                for (int j = 1; j <= (fleeing ? 10 : 19); j++)
                {
                    float distance = j * .4f;
                    Vector3 p = start + dir * distance;
                    if ((inside && !snow.InsideGlobe(p, 1.15f)) ||
                        (snow.Sample(p - Vector3.up * .72f) > .12f &&
                         !TryFloor(p, .85f, out _)))
                        break;
                    if (distance <= 4f && Blocked(snow, p - dir * .4f, p)) break;
                    if (snow.HardSnowAlong(p, p + ChestOffset, SnowSurface.Packed)) break;
                    if (snow.Sample(p + Vector3.up * .22f) > .22f)
                    {
                        open += .4f;
                        lastOpening = distance;
                        if (gap == 0f) clearRun = distance;
                        if (gap > 0f) connected += .4f;
                    }
                    else gap += .4f;
                    length = distance;
                }
                if (length < .8f) continue;
                float reach = Mathf.Min(length, 4f);
                if (searching)
                    reach = Mathf.Min(reach, Mathf.Max(.9f, targetDistance));
                if (!fleeing && !explore && lastOpening >= 1.2f)
                    reach = Mathf.Min(reach, lastOpening);
                Vector3 end = start + dir * reach;
                float score = reach * .45f + open * .85f + connected * .55f;
                if (fleeing)
                {
                    score += 3f * Vector3.Dot(dir, away) + .8f * Flat(end - playerCenter).magnitude;
                    if (Vector3.Dot(dir, away) >= -.1f) score += clearRun * 1.5f;
                    if (snow.RaycastSolid(playerCenter, (end - playerCenter).normalized,
                        Vector3.Distance(end, playerCenter), player.transform, out _)) score += 1.6f;
                }
                else
                {
                    score += Vector3.Dot(dir, body.forward) + Random.Range(0f, .8f);
                    if (searching)
                        score += 4f * (targetDistance - Flat(end - playerCenter).magnitude);
                    if (lastOpening < 1.2f && consecutiveCuts >= 6) score -= 12f;
                    if (lastOpening > 3f && connected > .4f) score += 3f;
                    if (explore && consecutiveCuts < 6 && gap >= 2f)
                        score += 6f + 2f * Vector3.Dot(dir, body.forward);
                    for (int k = 0; k < remembered; k++)
                        score -= .65f * Mathf.Max(0f, 2.8f - Vector3.Distance(end, recent[k]));
                }
                if (avoidTime > 0f && Vector3.Dot(dir, rejected) > .64f) score -= 15f;
                if (pack != null)
                    score -= pack.PathPenalty(this, end);
                if (score <= best) continue;
                best = score;
                destination = end;
            }
            return !float.IsNegativeInfinity(best);
        }

        private bool Move(SnowVolume snow, Vector3 destination, float speed, float delta)
        {
            Vector3 position = body.position;
            Vector3 offset = Vector3.ProjectOnPlane(destination - position, Vector3.up);
            if (offset.sqrMagnitude < .0001f)
                return true;

            float dt = Mathf.Min(delta, .05f);
            float angle = Vector3.Angle(body.forward, offset);
            Turn(offset, dt);
            float turnSpeedFactor = 1f - Mathf.InverseLerp(8f, 105f, angle);
            float approachFactor = Mathf.Lerp(.25f, 1f, Mathf.InverseLerp(.4f, 1.1f, offset.magnitude));
            float desiredSpeed = speed * Mathf.Min(turnSpeedFactor, approachFactor);
            movementSpeed = Mathf.MoveTowards(movementSpeed, desiredSpeed,
                (desiredSpeed > movementSpeed ? Acceleration : Braking) * dt);
            if (movementSpeed <= .001f)
                return true;
            float step = Mathf.Min(offset.magnitude, movementSpeed * dt);
            Vector3 direction = body.forward;
            Vector3 next = position + direction * step;
            if (pack != null && pack.CrowdsMember(this, position, next))
                return false;
            if (snow.InsideGlobe(position, 0f) && !snow.InsideGlobe(next, .8f))
                return false;
            if (snow.Sample(position + direction * .48f - Vector3.up * .72f) > .12f &&
                !TryFloor(position + direction * .48f, .85f, out _))
                return false;
            if (TryFloor(next, StepUp + SnowmanRig.RollingRadius, out float floor))
                next.y = Mathf.Max(next.y, floor + SnowmanRig.RollingRadius);
            if (snow.MovesIntoIce(position, next, Clearance)
                || snow.MovesIntoIce(position + ChestOffset, next + ChestOffset, Clearance)
                || snow.HardSnowAlong(position + ChestOffset, position + direction * .55f + ChestOffset, SnowSurface.Packed)
                || Blocked(snow, position, next))
            {
                movementSpeed = 0f;
                return false;
            }

            if (digCooldown <= 0f && fallSpeed <= 0f &&
                (!HasClearance(snow, next) || !HasClearance(snow, position + direction * .27f)))
            {
                // Keep one grade across consecutive cuts. The rounded lip of a fresh
                // cut would otherwise lift the next one a little higher every time.
                if (position.y < tunnelLevel - .08f || position.y > tunnelLevel + .45f)
                    tunnelLevel = position.y;
                Vector3 center = position;
                center.y = tunnelLevel + DigRadius - SnowmanRig.RollingRadius;
                Vector3 end = center + direction * DigReach;
                snow.CarveFromView(center, end, DigRadius, center, body, bySnowman: true);
                if (!HasClearance(snow, next))
                {
                    Vector3 upper = position + Vector3.up * .46f;
                    snow.CarveFromView(upper, upper + direction * DigReach, DigRadius, upper, body, bySnowman: true);
                }
                consecutiveCuts++;
                digCooldown = mode == Mode.Flee ? .30f : DigInterval;
            }
            if (HasClearance(snow, next))
                body.position = next;
            else
                movementSpeed = 0f;
            return true;
        }

        private bool Blocked(SnowVolume snow, Vector3 start, Vector3 end)
        {
            Vector3 travel = end - start;
            int count = Physics.CapsuleCastNonAlloc(start, start + Vector3.up * .52f, BodyRadius,
                travel.normalized, sweepHits, travel.magnitude + .015f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = sweepHits[i];
                if (!IsOwn(hit.collider) && !snow.OwnsCollider(hit.collider) && hit.normal.y < .65f)
                    return true;
            }
            return false;
        }

        private void Settle(SnowVolume snow, float delta)
        {
            fallSpeed = Mathf.Min(12f, fallSpeed - Physics.gravity.y * delta);
            float drop = fallSpeed * delta;
            Vector3 position = body.position;
            if (TryFloor(position, SnowmanRig.RollingRadius + drop + .06f, out float floor))
            {
                position.y = floor + SnowmanRig.RollingRadius;
                fallSpeed = 0f;
            }
            else
            {
                // A vertical ray can miss the edge of a freshly meshed steep face.
                // Sweep the foot against the same density field used for digging.
                float foot = position.y - SnowmanRig.RollingRadius;
                Vector3 sample = position;
                sample.y = foot - drop;
                if (snow.Sample(sample) <= 0f)
                {
                    float low = sample.y, high = foot + StepUp;
                    for (int i = 0; i < 7; i++)
                    {
                        sample.y = (low + high) * .5f;
                        if (snow.Sample(sample) > 0f) high = sample.y;
                        else low = sample.y;
                    }
                    position.y = high + SnowmanRig.RollingRadius;
                    fallSpeed = 0f;
                }
                else position.y -= drop;
            }
            body.position = position;
        }

        private bool TryFloor(Vector3 position, float depth, out float floor)
        {
            floor = float.NegativeInfinity;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * StepUp, Vector3.down, sweepHits,
                depth + StepUp, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = sweepHits[i];
                if (!IsOwn(hit.collider) && hit.collider != player && hit.normal.y > .45f)
                    floor = Mathf.Max(floor, hit.point.y);
            }
            return floor > position.y - depth && floor + SnowmanRig.RollingRadius <= position.y + StepUp;
        }

        private bool IsOwn(Collider collider) => collider.transform.IsChildOf(body) ||
            collider.transform.IsChildOf(ball);

        // The lower probe also sees the curved floor on the .4 m snow grid.
        // Keep the full clearance at chest height, with some tolerance at the ball.
        private static bool HasClearance(SnowVolume snow, Vector3 position) =>
            snow.Sample(position + Vector3.up * .09f) >= .16f && snow.Sample(position + ChestOffset) >= Clearance;

        private void Turn(Vector3 direction, float delta)
        {
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (flat.sqrMagnitude > .0001f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(flat), TurnRate * delta);
        }
    }
}
