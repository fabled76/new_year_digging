using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed class CaveInFlurry
    {
        private const float Duration = 3.1f;
        private readonly Camera camera;
        private ParticleSystem snow;
        private Material material;
        private Image veil;
        private float time = Duration;

        internal CaveInFlurry(Camera camera) => this.camera = camera;

        internal void Begin()
        {
            if (snow == null)
                CreateSnow();
            if (veil == null)
                veil = ScreenVeil.Create("Third Phase Whiteout", -1);
            veil.enabled = true;
            veil.color = Color.clear;
            time = 0f;
            FollowView();
            snow.Play();
        }

        internal void Tick(float delta)
        {
            if (time >= Duration)
                return;
            time = Mathf.Min(time + delta, Duration);
            FollowView();
            float gust = Mathf.SmoothStep(0f, 1f, time / .42f) *
                (1f - Mathf.SmoothStep(0f, 1f, (time - 1.55f) / .95f));
            var emission = snow.emission;
            emission.rateOverTime = 410f * gust;
            float cover = Mathf.SmoothStep(0f, .86f, Mathf.InverseLerp(.30f, 1.0f, time)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.13f, 2.75f, time)));
            veil.color = new Color(.86f, .91f, .96f, cover);
            if (time >= Duration)
                Clear();
        }

        private void FollowView()
        {
            Transform view = camera.transform;
            snow.transform.SetPositionAndRotation(
                view.position + view.forward * 3.2f - view.right * 2.5f + view.up * .32f,
                view.rotation);
            Vector3 right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
            var velocity = snow.velocityOverLifetime;
            velocity.x = new ParticleSystem.MinMaxCurve(right.x * 11f);
            velocity.z = new ParticleSystem.MinMaxCurve(right.z * 11f);
        }

        private void CreateSnow()
        {
            snow = new GameObject("Third phase snow flurry").AddComponent<ParticleSystem>();
            var main = snow.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 360;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .55f);
            main.startSize = new ParticleSystem.MinMaxCurve(.018f, .060f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.59f, .70f, .82f, .34f), new Color(.87f, .93f, 1f, .73f));
            var shape = snow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(3.2f, 4.0f, 5.3f);
            var velocity = snow.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = new ParticleSystem.MinMaxCurve(-1.35f);
            var colors = snow.colorOverLifetime;
            colors.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .17f),
                    new GradientAlphaKey(.75f, .62f), new GradientAlphaKey(0f, 1f) });
            colors.color = fade;
            var emission = snow.emission;
            emission.rateOverTime = 0f;
            material = new Material(Shader.Find("Sprites/Default"));
            var renderer = snow.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.35f;
            renderer.velocityScale = .040f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal void Clear()
        {
            time = Duration;
            if (snow != null)
                snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (veil != null)
                veil.enabled = false;
        }

        internal void Dispose()
        {
            if (snow != null)
            {
                Object.Destroy(snow.gameObject);
                Object.Destroy(material);
            }
            if (veil != null)
                Object.Destroy(veil.transform.parent.gameObject);
        }
    }
}
