using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    internal sealed class TreeOrnamentMount : MonoBehaviour
    {
        [SerializeField] private Transform attachment;
        [SerializeField] private Vector3 localOffset;
        [SerializeField] private LineRenderer cord;
        [SerializeField] private Vector3 cordEnd;

        internal void SetHung(bool hung)
        {
            if (cord != null)
                cord.enabled = hung;
        }

        private void LateUpdate()
        {
            if (attachment == null)
                return;

            transform.position = attachment.position + transform.rotation * localOffset;
            if (cord != null && cord.enabled)
            {
                cord.SetPosition(0, attachment.position);
                cord.SetPosition(1, transform.position + transform.rotation * cordEnd);
            }
        }
    }
}
