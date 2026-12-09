using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    internal sealed class TreeOrnamentMount : MonoBehaviour
    {
        [SerializeField] private Transform attachment;
        [SerializeField] private Vector3 localOffset;

        private void LateUpdate()
        {
            if (attachment != null)
                transform.position = attachment.position + transform.rotation * localOffset;
        }
    }
}
