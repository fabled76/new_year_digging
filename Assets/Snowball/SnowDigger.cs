using UnityEngine;

namespace Snowball
{
    internal sealed class SnowDigger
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
        private const float Cooldown = 9f;
        private const float BallRadius = .095f;
        private static readonly Vector3[] Route =
        {
            new(1.95f, 0f, -.75f), new(2.40f, 0f, 1.55f),
            new(.30f, 0f, 2.45f), new(-2.10f, 0f, .85f), new(-1.75f, 0f, -1.60f)
        };
        private static readonly Vector3 ChestOffset = Vector3.up * .42f;
        private const float BodyRadius = .22f;
        private const float StepUp = .14f;

        private enum Mode { Patrol, Aim, Stumble, Flee, Rest }

        private readonly Transform body;
        private readonly Transform ball;
        private readonly CharacterController player;
        private readonly SnowmanRig rig;
        private readonly Vector3 startPosition;
        private readonly Quaternion startRotation;
        private readonly RaycastHit[] sweepHits = new RaycastHit[32];
        private Vector3 patrolOrigin;
        private Vector3 fleeTarget;
        private Vector3 ballVelocity;
        private Mode mode;
        private int waypoint;
        private float timeInMode;
        private float nextScan;
        private float digCooldown;
        private float flightTime;
        private float movementSpeed;
        private float fallSpeed;
        private bool CanBeStruck => mode != Mode.Stumble && rig != null && rig.CanBeStruck;
        internal SnowmanRig Rig => rig;

        public SnowDigger(Transform body, Transform ball, CharacterController player)
        {
            this.body = body;
            this.ball = ball;
            this.player = player;
            rig = body.GetComponent<SnowmanRig>();
            body.GetPositionAndRotation(out startPosition, out startRotation);
        }

        public void Reset(Transform spawn = null)
        {
            patrolOrigin = spawn != null ? spawn.position : startPosition;
            body.SetPositionAndRotation(patrolOrigin, spawn != null ? spawn.rotation : startRotation);
            StopBall();
            mode = Mode.Patrol;
            waypoint = 0;
            timeInMode = 1.6f;
            nextScan = 2.4f;
            digCooldown = 0f;
            movementSpeed = 0f;
            fallSpeed = 0f;
            rig?.ResetPose();
        }

