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
        private const float CrouchDigRadius = .60f;
        private const float DigInterval = .36f;
        private const float CrouchDigInterval = .62f;
        private const float EndNightHoldSeconds = .85f;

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
        [SerializeField] private BoxCollider treeIceFooting;
        [SerializeField] private BoxCollider[] hutIceFootings = System.Array.Empty<BoxCollider>();
        [SerializeField] private Collider[] iceFoundations = System.Array.Empty<Collider>();
        [SerializeField] private Transform garlandBox;
        [SerializeField] private CeilingGarland ceilingGarland;
        [SerializeField] private RoundLayout roundLayout = new();

        private SnowVolume snow;
        private Camera viewCamera;
        private SnowballRun run;
        private Garland garland;
        private BlackoutLighting blackoutLighting;
        private GameMenu menu;
        private WinterIntro intro;
        private AudioSource audioSource;
        private AudioClip crunch;
        private AudioClip packedImpact;
        private AudioClip iceImpact;
        private ParticleSystem shovelDebris;
        private Mesh debrisMesh;
        private GameObject quietDigEmitter;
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
        private float swingDuration = DigInterval;
        private float crouchGrip;
        private float endNightHeld = -1f;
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
            viewCamera = GetComponent<Camera>();
            crunch = MakeCrunch();
            packedImpact = MakeCrunch(SnowSurface.Packed);
            iceImpact = MakeCrunch(SnowSurface.Ice);
            if (shovelGrip != null)
                shovelGrip.GetLocalPositionAndRotation(out shovelRestPosition, out shovelRestRotation);
            transform.GetPositionAndRotation(out startPosition, out startRotation);
            standingViewPosition = transform.localPosition;
            startBodyPosition = motor.transform.position;
            propStarts = System.Array.ConvertAll(sceneProps, body => body != null
                ? new Pose(body.transform.localPosition, body.transform.localRotation) : default);
            snow = new SnowVolume(snowBlocks, snowCavities, snowMaterial, iceFoundations, roundLayout?.RegisterLocationCutouts());
            snow.SetIceFootings(treeIceFooting, hutIceFootings);
            blackoutLighting = new BlackoutLighting();
            run = new SnowballRun(snow, transform, ornament, ornamentSocket, additionalOrnaments,
                additionalOrnamentSockets, treeAnimator, snowman, snowmanSnowball, motor.GetComponent<CharacterController>(),
                droppedShovel, nutcracker, gifts, roundLayout);
            if (garlandBox != null)
                garland = new Garland(snow, motor.transform, garlandBox, ceilingGarland);
            ResetPlayer();
            menu = new GameMenu(viewCamera, hud != null ? hud.MenuFont : null, StartCampaign, () => RestartRun(), SetCursor);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            menu.NightTwoTest = StartNightTwoTest;
