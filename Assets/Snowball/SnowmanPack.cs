using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed class SnowmanPack
    {
        private IReadOnlyList<Snowman> members;
        private Snowman aiming;
        private float throwPause;

        internal void Reset(IReadOnlyList<Snowman> group)
        {
            members = group;
            aiming = null;
            throwPause = 0f;
        }

        internal void Tick(float delta) => throwPause = Mathf.Max(0f, throwPause - delta);

        internal bool TryAim(Snowman snowman)
        {
            if (members.Count <= 1)
                return true;
            if (throwPause > 0f || aiming != null)
                return false;
            aiming = snowman;
            return true;
        }

        internal void Release(Snowman snowman, bool thrown)
        {
            if (aiming != snowman)
                return;
            aiming = null;
            if (thrown)
                throwPause = 1.15f;
        }

        internal bool CrowdsMember(Snowman snowman, Vector3 from, Vector3 next)
        {
            foreach (Snowman other in members)
            {
                if (other == snowman)
                    continue;
                float after = (other.Position - next).sqrMagnitude;
                if (after < .65f * .65f && after < (other.Position - from).sqrMagnitude)
                    return true;
            }
            return false;
        }

        internal float PathPenalty(Snowman snowman, Vector3 point)
        {
            float penalty = 0f;
            foreach (Snowman other in members)
                if (other != snowman)
                    penalty += Mathf.Max(0f, 2.4f - Vector3.Distance(other.Position, point)) * 2f;
            return penalty;
        }
    }
}
