using UnityEngine;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed class VictoryScene
    {
        private const float Duration = 10.7f;
        private static readonly int Celebrate = Animator.StringToHash("Base Layer.Celebrate");
        private readonly Camera camera;
        private readonly Animator animator;
        private readonly SnowVolume snow;
        private Pose originalView;
        private float originalFov;
        private Vector3 opening, closing, focus;
        private Vector3 treeBase;
        private float time;
        private Light lantern;
        private Light rim;
        private AudioSource chimes;
        private bool staged;

        internal bool Active { get; private set; }

        internal VictoryScene(Camera camera, Animator animator, SnowVolume snow)
        {
            this.camera = camera;
            this.animator = animator;
            this.snow = snow;
        }

        internal void Begin()
        {
            originalView = new Pose(camera.transform.position, camera.transform.rotation);
            originalFov = camera.fieldOfView;
            treeBase = animator.transform.position;
            focus = treeBase + Vector3.up * 1.64f;
            FindShot();

            var origin = new GameObject("Tree celebration");
            origin.transform.position = treeBase + Vector3.up * 1.3f;
            chimes = origin.AddComponent<AudioSource>();
            chimes.playOnAwake = false;
            chimes.spatialBlend = .25f;
            chimes.clip = Resources.Load<AudioClip>("Victory Chimes");
            chimes.volume = .75f * GameAudio.UnityEffects;

            lantern = AddLight(origin.transform, "Golden key light", new Color(1f, .65f, .30f), 5f);
            rim = AddLight(origin.transform, "Cool rim light", new Color(.32f, .55f, 1f), 4.3f);
            rim.transform.position = treeBase - animator.transform.forward * .25f + animator.transform.right * 1.25f + Vector3.up * 2.45f;
            animator.Play(Celebrate, 0, 0f);
            if (chimes.clip != null)
                chimes.Play();

            time = 0f;
            Active = staged = true;
            UpdateShot();
        }

        internal void Tick(float delta, bool skip)
        {
            time = skip ? Duration : Mathf.Min(Duration, time + Mathf.Min(delta, .10f));
            UpdateShot();
            if (time < Duration)
                return;
            Active = false;
            if (skip)
                chimes.Stop();
        }

        private void UpdateShot()
        {
            float travel = Mathf.SmoothStep(0f, 1f, time / Duration);
            Vector3 position = Vector3.Lerp(opening, closing, travel);
            Vector3 toTree = focus - position;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toTree));
            float neededFov = Mathf.Atan2(1.86f, toTree.magnitude) * 2f * Mathf.Rad2Deg + 11f;
            camera.fieldOfView = Mathf.Clamp(neededFov, 49f, 83f);
            lantern.transform.position = Vector3.Lerp(position, focus, .34f) +
                camera.transform.right * .55f + Vector3.up * .32f;
            float glow = Mathf.SmoothStep(.25f, 1f, Mathf.InverseLerp(0f, 2.2f, time));
            float ring = time >= 2.62f && time < 9.70f
                ? Mathf.Exp(-8f * Mathf.Repeat(time - 2.62f, .59f)) : 0f;
            lantern.intensity = 4.3f * glow + .64f * ring;
            rim.intensity = 1.15f * glow;
        }

        private void FindShot()
        {
            Vector3 front = Vector3.ProjectOnPlane(-animator.transform.forward, Vector3.up).normalized;
            Vector3? stillShot = null;
            for (float distance = 4.6f; distance >= 2f; distance -= .28f)
            {
                Vector3 center = treeBase + Vector3.up * 1.56f + front * distance;
                Vector3 side = Vector3.Cross(Vector3.up, front) * .58f;
                Vector3 start = center - side + Vector3.up * .22f;
                Vector3 end = center + side - front * .26f;
                if (Clear(start) && Clear(center) && Clear(end))
                {
                    opening = start;
                    closing = end;
                    return;
                }
                if (stillShot == null && Clear(center))
                    stillShot = center;
            }

            opening = closing = stillShot ?? originalView.position;
        }

        private bool Clear(Vector3 point)
        {
            if (snow.Sample(point) < .20f || (focus - point).sqrMagnitude < .01f)
                return false;
            Vector3 direction = focus - point;
            float distance = direction.magnitude;
            return !snow.HitsIce(point, direction / distance, distance) &&
                !snow.FindObstruction(point, direction / distance, distance, .11f, out _);
        }

        private static Light AddLight(Transform root, string name, Color color, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            return light;
        }

        internal void Reset()
        {
            if (!staged)
                return;
            Active = staged = false;
            if (camera != null)
            {
                camera.transform.SetPositionAndRotation(originalView.position, originalView.rotation);
                camera.fieldOfView = originalFov;
            }
            if (chimes != null)
            {
                chimes.Stop();
                chimes.gameObject.SetActive(false);
                Object.Destroy(chimes.gameObject);
            }
        }
    }
}
