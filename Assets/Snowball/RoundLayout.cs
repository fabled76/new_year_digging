using System;
using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [Serializable]
    internal sealed class RoundLayout
    {
        internal const int DefaultOrnamentPointQuota = 18;
        private enum SiteKind { Building, PrizeGift, DecoyGift }

        [Serializable]
        private sealed class Location
        {
            [SerializeField] private Transform root;
            [SerializeField] private Transform[] snowCutouts = Array.Empty<Transform>();
            [SerializeField] private Transform fixedOrnament;
            [SerializeField] private SiteKind siteKind;
            [SerializeField, Min(0f)] private float horizontalSpread = 2.8f;
            [SerializeField, Min(0f)] private float verticalSpread = 1.15f;

            private static readonly Vector3[] Offsets =
            {
                new(-1f, -.65f, .18f), new(.82f, .8f, -.43f), new(.12f, -1f, -.9f),
                new(-.46f, .42f, .93f), new(.64f, -.28f, .78f)
            };

            private Pose home;
            private Pose fixedOrnamentHome;
            private Pose[] cutoutHomes;
            private Collider[] geometry;

            internal Transform Root => root;
            internal Pose Home => home;
            internal SiteKind Kind => siteKind;

            internal bool Contains(Transform parent) => root != null && parent != null && parent.IsChildOf(root);
            internal bool ContainsPoint(Vector3 point)
            {
                if (geometry == null)
                    return false;
                foreach (Collider shape in geometry)
                    if (shape != null && SnowVolume.IsInsideLocationCutout(shape, point))
                        return true;
                return false;
            }

            internal IEnumerable<Vector3> ShelterCenters()
            {
                if (geometry == null)
                    yield break;
                foreach (Collider shape in geometry)
                    if (shape is BoxCollider box)
                        yield return box.transform.TransformPoint(box.center);
                    else if (shape is SphereCollider sphere)
                        yield return sphere.transform.TransformPoint(sphere.center);
            }

            internal Pose? OrnamentPose(Transform item) => root != null && fixedOrnament == item
                ? new Pose(root.TransformPoint(fixedOrnamentHome.position), root.rotation * fixedOrnamentHome.rotation)
                : null;

            internal void RegisterCutouts(HashSet<Collider> destination)
            {
                if (root == null)
                    return;
                home = new Pose(root.position, root.rotation);
                if (fixedOrnament != null)
                    fixedOrnamentHome = new Pose(root.InverseTransformPoint(fixedOrnament.position),
                        Quaternion.Inverse(root.rotation) * fixedOrnament.rotation);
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

            internal void Place(SnowVolume snow, Pose placement, bool jitter)
            {
                if (root == null || geometry == null)
                    return;
                Vector3 offset = Vector3.zero;
                if (jitter)
                {
                    Vector3 spread = new(horizontalSpread * .28f, verticalSpread * .45f, horizontalSpread * .28f);
                    offset = Vector3.Scale(Offsets[UnityEngine.Random.Range(0, Offsets.Length)], spread);
                }
                root.SetPositionAndRotation(placement.position + offset, placement.rotation);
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
        [SerializeField] private Transform prizeGiftSites;
        [SerializeField] private Transform decoyGiftSites;
        [SerializeField] private Location[] locations = Array.Empty<Location>();
        [SerializeField] private MineCaves mines;

        private int lastNutcracker = -1;
        private int lastSnowman = -1;
        private int lastPrize = -1;
        private int lastDecoy = -1;
        private int[] previousBuildings;
        private readonly List<Vector3> occupied = new();
        private readonly List<Vector3> approaches = new();

        internal int OrnamentPointQuota => ornamentPointQuota;
        internal Transform SnowmanOrnament => snowmanOrnament;
        internal MineCaves Mines => mines;
        internal int BuildingCount => Array.FindAll(locations, location =>
            location.Kind == SiteKind.Building && location.Root != null && location.Root.gameObject.activeInHierarchy).Length;

        internal void VisitLocations(Vector3 center, HashSet<Transform> visited, HashSet<Transform> visitedMines)
        {
            foreach (Location location in locations)
                if (location.Kind == SiteKind.Building && location.Root != null && location.Root.gameObject.activeInHierarchy &&
                    !visited.Contains(location.Root) && location.ContainsPoint(center))
                    visited.Add(location.Root);
            mines?.Visit(center, visitedMines);
        }
        internal Transform NextNutcracker(SnowVolume snow) => Reserve(nutcrackerSites, 3.65f, ref lastNutcracker, site =>
        {
            // A buried capsule needs a solid floor and space to make its first cut toward the hub.
            for (float distance = 0f; distance <= 2.45f; distance += .6f)
            {
                Vector3 p = site.position + site.forward * distance;
                if (snow.Sample(p - Vector3.up * .55f) > -.14f || snow.Sample(p + Vector3.up * .62f) > .10f ||
                    snow.HasFixedObstacle(p + Vector3.up * .65f, .43f) || snow.HasFixedObstacle(p + Vector3.up * 1.38f, .43f))
                    return false;
            }
            return true;
        });
        internal Transform NextSnowman() => Reserve(snowmanSites, 3.2f, ref lastSnowman);

        internal HashSet<Collider> RegisterLocationCutouts()
        {
            var cutouts = new HashSet<Collider>();
            foreach (Location location in locations)
                location.RegisterCutouts(cutouts);
            return cutouts;
        }

        internal void PlaceLocations(SnowVolume snow, Vector3 start)
        {
            occupied.Clear();
            approaches.Clear();
            var buildings = new List<Location>();
            foreach (Location location in locations)
                if (location.Root != null && location.Kind == SiteKind.Building)
                    buildings.Add(location);

            int count = buildings.Count;
            var slots = new int[count];
            for (int i = 0; i < count; i++)
                slots[i] = i;

            bool changes = false;
            for (int attempt = 0; attempt < 20 && !changes; attempt++)
            {
                for (int i = 0; i < count; i++)
                {
                    int other = UnityEngine.Random.Range(i, count);
                    (slots[i], slots[other]) = (slots[other], slots[i]);
                }
                changes = true;
                for (int i = 0; previousBuildings != null && count > 1 && i < count; i++)
                    changes &= slots[i] != previousBuildings[i];
            }
            if (!changes)
                for (int i = 0; i < count; i++)
                    slots[i] = previousBuildings[(i + 1) % count];
            previousBuildings = slots;

            for (int i = 0; i < count; i++)
            {
                Location building = buildings[i];
                Vector3 site = buildings[slots[i]].Home.position;
                Vector3 from = Vector3.ProjectOnPlane(start - building.Home.position, Vector3.up);
                Vector3 toward = Vector3.ProjectOnPlane(start - site, Vector3.up);
                float yaw = Vector3.SignedAngle(from, toward, Vector3.up);
                building.Place(snow, new Pose(site, Quaternion.Euler(0f, yaw, 0f) * building.Home.rotation), jitter: true);
                occupied.Add(building.Root.position);
            }
        }

        internal bool CanUseMineSite(Vector3 point) => IsFree(point, 5.2f);
        internal bool CanScatter(Vector3 point) => IsFree(point, 3.65f);

        internal void PlaceGifts(SnowVolume snow, Vector3 start, bool far)
        {
            if (mines != null)
                foreach (Transform cave in mines.Caves)
                    if (cave != null)
                        occupied.Add(cave.position);

            foreach (Location location in locations)
            {
                if (location.Root == null || location.Kind == SiteKind.Building)
                    continue;
                Transform site = location.Kind == SiteKind.PrizeGift
                    ? Reserve(prizeGiftSites, 3.5f, ref lastPrize, farFrom: far ? start : null)
                    : Reserve(decoyGiftSites, 3.5f, ref lastDecoy, farFrom: far ? start : null);
                if (site == null)
                    continue;
                location.Place(snow, new Pose(site.position, site.rotation), jitter: false);
            }
        }

        private bool IsFree(Vector3 point, float spacing)
        {
            foreach (Vector3 used in occupied)
                if ((used - point).sqrMagnitude < spacing * spacing)
                    return false;
            return true;
        }

        internal void PlaceSurfaces(SnowVolume snow, Vector3 start, IReadOnlyList<Vector3> protectedSites, int night)
        {
            var anchors = new List<Vector3>(approaches);
            foreach (Location location in locations)
                if (location.Root != null && Vector3.Distance(start, location.Root.position) > 7f)
                    anchors.Add(location.Root.position);
            if (mines != null)
                foreach (Transform cave in mines.Caves)
                    if (cave != null)
                        anchors.Add(cave.position);
            snow.PlaceSurfaces(start, anchors, protectedSites, night);
        }

        internal bool IsInLocation(Transform parent)
        {
            foreach (Location location in locations)
                if (location.Contains(parent))
                    return true;
            return false;
        }

        internal Pose? FixedOrnamentPose(Transform item)
        {
            foreach (Location location in locations)
                if (location.OrnamentPose(item) is Pose pose)
                    return pose;
            return null;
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

        internal List<Transform> ExtraSnowmanSites(Transform primary, int count, Vector3 start)
        {
            var chosen = new List<Transform>(count);
            var candidates = new List<Transform>();
            if (snowmanSites == null)
                return chosen;
            foreach (Transform site in snowmanSites)
                if (site != primary && Vector3.Distance(site.position, start) > 4f && IsFree(site.position, 2.4f))
                    candidates.Add(site);

            while (chosen.Count < count && candidates.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, candidates.Count);
                Transform site = candidates[index];
                candidates.RemoveAt(index);
                if ((primary == null || Vector3.Distance(site.position, primary.position) > 2.4f) &&
                    !chosen.Exists(other => Vector3.Distance(other.position, site.position) < 2.4f))
                    chosen.Add(site);
            }
            for (int i = 0; chosen.Count < count && i < snowmanSites.childCount; i++)
            {
                Transform site = snowmanSites.GetChild(i);
                if (site != primary && !chosen.Contains(site))
                    chosen.Add(site);
            }
            return chosen;
        }

        internal bool TryShelterStart(SnowVolume snow, Vector3 hubFeet, List<Vector3> route, out Pose spawn)
        {
            var buildings = new List<Location>();
            foreach (Location site in locations)
                if (site.Kind == SiteKind.Building && site.Root != null && site.Root.gameObject.activeInHierarchy)
                    buildings.Add(site);

            for (int i = 0; i < buildings.Count; i++)
            {
                int next = UnityEngine.Random.Range(i, buildings.Count);
                (buildings[i], buildings[next]) = (buildings[next], buildings[i]);
                foreach (Vector3 center in buildings[i].ShelterCenters())
                {
                    foreach (RaycastHit hit in Physics.RaycastAll(center + Vector3.up * .6f, Vector3.down, 3.8f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.normal.y < .65f || hit.rigidbody != null)
                            continue;
                        Vector3 feet = hit.point + Vector3.up * .06f;
                        Vector3 waist = feet + Vector3.up * .85f;
                        if (!buildings[i].ContainsPoint(waist) || snow.Sample(waist) < .32f ||
                            !snow.TryStarterPassage(hubFeet, feet, route))
                            continue;
                        snow.CarveStarterPassage(route);
                        Vector3 direction = Vector3.ProjectOnPlane(route[^2] - feet, Vector3.up);
                        spawn = new Pose(feet, Quaternion.LookRotation(direction.normalized));
                        return true;
                    }
                }
            }
            spawn = default;
            return false;
        }

        private Transform Reserve(Transform group, float spacing, ref int previous, Predicate<Transform> allowed = null, Vector3? farFrom = null)
        {
            int count = group != null ? group.childCount : 0;
            if (count == 0)
                return null;
            var open = new List<int>(count);
            for (int i = 0; i < count; i++)
                if (i != previous && Fits(group.GetChild(i)))
                    open.Add(i);

            if (open.Count != 0)
            {
                if (farFrom is Vector3 from)
                    open.Sort((a, b) => (group.GetChild(b).position - from).sqrMagnitude.CompareTo((group.GetChild(a).position - from).sqrMagnitude));
                int options = farFrom.HasValue ? Mathf.CeilToInt(open.Count * .40f) : open.Count;
                previous = open[UnityEngine.Random.Range(0, options)];
            }
            else if (previous < 0 || !Fits(group.GetChild(previous)))
                return null;

            Transform site = group.GetChild(previous);
            occupied.Add(site.position);
            approaches.Add(site.position);
            return site;

            bool Fits(Transform candidate) => IsFree(candidate.position, spacing) && (allowed == null || allowed(candidate));
        }
    }
}
