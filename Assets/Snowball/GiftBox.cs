using System;
using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    internal sealed class GiftBox : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private BoxCollider shell;
        [SerializeField] private Transform releasePoint;
        [SerializeField] private OpeningSound openingSound;

        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Open = Animator.StringToHash("Base Layer.Open");
        private static readonly int OutIdle = Animator.StringToHash("Base Layer.OutIdle");
        private static readonly int Vanish = Animator.StringToHash("Base Layer.Vanish");
        private enum State { Closed, Opening, Opened, Vanishing, Gone }
        private enum OpeningSound { Pop, RedLid, Mimic, Spring }
        private State state;
        private float timeLeft;
        private float openDuration;
        private float vanishDuration;
        private Transform spring;
        private Transform opener;
        private Vector3 springFront;
        private Vector3 openingEye;
        private Vector3 openingFace;

        internal bool CanOpen => state == State.Closed;
        internal bool Sealed => state == State.Closed || state == State.Opening;
        internal Vector3 Center => shell.bounds.center;
        internal BoxCollider Shell => shell;
        internal Vector3 ReleasePosition => releasePoint.position;

        internal Vector3 FindReleasePosition(SnowVolume snow, float clearance)
        {
            if (IsClear(ReleasePosition))
                return ReleasePosition;

            Vector3 direction = (openingEye - openingFace).normalized;
            for (float distance = .22f; distance <= 1.65f; distance += .22f)
            {
                Vector3 point = openingFace + direction * distance;
                if (IsClear(point))
                    return point;
            }
            return ReleasePosition;

            bool IsClear(Vector3 point) => snow.Sample(point) >= clearance && !snow.HasFixedObstacle(point, clearance);
        }

        private void Awake()
        {
            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            openDuration = Array.Find(clips, clip => clip.name.EndsWith("_Open", StringComparison.Ordinal)).length;
            vanishDuration = Array.Find(clips, clip => clip.name.EndsWith("_Vanish", StringComparison.Ordinal)).length;
            if (Array.Exists(clips, clip => clip.name.EndsWith("_OutIdle", StringComparison.Ordinal)))
            {
                foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true))
                    if (bone.name == "spring")
                    {
                        spring = bone;
                        springFront = spring.InverseTransformDirection(animator.transform.TransformDirection(Vector3.left));
                        break;
                    }
            }
        }

        internal void ResetGift()
        {
            state = State.Closed;
            opener = null;
            shell.enabled = true;
            animator.gameObject.SetActive(true);
            animator.Play(Idle, 0, 0f);
        }

        internal void BeginOpen(Transform viewer)
        {
            opener = viewer;
            openingEye = viewer.position;
            openingFace = shell.ClosestPoint(openingEye);
            if (shell.Raycast(new Ray(openingEye, viewer.forward), out RaycastHit hit, 2.2f))
                openingFace = hit.point;
            state = State.Opening;
            timeLeft = openDuration;
            animator.Play(Open, 0, 0f);
            GameAudio.PlayAt(openingSound switch
            {
                OpeningSound.RedLid => SoundCue.RedBoxOpen,
                OpeningSound.Mimic => SoundCue.MimicChomp,
                OpeningSound.Spring => SoundCue.JackSpring,
                _ => SoundCue.BoxPop
            }, Center);
        }

        internal bool Tick(float delta)
        {
            if (state == State.Closed || state == State.Gone || (state == State.Opened && spring != null))
                return false;

            timeLeft -= delta;
            if (timeLeft > 0f)
                return false;

            if (state == State.Opening)
            {
                state = State.Opened;
                timeLeft = .8f;
                shell.enabled = spring != null;
                if (animator.HasState(0, OutIdle))
                    animator.Play(OutIdle, 0, 0f);
                return true;
            }
            if (state == State.Opened)
            {
                state = State.Vanishing;
                timeLeft = vanishDuration;
                animator.Play(Vanish, 0, 0f);
                GameAudio.PlayAt(SoundCue.BoxVanish, Center);
            }
            else
            {
                state = State.Gone;
                animator.gameObject.SetActive(false);
            }
            return false;
        }

        private void LateUpdate()
        {
            if (spring == null || opener == null || (state != State.Opening && state != State.Opened))
                return;

            Vector3 direction = Vector3.ProjectOnPlane(opener.position - spring.position, Vector3.up);
            Vector3 forward = Vector3.ProjectOnPlane(spring.TransformDirection(springFront), Vector3.up);
            if (direction.sqrMagnitude > .01f && forward.sqrMagnitude > .01f)
                spring.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(forward, direction, Vector3.up), Vector3.up) * spring.rotation;
        }
    }
}
