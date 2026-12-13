using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Snowball
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Snowball/PSX Screen Settings")]
    public sealed class PsxScreenSettings : MonoBehaviour
    {
        private static readonly List<PsxScreenSettings> Active = new();

        [SerializeField] private bool effectEnabled = true;
        [SerializeField, Range(1, 8)] private int pixelSize = 1;
        [SerializeField, Range(0, 1)] private float colorReduction = .45f;
        [SerializeField, Range(4, 64)] private int colorLevels = 32;
        [SerializeField, Range(0, 1)] private float ditherStrength = .55f;
        [SerializeField, Range(1, 8)] private int ditherPixelSize = 1;

        internal Vector4 ScreenParameters => new(pixelSize, colorReduction, colorLevels, ditherStrength);
        internal int DitherPixelSize => ditherPixelSize;
        internal bool EffectEnabled { get => effectEnabled; set => effectEnabled = value; }

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        internal static PsxScreenSettings ForCamera(Camera camera)
        {
            Scene scene = camera.cameraType == CameraType.SceneView ? SceneManager.GetActiveScene() : camera.gameObject.scene;
            foreach (var settings in Active)
            {
                if (settings != null && settings.effectEnabled && settings.gameObject.scene == scene)
                    return settings;
            }
            return null;
        }
    }
}
