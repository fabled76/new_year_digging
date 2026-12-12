using System;
using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [Serializable]
    internal sealed class RoundLayout
    {
        internal const int DefaultOrnamentPointQuota = 18;

        [Serializable]
        private sealed class Location
        {
            [SerializeField] private Transform root;
            [SerializeField] private Transform[] snowCutouts = Array.Empty<Transform>();
            [SerializeField, Min(0f)] private float horizontalSpread = 2.8f;
            [SerializeField, Min(0f)] private float verticalSpread = 1.15f;

            private static readonly Vector3[] Offsets =
            {
                new(-1f, -.65f, .18f), new(.82f, .8f, -.43f), new(.12f, -1f, -.9f),
                new(-.46f, .42f, .93f), new(.64f, -.28f, .78f)
            };

            private Pose home;
            private Pose[] cutoutHomes;
            private Collider[] geometry;
            private int previous = -1;

            internal bool Contains(Transform parent) => root != null && parent != null && parent.IsChildOf(root);

            internal void RegisterCutouts(HashSet<Collider> destination)
            {
                if (root == null)
                    return;
                home = new Pose(root.position, root.rotation);
                cutoutHomes = new Pose[snowCutouts.Length];
                var cutoutColliders = new List<Collider>();
                for (int i = 0; i < snowCutouts.Length; i++)
                {
                    Transform cutout = snowCutouts[i];
                    if (cutout == null)
                        continue;
                    cutoutHomes[i] = new Pose(root.InverseTransformPoint(cutout.position),
                        Quaternion.Inverse(root.rotation) * cutout.rotation);
                    foreach (Collider shape in cutout.GetComponentsInChildren<Collider>(true))
                        if (shape.enabled && (shape is BoxCollider || shape is SphereCollider) && destination.Add(shape))
                            cutoutColliders.Add(shape);
                }
                geometry = cutoutColliders.ToArray();
            }

            internal void Place(SnowVolume snow)
            {
                if (root == null || geometry == null)
                    return;
                int choice = PickIndex(Offsets.Length, ref previous);
                Vector3 spread = new(horizontalSpread, verticalSpread, horizontalSpread);
                Vector3 offset = Vector3.Scale(Offsets[choice], spread);
                root.SetPositionAndRotation(home.position + offset, home.rotation);
                for (int i = 0; i < snowCutouts.Length; i++)
                    if (snowCutouts[i] != null)
                    {
                        Pose relative = cutoutHomes[i];
                        snowCutouts[i].SetPositionAndRotation(root.TransformPoint(relative.position),
                            root.rotation * relative.rotation);
                    }
                snow.CarveLocation(geometry);
            }
        }

        [SerializeField, Min(1)] private int ornamentPointQuota = DefaultOrnamentPointQuota;
        [SerializeField] private Transform nutcrackerSites;
        [SerializeField] private Transform snowmanSites;
        [SerializeField] private Transform ornamentSites;
        [SerializeField] private Transform snowmanOrnament;
        [SerializeField] private Location[] locations = Array.Empty<Location>();
        [SerializeField] private MineCaves mines;

        private int lastNutcracker = -1;
        private int lastSnowman = -1;

        internal int OrnamentPointQuota => ornamentPointQuota;
        internal Transform SnowmanOrnament => snowmanOrnament;
        internal MineCaves Mines => mines;
        internal Transform NextNutcracker() => Pick(nutcrackerSites, ref lastNutcracker);
        internal Transform NextSnowman() => Pick(snowmanSites, ref lastSnowman);

        internal HashSet<Collider> RegisterLocationCutouts()
        {
            var cutouts = new HashSet<Collider>();
            foreach (Location location in locations)
                location.RegisterCutouts(cutouts);
            return cutouts;
        }

        internal void PlaceLocations(SnowVolume snow)
        {
            foreach (Location location in locations)
                location.Place(snow);
        }

        internal bool IsInLocation(Transform parent)
        {
            foreach (Location location in locations)
                if (location.Contains(parent))
                    return true;
            return false;
        }

        internal Transform[] CopyOrnamentSites()
        {
            if (ornamentSites == null)
                return Array.Empty<Transform>();

            var sites = new Transform[ornamentSites.childCount];
            for (int i = 0; i < sites.Length; i++)
                sites[i] = ornamentSites.GetChild(i);
            return sites;
        }

        private static Transform Pick(Transform group, ref int previous)
        {
            int count = group != null ? group.childCount : 0;
            if (count == 0)
                return null;

            return group.GetChild(PickIndex(count, ref previous));
        }

        private static int PickIndex(int count, ref int previous)
        {
            int site = UnityEngine.Random.Range(0, count - (previous >= 0 && count > 1 ? 1 : 0));
            if (count > 1 && previous >= 0 && site >= previous)
                site++;
            previous = site;
            return site;
        }
    }
}
