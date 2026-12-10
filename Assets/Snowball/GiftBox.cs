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

        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Open = Animator.StringToHash("Base Layer.Open");
        private static readonly int OutIdle = Animator.StringToHash("Base Layer.OutIdle");
        private static readonly int Vanish = Animator.StringToHash("Base Layer.Vanish");
        private enum State { Closed, Opening, Opened, Vanishing, Gone }
        private State state;
        private float timeLeft;
        private float openDuration;
        private float vanishDuration;

        internal bool CanOpen => state == State.Closed;
        internal bool Sealed => state == State.Closed || state == State.Opening;
        internal Vector3 Center => shell.bounds.center;
        internal BoxCollider Shell => shell;
        internal Vector3 ReleasePosition => releasePoint.position;

        private void Awake()
        {
            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            openDuration = Array.Find(clips, clip => clip.name.EndsWith("_Open", StringComparison.Ordinal)).length;
            vanishDuration = Array.Find(clips, clip => clip.name.EndsWith("_Vanish", StringComparison.Ordinal)).length;
        }

        internal void ResetGift()
        {
            state = State.Closed;
            shell.enabled = true;
            animator.gameObject.SetActive(true);
            animator.Play(Idle, 0, 0f);
        }

        internal void BeginOpen()
        {
            state = State.Opening;
            timeLeft = openDuration;
            animator.Play(Open, 0, 0f);
        }

        internal bool Tick(float delta)
        {
            if (state == State.Closed || state == State.Gone)
                return false;

            timeLeft -= delta;
            if (timeLeft > 0f)
                return false;

            if (state == State.Opening)
            {
                state = State.Opened;
                timeLeft = .8f;
                shell.enabled = false;
                if (animator.HasState(0, OutIdle))
                    animator.Play(OutIdle, 0, 0f);
                return true;
            }
            if (state == State.Opened)
            {
                state = State.Vanishing;
                timeLeft = vanishDuration;
                animator.Play(Vanish, 0, 0f);
            }
            else
            {
                state = State.Gone;
                animator.gameObject.SetActive(false);
            }
            return false;
        }
    }
}
