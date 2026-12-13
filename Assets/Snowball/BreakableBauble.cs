using System;
using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    internal sealed class BreakableBauble : MonoBehaviour
    {
        private const float BreakChance = .5f;
        private const float NaturalFallHeight = .16f;
        private Rigidbody body;
        private Material surface;
        private static Mesh shard;
        private System.Random impactRandom;
        private float fallTop;
        private float supportHeight;
        private bool freshFall;
        private bool released;

        internal event Action<Vector3> Shattered;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            surface = GetComponentInChildren<MeshRenderer>()?.sharedMaterial;
            impactRandom = new System.Random(UnityEngine.Random.Range(0, int.MaxValue));
        }

        internal void BeginFall(bool wasDropped)
        {
            fallTop = body.position.y;
            freshFall = true;
            released = wasDropped;
        }

        private void FixedUpdate()
        {
            if (!body.isKinematic)
                fallTop = Mathf.Max(fallTop, body.position.y);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (body.isKinematic || !HasSupport(collision))
                return;

            // A short release from the inventory counts, while rolls and small bounces do not.
            float height = released ? .03f : NaturalFallHeight;
            float landing = body.position.y;
            bool impact = (freshFall || supportHeight - landing >= NaturalFallHeight) &&
                fallTop - landing >= height && Mathf.Abs(collision.relativeVelocity.y) >= .9f;
            Settle();
            if (!impact || impactRandom.NextDouble() >= BreakChance)
                return;

            Vector3 point = collision.GetContact(0).point;
            GameAudio.PlayAt(SoundCue.OrnamentBreak, point);
            Burst(point);
            Shattered?.Invoke(point);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!body.isKinematic && HasSupport(collision))
                Settle();
        }

        private void Settle()
        {
            fallTop = body.position.y;
            supportHeight = fallTop;
            freshFall = false;
            released = false;
        }

        private static bool HasSupport(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > .40f)
                    return true;
            return false;
        }

        private void Burst(Vector3 position)
        {
            if (surface == null)
                return;

            var fragments = new GameObject("Bauble fragments");
            fragments.transform.SetPositionAndRotation(position + Vector3.up * .02f, Quaternion.LookRotation(Vector3.up, Vector3.forward));
            var particles = fragments.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.duration = .65f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2f);
            main.startSize = new ParticleSystem.MinMaxCurve(.025f, .064f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = .75f;
            var emission = particles.emission;
            emission.rateOverTime = 0f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 64f;
            shape.radius = .025f;
            var renderer = fragments.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = shard != null ? shard : shard = CreateShard();
            renderer.sharedMaterial = surface;
            particles.Play();
            particles.Emit(14);
        }

        private static Mesh CreateShard()
        {
            var mesh = new Mesh { name = "Bauble shard" };
            mesh.vertices = new[] { new Vector3(-.5f, -.3f, 0), new Vector3(.25f, .5f, -.08f), new Vector3(.5f, -.3f, .1f) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