#endif
            if (hud != null)
                hud.Bindings = menu.Settings.Bindings;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (intro != null)
            {
                if (intro.Tick(keyboard?.escapeKey.wasPressedThisFrame == true, StartFirstNight))
                {
                    intro.Dispose();
                    intro = null;
                }
                return;
            }
            if (run?.Victory.Active == true)
            {
                run.Victory.Tick(Time.unscaledDeltaTime, keyboard?.escapeKey.wasPressedThisFrame == true);
                return;
            }
            var mouse = Mouse.current;
            if (snow == null || menu == null || menu.UpdateInput() || keyboard == null || mouse == null)
                return;
            GameSettings settings = menu.Settings;
            GameBindings keys = settings.Bindings;

            if (run.Finale.Active)
            {
                endNightHeld = -1f;
                run.Tick(Time.deltaTime);
                return;
            }

            if (keys.Pressed(GameAction.Restart))
            {
                RestartRun();
                return;
            }

            if (run.CanStartNextNight)
            {
                if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)
                    run.CycleReward(-1);
                else if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)
                    run.CycleReward(1);
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                    RestartRun(advanceNight: true);
                return;
            }

            if (run.IsOver)
                return;

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                endNightHeld = -1f;
                if (mouse.leftButton.wasPressedThisFrame)
                    SetCursor(true);
                motor.Step(Vector3.zero, false, Mathf.Min(Time.deltaTime, .05f));
                return;
            }

            Vector2 look = mouse.delta.ReadValue() * settings.Sensitivity;
            yaw = Mathf.Repeat(yaw + look.x, 360f);
            pitch = Mathf.Clamp(pitch + look.y * (settings.InvertY ? 1f : -1f), -89.9f, 89.9f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            int previousSlot = run.ActiveSlot;
            if (keys.Pressed(GameAction.SlotOne))
                run.SelectSlot(0);
            else if (keys.Pressed(GameAction.SlotTwo))
                run.SelectSlot(1);
            else if (keys.Pressed(GameAction.SlotThree))
                run.SelectSlot(2);
            else if (keys.Pressed(GameAction.SlotFour))
                run.SelectSlot(3);
            else
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f)
                    run.SelectSlot((run.ActiveSlot + run.InventorySlots + (scroll > 0f ? -1 : 1)) % run.InventorySlots);
            }

            if (run.ActiveSlot != previousSlot && run.CanDropHeldItem)
                hud?.ShowDropHint(run.ActiveSlot);

            if (keys.Pressed(GameAction.Drop))
                run.DropHeldItem();

            motor.UpdateCrouch(keys.Held(GameAction.Crouch));
            Vector3 eye = standingViewPosition - Vector3.up * motor.ViewDrop;
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, eye, 6f * Time.deltaTime);

            Vector3 hit = default;
            SnowSurface surface = SnowSurface.Loose;
            Ray shovelRay = new(transform.position, transform.forward);
            bool canStrike = run.ShovelEquipped && run.CanStrikeSnowman(shovelRay);
            canDig = canStrike || (run.ShovelEquipped &&
                snow.FindShovelImpact(shovelRay, Reach, Clearance, motor.transform, out hit, out surface));
            bool swing = canStrike ? keys.Pressed(GameAction.Dig) : keys.Held(GameAction.Dig);
            if (canDig && swing && Time.time >= nextDig)
            {
                if (canStrike)
                {
                    run.StrikeSnowman();
                    SwingShovel(true);
                }
                else
                    Dig(hit, surface);
            }

            float forward = Axis(keys.Held(GameAction.Forward), keys.Held(GameAction.Backward));
            float strafe = Axis(keys.Held(GameAction.Right), keys.Held(GameAction.Left));
            Vector3 input = Vector3.ClampMagnitude(new Vector3(strafe, 0f, forward), 1f);
            Vector3 previousFeet = motor.transform.position;
            motor.Step(Quaternion.Euler(0f, yaw, 0f) * input, keys.Pressed(GameAction.Jump),
                Mathf.Min(Time.deltaTime, .05f));
            run.Statistics.DistanceTravelled += Vector3.ProjectOnPlane(motor.transform.position - previousFeet, Vector3.up).magnitude;
            UpdateFootsteps(previousFeet);
            if (transform.position.y < startPosition.y - 30f)
            {
                RestartRun();
                return;
            }

            garland?.UpdateAim(new Ray(transform.position, transform.forward));
            UpdateInteraction(keys.Pressed(GameAction.Interact), keys.Held(GameAction.Interact), Time.unscaledDeltaTime);
            if (keys.Pressed(GameAction.Garland) && garland != null)
                run.Statistics.LongestGarland = Mathf.Max(run.Statistics.LongestGarland, garland.UsePlacement());
            if (keys.Pressed(GameAction.Bucket))
                run.RemoveBucket();

            run.Tick(Time.deltaTime);
        }

        private void UpdateInteraction(bool pressed, bool held, float delta)
        {
            if (pressed)
            {
                if (garland?.TryInteract() == true)
                {
                    endNightHeld = -1f;
                    return;
                }
                if (!run.CanEndNight)
                {
                    run.Interact();
                    return;
                }
                endNightHeld = 0f;
            }

            if (endNightHeld < 0f)
                return;
            if (!run.CanEndNight)
            {
                endNightHeld = -1f;
                return;
            }
            if (!held)
            {
                endNightHeld = -1f;
                if (run.IsCarrying)
                    run.Interact();
                return;
            }

            if (!pressed)
                endNightHeld += delta;
            if (endNightHeld >= EndNightHoldSeconds)
            {
                endNightHeld = -1f;
                run.TryEndNight();
            }
        }

        private void Dig(Vector3 hit, SnowSurface surface)
        {
            bool quiet = motor.IsCrouching;
            Vector3 direction = transform.forward;
            float back = Mathf.Min(.46f, Vector3.Distance(transform.position, hit));
            Vector3 shoulderOffset = Vector3.down * (quiet ? .27f : .56f);
            float radius = quiet ? CrouchDigRadius : DigRadius;
            if (run.Reward == NightReward.Shovel)
                radius *= 1.15f;
            bool cutSnow = surface != SnowSurface.Ice &&
                snow.CarveFromView(hit - direction * back + shoulderOffset,
                    hit + direction * (quiet ? .22f : .30f) + shoulderOffset, radius, transform.position, motor.transform);
            EmitShovelDebris(hit, direction, surface, quiet);
            run.ReportPlayerDig(motor.transform.position, quiet, surface, cutSnow);
            SwingShovel(false, quiet, surface);
        }

        private void SwingShovel(bool hitSnowman, bool quiet = false, SnowSurface surface = SnowSurface.Loose)
        {
            striking = hitSnowman;
            swingDuration = (quiet ? CrouchDigInterval : DigInterval) + (surface == SnowSurface.Packed ? .13f : 0f);
            if (run.Reward == NightReward.Shovel)
                swingDuration *= .8f;
            nextDig = Time.time + swingDuration;
            if (surface == SnowSurface.Ice)
            {
                if (quiet && quietDigEmitter == null && GameAudio.Ready)
                {
                    quietDigEmitter = new GameObject("Quiet Dig Emitter");
                    quietDigEmitter.transform.SetParent(transform, false);
                }
                uint ice = quiet ? GameAudio.PlayQuiet(SoundCue.IceBreak, quietDigEmitter)
                    : GameAudio.Play(SoundCue.IceBreak, gameObject);
                if (ice != 0)
                    return;
            }
            if (surface != SnowSurface.Loose)
            {
                audioSource.pitch = Random.Range(.94f, 1.06f);
                audioSource.PlayOneShot(surface == SnowSurface.Ice ? iceImpact : packedImpact,
                    (quiet ? .19f : .44f) * GameAudio.UnityEffects);
                return;
            }
            if (quiet && quietDigEmitter == null && GameAudio.Ready)
            {
                quietDigEmitter = new GameObject("Quiet Dig Emitter");
                quietDigEmitter.transform.SetParent(transform, false);
            }
            uint sound = quiet ? GameAudio.PlayQuietDig(quietDigEmitter) :
                GameAudio.Play(hitSnowman ? SoundCue.SnowmanHit : SoundCue.Dig, gameObject);
            if (sound != 0)
                return;
            audioSource.pitch = hitSnowman ? .68f : Random.Range(.89f, 1.12f);
            audioSource.PlayOneShot(crunch, (quiet ? .10f : .25f) * GameAudio.UnityEffects);
        }

        private void EmitShovelDebris(Vector3 hit, Vector3 direction, SnowSurface surface, bool quiet)
        {
            if (shovelDebris == null)
            {
                var effect = new GameObject("Shovel debris");
                effect.transform.SetParent(transform, false);
                shovelDebris = effect.AddComponent<ParticleSystem>();
                shovelDebris.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var setup = shovelDebris.main;
                setup.loop = false;
                setup.playOnAwake = false;
                setup.simulationSpace = ParticleSystemSimulationSpace.World;
                setup.gravityModifier = .9f;
                setup.maxParticles = 96;
                var emission = shovelDebris.emission;
                emission.enabled = false;
                var shape = shovelDebris.shape;
                shape.enabled = false;

                debrisMesh = new Mesh { name = "Snow chip" };
                debrisMesh.vertices = new[] { new Vector3(-.6f, -.3f, -.3f), new Vector3(.65f, -.3f, -.2f),
                    new Vector3(.05f, -.36f, .62f), new Vector3(-.13f, .66f, .03f) };
                debrisMesh.triangles = new[] { 0, 1, 2, 0, 3, 1, 1, 3, 2, 2, 3, 0 };
                debrisMesh.RecalculateNormals();
                var renderer = effect.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = debrisMesh;
                renderer.sharedMaterial = snowMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            if (!shovelDebris.isPlaying)
                shovelDebris.Play();
            Color32 tint = surface switch
            {
                SnowSurface.Packed => new Color32(255, 0, 0, 255),
                SnowSurface.Ice => new Color32(0, 255, 0, 255),
                _ => new Color32(0, 0, 0, 255)
            };
            int count = surface == SnowSurface.Ice ? 7 : quiet ? 10 : 18;
            for (int i = 0; i < count; i++)
            {
                var chip = new ParticleSystem.EmitParams
                {
                    position = hit - direction * .16f + Random.insideUnitSphere * .095f,
                    velocity = -direction * Random.Range(.55f, 1.55f) + Vector3.up * Random.Range(.4f, 1.8f) + Random.insideUnitSphere * .6f,
                    startSize = surface == SnowSurface.Packed ? Random.Range(.065f, .16f) : Random.Range(.028f, .093f),
                    startLifetime = Random.Range(.28f, .60f),
                    rotation3D = Random.rotation.eulerAngles,
                    angularVelocity3D = Random.insideUnitSphere * 180f,
                    startColor = tint
                };
                shovelDebris.Emit(chip, 1);
            }
        }

        private void UpdateFootsteps(Vector3 previousFeet)
        {
            if (motor.Jumped)
                GameAudio.Play(SoundCue.PlayerJump, gameObject);
            if (motor.Landed)
            {
                Vector3 landing = motor.transform.position;
                GameAudio.PlaySurface(SoundCue.PlayerLand, gameObject,
                    Physics.Raycast(landing + Vector3.up * .25f, Vector3.down, out RaycastHit ground, .75f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && snow.OwnsCollider(ground.collider));
                footstepDistance = 0f;
            }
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
            if (!motor.IsCrouching)
                run.ReportPlayerFootstep(feet);
            lastStepOnSnow = snowUnderfoot;
        }

        private void LateUpdate()
        {
            if (intro != null || menu?.BlocksGameplay == true)
            {
                endNightHeld = -1f;
                garland?.HidePreview();
                if (hud != null)
                    hud.gameObject.SetActive(false);
                return;
            }
            garland?.RefreshLighting(run?.GarlandThreat);
            bool showShovel = run != null && run.ShovelEquipped && !run.TreeAttacked && !run.HasWon;
            if (shovelView != null && shovelView.activeSelf != showShovel)
                shovelView.SetActive(showShovel);
            bool captured = Cursor.lockState == CursorLockMode.Locked;
            if (!captured || run == null || run.IsOver || run.IsCinematic)
                garland?.HidePreview();
            if (hud != null && run != null)
                hud.Refresh(run, transform, captured, canDig, Time.time < nextDig,
                    garland?.InteractionHint, garland?.PlacementHint, endNightHeld / EndNightHoldSeconds);

            if (shovelGrip == null)
                return;

            crouchGrip = Mathf.MoveTowards(crouchGrip, motor.IsCrouching ? 1f : 0f, 7f * Time.deltaTime);
            float phase = Mathf.Clamp01(1f - (nextDig - Time.time) / swingDuration);
            float stroke = 4f * phase * (1f - phase);
            Vector3 swing = striking ? new(-.028f, -.024f, .056f) :
                Vector3.Lerp(new(-.008f, .004f, .018f), new(-.014f, -.013f, .026f), crouchGrip);
            float wideView = Mathf.InverseLerp(2f, 2.9f, viewCamera.aspect);
            Vector3 position = shovelRestPosition + new Vector3(-.042f, -.050f, .024f) * crouchGrip + swing * stroke
                + Vector3.right * (.055f * wideView);
            float wideRoll = -19f * wideView;
            Quaternion grip = Quaternion.Euler(new Vector3(12f, -5f, -7f) * crouchGrip + Vector3.forward * wideRoll);
            Quaternion rotation = shovelRestRotation * grip * Quaternion.Euler((striking ? 23f : 9f) * stroke, -5f * stroke, 0f);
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
            crouchGrip = 0f;
            endNightHeld = -1f;
            shovelDebris?.Clear();
            footstepDistance = 0f;
            canDig = false;
        }

        private void StartCampaign()
        {
            intro = WinterIntro.Begin(viewCamera, menu.Settings.Master * menu.Settings.Effects);
            if (intro == null)
                StartFirstNight();
        }

        private void StartFirstNight()
        {
            run.BeginCampaign();
            RestartRun();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void StartNightTwoTest()
        {
            StartFirstNight();
            run.CompleteFirstNightForTest();
        }
#endif

        private void RestartRun(bool advanceNight = false)
        {
            run.Victory.Reset();
            snow.Reset();
            ResetPlayer();
            run.Reset(advanceNight);
            if (run.ShelterSpawn is Pose start)
            {
                motor.ResetPosition(start.position);
                transform.rotation = start.rotation;
                yaw = start.rotation.eulerAngles.y;
                pitch = 0f;
            }
            bool blackout = run.Modifier == NightModifier.Blackout;
            blackoutLighting.SetActive(blackout);
            if (garland != null)
            {
                garland.Reset(blackout, run.ShelterSpawn);
                garland.LightShelterRoute(run.ShelterRoute);
            }
            hud?.ResetRoundHints();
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

        private static AudioClip MakeCrunch(SnowSurface surface = SnowSurface.Loose)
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
                float seconds = (float)i / sampleRate;
                if (surface == SnowSurface.Packed)
                    samples[i] = samples[i] * 1.5f + .44f * Mathf.Sin(seconds * 920f) * Mathf.Exp(-seconds * 88f) * Mathf.Min(i * .05f, 1f);
                else if (surface == SnowSurface.Ice)
                    samples[i] = .42f * (Mathf.Sin(seconds * 11800f) + .43f * Mathf.Sin(seconds * 17100f))
                        * Mathf.Exp(-seconds * 35f) * Mathf.Min(i * .055f, 1f) + samples[i] * .34f;
            }

            AudioClip clip = AudioClip.Create($"Shovel impact ({surface})", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            intro?.Dispose();
            menu?.Dispose();
            blackoutLighting?.SetActive(false);
            if (snow == null)
                return;

            run?.Finale.Dispose();
            run?.Victory.Reset();
            run?.DisposeFlurry();
            garland?.Dispose();
            snow.Dispose();
            Destroy(crunch);
            Destroy(packedImpact);
            Destroy(iceImpact);
            Destroy(debrisMesh);
            SetCursor(false);
        }
    }
}
