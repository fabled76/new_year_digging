using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    internal sealed class GameAudio : MonoBehaviour
    {
        private const string Bank = "Main";
        private const uint SurfaceSwitch = 1834394558;
        private const uint SnowSurface = 787898836;
        private const uint FloorSurface = 1088209313;

        [SerializeField] private Camera listener;
        [SerializeField] private Transform stove;
        [SerializeField] private Transform clock;

        private static GameAudio active;
        private uint bankId;
        private uint ambienceId;
        private uint stoveId;
        private uint clockId;
        private const string LanternGroup = "Lanterns between dig sites";
        private readonly List<uint> lampIds = new();
        private enum Channel { Effects, QuietEffects, Ambience }
        private readonly Dictionary<GameObject, Channel> emitters = new();
        private readonly List<GameObject> deadEmitters = new();
        private static float masterVolume = 1f, effectsVolume = 1f, ambienceVolume = 1f, gameplayVolume = 1f;
        internal static bool Ready => active != null && active.bankId != 0 && AkUnitySoundEngine.IsInitialized();
        internal static float UnityEffects => effectsVolume;

        private void Awake()
        {
            if (active != null && active != this)
            {
                enabled = false;
                return;
            }

            active = this;
            if (FindAnyObjectByType<AkInitializer>() == null)
                new GameObject("Wwise Global").AddComponent<AkInitializer>();

            if (listener != null && listener.GetComponent<AkAudioListener>() == null)
                listener.gameObject.AddComponent<AkAudioListener>();
        }

        private void Start()
        {
            if (!AkUnitySoundEngine.IsInitialized())
            {
                Debug.LogWarning("Wwise did not initialize. Check the platform plug-in and Init SoundBank.", this);
                return;
            }

            bankId = AkBankManager.LoadBank(Bank, false, false);
            if (bankId == 0)
            {
                Debug.LogWarning("Wwise did not load the Main SoundBank.", this);
                return;
            }

            if (listener != null)
            {
                var ambience = new GameObject("Snow Ambience Emitter");
                ambience.transform.SetParent(listener.transform, false);
                ambienceId = Play(SoundCue.SnowAmbience, ambience);
            }
            stoveId = Play(SoundCue.StoveFire, stove != null ? stove.gameObject : null);
            clockId = Play(SoundCue.ClockTick, clock != null ? clock.gameObject : null);
            GameObject lanterns = GameObject.Find(LanternGroup);
            if (lanterns != null)
                foreach (Transform group in lanterns.transform)
                    foreach (Transform lantern in group)
                        lampIds.Add(Play(SoundCue.LampHum, lantern.gameObject));
        }

        internal static uint Play(SoundCue cue, GameObject target)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return 0;

            TrackEmitter(target, cue is SoundCue.SnowAmbience or SoundCue.StoveFire or SoundCue.ClockTick or SoundCue.LampHum
                ? Channel.Ambience : Channel.Effects);
            return AkUnitySoundEngine.PostEvent((uint)cue, target);
        }

        internal static uint PlayQuietDig(GameObject target)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return 0;

            TrackEmitter(target, Channel.QuietEffects);
            return AkUnitySoundEngine.PostEvent((uint)SoundCue.Dig, target);
        }

        internal static void PlayAt(SoundCue cue, Vector3 position)
        {
            if (!Ready)
                return;

            var source = new GameObject(cue.ToString());
            source.transform.SetParent(active.transform);
            source.transform.position = position;
            uint id = Play(cue, source);
            Destroy(source, id == 0 ? 0f : 5f);
        }

        internal static void Footstep(GameObject target, bool snow)
        {
            if (!Ready)
                return;

            TrackEmitter(target, Channel.Effects);
            AkUnitySoundEngine.SetSwitch(SurfaceSwitch, snow ? SnowSurface : FloorSurface, target);
            AkUnitySoundEngine.PostEvent((uint)SoundCue.Footstep, target);
        }

        internal static void Stop(uint playingId)
        {
            if (playingId != 0 && AkUnitySoundEngine.IsInitialized())
                AkUnitySoundEngine.StopPlayingID(playingId, 120);
        }

        internal static void SetMix(float master, float effects, float ambience)
        {
            masterVolume = master;
            effectsVolume = effects;
            ambienceVolume = ambience;
            ApplyMix();
        }

        internal static void SetGameplayAudible(bool audible)
        {
            gameplayVolume = audible ? 1f : 0f;
            ApplyMix();
        }

        private static void ApplyMix()
        {
            AudioListener.volume = masterVolume * gameplayVolume;
            if (!Ready)
                return;
            foreach (var (target, channel) in active.emitters)
                if (target == null)
                    active.deadEmitters.Add(target);
                else if (target.activeInHierarchy)
                    ApplyVolume(target, channel);
            foreach (GameObject target in active.deadEmitters)
                active.emitters.Remove(target);
            active.deadEmitters.Clear();
        }

        private static void TrackEmitter(GameObject target, Channel channel)
        {
            EnsureEmitter(target);
            active.emitters[target] = channel;
            ApplyVolume(target, channel);
        }

        private static void ApplyVolume(GameObject target, Channel channel)
        {
            float channelVolume = channel == Channel.Ambience ? ambienceVolume : effectsVolume;
            if (channel == Channel.QuietEffects)
                channelVolume *= .4f;
            AkUnitySoundEngine.SetGameObjectOutputBusVolume(AkUnitySoundEngine.GetAkGameObjectID(target),
                ulong.MaxValue, masterVolume * gameplayVolume * channelVolume);
        }

        private static void EnsureEmitter(GameObject target)
        {
            if (!target.TryGetComponent(out AkGameObj emitter))
                emitter = target.AddComponent<AkGameObj>();
            emitter.Register();
        }

        private void OnDestroy()
        {
            if (active != this)
                return;

            if (Ready)
            {
                Stop(ambienceId);
                Stop(stoveId);
                Stop(clockId);
                foreach (uint lampId in lampIds)
                    Stop(lampId);
                AkBankManager.UnloadBank(Bank);
            }
            active = null;
        }
    }
}
