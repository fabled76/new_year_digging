using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed class WinterIntro : IDisposable
    {
        private const float WhiteoutStart = 5.3f;
        private const float CutToSnow = 6.85f;
        private const float RevealStart = 7.30f;
        private const float End = 8.65f;
        private static readonly Vector3 StageOrigin = new(220f, 0f, 0f);
        private static readonly Color Sky = new(.16f, .22f, .33f);
        private static readonly Color Whiteout = new(.77f, .83f, .89f);

        private readonly GameObject town;
        private readonly Camera playerCamera;
        private readonly Camera townCamera;
        private readonly ParticleSystem snowfall;
        private readonly Image veil;
        private readonly AudioSource wind;
        private readonly AudioClip windClip;
        private readonly float windVolume;
        private readonly float previousTimeScale;
        private readonly bool originalFog;
        private readonly FogMode originalFogMode;
        private readonly Color originalFogColor;
        private readonly float originalFogStart;
        private readonly float originalFogEnd;
        private float time;
        private bool underground;
        private bool disposed;

        internal static WinterIntro Begin(Camera playerCamera, float windVolume)
        {
            var townPrefab = Resources.Load<GameObject>("Winter Town");
            return townPrefab != null ? new WinterIntro(townPrefab, playerCamera, windVolume) : null;
        }

        private WinterIntro(GameObject townPrefab, Camera playerCamera, float windVolume)
        {
            this.playerCamera = playerCamera;
            this.windVolume = windVolume;
            previousTimeScale = Time.timeScale;
            originalFog = RenderSettings.fog;
            originalFogMode = RenderSettings.fogMode;
            originalFogColor = RenderSettings.fogColor;
            originalFogStart = RenderSettings.fogStartDistance;
            originalFogEnd = RenderSettings.fogEndDistance;

            town = Object.Instantiate(townPrefab, StageOrigin, Quaternion.identity);
            town.name = "Winter Town Intro";
            townCamera = new GameObject("Town Camera").AddComponent<Camera>();
            townCamera.transform.SetParent(town.transform, false);
            townCamera.CopyFrom(playerCamera);
            townCamera.clearFlags = CameraClearFlags.SolidColor;
            townCamera.backgroundColor = Sky;
            townCamera.nearClipPlane = .08f;
            townCamera.farClipPlane = 100f;
            townCamera.fieldOfView = 55f;
            townCamera.useOcclusionCulling = false;
            townCamera.GetUniversalAdditionalCameraData().renderPostProcessing =
                playerCamera.GetUniversalAdditionalCameraData().renderPostProcessing;

            snowfall = town.GetComponentInChildren<ParticleSystem>();
            veil = ScreenVeil.Create("Blizzard Transition", 600);
            wind = veil.gameObject.AddComponent<AudioSource>();
            windClip = CreateWind();
            wind.clip = windClip;
            wind.loop = true;
            wind.ignoreListenerVolume = true;
            wind.volume = 0f;
            // Wwise storm (Snow_Storm_01); the procedural wind only plays if Wwise is not ready.
            if (GameAudio.PlayCutscene(SoundCue.SnowStorm) == 0)
                wind.Play();

            playerCamera.enabled = false;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            Time.timeScale = 0f;
            GameAudio.SetGameplayAudible(false);
            UpdateTown();
        }

        internal bool Tick(bool skip, Action enterSnow)
        {
            if (skip)
                time = End;
            else
                time += Mathf.Min(Time.unscaledDeltaTime, .08f);

            if (!underground)
            {
                if (time < CutToSnow)
                    UpdateTown();
                else
                {
                    underground = true;
                    RestorePlayerView();
                    enterSnow();
                }
            }

            float cover = underground
                ? 1f - Ease(Mathf.InverseLerp(RevealStart, End, time))
                : Ease(Mathf.InverseLerp(WhiteoutStart, CutToSnow - .16f, time));
            veil.color = new Color(Whiteout.r, Whiteout.g, Whiteout.b, cover);
            float gust = Ease(Mathf.InverseLerp(3.2f, CutToSnow, time));
            float fadeWind = 1f - Ease(Mathf.InverseLerp(CutToSnow, End, time));
            wind.volume = windVolume * Mathf.Lerp(.055f, .50f, gust) * fadeWind;
            return time >= End;
        }

        private void UpdateTown()
        {
            float travel = Ease(Mathf.InverseLerp(0f, CutToSnow, time));
            float gust = Ease(Mathf.InverseLerp(3.3f, CutToSnow, time));
            Vector3 position = Vector3.Lerp(new Vector3(-.8f, 5.6f, -16.3f),
                new Vector3(.35f, 1.8f, -5.8f), travel);
            position += new Vector3(Mathf.Sin(time * 17f), Mathf.Sin(time * 23f), 0f) * (.035f * gust);
            Vector3 lookAt = new(.05f, 1.85f, .6f);
            townCamera.transform.SetLocalPositionAndRotation(position,
                Quaternion.LookRotation(lookAt - position) * Quaternion.Euler(0f, 0f, gust * Mathf.Sin(time * 10f) * 1.4f));
            townCamera.backgroundColor = Color.Lerp(Sky, Whiteout, gust);
            RenderSettings.fogStartDistance = Mathf.Lerp(16f, .2f, gust);
            RenderSettings.fogEndDistance = Mathf.Lerp(77f, 4.2f, gust);
            RenderSettings.fogColor = townCamera.backgroundColor;

            if (snowfall != null)
            {
                snowfall.transform.localPosition = position + new Vector3(-4.2f, 2.4f, 8.5f);
                var emission = snowfall.emission;
                emission.rateOverTime = Mathf.Lerp(68f, 1250f, gust);
                var velocity = snowfall.velocityOverLifetime;
                velocity.x = new ParticleSystem.MinMaxCurve(1f + gust * 18f, 2.2f + gust * 25f);
                var renderer = snowfall.GetComponent<ParticleSystemRenderer>();
                renderer.velocityScale = Mathf.Lerp(.016f, .072f, gust);
            }
        }

        private void RestorePlayerView()
        {
            town.SetActive(false);
            playerCamera.enabled = true;
            RenderSettings.fog = originalFog;
            RenderSettings.fogMode = originalFogMode;
            RenderSettings.fogStartDistance = originalFogStart;
            RenderSettings.fogEndDistance = originalFogEnd;
            RenderSettings.fogColor = originalFogColor;
        }

        private static float Ease(float value) => value * value * (3f - 2f * value);

        private static AudioClip CreateWind()
        {
            const int sampleRate = 22050;
            var samples = new float[4 * sampleRate];
            var random = new System.Random(4455);
            float bass = 0f;
            float hiss = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float noise = (float)random.NextDouble() * 2f - 1f;
                bass += (noise - bass) * .023f;
                hiss += (noise - hiss) * .19f;
                float breath = .73f + .27f * Mathf.Cos(i * (4f * Mathf.PI / samples.Length));
                float seam = Mathf.Clamp01(Mathf.Min(i, samples.Length - 1 - i) / 1200f);
                samples[i] = (bass * 1.9f + hiss * .50f + noise * .07f) * breath * seam;
            }
            var clip = AudioClip.Create("Blizzard wind", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (!underground && playerCamera != null)
                RestorePlayerView();
            Time.timeScale = previousTimeScale;
            GameAudio.SetGameplayAudible(true);
            wind.Stop();
            GameAudio.PlayCutscene(SoundCue.SnowStormStop);
            Object.Destroy(windClip);
            Object.Destroy(veil.transform.parent.gameObject);
            Object.Destroy(town);
        }
    }
}
