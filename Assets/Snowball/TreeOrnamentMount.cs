using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    internal sealed class TreeOrnamentMount : MonoBehaviour
    {
        [SerializeField] private Transform attachment;
        [SerializeField] private Vector3 attachmentOffset;
        [SerializeField] private LineRenderer cord;
        [SerializeField] private Vector3 cordEnd;
        private Vector3 localOffset;

        private Vector3 AnchorPosition => attachment.position + attachment.rotation * attachmentOffset;

        private void Awake()
        {
            if (attachment != null)
                localOffset = Quaternion.Inverse(transform.rotation) * (transform.position - AnchorPosition);
        }

        internal void SetHung(bool hung)
        {
            if (cord != null)
                cord.enabled = hung;
            if (hung)
                UpdateMount();
        }

        private void LateUpdate() => UpdateMount();

        private void UpdateMount()
        {
            if (attachment == null)
                return;

            Vector3 anchor = AnchorPosition;
            transform.position = anchor + transform.rotation * localOffset;
            if (cord != null && cord.enabled)
            {
                cord.SetPosition(0, anchor);
                cord.SetPosition(1, transform.position + transform.rotation * cordEnd);
            }
        }
    }
}
