using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    internal sealed class SnowmanRig : MonoBehaviour
    {
        [SerializeField] private Transform rollingBall;
        [SerializeField] private Transform leftArm;
        [SerializeField] private Transform rightArm;
        [SerializeField] private Transform snowballGrip;

        internal const float RollingRadius = .248f;
        private Quaternion ballRotation;
        private Quaternion ballRest;
        private Quaternion leftRest;
        private Quaternion rightRest;
        private float leftPitch;
        private float rightPitch;

        internal Vector3 GripPosition => snowballGrip.position;

        private void Awake()
        {
            ballRest = Quaternion.Inverse(transform.rotation) * rollingBall.rotation;
            leftRest = leftArm.localRotation;
            rightRest = rightArm.localRotation;
            ResetPose();
        }

        internal void ResetPose()
        {
            ballRotation = transform.rotation * ballRest;
            rollingBall.rotation = ballRotation;
            leftPitch = rightPitch = 22f;
            ApplyArms();
        }

        internal void Roll(Vector3 displacement, float delta)
        {
            Vector3 travel = Vector3.ProjectOnPlane(displacement, Vector3.up);
            float distance = travel.magnitude;
            if (distance > .0001f)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, travel / distance);
                ballRotation = Quaternion.AngleAxis(distance / RollingRadius * Mathf.Rad2Deg, axis) * ballRotation;
            }
            rollingBall.rotation = ballRotation;

            float pitch = Mathf.Lerp(22f, -7f, (distance / Mathf.Max(delta, .0001f)) / .7f);
            leftPitch = Mathf.MoveTowards(leftPitch, pitch, 175f * delta);
            rightPitch = Mathf.MoveTowards(rightPitch, pitch, 175f * delta);
            ApplyArms();
        }

        internal void Aim(Vector3 target, float delta)
        {
            rollingBall.rotation = ballRotation;
            Vector3 offset = transform.InverseTransformPoint(target) - transform.InverseTransformPoint(rightArm.position);
            float pitch = Mathf.Atan2(-offset.y, new Vector2(offset.x, offset.z).magnitude) * Mathf.Rad2Deg;
            leftPitch = Mathf.MoveTowards(leftPitch, 11f, 260f * delta);
            rightPitch = Mathf.MoveTowards(rightPitch, Mathf.Clamp(pitch - 11f, -38f, 32f), 260f * delta);
            ApplyArms();
        }

        private void ApplyArms()
        {
            leftArm.localRotation = leftRest * Quaternion.Euler(leftPitch, 0f, 0f);
            rightArm.localRotation = rightRest * Quaternion.Euler(rightPitch, 0f, 0f);
        }
    }
}
