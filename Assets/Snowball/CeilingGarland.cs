using System;
using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [ExecuteAlways]
    internal sealed class CeilingGarland : MonoBehaviour
    {
        [SerializeField] private Light[] bulbs = Array.Empty<Light>();
        [SerializeField] private LineRenderer[] cables = Array.Empty<LineRenderer>();

        internal IReadOnlyList<Light> Bulbs => bulbs;

        internal void SetLoopVisible(bool visible)
        {
            if (cables.Length > 0 && cables[0] != null)
                cables[0].enabled = visible;
        }

        private void Awake() => AlignCables();

        private void LateUpdate()
        {
            if (!Application.IsPlaying(gameObject))
                AlignCables();
        }

        private void AlignCables()
        {
            if (cables.Length != bulbs.Length)
                return;
            for (int i = 0; i < bulbs.Length; i++)
            {
                Light previous = bulbs[(i + bulbs.Length - 1) % bulbs.Length];
                if (previous == null || bulbs[i] == null || cables[i] == null)
                    continue;
                Vector3 from = previous.transform.position;
                Vector3 to = bulbs[i].transform.position;
                LineRenderer cable = cables[i];
                Vector3 start = cable.useWorldSpace ? from : cable.transform.InverseTransformPoint(from);
                Vector3 end = cable.useWorldSpace ? to : cable.transform.InverseTransformPoint(to);
                if (cable.positionCount != 3 || cable.GetPosition(0) != start || cable.GetPosition(2) != end)
                    Garland.SetCable(cable, from, to, .07f);
            }
        }
    }
}
