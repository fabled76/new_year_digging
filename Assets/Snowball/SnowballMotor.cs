using UnityEngine;

namespace Snowball
{
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class SnowballMotor : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 3.8f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.05f;

        private CharacterController controller;
        private float verticalSpeed;

        private void Awake() => controller = GetComponent<CharacterController>();

        internal void Step(Vector3 direction, bool jump, float delta)
        {
            float gravity = Physics.gravity.y;
            if (controller.isGrounded)
                verticalSpeed = jump ? Mathf.Sqrt(-2f * gravity * jumpHeight) : -2f;

            verticalSpeed += gravity * delta;
            CollisionFlags contacts = controller.Move((direction * speed + Vector3.up * verticalSpeed) * delta);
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
