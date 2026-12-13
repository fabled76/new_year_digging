using UnityEngine;

namespace Snowball
{
    internal sealed partial class SnowVolume
    {
        private BoxCollider treeFooting;
        private BoxCollider[] hutFootings;

        internal void SetIceFootings(BoxCollider tree, BoxCollider[] huts)
        {
            if (snowSpheres.Count != 1)
                return;
            treeFooting = tree;
            hutFootings = huts;
            HideFooting(tree);
            foreach (BoxCollider hut in huts)
                HideFooting(hut);
        }

        private static void HideFooting(BoxCollider footing)
        {
            if (footing == null)
                return;
            footing.enabled = false;
            if (footing.TryGetComponent(out Renderer renderer))
                renderer.enabled = false;
        }

        internal void BuildIceFootings()
        {
            if (hutFootings == null)
                return;
            if (treeFooting != null)
                BuildIceFooting(treeFooting, true);
            foreach (BoxCollider hut in hutFootings)
                if (hut != null)
                    BuildIceFooting(hut, false);
        }

        private void BuildIceFooting(BoxCollider footing, bool tree)
        {
            Transform anchor = footing.transform;
            Bounds globe = snowSpheres[0].Bounds;
            float globeRadius = globe.extents.x;
            Vector3 scale = anchor.lossyScale;
            Vector3 halfSize = Vector3.Scale(footing.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))) * .5f;
            Vector3 top = anchor.TransformPoint(footing.center) + Vector3.up * halfSize.y;
            Vector3 side = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(top - globe.center, Vector3.up).normalized);
            Vector3 outward = Vector3.Cross(side, Vector3.up);
            Vector3 down = tree
                ? (Vector3.down + new Vector3(-.085f, 0f, .045f)).normalized
                : (outward + side * .34f + Vector3.down * .86f).normalized;
            Vector3 offset = top - globe.center;
            float along = Vector3.Dot(offset, down);
            float depth = -along + Mathf.Sqrt(Mathf.Max(0f, along * along + globeRadius * globeRadius - offset.sqrMagnitude));
            Vector3 rootPoint = top + down * (depth + .5f);
            Vector3 across = tree ? anchor.right : side;
            float deckAngle = Vector3.SignedAngle(across, anchor.right, Vector3.up);
            deckAngle = Mathf.DeltaAngle(0f, deckAngle * 2f) * .5f;
            float rootWidth = tree ? 3.65f : 2.45f;
            float rootDepth = tree ? 2.35f : 1.85f;
            float clearance = Mathf.Max(rootWidth, halfSize.x, halfSize.z) + 1.4f;
            var region = new Bounds(top, Vector3.zero);
            region.Encapsulate(rootPoint);
            region.Expand(new Vector3(2f * clearance, Step * 3f, 2f * clearance));
            Vector3Int min = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt((region.min - origin) / Step));
            Vector3Int max = Vector3Int.Min(cells, Vector3Int.CeilToInt((region.max - origin) / Step));
            Vector3Int first = cells;
            Vector3Int last = Vector3Int.one * -1;

            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                var cell = new Vector3Int(x, y, z);
                Vector3 point = Position(cell);
                float height = Mathf.InverseLerp(rootPoint.y, top.y, point.y);
                float bow = Mathf.Sin(height * Mathf.PI);
                Vector3 center = Vector3.Lerp(rootPoint, top, height) + across * (bow * (tree ? .98f : -.85f));
                float shoulder = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.80f, 1f, height));
                if (!tree)
                {
                    // Give the floor a full neck before the branch bends into the side of the globe.
                    float collar = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(top.y - 1.6f, top.y - .75f, point.y));
                    center = Vector3.Lerp(center, top, collar);
                    shoulder = Mathf.Max(shoulder, collar);
                }
                Vector3 delta = point - center;
                float taper = Mathf.Pow(1f - height, .70f);
                float width = Mathf.Lerp(.62f + rootWidth * taper, halfSize.x * 1.12f, shoulder);
                float length = Mathf.Lerp(.58f + rootDepth * taper, halfSize.z * 1.12f, shoulder);
                Vector3 axisX = Quaternion.AngleAxis(deckAngle * shoulder, Vector3.up) * across;
                Vector3 axisZ = Vector3.Cross(axisX, Vector3.up);
                float u = Mathf.Abs(Vector3.Dot(delta, axisX)) / width;
                float v = Mathf.Abs(Vector3.Dot(delta, axisZ)) / length;
                float shape = Mathf.Max(u, v) + Mathf.Min(u, v) * .30f;
                float roughness = (Mathf.PerlinNoise(point.y * .24f + point.x * .27f, point.z * .28f) - .5f)
                    * .21f * (1f - shoulder);
                float density = Mathf.Max((shape - 1f) * Mathf.Min(width, length) + roughness,
                    Mathf.Max(point.y - top.y, snowSpheres[0].Sample(point)));
                if (density > Step)
                    continue;

                float previous = field[x, y, z];
                if (density >= 0f && density >= previous)
                    continue;
                field[x, y, z] = Mathf.Min(previous, density);
                if (density < 0f)
                    surfaces[x, y, z] = SnowSurface.FoundationIce;
                first = Vector3Int.Min(first, cell);
                last = Vector3Int.Max(last, cell);
            }
            RebuildCut(first, last);
        }
    }
}
