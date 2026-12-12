using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace Snowball
{
    [RequireComponent(typeof(Camera), typeof(AudioSource))]
    [DisallowMultipleComponent]
    public sealed class SnowballPlayer : MonoBehaviour
    {
        private const float Clearance = .26f;
        private const float Reach = 2.45f;
        private const float DigRadius = .92f;
        private const float CrouchDigRadius = .67f;
        private const float DigInterval = .36f;

        [SerializeField] private Transform shovelGrip;
        [SerializeField] private GameObject shovelView;
        [SerializeField] private SnowballHud hud;
        [SerializeField] private SnowballMotor motor;
        [Header("Level")]
        [SerializeField] private Transform snowBlocks;
        [SerializeField] private Transform snowCavities;
        [SerializeField] private Material snowMaterial;
        [SerializeField] private Transform ornament;
        [SerializeField] private Transform[] additionalOrnaments = System.Array.Empty<Transform>();
        [SerializeField] private Transform ornamentSocket;
        [SerializeField] private Transform[] additionalOrnamentSockets = System.Array.Empty<Transform>();
        [SerializeField] private GiftBox[] gifts = System.Array.Empty<GiftBox>();
        [SerializeField] private Animator treeAnimator;
        [FormerlySerializedAs("enemy"), SerializeField] private Transform snowman;
        [FormerlySerializedAs("enemySnowball"), SerializeField] private Transform snowmanSnowball;
        [SerializeField] private Nutcracker nutcracker;
        [SerializeField] private Rigidbody droppedShovel;
        [SerializeField] private Rigidbody[] sceneProps = System.Array.Empty<Rigidbody>();
        [SerializeField] private Collider[] iceFoundations = System.Array.Empty<Collider>();
        [SerializeField] private Transform garlandBox;
        [SerializeField] private RoundLayout roundLayout = new();

        private SnowVolume snow;
        private SnowballRun run;
        private Garland garland;
        private AudioSource audioSource;
        private AudioClip crunch;
        private Vector3 shovelRestPosition;
        private Quaternion shovelRestRotation;
        private Vector3 startPosition;
        private Vector3 startBodyPosition;
        private Vector3 standingViewPosition;
        private Pose[] propStarts;
        private Quaternion startRotation;
        private float pitch, yaw, nextDig;
        private bool canDig;
        private bool striking;
        private float footstepDistance;
        private bool lastStepOnSnow = true;

        private void Start()
        {
            if (motor == null || snowBlocks == null || snowCavities == null || !snowCavities.IsChildOf(snowBlocks)
                || snowMaterial == null || ornament == null || ornamentSocket == null
                || snowman == null || snowmanSnowball == null || droppedShovel == null
                || treeAnimator == null || treeAnimator.runtimeAnimatorController == null
                || additionalOrnaments.Length != additionalOrnamentSockets.Length
                || System.Array.Exists(additionalOrnaments, item => item == null)
                || System.Array.Exists(additionalOrnamentSockets, socket => socket == null))
            {
                Debug.LogError("Assign the player motor and level references in the Inspector.", this);
                enabled = false;
                return;
            }

            audioSource = GetComponent<AudioSource>();
            crunch = MakeCrunch();
            if (shovelGrip != null)
                shovelGrip.GetLocalPositionAndRotation(out shovelRestPosition, out shovelRestRotation);
            transform.GetPositionAndRotation(out startPosition, out startRotation);
            standingViewPosition = transform.localPosition;
            startBodyPosition = motor.transform.position;
            propStarts = System.Array.ConvertAll(sceneProps, body => body != null
                ? new Pose(body.transform.localPosition, body.transform.localRotation) : default);
            snow = new SnowVolume(snowBlocks, snowCavities, snowMaterial, iceFoundations, roundLayout?.RegisterLocationCutouts());
            run = new SnowballRun(snow, transform, ornament, ornamentSocket, additionalOrnaments,
                additionalOrnamentSockets, treeAnimator, snowman, snowmanSnowball, motor.GetComponent<CharacterController>(),
                droppedShovel, nutcracker, gifts, roundLayout);
            if (garlandBox != null)
                garland = new Garland(snow, motor.transform, garlandBox);
            ResetPlayer();
            SetCursor(true);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (snow == null || keyboard == null || mouse == null)
                return;

            if (run.Finale.Active)
            {
                run.Tick(Time.deltaTime);
                return;
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCursor(false);
                return;
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                RestartRun();
                return;
            }

            if (run.CanStartNextNight && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                RestartRun(advanceNight: true);
                return;
            }

            if (run.IsOver)
                return;

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                    SetCursor(true);
                motor.Step(Vector3.zero, false, Mathf.Min(Time.deltaTime, .05f));
                return;
            }

            Vector2 look = mouse.delta.ReadValue() * 0.13f;
            yaw = Mathf.Repeat(yaw + look.x, 360f);
            pitch = Mathf.Clamp(pitch - look.y, -89.9f, 89.9f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            int previousSlot = run.ActiveSlot;
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
                run.SelectSlot(0);
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
                run.SelectSlot(1);
            else if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
                run.SelectSlot(2);

            if (run.ActiveSlot != previousSlot && run.CanDropHeldItem)
                hud?.ShowDropHint(run.ActiveSlot);

            if (keyboard.qKey.wasPressedThisFrame)
                run.DropHeldItem();

            motor.UpdateCrouch(keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            Vector3 eye = standingViewPosition - Vector3.up * motor.ViewDrop;
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, eye, 6f * Time.deltaTime);

            Vector3 hit = default;
            Ray shovelRay = new(transform.position, transform.forward);
            bool canStrike = run.ShovelEquipped && run.CanStrikeSnowman(shovelRay);
            canDig = canStrike || (run.ShovelEquipped &&
                snow.FindPlayerDig(shovelRay, Reach, Clearance, motor.transform, out hit));
            bool swing = canStrike ? mouse.leftButton.wasPressedThisFrame : mouse.leftButton.isPressed;
            if (canDig && swing && Time.time >= nextDig)
            {
                if (canStrike)
                {
                    run.StrikeSnowman();
                    SwingShovel(true);
                }
                else
                    Dig(hit);
            }

            float forward = Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed);
            float strafe = Axis(keyboard.dKey.isPressed, keyboard.aKey.isPressed);
            Vector3 input = Vector3.ClampMagnitude(new Vector3(strafe, 0f, forward), 1f);
            Vector3 previousFeet = motor.transform.position;
            motor.Step(Quaternion.Euler(0f, yaw, 0f) * input, keyboard.spaceKey.wasPressedThisFrame,
                Mathf.Min(Time.deltaTime, .05f));
            UpdateFootsteps(previousFeet);
            if (transform.position.y < startPosition.y - 30f)
            {
                RestartRun();
                return;
            }

            garland?.UpdateAim(new Ray(transform.position, transform.forward));
            if (keyboard.eKey.wasPressedThisFrame && garland?.TryInteract() != true)
                run.Interact();
            if (keyboard.fKey.wasPressedThisFrame)
                garland?.Place();
            if (keyboard.bKey.wasPressedThisFrame)
                run.RemoveBucket();

            run.Tick(Time.deltaTime);
        }

        private void Dig(Vector3 hit)
        {
            Vector3 direction = transform.forward;
            float back = Mathf.Min(.46f, Vector3.Distance(transform.position, hit));
            Vector3 shoulderOffset = Vector3.down * (motor.IsCrouching ? .24f : .56f);
            float radius = motor.IsCrouching ? CrouchDigRadius : DigRadius;
            snow.CarveFromView(hit - direction * back + shoulderOffset,
                hit + direction * .30f + shoulderOffset, radius, transform.position, motor.transform);
            run.ReportPlayerDig(motor.transform.position);
            SwingShovel(false);
        }

        private void SwingShovel(bool hitSnowman)
        {
            striking = hitSnowman;
            nextDig = Time.time + DigInterval;
            if (GameAudio.Play(hitSnowman ? SoundCue.SnowmanHit : SoundCue.Dig, gameObject) != 0)
                return;
            audioSource.pitch = hitSnowman ? .68f : Random.Range(.89f, 1.12f);
            audioSource.PlayOneShot(crunch, 0.25f);
        }

        private void UpdateFootsteps(Vector3 previousFeet)
        {
            if (!motor.IsGrounded)
                return;

            Vector3 feet = motor.transform.position;
            footstepDistance += Vector3.ProjectOnPlane(feet - previousFeet, Vector3.up).magnitude;
            float stride = motor.IsCrouching ? .44f : .65f;
            if (!lastStepOnSnow)
                stride *= 2.4f;
            if (footstepDistance < stride)
                return;

            footstepDistance -= stride;
            bool snowUnderfoot = Physics.Raycast(feet + Vector3.up * .25f, Vector3.down, out RaycastHit floor,
                .75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && snow.OwnsCollider(floor.collider);
            GameAudio.Footstep(gameObject, snowUnderfoot);
            lastStepOnSnow = snowUnderfoot;
        }

        private void LateUpdate()
        {
            garland?.RefreshLighting();
            bool showShovel = run != null && run.ShovelEquipped && !run.TreeAttacked;
            if (shovelView != null && shovelView.activeSelf != showShovel)
                shovelView.SetActive(showShovel);
            bool captured = Cursor.lockState == CursorLockMode.Locked;
            if (!captured || run == null || run.IsOver || run.Finale.Active)
                garland?.HidePreview();
            if (hud != null && run != null)
                hud.Refresh(run, transform, captured, canDig, Time.time < nextDig,
                    garland?.InteractionHint, garland?.PlacementHint);

            if (shovelGrip == null)
                return;

            float phase = Mathf.Clamp01(1f - (nextDig - Time.time) / DigInterval);
            float stroke = 4f * phase * (1f - phase);
            Vector3 swing = striking ? new(-.028f, -.024f, .056f) : new(-.008f, .004f, .018f);
            Vector3 position = shovelRestPosition + swing * stroke;
            Quaternion rotation = shovelRestRotation * Quaternion.Euler((striking ? 23f : 9f) * stroke, -5f * stroke, 0f);
            shovelGrip.SetLocalPositionAndRotation(position, rotation);
        }

        private void ResetPlayer()
        {
            motor.ResetPosition(startBodyPosition);
            motor.ResetCrouch();
            transform.localPosition = standingViewPosition;
            transform.rotation = startRotation;
            pitch = Mathf.DeltaAngle(0f, startRotation.eulerAngles.x);
            yaw = startRotation.eulerAngles.y;
            nextDig = 0f;
            footstepDistance = 0f;
            canDig = false;
        }

        private void RestartRun(bool advanceNight = false)
        {
            snow.Reset();
            ResetPlayer();
            run.Reset(advanceNight);
            garland?.Reset();
            hud?.ClearDropHint();
            for (int i = 0; i < sceneProps.Length; i++)
            {
                Rigidbody body = sceneProps[i];
                if (body == null)
                    continue;

                Transform parent = body.transform.parent;
                Pose home = propStarts[i];
                body.position = parent != null ? parent.TransformPoint(home.position) : home.position;
                body.rotation = parent != null ? parent.rotation * home.rotation : home.rotation;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
            SetCursor(true);
        }

        private static float Axis(bool positive, bool negative) =>
            (positive ? 1f : 0f) - (negative ? 1f : 0f);

        private static void SetCursor(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        private static AudioClip MakeCrunch()
        {
            const int sampleRate = 22050;
            var noise = new System.Random(892);
            var samples = new float[sampleRate / 8];
            float low = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float grain = (float)noise.NextDouble() * 2f - 1f;
                low += (grain - low) * 0.16f;
                float envelope = Mathf.Min(t * 45f, 1f) * Mathf.Pow(1f - t, 2.2f);
                float texture = 0.66f + 0.34f * Mathf.Cos(t * 61f);
                samples[i] = (low * 0.72f + grain * 0.12f) * envelope * texture;
            }

            AudioClip clip = AudioClip.Create("Snow crunch", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (snow == null)
                return;

            run?.Finale.Dispose();
            garland?.Dispose();
            snow.Dispose();
            Destroy(crunch);
            SetCursor(false);
        }
    }
}
