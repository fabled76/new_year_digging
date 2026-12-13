using UnityEngine;

namespace Snowball
{
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class SnowballMotor : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 3.8f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.05f;

        private readonly Collider[] overhead = new Collider[16];
        private CharacterController controller;
        private float verticalSpeed;
        private float standingHeight;
        private float standingStepOffset;
        private Vector3 standingCenter;

        internal bool IsCrouching { get; private set; }
        internal bool IsGrounded => controller.isGrounded;
        internal bool Jumped { get; private set; }
        internal bool Landed { get; private set; }
        internal float ViewDrop => standingHeight - controller.height;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            standingHeight = controller.height;
            standingStepOffset = controller.stepOffset;
            standingCenter = controller.center;
        }

        internal void UpdateCrouch(bool held)
        {
            if (held == IsCrouching || (!held && !HasStandingRoom()))
                return;
            SetCrouch(held);
        }

        internal void ResetCrouch() => SetCrouch(false);

        private void SetCrouch(bool crouching)
        {
            if (IsCrouching == crouching)
                return;

            float height = crouching ? Mathf.Max(.86f, controller.radius * 2f) : standingHeight;
            if (crouching)
                controller.stepOffset = Mathf.Min(.14f, standingStepOffset);
            controller.height = height;
            controller.center = standingCenter - Vector3.up * ((standingHeight - height) * .5f);
            if (!crouching)
                controller.stepOffset = standingStepOffset;
            IsCrouching = crouching;
        }

        private bool HasStandingRoom()
        {
            float radius = Mathf.Max(.01f, controller.radius - controller.skinWidth);
            Vector3 crouchedTop = transform.TransformPoint(controller.center +
                Vector3.up * (controller.height * .5f - controller.radius));
            Vector3 standingTop = transform.TransformPoint(standingCenter +
                Vector3.up * (standingHeight * .5f - controller.radius));
            int count = Physics.OverlapCapsuleNonAlloc(crouchedTop, standingTop, radius, overhead,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (overhead[i] != controller)
                    return false;
            return true;
        }

        internal void Step(Vector3 direction, bool jump, float delta)
        {
            float gravity = Physics.gravity.y;
            bool wasGrounded = controller.isGrounded;
            Jumped = wasGrounded && jump && !IsCrouching;
            if (controller.isGrounded)
                verticalSpeed = jump && !IsCrouching ? Mathf.Sqrt(-2f * gravity * jumpHeight) : -2f;

            verticalSpeed += gravity * delta;
            float moveSpeed = IsCrouching ? speed * .42f : speed;
            CollisionFlags contacts = controller.Move((direction * moveSpeed + Vector3.up * verticalSpeed) * delta);
            Landed = !wasGrounded && controller.isGrounded && verticalSpeed < -3.5f;
            if ((contacts & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
                verticalSpeed = 0f;
        }

        internal void ResetPosition(Vector3 position)
        {
            controller.enabled = false;
            transform.position = position;
            controller.enabled = true;
            verticalSpeed = 0f;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Rigidbody body = hit.rigidbody;
            if (body == null || body.isKinematic || Mathf.Abs(hit.normal.y) > .55f)
                return;

            Vector3 direction = Vector3.ProjectOnPlane(hit.moveDirection, Vector3.up).normalized;
            float push = Mathf.Clamp(1.35f - Vector3.Dot(body.linearVelocity, direction), 0f, .14f);
            body.AddForce(direction * push, ForceMode.VelocityChange);
        }
    }
}
