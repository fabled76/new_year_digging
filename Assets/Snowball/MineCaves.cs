using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    internal sealed class MineCaves : MonoBehaviour
    {
        [SerializeField] private Transform[] sites = System.Array.Empty<Transform>();
        [SerializeField] private Transform[] caves = System.Array.Empty<Transform>();
        [SerializeField] private Transform cartToy;
        [SerializeField] private Transform cartSocket;

        internal Transform CartToy => cartToy;
        internal Transform CartSocket => cartSocket;
        internal IReadOnlyList<Transform> Caves => caves;
        internal int ActiveCount => System.Array.FindAll(caves, IsActive).Length;

        internal void Visit(Vector3 center, HashSet<Transform> visited)
        {
            foreach (Transform cave in caves)
            {
                if (!IsActive(cave) || visited.Contains(cave))
                    continue;
                Vector3 local = cave.InverseTransformPoint(center);
                if (Mathf.Abs(local.x) < 1f && local.y > .25f && local.y < 2.25f && Mathf.Abs(local.z) < 1.65f)
                    visited.Add(cave);
            }
        }

        private static bool IsActive(Transform cave) => cave != null && cave.gameObject.activeInHierarchy;

        internal void Place(SnowVolume snow, System.Predicate<Vector3> allowed)
        {
            var choices = System.Array.FindAll(sites, site => site != null && allowed(site.position));
            var selected = new Transform[caves.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                int other = Random.Range(i, choices.Length);
                (choices[i], choices[other]) = (choices[other], choices[i]);
            }
            if (!PickSite(0))
                return;

            for (int i = 0; i < caves.Length; i++)
            {
                Transform cave = caves[i];
                if (cave == null)
                    continue;

                Transform site = selected[i];
                cave.SetPositionAndRotation(site.position, site.rotation);
                snow.CarveMine(cave);
            }
            Physics.SyncTransforms();

            bool PickSite(int index)
            {
                if (index == selected.Length)
                    return true;
                foreach (Transform site in choices)
                {
                    bool fits = true;
                    for (int i = 0; i < index; i++)
                        if ((selected[i].position - site.position).sqrMagnitude < 4.75f * 4.75f)
                        {
                            fits = false;
                            break;
                        }
                    if (!fits)
                        continue;
                    selected[index] = site;
                    if (PickSite(index + 1))
                        return true;
                }
                return false;
            }
        }
    }
}
