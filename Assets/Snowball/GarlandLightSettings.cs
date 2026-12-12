using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Snowball/Garland Light Settings")]
    public sealed class GarlandLightSettings : MonoBehaviour
    {
        internal static readonly (float Intensity, float Range, float Glow, LightShadows Shadows) Defaults =
            (1.4f, 1.65f, 1.65f, LightShadows.Hard);

        [SerializeField, Min(0f), Tooltip("Brightness of the light cast by each bulb.")]
        private float lightIntensity = Defaults.Intensity;
        [SerializeField, Min(.1f), Tooltip("Distance each bulb lights up, in metres.")]
        private float lightRange = Defaults.Range;
        [SerializeField, Min(0f), Tooltip("Brightness of the glass itself.")]
        private float bulbGlow = Defaults.Glow;
        [SerializeField, Tooltip("Use shadows to keep snow walls from letting light through.")]
        private LightShadows shadows = Defaults.Shadows;

        internal (float Intensity, float Range, float Glow, LightShadows Shadows) Values =>
            (Mathf.Max(0f, lightIntensity), Mathf.Max(.1f, lightRange), Mathf.Max(0f, bulbGlow), shadows);
    }
}