        public bool Tick(SnowVolume snow, float delta)
        {
            Vector3 previousPosition = body.position;
            bool hit = StepBall(delta);
            timeInMode -= delta;
            digCooldown -= delta;
            Vector3 target = player.bounds.center;
            switch (mode)
            {
                case Mode.Patrol:
                    Patrol(snow, target, delta);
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
                        BeginFlee(target);
                    }
                    break;
                case Mode.Flee:
                    if (timeInMode <= 0f || Vector3.ProjectOnPlane(body.position - fleeTarget, Vector3.up).sqrMagnitude < .24f)
                    {
                        mode = Mode.Rest;
                        timeInMode = Cooldown;
                        movementSpeed = 0f;
                    }
                    else
                        Move(snow, fleeTarget, FleeSpeed, delta);
                    break;
                case Mode.Rest:
                    if (timeInMode <= 0f)
                    {
                        mode = Mode.Patrol;
                        nextScan = 2f;
                    }
                    break;
            }
            Settle(Mathf.Min(delta, .05f));
            if (mode != Mode.Aim)
                rig?.Roll(body.position - previousPosition, delta);
            return hit;
        }

        public void Laugh() => GameAudio.Post("Play_Snowman_Laugh", body.gameObject);

        public void StopBall()
        {
            flightTime = 0f;
            ball.gameObject.SetActive(false);
        }

        public bool TryFindStrike(Ray ray, float reach, out RaycastHit hit)
        {
            hit = default;
            return CanBeStruck && rig.Raycast(ray, reach, out hit);
        }

        public void Strike(SnowVolume snow, Vector3 attacker)
        {
            if (!CanBeStruck)
                return;

            StopBall();
            movementSpeed = 0f;
            rig.BeginStumble(snow, attacker);
            mode = Mode.Stumble;
            timeInMode = SnowmanRig.StumbleTime;
        }

        private void Patrol(SnowVolume snow, Vector3 target, float delta)
        {
            nextScan -= delta;
            if (nextScan <= 0f)
            {
                nextScan = .9f;
                Vector3 look = Vector3.ProjectOnPlane(target - body.position, Vector3.up).normalized;
                if (Vector3.Dot(body.forward, look) >= .78f && CanSee(snow, target))
                {
                    mode = Mode.Aim;
                    timeInMode = Windup;
                    movementSpeed = 0f;
                    ShowHeldBall(target, delta);
                    return;
                }
            }

            if (timeInMode > 0f)
                return;

            Vector3 destination = patrolOrigin + Route[waypoint];
            if (Vector3.ProjectOnPlane(body.position - destination, Vector3.up).sqrMagnitude < .16f)
            {
                waypoint = (waypoint + 1) % Route.Length;
                timeInMode = 1.25f;
                movementSpeed = 0f;
            }
            else if (!Move(snow, destination, PatrolSpeed, delta))
            {
                waypoint = (waypoint + 1) % Route.Length;
                timeInMode = .65f;
            }
        }

        private void Aim(SnowVolume snow, Vector3 target, float delta)
        {
            if (!CanSee(snow, target))
            {
                StopBall();
                mode = Mode.Patrol;
                timeInMode = .9f;
                nextScan = 1.5f;
                return;
            }
            ShowHeldBall(target, delta);
            if (timeInMode > 0f)
                return;

            Vector3 throwOffset = target - ball.position;
            ballVelocity = throwOffset.normalized * 8.5f;
            flightTime = Mathf.Max(1.35f, throwOffset.magnitude / 8.5f + .18f);
            GameAudio.Post("Play_Snowman_Throw", body.gameObject);
            BeginFlee(target);
        }

        private void BeginFlee(Vector3 target)
        {
            Vector3 away = Vector3.ProjectOnPlane(body.position - target, Vector3.up).normalized;
            if (away.sqrMagnitude < .01f)
                away = -body.forward;
            fleeTarget = body.position + away * 3f;
            mode = Mode.Flee;
            timeInMode = 2.3f;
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

        private bool StepBall(float delta)
        {
            if (flightTime <= 0f)
                return false;

            float step = Mathf.Min(flightTime, delta);
            Vector3 travel = ballVelocity * step;
            flightTime -= step;
            int count = Physics.SphereCastNonAlloc(ball.position, BallRadius, travel.normalized, sweepHits,
                travel.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int nearest = -1;
            for (int i = 0; i < count; i++)
                if (!IsOwn(sweepHits[i].collider) && (nearest < 0 || sweepHits[i].distance < sweepHits[nearest].distance))
                    nearest = i;
            if (nearest >= 0)
            {
                StopBall();
                return sweepHits[nearest].collider == player;
            }
            ball.position += travel;
            if (flightTime <= 0f)
                StopBall();
            return false;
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
            if (TryFloor(next, StepUp + SnowmanRig.RollingRadius, out float floor))
                next.y = Mathf.Max(next.y, floor + SnowmanRig.RollingRadius);
            if (snow.MovesIntoIce(position, next, Clearance)
                || snow.MovesIntoIce(position + ChestOffset, next + ChestOffset, Clearance)
                || Blocked(snow, position, next))
            {
                movementSpeed = 0f;
                return false;
            }

            if (!HasClearance(snow, next) && digCooldown <= 0f)
            {
                Vector3 lower = position + Vector3.up * .13f;
                snow.CarveFromView(lower, lower + direction * DigReach, DigRadius, lower, body);
                Vector3 upper = position + ChestOffset;
                snow.CarveFromView(upper, upper + direction * DigReach, DigRadius, upper, body);
                digCooldown = DigInterval;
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

        private void Settle(float delta)
        {
            fallSpeed += -Physics.gravity.y * delta;
            float drop = fallSpeed * delta;
            Vector3 position = body.position;
            if (TryFloor(position, SnowmanRig.RollingRadius + drop + .06f, out float floor))
            {
                position.y = floor + SnowmanRig.RollingRadius;
                fallSpeed = 0f;
            }
            else
                position.y -= drop;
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

        private static bool HasClearance(SnowVolume snow, Vector3 position) =>
            snow.Sample(position) >= Clearance && snow.Sample(position + ChestOffset) >= Clearance;

        private void Turn(Vector3 direction, float delta)
        {
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (flat.sqrMagnitude > .0001f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(flat), TurnRate * delta);
        }
    }
}
