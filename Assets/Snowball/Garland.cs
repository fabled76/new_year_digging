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
        internal const int StandardCapacity = 8;
        private const int MaxCapacity = StandardCapacity * 2;
        private const float Reach = 2.45f;
        private const float CableLength = 8f;
        private const float MinimumSpacing = .32f;
        private const float BaseHalfHeight = .065f;
        private const float BaseOffset = .071f;
        private const float FlickerRange = 4.5f;
        private const float ExtinguishRange = 1.15f;
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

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
        private readonly MeshRenderer[] stock = new MeshRenderer[MaxCapacity];
        private readonly List<(Light Light, MeshRenderer Glass, float CableLength)> bulbs = new(MaxCapacity);
        private readonly List<Light> guideLights = new();
        private readonly List<MeshRenderer> guideGlass = new();
        private readonly MaterialPropertyBlock bulbProperties = new();
        private readonly List<Material> materials = new();
        private readonly (Color Color, Material Material)[] bulbStyles = new (Color, Material)[MaxCapacity];
        private readonly System.Random colorRandom = new();
        private (float Intensity, float Range, float Glow, LightShadows Shadows) lighting;
        private readonly Material socketMaterial;
        private readonly Material cableMaterial;
        private bool carrying;
        private Pose candidate;
        private bool canPlace;
        private Interaction interaction;
        private float cableLength;
        private int capacity = StandardCapacity;
        private readonly Pose boxHome;

        private Vector3 BoxSocket => box.TransformPoint(0f, .16f, .20f);
        private Vector3 CableStart => bulbs.Count == 0 ? BoxSocket : bulbs[^1].Light.transform.position;
        private int Remaining => capacity - bulbs.Count;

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
            boxHome = new Pose(box.position, box.rotation);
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
                Color color = BulbColors[i % BulbColors.Length];
                var bulbMaterial = MakeMaterial($"Garland bulb {i + 1}", color, color * lighting.Glow);
                bulbStyles[i] = (color, bulbMaterial);
                stock[i] = Shape(PrimitiveType.Sphere, "Packed bulb", props,
                    new Vector3((i % 4 - 1.5f) * .105f, .22f + (i / 8) * .03f, (i / 4 % 2 - .5f) * .12f),
                    new Vector3(.064f, .049f, .089f), bulbMaterial).GetComponent<MeshRenderer>();
            }
            ShuffleBulbs();
            ShowStock(true);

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
                    GameAudio.PlayAt(SoundCue.GarlandBulbOff, bulbs[^1].Light.transform.position);
                    Object.Destroy(bulbs[^1].Light.gameObject);
                    cableLength = Mathf.Max(0f, cableLength - bulbs[^1].CableLength);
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

        internal float Place()
        {
            if (!canPlace)
                return cableLength;

            Vector3 from = CableStart;
            var (light, glass) = MakeLight(candidate, from, bulbs.Count, $"Garland bulb {bulbs.Count + 1}");
            float segmentLength = Vector3.Distance(from, light.transform.position);
            bulbs.Add((light, glass, segmentLength));
            GameAudio.PlayAt(SoundCue.GarlandBulbOn, light.transform.position);
            cableLength += segmentLength;
            carrying = Remaining > 0;
            HidePreview();
            return cableLength;
        }

        private (Light Light, MeshRenderer Glass) MakeLight(Pose pose, Vector3? from, int index, string name)
        {
            var style = bulbStyles[index % bulbStyles.Length];
            Transform bulb = new GameObject(name).transform;
            bulb.SetParent(props);
            bulb.SetPositionAndRotation(pose.position, pose.rotation);
            MeshRenderer glass = MakeBulbBody(bulb, socketMaterial, style.Material);
            if (from is Vector3 start)
                SetCable(MakeCable(bulb, cableMaterial), start, bulb.position);
            var light = bulb.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = style.Color;
            ApplyLighting(light);
            light.GetUniversalAdditionalLightData().usePipelineSettings = false;
            light.shadowBias = .035f;
            light.shadowNormalBias = .15f;
            return (light, glass);
        }

        internal void LightShelterRoute(IReadOnlyList<Vector3> route)
        {
            Vector3? previous = null;
            for (int i = 1; i < route.Count; i++)
            {
                Vector3 from = route[i - 1], to = route[i];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 3.6f));
                for (int k = 0; k < steps; k++)
                    Add(Vector3.Lerp(from, to, (float)k / steps));
            }
            if (route.Count > 1)
                Add(route[^1]);

            void Add(Vector3 feet)
            {
                Vector3 position = feet + Vector3.up * 1.65f;
                if (Physics.Raycast(feet + Vector3.up, Vector3.up, out RaycastHit roof, 2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && roof.rigidbody == null)
                    position = roof.point + roof.normal * .13f;
                var (light, glass) = MakeLight(new Pose(position, Quaternion.FromToRotation(Vector3.up, Vector3.down)),
                    previous, guideLights.Count, "Shelter garland bulb");
                light.shadows = LightShadows.None;
                guideLights.Add(light);
                guideGlass.Add(glass);
                previous = position;
            }
        }

        internal void RefreshLighting(Vector3? threat)
        {
            var settings = lightSettings != null ? lightSettings.Values : lighting;
            bool settingsChanged = lighting != settings;
            if (settingsChanged)
            {
                lighting = settings;
                foreach (var style in bulbStyles)
                    style.Material.SetColor(Emission, style.Color * lighting.Glow);
            }

            for (int i = 0; i < bulbs.Count; i++)
            {
                var (light, glass, _) = bulbs[i];
                if (settingsChanged)
                    ApplyLighting(light);
                SetFlicker(light, glass, i);
            }

            for (int i = 0; i < guideLights.Count; i++)
            {
                Light light = guideLights[i];
                if (settingsChanged)
                    light.range = lighting.Range;
                SetFlicker(light, guideGlass[i], i);
            }

            void SetFlicker(Light light, MeshRenderer glass, int index)
            {
                float strength = 1f;
                if (threat is Vector3 position)
                {
                    float distance = Vector3.Distance(light.transform.position, position);
                    if (distance <= ExtinguishRange)
                        strength = 0f;
                    else if (distance < FlickerRange)
                    {
                        float flicker = Mathf.PerlinNoise(Time.time * 12f, 4.7f * index + .31f);
                        float interference = Mathf.InverseLerp(FlickerRange, ExtinguishRange, distance);
                        strength = Mathf.Lerp(1f, Mathf.InverseLerp(.25f, .72f, flicker), Mathf.Sqrt(interference));
                    }
                }

                light.enabled = strength > 0f;
                light.intensity = lighting.Intensity * strength;
                bulbProperties.SetColor(Emission, light.color * (lighting.Glow * strength));
                glass.SetPropertyBlock(bulbProperties);
            }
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
            foreach (var bulb in bulbs)
                if ((bulb.Light.transform.position - position).sqrMagnitude < MinimumSpacing * MinimumSpacing)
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

        internal void Reset() => Reset(false, null);

        internal void Reset(bool blackout, Pose? shelter)
        {
            foreach (var bulb in bulbs)
                Object.Destroy(bulb.Light.gameObject);
            bulbs.Clear();
            foreach (Light light in guideLights)
                Object.Destroy(light.gameObject);
            guideLights.Clear();
            guideGlass.Clear();
            cableLength = 0f;
            capacity = blackout ? MaxCapacity : StandardCapacity;
            carrying = blackout;
            Pose location = shelter is Pose remote
                ? new Pose(remote.position + remote.rotation * (Vector3.right * .65f), remote.rotation)
                : boxHome;
            box.SetPositionAndRotation(location.position, location.rotation);
            interaction = Interaction.None;
            ShuffleBulbs();
            ShowStock(!carrying);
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
            for (int i = 0; i < stock.Length; i++)
                stock[i].gameObject.SetActive(visible && i < capacity);
        }

        private Material MakeMaterial(string name, Color color, Color emission)
        {
            var material = new Material(Shader.Find("Snowball/Matte Surface")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", emission);
            materials.Add(material);
            return material;
        }

        private static MeshRenderer MakeBulbBody(Transform parent, Material baseMaterial, Material glassMaterial)
        {
            Shape(PrimitiveType.Cylinder, "Base", parent, Vector3.down * BaseOffset,
                new Vector3(.09f, BaseHalfHeight, .09f), baseMaterial);
            return Shape(PrimitiveType.Sphere, "Glass", parent, Vector3.zero,
                new Vector3(.095f, .12f, .095f), glassMaterial).GetComponent<MeshRenderer>();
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
