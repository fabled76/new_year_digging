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

        internal void Place(SnowVolume snow)
        {
            if (sites.Length < caves.Length)
                return;

            var choices = (Transform[])sites.Clone();
            for (int i = 0; i < caves.Length; i++)
            {
                int selected = Random.Range(i, choices.Length);
                (choices[i], choices[selected]) = (choices[selected], choices[i]);
                Transform site = choices[i];
                Transform cave = caves[i];
                if (site == null || cave == null)
                    continue;

                cave.SetPositionAndRotation(site.position, site.rotation);
                snow.CarveMine(cave);
            }
            Physics.SyncTransforms();
        }
    }
}
