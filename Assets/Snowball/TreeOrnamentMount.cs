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

        internal static Transform Alternate(Transform original, Vector3 position)
        {
            var root = new GameObject(original.name + " Night Two");
            root.SetActive(false);
            root.transform.SetParent(original.parent);
            root.transform.SetPositionAndRotation(position, original.rotation);
            root.transform.localScale = original.localScale;
            if (original.TryGetComponent<TreeOrnamentMount>(out var source))
            {
                var mount = root.AddComponent<TreeOrnamentMount>();
                mount.attachment = source.attachment;
                mount.attachmentOffset = source.attachmentOffset;
                mount.cordEnd = source.cordEnd;
                if (source.cord != null)
                {
                    mount.cord = root.AddComponent<LineRenderer>();
                    mount.cord.sharedMaterial = source.cord.sharedMaterial;
                    mount.cord.widthCurve = source.cord.widthCurve;
                    mount.cord.widthMultiplier = source.cord.widthMultiplier;
                    mount.cord.shadowCastingMode = source.cord.shadowCastingMode;
                    mount.cord.receiveShadows = source.cord.receiveShadows;
                    mount.cord.positionCount = 2;
                    mount.cord.enabled = false;
                }
            }
            root.SetActive(true);
            return root.transform;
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
