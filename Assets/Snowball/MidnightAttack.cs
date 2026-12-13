using UnityEngine;

namespace Snowball
{
    // The Blender rig faces local -Z. Finish with the lens behind the teeth.
    internal sealed class MidnightAttack
    {
        private static readonly Vector3 Face = new Vector3(0f, .98f, -.35f);
        private static readonly int Bite = Animator.StringToHash("Base Layer.Eat");
        private const float RushStart = .10f;
        private const float TurnTime = .48f;
        private const float SnowCutInterval = .46f;
        private readonly Camera camera;
        private readonly Animator animator;
        private readonly Transform tree;
        private readonly AudioSource source;
        private readonly SnowVolume snow;
        private readonly Pose home;
        private readonly float normalFov;
        private readonly int normalMask;
        private readonly CameraClearFlags clearFlags;
        private readonly Color background;
        private Quaternion initialView, view;
        private Vector3 end;
        private float time, impact, approach;
        private bool needsReset, biting, struck;
        private Vector3 lastCut;
        private Light flash;
        private AudioClip crack;
        private uint chimeId, biteId;
        internal bool Active { get; private set; }

        internal MidnightAttack(Camera camera, Animator animator, SnowVolume snow)
        {
            this.camera = camera;
            this.animator = animator;
            tree = animator.transform;
            home = new Pose(tree.position, tree.rotation);
            this.snow = snow;
            source = camera.GetComponent<AudioSource>();
            normalFov = camera.fieldOfView;
            normalMask = camera.cullingMask;
            clearFlags = camera.clearFlags;
            background = camera.backgroundColor;
        }

        internal void Begin()
        {
            Active = true;
            time = 0f;
            needsReset = true;
            biting = struck = false;
            lastCut = home.position;
            initialView = camera.transform.rotation;
            Vector3 offset = home.position + Vector3.up * Face.y - camera.transform.position;
            Vector3 direction = offset.sqrMagnitude < .001f ? camera.transform.forward : offset.normalized;
            Vector3 up = Mathf.Abs(direction.y) > .98f ? camera.transform.forward : Vector3.up;
            if (Mathf.Abs(Vector3.Dot(direction, up)) > .99f) up = Vector3.forward;
            view = Quaternion.LookRotation(direction, up);
            end = camera.transform.position - view * Face;
            approach = 1f - Mathf.Clamp01(1.38f / Mathf.Max(.01f, Vector3.Distance(home.position, end)));
            impact = TurnTime + Mathf.Clamp(offset.magnitude / 14f, .55f, 1.45f);
            if (flash == null)
            {
                flash = new GameObject("Midnight glow").AddComponent<Light>();
                flash.transform.SetParent(camera.transform, false);
                flash.type = LightType.Point;
                flash.color = new Color(1f, .23f, .12f);
                flash.range = 4f;
                flash.intensity = 0f;
            }
            flash.enabled = true;
            if (source != null && crack == null) crack = MakeCrack();
            chimeId = GameAudio.Play(SoundCue.ClockChime, camera.gameObject);
        }

        internal void Tick(float delta)
        {
            time += delta;
            float turn = Mathf.SmoothStep(0f, 1f, time / TurnTime);
            float rush = Mathf.InverseLerp(RushStart, impact, time);
            float hit = time - impact;
            // Eat holds the mouth open from frames 6 to 15 at 24 fps.
            float swallow = Mathf.Clamp01(hit / .48f);
            float travel = approach * rush * rush + (1f - approach) * swallow * swallow;
            Vector3 position = Vector3.Lerp(home.position, end, travel);
            tree.SetPositionAndRotation(position,
                Quaternion.Slerp(home.rotation, view, turn));
            if (hit < 0f)
            {
                Vector3 lookAt = tree.TransformPoint(Face + Vector3.up * (.35f * (1f - rush)));
                Vector3 toTree = lookAt - camera.transform.position;
                Quaternion tracking = Vector3.Dot(toTree, view * Vector3.forward) > .05f
                    ? Quaternion.LookRotation(toTree, view * Vector3.up)
                    : view;
                // Settle onto the mouth before the teeth pass the lens.
                float align = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.72f, 1f, rush));
                camera.transform.rotation = Quaternion.Slerp(initialView,
                    Quaternion.Slerp(tracking, view, align), turn);
            }
            if ((position - lastCut).sqrMagnitude >= SnowCutInterval * SnowCutInterval ||
                (swallow >= 1f && position != lastCut))
            {
                snow.CarveTreePassage(lastCut, position, view);
                lastCut = position;
            }
            if (!biting && hit >= -.23f)
            {
                biting = true;
                animator.Play(Bite, 0, 0f);
            }
            flash.intensity = (.85f * rush + 1.4f * Mathf.Clamp01(1f - Mathf.Abs(hit) * 5f))
                * Mathf.InverseLerp(.46f, .27f, hit);
            camera.fieldOfView = Mathf.Lerp(normalFov, 74f, rush * rush) + 10f * swallow;
            if (hit < 0f) return;
            if (!struck)
            {
                struck = true;
                biteId = GameAudio.Play(SoundCue.PlayerEaten, camera.gameObject);
                if (biteId == 0 && source != null)
                {
                    source.pitch = 1f;
                    source.PlayOneShot(crack, .65f * GameAudio.UnityEffects);
                }
            }
            float kick = Mathf.Clamp01(1f - hit / .32f);
            camera.transform.rotation = view * Quaternion.Euler(3f * kick * Mathf.Sin(hit * 48f), 0f, -4f * kick);
            if (hit >= .48f)
            {
                camera.cullingMask = 0;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                flash.enabled = false;
            }
            if (hit >= .73f) Active = false;
        }

        internal void Reset()
        {
            if (!needsReset) return;
            Active = needsReset = false;
            tree.SetPositionAndRotation(home.position, home.rotation);
            camera.fieldOfView = normalFov;
            camera.cullingMask = normalMask;
            camera.clearFlags = clearFlags;
            camera.backgroundColor = background;
            flash.enabled = false;
            GameAudio.Stop(chimeId);
            GameAudio.Stop(biteId);
            chimeId = biteId = 0;
            if (source != null) source.Stop();
        }

        internal void Dispose()
        {
            if (crack != null) Object.Destroy(crack);
            if (flash != null) Object.Destroy(flash.gameObject);
        }

        private static AudioClip MakeCrack()
        {
            const int rate = 22050;
            var samples = new float[rate / 2];
            var noise = new System.Random(812);
            float low = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                float grain = (float)noise.NextDouble() * 2f - 1f;
                low += .105f * (grain - low);
                samples[i] = (grain * .42f * Mathf.Exp(-42f * t) + low * 1.4f) *
                    Mathf.Min(1f, t * 450f) * Mathf.Pow(1f - 2f * t, 3f);
            }
            AudioClip clip = AudioClip.Create("Tree snap", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
