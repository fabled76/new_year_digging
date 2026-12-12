using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed class Garland : IDisposable
    {
        private const int Capacity = 8;
        private const float Reach = 2.45f;
        private const float CableLength = 8f;
        private const float MinimumSpacing = .32f;
        private const float BaseHalfHeight = .065f;
        private const float BaseOffset = .071f;

        private enum Interaction { None, Take, Retrieve }

        private static readonly Color[] BulbColors =
        {
            new(1f, .26f, .18f),
            new(1f, .64f, .2f),
            new(1f, .94f, .38f),
            new(.38f, .94f, .34f),
            new(.25f, .93f, .83f),
            new(.36f, .61f, 1f),
            new(.69f, .40f, 1f),
            new(1f, .43f, .73f)
        };

        private readonly SnowVolume snow;
        private readonly Transform owner;
        private readonly Transform box;
        private readonly GarlandLightSettings lightSettings;
        private readonly Transform props;
        private readonly Transform preview;
        private readonly LineRenderer previewCable;
        private readonly MeshRenderer[] stock = new MeshRenderer[Capacity];
        private readonly List<Transform> bulbs = new(Capacity);
        private readonly List<Material> materials = new();
        private readonly (Color Color, Material Material)[] bulbStyles = new (Color, Material)[Capacity];
        private readonly System.Random colorRandom = new();
        private (float Intensity, float Range, float Glow, LightShadows Shadows) lighting;
        private readonly Material socketMaterial;
        private readonly Material cableMaterial;
        private bool carrying;
        private Pose candidate;
        private bool canPlace;
        private Interaction interaction;

        private Vector3 BoxSocket => box.TransformPoint(0f, .16f, .20f);
        private Vector3 CableStart => bulbs.Count == 0 ? BoxSocket : bulbs[^1].position;
        private int Remaining => Capacity - bulbs.Count;

        internal string InteractionHint => interaction switch
        {
            Interaction.Take => "E   TAKE GARLAND",
            Interaction.Retrieve => "E   PICK UP LAST BULB",
            _ => null
        };

        internal string PlacementHint => canPlace ? $"F   PLACE BULB  ({Remaining})" : null;

        internal Garland(SnowVolume snow, Transform owner, Transform box)
        {
            this.snow = snow;
            this.owner = owner;
            this.box = box;
            lightSettings = box.GetComponent<GarlandLightSettings>();
            lighting = lightSettings != null ? lightSettings.Values : GarlandLightSettings.Defaults;
            props = new GameObject("Garland props").transform;
            props.SetParent(box, false);

            var wood = MakeMaterial("Garland wood", new Color(.29f, .14f, .08f), new Color(.014f, .006f, .003f));
            socketMaterial = MakeMaterial("Garland socket", new Color(.12f, .17f, .12f), new Color(.011f, .014f, .009f));
            cableMaterial = MakeMaterial("Garland cable", new Color(.12f, .18f, .09f), new Color(.021f, .029f, .012f));
            var previewMaterial = MakeMaterial("Garland placement preview", new Color(.3f, .84f, .68f), new Color(.22f, .7f, .52f));

            Shape(PrimitiveType.Cube, "Crate", props, new Vector3(0f, .09f, 0f), new Vector3(.55f, .18f, .37f), wood);
            Shape(PrimitiveType.Cube, "Crate insert", props, new Vector3(0f, .189f, 0f), new Vector3(.49f, .027f, .31f), socketMaterial);
            Shape(PrimitiveType.Cube, "Cable socket", props, new Vector3(0f, .16f, .178f), new Vector3(.11f, .08f, .05f), socketMaterial);
            for (int i = 0; i < stock.Length; i++)
            {
                Color color = BulbColors[i];
                var bulbMaterial = MakeMaterial($"Garland bulb {i + 1}", color, color * lighting.Glow);
                bulbStyles[i] = (color, bulbMaterial);
                stock[i] = Shape(PrimitiveType.Sphere, "Packed bulb", props,
                    new Vector3((i % 4 - 1.5f) * .105f, .22f, (i / 4 - .5f) * .12f),
                    new Vector3(.064f, .049f, .089f), bulbMaterial).GetComponent<MeshRenderer>();
            }
            ShuffleBulbs();

            preview = new GameObject("Bulb placement preview").transform;
            preview.SetParent(props, false);
            MakeBulbBody(preview, previewMaterial, previewMaterial);
            previewCable = MakeCable(preview, previewMaterial);
            HidePreview();
        }

        internal void UpdateAim(Ray aim)
        {
            interaction = Interaction.None;
            if (bulbs.Count > 0 && LooksAt(aim, CableStart, .18f))
                interaction = Interaction.Retrieve;
            else if (!carrying && bulbs.Count == 0 && LooksAt(aim, box.TransformPoint(0f, .20f, 0f), .31f))
                interaction = Interaction.Take;

            canPlace = false;
            if (carrying && interaction == Interaction.None &&
                Physics.Raycast(aim, out RaycastHit hit, Reach, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.rigidbody == null &&
                hit.collider is not CharacterController && !hit.transform.IsChildOf(owner))
            {
                Vector3 position = hit.point + hit.normal * (BaseOffset + BaseHalfHeight);
                canPlace = CanConnect(position);
                if (canPlace)
                    candidate = new Pose(position, Quaternion.FromToRotation(Vector3.up, hit.normal));
            }

            preview.gameObject.SetActive(canPlace);
            if (canPlace)
            {
                preview.SetPositionAndRotation(candidate.position, candidate.rotation);
                SetCable(previewCable, CableStart, candidate.position);
            }
        }

        internal bool TryInteract()
        {
            switch (interaction)
            {
                case Interaction.Take:
                    carrying = true;
                    ShowStock(false);
                    break;
                case Interaction.Retrieve:
                    Object.Destroy(bulbs[^1].gameObject);
                    bulbs.RemoveAt(bulbs.Count - 1);
                    carrying = true;
                    break;
                default:
                    return false;
            }
            interaction = Interaction.None;
            HidePreview();
            return true;
        }

        internal void Place()
        {
            if (!canPlace)
                return;

            Vector3 from = CableStart;
            var style = bulbStyles[bulbs.Count];
            Transform bulb = new GameObject($"Garland bulb {bulbs.Count + 1}").transform;
            bulb.SetParent(props);
            bulb.SetPositionAndRotation(candidate.position, candidate.rotation);
            MakeBulbBody(bulb, socketMaterial, style.Material);
            SetCable(MakeCable(bulb, cableMaterial), from, bulb.position);

            var light = bulb.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = style.Color;
            ApplyLighting(light);
            light.GetUniversalAdditionalLightData().usePipelineSettings = false;
            light.shadowBias = .035f;
            light.shadowNormalBias = .15f;

            bulbs.Add(bulb);
            carrying = Remaining > 0;
            HidePreview();
        }

        internal void RefreshLighting()
        {
            if (lightSettings == null)
                return;
            var settings = lightSettings.Values;
            if (lighting == settings)
                return;

            lighting = settings;
            foreach (var style in bulbStyles)
                style.Material.SetColor("_EmissionColor", style.Color * lighting.Glow);
            foreach (Transform bulb in bulbs)
                ApplyLighting(bulb.GetComponent<Light>());
        }

        private void ApplyLighting(Light light)
        {
            light.intensity = lighting.Intensity;
            light.range = lighting.Range;
            light.shadows = lighting.Shadows;
        }

        private bool CanConnect(Vector3 position)
        {
            Vector3 offset = position - CableStart;
            float distance = offset.magnitude;
            if (distance < MinimumSpacing || distance > CableLength)
                return false;
            foreach (Transform bulb in bulbs)
                if ((bulb.position - position).sqrMagnitude < MinimumSpacing * MinimumSpacing)
                    return false;
            return !PathBlocked(CableStart, offset / distance, distance);
        }

        private bool LooksAt(Ray aim, Vector3 point, float radius)
        {
            Vector3 offset = point - aim.origin;
            float depth = Vector3.Dot(offset, aim.direction);
            return depth > 0f && depth <= Reach && (point - aim.GetPoint(depth)).sqrMagnitude <= radius * radius &&
                !PathBlocked(aim.origin, offset.normalized, offset.magnitude);
        }

        private bool PathBlocked(Vector3 from, Vector3 direction, float distance) =>
            snow.FindObstruction(from, direction, distance, .012f, out _) ||
            snow.RaycastSolid(from, direction, distance, owner, out _);

        internal void HidePreview()
        {
            preview.gameObject.SetActive(false);
            canPlace = false;
        }

        internal void Reset()
        {
            foreach (Transform bulb in bulbs)
                Object.Destroy(bulb.gameObject);
            bulbs.Clear();
            carrying = false;
            interaction = Interaction.None;
            ShuffleBulbs();
            ShowStock(true);
            HidePreview();
        }

        private void ShuffleBulbs()
        {
            for (int i = bulbStyles.Length - 1; i > 0; i--)
            {
                int other = colorRandom.Next(i + 1);
                (bulbStyles[i], bulbStyles[other]) = (bulbStyles[other], bulbStyles[i]);
            }

            for (int i = 0; i < stock.Length; i++)
                stock[i].sharedMaterial = bulbStyles[i].Material;
        }

        private void ShowStock(bool visible)
        {
            foreach (MeshRenderer bulb in stock)
                bulb.gameObject.SetActive(visible);
        }

        private Material MakeMaterial(string name, Color color, Color emission)
        {
            var material = new Material(Shader.Find("Snowball/Matte Surface")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", emission);
            materials.Add(material);
            return material;
        }

        private static void MakeBulbBody(Transform parent, Material baseMaterial, Material glassMaterial)
        {
            Shape(PrimitiveType.Cylinder, "Base", parent, Vector3.down * BaseOffset,
                new Vector3(.09f, BaseHalfHeight, .09f), baseMaterial);
            Shape(PrimitiveType.Sphere, "Glass", parent, Vector3.zero,
                new Vector3(.095f, .12f, .095f), glassMaterial);
        }

        private static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position,
            Vector3 scale, Material material)
        {
            var shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            var collider = shape.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            shape.GetComponent<MeshRenderer>().sharedMaterial = material;
            return shape;
        }

        private static LineRenderer MakeCable(Transform parent, Material material)
        {
            var segment = new GameObject("Garland cable");
            segment.transform.SetParent(parent, false);
            var line = segment.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.widthMultiplier = .018f;
            line.positionCount = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            return line;
        }

        private static void SetCable(LineRenderer line, Vector3 start, Vector3 end)
        {
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        public void Dispose()
        {
            if (props != null)
                Object.Destroy(props.gameObject);
            foreach (Material material in materials)
                Object.Destroy(material);
        }
    }
}
