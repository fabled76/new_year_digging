using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Snowball
{
    internal sealed class GameSettings : IDisposable
    {
        private const string Prefix = "Snowball.Options.";
        private readonly Camera camera;
        private readonly PsxScreenSettings psx;
        private readonly int originalVsync, originalFrameRate;
        private readonly bool originalShadows, originalPsx;

        internal GameBindings Bindings { get; } = new();
        internal float Sensitivity { get; private set; }
        internal bool InvertY { get; private set; }
        internal bool Fullscreen { get; private set; }
        internal bool Vsync { get; private set; }
        internal bool Shadows { get; private set; }
        internal bool Psx { get; private set; }
        internal int FrameRate { get; private set; }
        internal Vector2Int Resolution { get; private set; }
        internal IReadOnlyList<Vector2Int> Resolutions { get; }
        internal float Master { get; private set; }
        internal float Effects { get; private set; }
        internal float Ambience { get; private set; }

        internal GameSettings(Camera camera)
        {
            this.camera = camera;
            psx = UnityEngine.Object.FindFirstObjectByType<PsxScreenSettings>();
            originalVsync = QualitySettings.vSyncCount;
            originalFrameRate = Application.targetFrameRate;
            originalShadows = camera.GetUniversalAdditionalCameraData().renderShadows;
            originalPsx = psx != null && psx.EffectEnabled;
            Sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Sensitivity", .13f), .03f, .40f);
            InvertY = Get("InvertY", false);
            Fullscreen = Get("Fullscreen", Screen.fullScreen);
            Vsync = Get("Vsync", originalVsync > 0);
            Shadows = Get("Shadows", originalShadows);
            Psx = Get("Psx", originalPsx);
            FrameRate = PlayerPrefs.GetInt(Prefix + "FPS", originalFrameRate);
            Master = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
            Effects = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Effects", 1f));
            Ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Ambience", 1f));

            var sizes = new List<Vector2Int>();
            var desktop = Screen.currentResolution;
            var current = new Vector2Int(Screen.width, Screen.height);
            foreach (var size in new[] { new Vector2Int(1024, 576), new Vector2Int(1280, 720), new Vector2Int(1600, 900),
                new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160),
                new Vector2Int(desktop.width, desktop.height), current })
                if (!sizes.Contains(size) && size.x > 0 && size.y > 0 && (size == current || size.x <= desktop.width && size.y <= desktop.height))
                    sizes.Add(size);
            sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            Resolutions = sizes;
            Vector2Int saved = new(PlayerPrefs.GetInt(Prefix + "Width", current.x), PlayerPrefs.GetInt(Prefix + "Height", current.y));
            Resolution = sizes.Contains(saved) ? saved : current;

            ApplyGraphics();
            if (PlayerPrefs.HasKey(Prefix + "Width") || PlayerPrefs.HasKey(Prefix + "Fullscreen"))
                ApplyDisplay();
            ApplyAudio();
        }

        internal void SetSensitivity(float value) { Sensitivity = value; Store("Sensitivity", value); }
        internal void ToggleInvert() { InvertY = !InvertY; Store("InvertY", InvertY); }
        internal void ToggleFullscreen() { Fullscreen = !Fullscreen; Store("Fullscreen", Fullscreen); ApplyDisplay(); }
        internal void ToggleVsync() { Vsync = !Vsync; Store("Vsync", Vsync); ApplyGraphics(); }
        internal void ToggleShadows() { Shadows = !Shadows; Store("Shadows", Shadows); ApplyGraphics(); }
        internal void TogglePsx() { Psx = !Psx; Store("Psx", Psx); ApplyGraphics(); }
        internal void SetFrameRate(int value) { FrameRate = value; Store("FPS", value); ApplyGraphics(); }
        internal void SetMaster(float value) { Master = value; Store("Master", value); ApplyAudio(); }
        internal void SetEffects(float value) { Effects = value; Store("Effects", value); ApplyAudio(); }
        internal void SetAmbience(float value) { Ambience = value; Store("Ambience", value); ApplyAudio(); }

        internal void SetResolution(Vector2Int value)
        {
            Resolution = value;
            Store("Width", value.x);
            Store("Height", value.y);
            ApplyDisplay();
        }

        internal void ResetControls()
        {
            Bindings.Reset();
            SetSensitivity(.13f);
            if (InvertY)
                ToggleInvert();
        }

        private static bool Get(string key, bool fallback) => PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) != 0;
        private static void Store(string key, bool value) => Store(key, value ? 1 : 0);
        private static void Store(string key, int value) { PlayerPrefs.SetInt(Prefix + key, value); PlayerPrefs.Save(); }
        private static void Store(string key, float value) => PlayerPrefs.SetFloat(Prefix + key, value);

        private void ApplyGraphics()
        {
            QualitySettings.vSyncCount = Vsync ? 1 : 0;
            Application.targetFrameRate = FrameRate;
            camera.GetUniversalAdditionalCameraData().renderShadows = Shadows;
            if (psx != null)
                psx.EffectEnabled = Psx;
        }

        private void ApplyDisplay()
        {
            if (!Application.isEditor)
                Screen.SetResolution(Resolution.x, Resolution.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        private void ApplyAudio() => GameAudio.SetMix(Master, Effects, Ambience);

        public void Dispose()
        {
            PlayerPrefs.Save();
            QualitySettings.vSyncCount = originalVsync;
            Application.targetFrameRate = originalFrameRate;
            if (camera != null)
                camera.GetUniversalAdditionalCameraData().renderShadows = originalShadows;
            if (psx != null)
                psx.EffectEnabled = originalPsx;
        }
    }
}
