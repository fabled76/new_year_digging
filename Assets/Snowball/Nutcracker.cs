using System;
using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    internal sealed class Nutcracker : MonoBehaviour
    {
        private const float AlertRange = 4.8f;
        private const float PursuitRange = 6.8f;
        private const float SightHalfAngle = 60f;
        private const float SightRecognitionTime = .5f;
        private const float HearingLeash = 10.5f;
        private const float BreachHearingRange = 2.4f;
        private const float SearchTime = 8f;
        private const float DigHearingRange = 8f;
        private const float MuffledDigRange = 5.25f;
        private const float QuietDigHearingRange = 4.5f;
        private const float QuietMuffledDigRange = 2.5f;
        private const float ShatterHearingRange = 8f;
        private const float MuffledShatterRange = 4f;
        private const float FootstepHearingRange = 3f;
        private const float MuffledFootstepRange = 1.5f;
        private const float DigRepeatWindow = 1.65f;
        private const float InvestigateTime = 10f;
        private const float ScanTime = 3.2f;
        private static readonly int EyeEmission = Shader.PropertyToID("_EmissionColor");
        private const float AttackRange = 1.42f;
        private const float AttackHeight = .85f;
        private const float CloseAttackSpeed = 1.25f;
        private const float LungeRange = 2.70f;
        private const float LungeDistance = 1.08f;
        private const float LungeStart = .20f;
        private const float LungeContact = .51f;
        private const float SwingReach = 1.90f;
        private const float SwingHeight = 1.08f;
        private const float SwingHalfAngle = 62f;
        private const float ChestHeight = .86f;
        private const float RetreatTime = 4.5f;
        private const float RecoveryTime = .85f;
        private const float SnowballStunTime = 2.4f;
        private const float TimeBetweenAttacks = 2.8f;
        private const float RewindInterval = 24f;
        private const float PursuitRewindInterval = 48f;
        private const float AttackDelayAfterEating = 3.8f;
        private const float TurnRate = 450f;
        private const float ChaseSpeed = 2.25f;
        private const float WalkProbe = .40f;
        private enum State { Buried, WindUp, Guard, Attack, Grab, Retreat, Bite, Recover, Stunned }

        [SerializeField] private Animator animator;
        [SerializeField] private Transform grip;
        [SerializeField] private Transform mouth;
        [SerializeField] private Transform carrySocket;
        [SerializeField] private Transform lure;
        [SerializeField, ColorUsage(false, true)] private Color pursuitEyeColor = new(4f, .20f, .08f);

        private CharacterController body;
        private NutcrackerMovement motion;
        private readonly NutcrackerPatrol patrol = new();
        private Pose home;
        private State state;
        private string currentClip;
        private float timeInState;
        private float clipTime;
        private float nextEscapeAttempt;
        private float attackCooldown;
        private float timeToRewind;
        private bool diggingOut;
        private Vector3 tunnelExit;
        private float nextCut;
        private float tunnelStall;
        private Vector3 tunnelHeading;
        private float tunnelBest;
        private float sightGrace;
        private float timeInView;
        private Vector3 lastSeenPosition;
        private Vector3 previousDig, heardFeet, scanHeading, lastSeenHeading;
        private float nextAlertSound;
        private float digWindow, investigationTravel, investigationScan;
        private bool Investigating => investigationTravel > 0f || investigationScan > 0f;
        private Vector3 steeringHeading;
        private Vector3 blockedHeading;
        private float steeringHold;
        private float blockedFor;
        private float blockedCooldown;
        private int bypassSide;
        private float bypassCommit;
        private readonly List<Vector3> walkingRoute = new();
        private int walkingWaypoint;
        private Vector3 routeTarget;
        private float routeBestDistance;
        private float timeWithoutProgress;
        private float nextPatrolCut;
        private Vector3 patrolExit;
        private float patrolExitBest;
        private float patrolExitStall;
        private float stepTravel;
        private bool acted;
        private Vector3 lungeDirection;
        private float lungeRemaining;
        private bool swingConnected;
        private Vector3 retreatDirection;
        private Transform leftPupil;
        private Transform rightPupil;
        private Transform face;
        private Vector3 leftPupilRest;
        private Vector3 rightPupilRest;
        private Vector3 faceRight;
        private Vector3 faceUp;
        private Vector3 faceForward;
        private Vector3 gazeTarget;
        private bool hasGazeTarget;
        private Vector2 pupilShift;
        private Renderer leftEye, rightEye;
        private MaterialPropertyBlock eyeProperties;
        private bool eyesGlowing;

        internal Transform Lure => lure;
        internal bool IsAwake => body != null && body.enabled && state != State.Buried;
        // Same condition the statistics count as a chase: the eyes glow while it hunts the player.
        internal bool IsChasing => IsAwake && state != State.Stunned && sightGrace > 0f;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            motion = new NutcrackerMovement(body);
            home = new Pose(transform.position, transform.rotation);
            FindPupils();
        }

        private void FindPupils()
        {
            if (animator == null)
                return;

            foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Pupil.L")
                    leftPupil = bone;
                else if (bone.name == "Pupil.R")
                    rightPupil = bone;
            }
            if (leftPupil == null || rightPupil == null || leftPupil.parent != rightPupil.parent)
                return;

            face = leftPupil.parent;
            leftPupilRest = leftPupil.localPosition;
            rightPupilRest = rightPupil.localPosition;
            faceRight = (rightPupilRest - leftPupilRest).normalized;
            faceUp = Vector3.ProjectOnPlane(face.InverseTransformDirection(transform.up), faceRight).normalized;
            faceForward = Vector3.Cross(faceRight, faceUp);
            if (Vector3.Dot(faceForward, face.InverseTransformDirection(transform.forward)) < 0f)
                faceForward = -faceForward;
            leftEye = leftPupil.GetComponent<Renderer>();
            rightEye = rightPupil.GetComponent<Renderer>();
            eyeProperties = new MaterialPropertyBlock();
        }

        internal Vector3 HomePosition => home.position;
        internal void SetHome(Pose spawn) => home = spawn;

        internal void ResetEncounter()
        {
            body.enabled = false;
            transform.SetPositionAndRotation(home.position, home.rotation);
            motion.Reset();
            patrol.Reset(home.position);
            nextEscapeAttempt = 0f;
            attackCooldown = 0f;
            timeToRewind = RewindInterval;
            diggingOut = false;
            tunnelStall = nextCut = 0f;
            nextPatrolCut = 0f;
            patrolExit = Vector3.zero;
            patrolExitStall = 0f;
            stepTravel = 0f;
            sightGrace = timeInView = 0f;
            digWindow = investigationTravel = investigationScan = 0f;
            lastSeenHeading = transform.forward;
            lastSeenPosition = home.position;
            steeringHold = 0f;
            blockedFor = 0f;
            blockedCooldown = 0f;
            bypassSide = 1;
            bypassCommit = 0f;
            walkingRoute.Clear();
            timeWithoutProgress = 0f;
            routeBestDistance = float.PositiveInfinity;
            currentClip = null;
            hasGazeTarget = false;
            pupilShift = Vector2.zero;
            PlacePupils();
            SetEyesGlowing(false);
            Enter(State.Buried, "Idle");
        }

        internal void Stop()
        {
            hasGazeTarget = false;
            sightGrace = timeInView = digWindow = investigationTravel = investigationScan = 0f;
            SetEyesGlowing(false);
            Enter(State.Recover, "Idle");
        }

        internal bool TryStun()
        {
            if (!IsAwake || state == State.Stunned)
                return false;

            hasGazeTarget = false;
            sightGrace = timeInView = digWindow = investigationTravel = investigationScan = 0f;
            SetEyesGlowing(false);
            ClearPursuitRoute();
            Enter(State.Stunned, "Idle");
            return true;
        }

        internal void HearDig(SnowVolume snow, Vector3 feet, bool quiet, SnowSurface surface)
        {
            if (state == State.Buried || diggingOut)
                return;

            float hearingRange = quiet ? QuietDigHearingRange : DigHearingRange;
            float muffledRange = quiet ? QuietMuffledDigRange : MuffledDigRange;
            float impact = surface == SnowSurface.Loose ? 1f : surface == SnowSurface.Packed ? 1.24f : 1.36f;
            hearingRange *= impact;
            muffledRange *= impact;
            Vector3 sound = feet + Vector3.up * (quiet ? .42f : .74f);
            if (!CanHear(snow, sound, hearingRange, muffledRange))
                return;

            bool repeated = digWindow > 0f && (previousDig - feet).sqrMagnitude <= 2.4f * 2.4f;
            previousDig = feet;
            digWindow = DigRepeatWindow;
            if (!repeated)
                return;

            digWindow = 0f;
            InvestigateAt(feet);
        }

        internal void HearOrnamentShatter(SnowVolume snow, Vector3 impact)
        {
            if (state != State.Buried && !diggingOut &&
                CanHear(snow, impact + Vector3.up * .12f, ShatterHearingRange, MuffledShatterRange))
                InvestigateAt(impact);
        }

        internal void HearFootstep(SnowVolume snow, Vector3 feet)
        {
            if (state == State.Guard && !diggingOut && !Investigating && sightGrace <= 0f &&
                CanHear(snow, feet + Vector3.up * .20f, FootstepHearingRange, MuffledFootstepRange))
                InvestigateAt(feet);
        }

        private bool CanHear(SnowVolume snow, Vector3 sound, float range, float muffledRange)
        {
            Vector3 ear = transform.position + Vector3.up * ChestHeight;
            Vector3 offset = sound - ear;
            float distance = offset.magnitude;
            if (distance > range)
                return false;
            Vector3 direction = offset.normalized;
            return !snow.HitsIce(ear, direction, distance) &&
                (distance <= muffledRange || !snow.FindObstruction(ear, direction, distance, .055f, out _));
        }

        private void InvestigateAt(Vector3 feet)
        {
            if (!Investigating && Time.time >= nextAlertSound)
            {
                nextAlertSound = Time.time + 4f;
                GameAudio.Play(SoundCue.NutAlert, gameObject);
            }
            if (!Investigating)
            {
                patrol.Interrupt();
                ClearPursuitRoute();
            }
            heardFeet = feet;
            investigationTravel = InvestigateTime;
            investigationScan = 0f;
        }

        internal void Tick(SnowVolume snow, Bounds player, SnowballRun run, float delta)
        {
            float step = Mathf.Min(delta, .05f);
            if (state == State.Stunned)
            {
                StepMotion(snow, run, Vector3.zero, step);
                timeInState += delta;
                if (timeInState >= SnowballStunTime && !motion.IsTraversing)
                    Enter(State.Guard, "Idle");
                return;
            }
            attackCooldown = Mathf.Max(0f, attackCooldown - delta);
            digWindow = Mathf.Max(0f, digWindow - delta);
            Vector3 offset = player.center - transform.position;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            float sightRange = state == State.Buried ? AlertRange : PursuitRange;
            Vector3 headTarget = player.center + Vector3.up * (.65f * player.extents.y);
            bool withinSight = offset.sqrMagnitude < sightRange * sightRange &&
                Vector3.Angle(transform.forward, flat) <= SightHalfAngle;
            bool seesHead = withinSight && state != State.Buried && SeesPlayer(snow, run, headTarget, sightRange);
            bool visible = seesHead || (withinSight && SeesPlayer(snow, run, player.center, sightRange));
            timeInView = visible ? Mathf.Min(SightRecognitionTime, timeInView + delta) : 0f;
            bool canSee = timeInView >= SightRecognitionTime;
            bool inAttackRange = flat.sqrMagnitude <= AttackRange * AttackRange &&
                Mathf.Abs(offset.y - ChestHeight) <= AttackHeight;
            bool hadSight = hasGazeTarget;
            bool wasPursuing = sightGrace > 0f;
            hasGazeTarget = canSee && state != State.Buried;
            gazeTarget = seesHead ? headTarget : player.center;
            sightGrace = canSee ? SearchTime : Mathf.Max(0f, sightGrace - delta);
            run.Statistics.TrackChase(delta, sightGrace > 0f);
            if (wasPursuing && sightGrace <= 0f)
                run.Statistics.ChasesEscaped++;
            if (state != State.Buried && state != State.WindUp)
            {
                float rewindRate = sightGrace > 0f ? RewindInterval / PursuitRewindInterval : 1f;
                timeToRewind = Mathf.Max(0f, timeToRewind - delta * rewindRate);
            }
            if (canSee)
            {
                patrol.Interrupt();
                if (Investigating)
                    ClearPursuitRoute();
                investigationTravel = investigationScan = 0f;
                Vector3 change = Vector3.ProjectOnPlane(player.center - lastSeenPosition, Vector3.up);
                if (!hadSight || change.sqrMagnitude > .0016f)
                    lastSeenHeading = hadSight ? change.normalized :
                        flat.sqrMagnitude > .025f ? flat.normalized : transform.forward;
                lastSeenPosition = player.center;
                diggingOut = false;
            }
            SetEyesGlowing(state != State.Buried && sightGrace > 0f);
            if (motion.IsTraversing || (state != State.Attack && TryEscapePit(snow, step)))
            {
                StepMotion(snow, run, Vector3.zero, step);
                return;
            }

            timeInState += delta;
            Vector3 movement = Vector3.zero;
            bool strike = false;
            switch (state)
            {
                case State.Buried:
                    if (canSee || run.TreeStage >= 1)
                    {
                        body.enabled = true;
                        diggingOut = !canSee;
                        if (diggingOut)
                        {
                            tunnelExit = snow.FindConnectedExit(run.TreeTarget, transform.position);
                            tunnelBest = float.PositiveInfinity;
                        }
                        Turn(diggingOut ? tunnelExit - transform.position : flat, 1f);
                        Enter(State.WindUp, "WindUp", 1.35f);
                    }
                    return;
                case State.WindUp:
                    if (diggingOut)
                        Turn(tunnelExit - transform.position, step);
                    else if (sightGrace > 0f)
                        Turn(lastSeenPosition - transform.position, step);
                    if (timeInState >= clipTime)
                        Enter(State.Guard, "Idle");
                    break;
                case State.Guard:
                    if (diggingOut)
                    {
                        movement = DigTowardExit(snow, run.TreeTarget, step);
                        break;
                    }
                    if (timeToRewind <= 0f && motion.CanPlan && !Investigating)
                    {
                        Enter(State.WindUp, "WindUp", 1.15f);
                        break;
                    }
                    if (canSee && inAttackRange)
                    {
                        Turn(flat, step);
                        if (attackCooldown <= 0f && Vector3.Angle(transform.forward, flat) <= 24f)
                            Enter(State.Attack, "Attack", CloseAttackSpeed);
                    }
                    else if (canSee && attackCooldown <= 0f && motion.CanPlan &&
                        flat.sqrMagnitude > AttackRange * AttackRange && flat.sqrMagnitude <= LungeRange * LungeRange &&
                        Mathf.Abs(offset.y - ChestHeight) <= AttackHeight &&
                        CanLungeStep(snow, flat.normalized, .23f))
                    {
                        Turn(flat, step);
                        if (Vector3.Angle(transform.forward, flat) <= 16f)
                        {
                            Enter(State.Attack, "LungeAttack");
                            lungeDirection = flat.normalized;
                            lungeRemaining = LungeDistance;
                        }
                    }
                    else
                    {
                        if (!canSee && Investigating)
                        {
                            movement = Investigate(snow, step);
                            break;
                        }
                        bool closeBehindSnow = !canSee && sightGrace > 0f &&
                            (player.center - lastSeenPosition).sqrMagnitude < 1f &&
                            flat.sqrMagnitude < BreachHearingRange * BreachHearingRange &&
                            (transform.position - home.position).sqrMagnitude < HearingLeash * HearingLeash &&
                            motion.CanBreakThinSnow(snow, flat.normalized);
                        if (canSee || closeBehindSnow || sightGrace > 0f)
                        {
                            if (!canSee) patrol.Interrupt();
                            Vector3 target = canSee || closeBehindSnow ? player.center : lastSeenPosition;
                            Vector3 targetFeet = target - Vector3.up * player.extents.y;
                            if (!canSee && NearSearchPoint(targetFeet))
                                LookAround(lastSeenHeading, SearchTime - sightGrace, step);
                            else
                                movement = MoveTo(snow, targetFeet, ChaseSpeed, step);
                        }
                        else if (motion.CanPlan)
                        {
                            Vector3 direction = patrol.Tick(snow, motion, transform.position, run.TreeTarget, step);
                            if (patrol.LeavingTree)
                                movement = LeaveTree(snow, run.TreeTarget, step);
                            else
                            {
                                patrolExit = Vector3.zero;
                                if (direction.sqrMagnitude > .01f)
                                    movement = Walk(direction, 1.48f, step);
                                else if (patrol.NeedsTreeApproach)
                                    movement = ApproachTree(snow, run.TreeTarget, step);
                            }
                        }
                    }
                    break;
                case State.Attack:
                    bool lunging = currentClip == "LungeAttack";
                    if (!lunging && timeInState < clipTime * .15f)
                        Turn(flat, step);
                    if (lunging && !acted)
                        movement = LungeStep(snow, flat, delta, step);
                    strike = !acted && timeInState >= clipTime * (lunging ? LungeContact : .44f);
                    if (acted && timeInState >= clipTime)
                    {
                        bool canGrab = swingConnected && run.CanStealToy;
                        Enter(canGrab ? State.Grab : State.Recover, canGrab ? "Grab" : "Idle");
                    }
                    break;
                case State.Grab:
                    if (run.TryGetTheftTarget(out Vector3 toy))
                        Turn(toy - transform.position, step);
                    if (!acted && timeInState >= clipTime * .42f)
                    {
                        acted = true;
                        if (run.TryGetTheftTarget(out toy) && HasClearView(snow, toy, 2.5f))
                            run.StealToy(carrySocket);
                    }
                    if (timeInState >= clipTime)
                    {
                        retreatDirection = flat.sqrMagnitude > .01f ? -flat.normalized : -transform.forward;
                        Enter(run.HasStolenToy ? State.Retreat : State.Recover, run.HasStolenToy ? "Walk" : "Idle");
                    }
                    break;
                case State.Retreat:
                    if (!run.HasStolenToy)
                        Enter(State.Recover, "Idle");
                    else if (timeInState >= RetreatTime)
                        Enter(State.Bite, "Bite");
                    else
                        movement = ChooseStep(snow, retreatDirection, 1.42f, step);
                    break;
                case State.Bite:
                    if (!acted && timeInState >= clipTime * .24f)
                    {
                        acted = true;
                        run.ConsumeStolenToy();
                    }
                    if (timeInState >= clipTime)
                        Enter(State.Recover, "Idle");
                    break;
                case State.Recover:
                    if (timeInState >= RecoveryTime)
                        Enter(State.Guard, "Idle");
                    break;
            }

            StepMotion(snow, run, movement, step);
            if (strike && state == State.Attack)
            {
                acted = true;
                flat = Vector3.ProjectOnPlane(player.center - transform.position, Vector3.up);
                swingConnected = CanLandSwing(snow, run, player.center, flat) && run.ReceiveNutcrackerHit();
            }
        }

        private Vector3 Investigate(SnowVolume snow, float delta)
        {
            if (investigationTravel > 0f)
            {
                investigationTravel = Mathf.Max(0f, investigationTravel - delta);
                if (NearSearchPoint(heardFeet, .75f))
                {
                    investigationTravel = 0f;
                    investigationScan = ScanTime;
                    scanHeading = transform.forward;
                    ClearPursuitRoute();
                }
                else if (investigationTravel > 0f)
                    return MoveTo(snow, heardFeet, 1.76f, delta);
                else
                    ClearPursuitRoute();
            }

            if (investigationScan > 0f)
            {
                investigationScan = Mathf.Max(0f, investigationScan - delta);
                LookAround(scanHeading, ScanTime - investigationScan, delta);
            }
            return Vector3.zero;
        }

        private bool NearSearchPoint(Vector3 feet, float radius = .55f)
        {
            Vector3 offset = feet - transform.position;
            return Mathf.Abs(offset.y) < .68f && offset.x * offset.x + offset.z * offset.z < radius * radius;
        }

        private void LookAround(Vector3 heading, float elapsed, float delta)
        {
            float angle = Mathf.Sin(elapsed * 2.4f) * 78f;
            Turn(Quaternion.Euler(0f, angle, 0f) * heading, delta);
        }

        private void ClearPursuitRoute()
        {
            walkingRoute.Clear();
            routeBestDistance = float.PositiveInfinity;
            timeWithoutProgress = 0f;
            steeringHold = blockedFor = blockedCooldown = bypassCommit = 0f;
        }

        private Vector3 MoveTo(SnowVolume snow, Vector3 targetFeet, float speed, float delta)
        {
            if (sightGrace > 0f && timeWithoutProgress > .64f &&
                motion.TryOpenSnowDescent(snow, targetFeet, out Vector3 descent))
            {
                ClearPursuitRoute();
                return motion.IsTraversing ? Vector3.zero : Walk(descent, speed, delta);
            }
            if (motion.TryJumpUpSnow(snow, targetFeet))
            {
                ClearPursuitRoute();
                return Vector3.zero;
            }
            if (TryFollowWalkingRoute(snow, targetFeet, speed, delta, out Vector3 movement))
                return movement;

            if (motion.TryFollowDrop(snow, targetFeet, out Vector3 approach) ||
                motion.TryReachRaisedFloor(snow, targetFeet, out approach))
            {
                if (motion.IsTraversing)
                    ClearPursuitRoute();
                return motion.IsTraversing || approach.sqrMagnitude <= .0036f
                    ? Vector3.zero : ChooseStep(snow, approach, speed, delta);
            }

            Vector3 heading = Vector3.ProjectOnPlane(targetFeet - transform.position, Vector3.up);
            return heading.sqrMagnitude <= .12f ? Vector3.zero : ChooseStep(snow, heading, speed, delta);
        }

        private void SetEyesGlowing(bool glowing)
        {
            if (eyeProperties == null || eyesGlowing == glowing)
                return;

            eyesGlowing = glowing;
            eyeProperties.SetColor(EyeEmission, glowing ? pursuitEyeColor : Color.black);
            if (leftEye != null) leftEye.SetPropertyBlock(eyeProperties);
            if (rightEye != null) rightEye.SetPropertyBlock(eyeProperties);
        }

        private Vector3 ApproachTree(SnowVolume snow, Vector3 tree, float delta)
        {
            Vector3 heading = Vector3.ProjectOnPlane(tree - transform.position, Vector3.up).normalized;
            Vector3 target = tree - Vector3.up * .86f - heading * 1.15f;
            if (motion.TryFollowDrop(snow, target, out Vector3 approach) ||
                motion.TryOpenSnowDescent(snow, tree - Vector3.up * .86f + heading * .65f, out approach) ||
                motion.TryReachRaisedFloor(snow, target, out approach))
                return motion.IsTraversing ? Vector3.zero : ChooseStep(snow, approach, 1.48f, delta);
            return ChooseStep(snow, heading, 1.48f, delta);
        }

        private Vector3 LeaveTree(SnowVolume snow, Vector3 tree, float delta)
        {
            Vector3 feet = transform.position;
            float distance = Vector3.Distance(feet, patrolExit);
            if (distance < patrolExitBest - .16f)
            {
                patrolExitBest = distance;
                patrolExitStall = 0f;
            }
            patrolExitStall += delta;
            if (patrolExit == Vector3.zero || patrolExitStall > 3.8f)
            {
                patrolExit = PickTreeExit(snow, tree, feet, patrolExit);
                patrolExitBest = Vector3.Distance(feet, patrolExit);
                patrolExitStall = 0f;
            }

            Vector3 offset = patrolExit - feet;
            Vector3 heading = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            nextPatrolCut -= delta;
            if (nextPatrolCut <= 0f && !motion.WalkBlockedBySolid(snow, heading, 1.1f, out _) &&
                snow.Sample(feet + heading * .62f + Vector3.up * .86f) < .24f)
            {
                nextPatrolCut = .23f;
                float rise = Mathf.Clamp(offset.y / Mathf.Max(1f, Vector3.ProjectOnPlane(offset, Vector3.up).magnitude), -.45f, .45f);
                Vector3 cut = feet + heading * .65f + Vector3.up * (.64f + Mathf.Max(0f, rise) * .65f);
                snow.CarveNutcracker(cut, cut + Vector3.up * .78f, .62f);
            }
            if (motion.TryReachRaisedFloor(snow, patrolExit, out Vector3 approach) ||
                motion.TryFollowDrop(snow, patrolExit, out approach))
                return motion.IsTraversing ? Vector3.zero : ChooseStep(snow, approach, 1.48f, delta);
            return ChooseStep(snow, heading, 1.48f, delta);
        }

        private Vector3 PickTreeExit(SnowVolume snow, Vector3 tree, Vector3 feet, Vector3 rejected)
        {
            Vector3 hub = new(tree.x, feet.y, tree.z);
            Vector3 away = Vector3.ProjectOnPlane(tree - home.position, Vector3.up).normalized;
            if (away == Vector3.zero)
                away = transform.forward;
            Vector3 target = hub + away * 7.4f;
            float best = float.NegativeInfinity;
            for (int i = -4; i <= 4; i++)
            {
                Vector3 heading = Quaternion.Euler(0f, 24f * i, 0f) * away;
                Vector3 end = hub + heading * 7.4f;
                Vector3 offset = Vector3.ProjectOnPlane(end - feet, Vector3.up);
                float distance = offset.magnitude;
                Vector3 path = offset.normalized;
                float score = -.12f * Mathf.Abs(i);
                if (rejected != Vector3.zero)
                    score -= .75f * Mathf.Max(0f, 6f - Vector3.Distance(end, rejected));
                for (float step = .65f; step <= distance; step += .55f)
                {
                    Vector3 point = feet + path * step;
                    Vector3 chest = point + Vector3.up * ChestHeight;
                    float density = snow.Sample(chest);
                    if (snow.HasFixedObstacle(chest, .32f) || (density <= 0f && snow.SurfaceAt(chest) == SnowSurface.Ice))
                    {
                        score -= 14f + (distance - step);
                        break;
                    }
                    score += density > .28f ? 1f : snow.SurfaceAt(chest) == SnowSurface.Packed ? -.54f : .07f;
                    if (snow.Sample(point - Vector3.up * .48f) > .12f && !motion.HasFooting(snow, point))
                        score -= .45f;
                }
                if (score <= best)
                    continue;
                best = score;
                target = end;
            }
            return target;
        }

        private Vector3 DigTowardExit(SnowVolume snow, Vector3 tree, float delta)
        {
            Vector3 feet = transform.position;
            Vector3 offset = tunnelExit - feet;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            if (flat.sqrMagnitude < 1.96f && Mathf.Abs(offset.y) < 1.2f &&
                (flat.sqrMagnitude < .36f || motion.WalkBlockedBySolid(snow, flat.normalized, .94f, out _)) &&
                (offset.sqrMagnitude < .01f || !snow.FindObstruction(feet + Vector3.up * ChestHeight,
                    offset.normalized, offset.magnitude, .22f, out _)))
            {
                diggingOut = false;
                return Vector3.zero;
            }

            if (offset.magnitude < tunnelBest - .25f)
            {
                tunnelBest = offset.magnitude;
                tunnelStall = 0f;
            }
            tunnelStall += delta;
            nextCut -= delta;
            if (nextCut <= 0f)
            {
                nextCut = .19f;
                if (tunnelStall > 2.5f)
                {
                    tunnelExit = snow.FindConnectedExit(tree, feet);
                    tunnelBest = float.PositiveInfinity;
                    tunnelStall = 0f;
                    bypassSide = -bypassSide;
                    return Vector3.zero;
                }
                float rise = Mathf.Clamp(offset.y / Mathf.Max(flat.magnitude, 1f), -.52f, .52f);
                Vector3 forward = flat.sqrMagnitude > .01f ? flat.normalized : transform.forward;
                tunnelHeading = Vector3.zero;
                // Try straight ahead, then alternate sides. Leave snow under the feet
                // when crossing above a lower chamber instead of opening a shaft.
                for (int i = 0; i <= 10; i++)
                {
                    float angle = ((i + 1) / 2) * 30f * (i % 2 == 0 ? -1 : 1) * bypassSide;
                    Vector3 candidate = Quaternion.Euler(0, angle, 0) * forward;
                    if (motion.WalkBlockedBySolid(snow, candidate, .94f, out _) ||
                        (flat.magnitude > 1.6f && !HasTunnelFloor(candidate, .85f) && !HasTunnelFloor(candidate, 1.45f)))
                        continue;
                    tunnelHeading = candidate;
                    if (angle != 0f)
                        bypassSide = angle > 0f ? 1 : -1;
                    break;
                }
                if (tunnelHeading != Vector3.zero)
                {
                    Vector3 cut = feet + tunnelHeading * .68f + Vector3.up * (.64f + Mathf.Max(0f, rise) * .68f);
                    snow.CarveNutcracker(cut, cut + Vector3.up * .74f, .60f);
                }
                else if (motion.TryFollowDrop(snow, tunnelExit, out Vector3 descent))
                    return motion.IsTraversing ? Vector3.zero : Walk(descent, 1.32f, delta);

                bool HasTunnelFloor(Vector3 direction, float distance)
                {
                    Vector3 predicted = feet + direction * distance + Vector3.up * (rise * distance);
                    return snow.Sample(predicted - Vector3.up * .47f) <= .05f || motion.HasFooting(snow, predicted);
                }
            }
            return Walk(tunnelHeading, 1.32f, delta);
        }

        private void StepMotion(SnowVolume snow, SnowballRun run, Vector3 movement, float delta)
        {
            bool traversing = motion.IsTraversing;
            if (traversing)
            {
                Turn(motion.JumpHeading, delta);
                string clip = motion.Animation;
                if (currentClip != clip)
                {
                    AnimationClip animation = Array.Find(animator.runtimeAnimatorController.animationClips, entry => entry.name == clip);
                    Play(clip, animation == null ? 1f : animation.length / Mathf.Max(.12f, motion.AnimationTime));
                }
            }
            Vector3 positionBefore = transform.position;
            motion.Step(snow, movement, delta);
            Vector3 planar = Vector3.ProjectOnPlane(transform.position - positionBefore, Vector3.up);
            if (!traversing && motion.CanPlan && movement.sqrMagnitude > .000001f)
            {
                stepTravel += planar.magnitude;
                if (stepTravel >= 1.04f)
                {
                    stepTravel -= 1.04f;
                    GameAudio.Play(SoundCue.NutStep, gameObject);
                }
            }
            FollowProgress(movement, planar, delta);
            if (motion.FellIntoPit)
            {
                run.DropStolenToy();
                steeringHold = 0f;
                bypassCommit = 0f;
                walkingRoute.Clear();
                timeWithoutProgress = 0f;
                if (state != State.Stunned)
                    Enter(State.Guard, "Idle");
            }
            else if (traversing && !motion.IsTraversing)
                Play("Idle");
            else if (!motion.IsTraversing && (state == State.Guard || state == State.Retreat))
                Play(planar.sqrMagnitude > .000004f ? "Walk" : "Idle");
        }

        private void FollowProgress(Vector3 attempted, Vector3 actual, float delta)
        {
            if (attempted.sqrMagnitude < .00001f || Vector3.Dot(actual, attempted) >= attempted.sqrMagnitude * .24f)
            {
                blockedFor = Mathf.Max(0f, blockedFor - delta * 2f);
                return;
            }

            blockedFor += delta;
            if (blockedFor >= (motion.ShovingProp ? .78f : .45f))
            {
                blockedHeading = attempted.normalized;
                blockedCooldown = .90f;
                steeringHold = 0f;
                blockedFor = 0f;
                if (bypassCommit <= 0f)
                    bypassSide = -bypassSide;
            }
        }

        private bool TryEscapePit(SnowVolume snow, float delta)
        {
            if (!motion.NeedsEscape || !motion.CanPlan)
                return false;
            nextEscapeAttempt -= delta;
            if (nextEscapeAttempt > 0f)
                return false;

            nextEscapeAttempt = .24f;
            Vector3 direction = motion.EscapeDirection(transform.forward);
            for (int i = 0; i < 8; i++)
            {
                Vector3 side = Quaternion.Euler(0f, i * 45f, 0f) * direction;
                if (!motion.TryJump(snow, side, true))
                    continue;

                Turn(side, 1f);
                return true;
            }
            return false;
        }

        private bool TryFollowWalkingRoute(SnowVolume snow, Vector3 target, float speed, float delta, out Vector3 movement)
        {
            movement = Vector3.zero;
            float distance = Vector3.Distance(transform.position, target);
            if ((target - routeTarget).sqrMagnitude > .81f || distance < routeBestDistance - .45f)
            {
                if ((target - routeTarget).sqrMagnitude > .81f)
                    walkingRoute.Clear();
                routeTarget = target;
                routeBestDistance = distance;
                timeWithoutProgress = 0f;
            }

            if (walkingRoute.Count == 0)
            {
                timeWithoutProgress += delta;
                if (timeWithoutProgress < 1.1f)
                    return false;

                timeWithoutProgress = 0f;
                walkingWaypoint = 0;
                if (!motion.FindWalkingRoute(snow, target, walkingRoute))
                    return false;
            }

            Vector3 direction = Vector3.ProjectOnPlane(walkingRoute[walkingWaypoint] - transform.position, Vector3.up);
            if (direction.sqrMagnitude < .05f)
            {
                walkingWaypoint++;
                if (walkingWaypoint == walkingRoute.Count)
                {
                    walkingRoute.Clear();
                    return false;
                }
                direction = Vector3.ProjectOnPlane(walkingRoute[walkingWaypoint] - transform.position, Vector3.up);
            }

            if (TryWalk(snow, direction.normalized))
            {
                movement = Walk(direction.normalized, speed, delta);
                return true;
            }
            walkingRoute.Clear();
            return false;
        }

        private bool CanLungeStep(SnowVolume snow, Vector3 direction, float distance)
        {
            Vector3 feet = transform.position;
            Vector3 next = feet + direction * distance;
            Vector3 center = Vector3.up * .62f;
            return !motion.WalkBlockedBySolid(snow, direction, distance, out _) &&
                !snow.MovesIntoIce(feet + center, next + center, body.radius) &&
                motion.WalkClearance(snow, next) && motion.HasFooting(snow, next);
        }

        private Vector3 LungeStep(SnowVolume snow, Vector3 target, float delta, float step)
        {
            float start = clipTime * LungeStart;
            float end = clipTime * LungeContact;
            float progress = Mathf.InverseLerp(start, end, timeInState);
            float previous = Mathf.InverseLerp(start, end, timeInState - Mathf.Min(delta, step));
            float travel = LungeDistance * (Mathf.SmoothStep(0f, 1f, progress) - Mathf.SmoothStep(0f, 1f, previous));
            float space = Vector3.Dot(target, lungeDirection) - (AttackRange - .10f);
            travel = Mathf.Min(travel, Mathf.Min(lungeRemaining, space));
            if (travel <= 0f)
                return Vector3.zero;
            if (!motion.CanPlan || !CanLungeStep(snow, lungeDirection, travel))
            {
                lungeRemaining = 0f;
                return Vector3.zero;
            }
            lungeRemaining -= travel;
            return lungeDirection * travel;
        }

        private bool CanLandSwing(SnowVolume snow, SnowballRun run, Vector3 target, Vector3 flat)
        {
            Vector3 chest = transform.position + Vector3.up * ChestHeight;
            Vector3 offset = target - chest;
            if (flat.sqrMagnitude > SwingReach * SwingReach || Mathf.Abs(offset.y) > SwingHeight ||
                Vector3.Angle(transform.forward, flat) > SwingHalfAngle)
                return false;

            float distance = offset.magnitude;
            if (!HasClearView(snow, target, distance))
                return false;

            return !snow.RaycastSolid(chest, offset.normalized, distance, transform, out RaycastHit hit) ||
                run.IsPlayerCollider(hit.collider);
        }

        private bool HasClearView(SnowVolume snow, Vector3 target, float reach = AlertRange)
        {
            Vector3 chest = transform.position + Vector3.up * ChestHeight;
            Vector3 offset = target - chest;
            float distance = offset.magnitude;
            if (distance > reach)
                return false;
            Vector3 direction = offset.normalized;
            return !snow.HitsIce(chest, direction, distance) &&
                !snow.FindObstruction(chest, direction, distance, .055f, out _);
        }

        private bool SeesPlayer(SnowVolume snow, SnowballRun run, Vector3 target, float reach)
        {
            if (!HasClearView(snow, target, reach))
                return false;

            Vector3 chest = transform.position + Vector3.up * ChestHeight;
            Vector3 offset = target - chest;
            return !snow.RaycastSolid(chest, offset.normalized, offset.magnitude, transform, out RaycastHit hit) ||
                run.IsPlayerCollider(hit.collider);
        }

        private Vector3 ChooseStep(SnowVolume snow, Vector3 direction, float speed, float delta)
        {
            Vector3 heading = direction.normalized;
            steeringHold -= delta;
            blockedCooldown -= delta;
            bypassCommit -= delta;
            // Leaving a recess can require taking a few steps away from the target.
            if (steeringHold > 0f && TryWalk(snow, steeringHeading))
                return Walk(steeringHeading, speed, delta);

            steeringHold = 0f;
            if (TryWalk(snow, heading))
                return Walk(heading, speed, delta);

            if (IsRecentlyBlocked(heading) && motion.TryHopOverSnow(snow, heading))
                return Vector3.zero;

            if (!IsRecentlyBlocked(heading) &&
                motion.TryJump(snow, heading, motion.HasFooting(snow, transform.position + heading * WalkProbe)))
            {
                Turn(heading, delta);
                return Vector3.zero;
            }

            if (motion.WalkBlockedBySolid(snow, heading, WalkProbe, out Vector3 wallNormal))
            {
                Vector3 tangent = Vector3.Cross(Vector3.up, wallNormal) * bypassSide;
                if (!TryWalk(snow, tangent))
                {
                    tangent = -tangent;
                    if (bypassCommit <= 0f && TryWalk(snow, tangent))
                        bypassSide = -bypassSide;
                    else
                        tangent = Vector3.zero;
                }
                if (tangent.sqrMagnitude > .5f)
                {
                    return WalkAround(tangent, speed, delta);
                }
            }

            int sides = bypassCommit > 0f ? 1 : 2;
            for (int candidateSide = 0; candidateSide < sides; candidateSide++)
            {
                int side = candidateSide == 0 ? bypassSide : -bypassSide;
                for (int i = 0; i < 5; i++)
                {
                    float angle = (35f + i * 31f) * side;
                    Vector3 candidate = Quaternion.Euler(0f, angle, 0f) * heading;
                    if ((bypassCommit > 0f && Vector3.Dot(candidate, steeringHeading) < -.15f) ||
                        !TryWalk(snow, candidate))
                        continue;

                    bypassSide = side;
                    return WalkAround(candidate, speed, delta);
                }
            }
            return Vector3.zero;
        }

        private Vector3 WalkAround(Vector3 direction, float speed, float delta)
        {
            steeringHeading = direction;
            steeringHold = .74f;
            if (bypassCommit <= 0f)
                bypassCommit = 1.8f;
            return Walk(direction, speed, delta);
        }

        private bool TryWalk(SnowVolume snow, Vector3 direction)
        {
            if (direction.sqrMagnitude < .01f || IsRecentlyBlocked(direction) ||
                motion.WalkBlockedBySolid(snow, direction, WalkProbe, out _))
                return false;

            Vector3 feet = transform.position;
            Vector3 next = feet + direction * WalkProbe;
            if (snow.MovesIntoIce(feet + Vector3.up * .62f, next + Vector3.up * .62f, body.radius))
                return false;

            if (motion.TrySnowAscent(snow, feet, next, out Vector3 slope) &&
                !snow.MovesIntoIce(feet + Vector3.up * .62f, slope + Vector3.up * .62f, body.radius))
                return true;

            bool hasRoom = motion.WalkClearance(snow, next);
            bool squeezing = !hasRoom && motion.CanBreakThinSnow(snow, direction);
            if ((!hasRoom && !squeezing) || (motion.CanPlan && !motion.HasFooting(snow, next) &&
                !(squeezing && motion.HasFooting(snow, feet + direction * .13f))))
                return false;

            if (squeezing)
                motion.MakeWalkingRoom(snow, direction);
            return true;
        }

        private bool IsRecentlyBlocked(Vector3 direction) =>
            blockedCooldown > 0f && Vector3.Dot(blockedHeading, direction) > .94f;

        private Vector3 Walk(Vector3 direction, float speed, float delta)
        {
            Turn(direction, delta);
            float alignment = Vector3.Dot(transform.forward, direction);
            return direction * (speed * delta * Mathf.InverseLerp(.25f, .90f, alignment));
        }

        private void Turn(Vector3 direction, float delta)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > .0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), TurnRate * delta);
        }

        private void Enter(State next, string clip, float speed = 1f)
        {
            if (next == State.Recover && state != State.Recover)
                attackCooldown = state == State.Bite ? AttackDelayAfterEating : TimeBetweenAttacks;
            if (next == State.WindUp)
                timeToRewind = RewindInterval;
            state = next;
            timeInState = 0f;
            acted = false;
            swingConnected = false;
            lungeRemaining = 0f;
            Play(clip, speed);
            switch (next)
            {
                case State.WindUp: GameAudio.Play(SoundCue.NutWindup, gameObject); break;
                case State.Attack: GameAudio.Play(SoundCue.NutAttack, gameObject); break;
                case State.Grab: GameAudio.Play(SoundCue.NutGrab, gameObject); break;
                case State.Bite: GameAudio.Play(SoundCue.NutBite, gameObject); break;
            }
            clipTime = Array.Find(animator.runtimeAnimatorController.animationClips, animation => animation.name == clip).length / speed;
        }

        private void Play(string clip, float speed = 1f)
        {
            int animation = Animator.StringToHash("Base Layer." + clip);
            if (!animator.HasState(0, animation))
            {
                clip = "Idle";
                animation = Animator.StringToHash("Base Layer.Idle");
            }
            if (currentClip == clip)
                return;
            currentClip = clip;
            animator.speed = speed;
            animator.Play(animation, 0, 0f);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit) => motion?.Push(hit);

        private void UpdateGaze(float delta)
        {
            if (face == null)
                return;

            Vector2 target = Vector2.zero;
            if (hasGazeTarget)
            {
                Vector3 eyeCenter = face.TransformPoint((leftPupilRest + rightPupilRest) * .5f);
                Vector3 direction = face.InverseTransformDirection((gazeTarget - eyeCenter).normalized);
                float depth = Mathf.Max(.35f, Vector3.Dot(direction, faceForward));
                target = Vector2.ClampMagnitude(new Vector2(
                    Vector3.Dot(direction, faceRight), Vector3.Dot(direction, faceUp)) / depth, 1f);
            }
            pupilShift = Vector2.Lerp(pupilShift, target, 1f - Mathf.Exp(-15f * delta));
            PlacePupils();
        }

        private void PlacePupils()
        {
            if (face == null)
                return;

            const float gazeRadius = .018f;
            Vector3 faceOffset = (faceRight * pupilShift.x + faceUp * pupilShift.y) * gazeRadius;
            Vector3 localOffset = face.InverseTransformVector(face.TransformDirection(faceOffset));
            leftPupil.localPosition = leftPupilRest + localOffset;
            rightPupil.localPosition = rightPupilRest + localOffset;
        }

        private void LateUpdate()
        {
            UpdateGaze(Time.deltaTime);
            if (motion.HoldingEdge)
            {
                Transform arm = grip.parent;
                Vector3 from = grip.position - arm.position;
                Vector3 to = motion.GrabPoint - arm.position;
                if (from.sqrMagnitude > .001f && to.sqrMagnitude > .001f)
                    arm.rotation = Quaternion.FromToRotation(from, to) * arm.rotation;
            }
            Transform hand = state == State.Bite ? mouth : grip;
            carrySocket.SetPositionAndRotation(hand.position, transform.rotation);
        }
    }
}
