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
        [SerializeField] private Transform[] headParts = System.Array.Empty<Transform>();
        [SerializeField] private Transform bucket;

        internal const float RollingRadius = .248f;
        internal const float FallTime = .42f;
        internal const float LookTime = 2f;
        internal const float RebuildTime = .44f;
        internal const float StumbleTime = FallTime + LookTime + RebuildTime;
        private static readonly Vector3 HeadMount = Vector3.up * .537f;
        private static readonly Vector3 BucketMount = Vector3.up * .68f;
        private Quaternion ballRotation;
        private Quaternion ballRest;
        private Quaternion leftRest;
        private Quaternion rightRest;
        private float leftPitch;
        private float rightPitch;
        private CapsuleCollider hitBox;
        private Transform headPivot;
        private Transform bucketPivot;
        private Pose headStart;
        private Pose bucketStart;
        private Vector3 headLanding;
        private Vector3 bucketLanding;
        private Quaternion bucketLandedRotation;
        private bool bucketFalling;

        internal Vector3 GripPosition => snowballGrip.position;
        internal bool CanBeStruck => hitBox != null && headPivot != null;

        private void Awake()
        {
            ballRest = Quaternion.Inverse(transform.rotation) * rollingBall.rotation;
            leftRest = leftArm.localRotation;
            rightRest = rightArm.localRotation;
            hitBox = GetComponent<CapsuleCollider>();
            if (headParts.Length > 0 && bucket != null)
            {
                headPivot = MakePivot("Head Pivot", HeadMount);
                foreach (Transform part in headParts)
                    part.SetParent(headPivot, true);
                bucketPivot = MakePivot("Bucket Pivot", BucketMount);
                bucket.SetParent(bucketPivot, true);
            }
            ResetPose();
        }

        private Transform MakePivot(string name, Vector3 position)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = position;
            return pivot;
        }

        internal void ResetPose()
        {
            ballRotation = transform.rotation * ballRest;
            rollingBall.rotation = ballRotation;
            leftPitch = rightPitch = 22f;
            ApplyArms();
            if (headPivot != null)
            {
                ReattachHead();
                if (bucketPivot.parent != transform)
                    bucketPivot.SetParent(transform, true);
                bucketPivot.SetLocalPositionAndRotation(BucketMount, Quaternion.identity);
                bucketFalling = false;
            }
        }

        internal bool Raycast(Ray ray, float reach, out RaycastHit hit) => hitBox.Raycast(ray, out hit, reach);

        internal void BeginStumble(SnowVolume snow, Vector3 attacker)
        {
            headStart = new Pose(headPivot.position, headPivot.rotation);
            Vector3 forward = Vector3.ProjectOnPlane(attacker - transform.position, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f)
                forward = transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            headLanding = FindLanding(snow, forward * .48f - side * .14f, .12f);
            if (bucketPivot.parent != transform)
                return;

            bucketStart = new Pose(bucketPivot.position, bucketPivot.rotation);
            bucketLanding = FindLanding(snow, forward * .16f + side * .46f, .078f);
            bucketLandedRotation = Quaternion.AngleAxis(72f, forward) * bucketStart.rotation;
            bucketPivot.SetParent(null, true);
            bucketFalling = true;
        }

        private Vector3 FindLanding(SnowVolume snow, Vector3 offset, float clearance)
        {
            Vector3 footing = transform.position - Vector3.up * RollingRadius;
            for (int i = 0; i < 3; i++)
            {
                Vector3 landing = footing + offset;
                Vector3 probe = landing + Vector3.up * .55f;
                if (snow.FindObstruction(probe, Vector3.down, .91f, 0f, out Vector3 floor))
                    landing.y = floor.y;
                landing += Vector3.up * clearance;
                if (snow.Sample(landing) >= clearance * .65f)
                    return landing;
                offset *= .65f;
            }
            return footing + offset + Vector3.up * clearance;
        }

        internal void Stumble(Vector3 target, float elapsed)
        {
            Vector3 gaze = Vector3.ProjectOnPlane(target - headLanding, Vector3.up);
            Quaternion facing = gaze.sqrMagnitude > .0001f ? Quaternion.LookRotation(gaze) : transform.rotation;
            float t = Mathf.Clamp01(elapsed / FallTime);
            float drop = t * t;
            if (bucketFalling)
            {
                PlaceOnArc(bucketPivot, bucketStart.position, bucketLanding, bucketStart.rotation,
                    bucketLandedRotation, drop, .18f);
                bucketFalling = t < 1f;
            }
            if (t < 1f)
            {
                PlaceOnArc(headPivot, headStart.position, headLanding, headStart.rotation, facing, drop, .06f);
                return;
            }

            t = Mathf.SmoothStep(0f, 1f, (elapsed - FallTime - LookTime) / RebuildTime);
            PlaceOnArc(headPivot, headLanding, transform.TransformPoint(HeadMount), facing, transform.rotation, t, .17f);
        }

        internal void ReattachHead() => headPivot.SetLocalPositionAndRotation(HeadMount, Quaternion.identity);

        private void OnDestroy()
        {
            if (bucketPivot != null && bucketPivot.parent == null)
                Destroy(bucketPivot.gameObject);
        }

        private static void PlaceOnArc(Transform part, Vector3 from, Vector3 to,
            Quaternion fromRotation, Quaternion toRotation, float t, float lift)
        {
            Vector3 position = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * lift);
            part.SetPositionAndRotation(position, Quaternion.Slerp(fromRotation, toRotation, t));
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
