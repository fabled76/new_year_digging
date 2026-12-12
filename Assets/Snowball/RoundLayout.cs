using System;
using UnityEngine;

namespace Snowball
{
    [Serializable]
    internal sealed class RoundLayout
    {
        internal const int DefaultOrnamentPointQuota = 18;

        [SerializeField, Min(1)] private int ornamentPointQuota = DefaultOrnamentPointQuota;
        [SerializeField] private Transform nutcrackerSites;
        [SerializeField] private Transform snowmanSites;
        [SerializeField] private Transform ornamentSites;
        [SerializeField] private Transform snowmanOrnament;
        [SerializeField] private Transform[] scatteredOrnaments = Array.Empty<Transform>();
        [SerializeField] private Transform[] shiftingBuildings = Array.Empty<Transform>();
        [SerializeField] private MineCaves mines;

        private int lastNutcracker = -1;
        private int lastSnowman = -1;
        private Pose[] buildingHomes;

        internal int OrnamentPointQuota => ornamentPointQuota;
        internal Transform SnowmanOrnament => snowmanOrnament;
        internal MineCaves Mines => mines;
        internal int ScatterCount => scatteredOrnaments.Length;
        internal Transform ScatterItem(int index) => scatteredOrnaments[index];
        internal Transform NextNutcracker() => Pick(nutcrackerSites, ref lastNutcracker);
        internal Transform NextSnowman() => Pick(snowmanSites, ref lastSnowman);

        internal void ShiftBuildings()
        {
            if (buildingHomes == null)
            {
                buildingHomes = new Pose[shiftingBuildings.Length];
                for (int i = 0; i < shiftingBuildings.Length; i++)
                {
                    Transform building = shiftingBuildings[i];
                    if (building != null)
                        buildingHomes[i] = new Pose(building.position, building.rotation);
                }
            }

            for (int i = 0; i < shiftingBuildings.Length; i++)
            {
                Transform building = shiftingBuildings[i];
                if (building == null)
                    continue;

                Pose home = buildingHomes[i];
                Vector3 shift = home.rotation * new Vector3(
                    UnityEngine.Random.Range(-.38f, .38f), 0f, UnityEngine.Random.Range(-.16f, .16f));
                building.SetPositionAndRotation(home.position + shift, home.rotation);
            }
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

            int site = UnityEngine.Random.Range(0, count - (previous >= 0 && count > 1 ? 1 : 0));
            if (count > 1 && previous >= 0 && site >= previous)
                site++;
            previous = site;
            return group.GetChild(site);
        }
    }
}
