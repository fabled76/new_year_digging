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
        private const uint MusicCorruption = 4086708778;
        private const float MusicFirstDelay = 4f;
        private const float MusicGapMin = 25f, MusicGapMax = 70f;
        private const float ChaseMinTime = 4f; // chase music plays at least this long, so short glimpses don't flicker it
        private const float MusicAfterChaseMin = 8f, MusicAfterChaseMax = 16f;

        [SerializeField] private Camera listener;
        [SerializeField] private Transform stove;
        [SerializeField] private Transform clock;

        private static GameAudio active;
        private uint bankId;
        private uint ambienceId;
        private uint stoveId;
        private uint clockId;
        private GameObject musicEmitter, cutsceneEmitter, uiEmitter, uiHoverEmitter;
        private uint musicId;
        private bool musicWanted, musicPlaying, musicRestarting, chasing;
        private float chaseSince;
        private bool debugChase;
        private float nextMusicTime, musicCorruption, debugCorruption = -1f;
        private const string LanternGroup = "Lanterns between dig sites";
        private readonly List<uint> lampIds = new();
        // Cutscene ignores the gameplay mute, so the intro storm is heard while the game itself is silent.
        // Cutscene and Ui ignore the gameplay mute (the menu mutes gameplay while it is open).
        private enum Channel { Effects, QuietEffects, Ambience, Cutscene, Ui, UiQuiet }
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
                uiEmitter = new GameObject("UI Emitter");
                uiEmitter.transform.SetParent(listener.transform, false);
                uiHoverEmitter = new GameObject("UI Hover Emitter");
                uiHoverEmitter.transform.SetParent(listener.transform, false);
                cutsceneEmitter = new GameObject("Cutscene Emitter");
                cutsceneEmitter.transform.SetParent(listener.transform, false);
                musicEmitter = new GameObject("Music Emitter");
                musicEmitter.transform.SetParent(listener.transform, false);
            }
            stoveId = Play(SoundCue.StoveFire, stove != null ? stove.gameObject : null);
            clockId = Play(SoundCue.ClockTick, clock != null ? clock.gameObject : null);
            GameObject lanterns = GameObject.Find(LanternGroup);
            if (lanterns != null)
                foreach (Transform group in lanterns.transform)
                    foreach (Transform lantern in group)
                        lampIds.Add(Play(SoundCue.LampHum, lantern.gameObject));
            StartMusic();
        }

        internal static uint Play(SoundCue cue, GameObject target)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return 0;

            TrackEmitter(target, cue is SoundCue.SnowAmbience or SoundCue.StoveFire or SoundCue.ClockTick or SoundCue.LampHum
                    or SoundCue.MusicGameplay or SoundCue.MusicGameplayStop
                ? Channel.Ambience : Channel.Effects);
            return AkUnitySoundEngine.PostEvent((uint)cue, target);
        }

        internal static uint PlayQuiet(SoundCue cue, GameObject target)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return 0;

            TrackEmitter(target, Channel.QuietEffects);
            return AkUnitySoundEngine.PostEvent((uint)cue, target);
        }

        // Menu note (UI_01..05 at random): full level on a press, quieter on hover.
        internal static void PlayUi(bool hover)
        {
            if (!Ready)
                return;
            GameObject emitter = hover ? active.uiHoverEmitter : active.uiEmitter;
            if (emitter == null)
                return;
            TrackEmitter(emitter, hover ? Channel.UiQuiet : Channel.Ui);
            AkUnitySoundEngine.PostEvent((uint)SoundCue.UiNote, emitter);
        }

        // 2D sound that plays even while gameplay audio is muted (intro).
        internal static uint PlayCutscene(SoundCue cue)
        {
            if (!Ready || active.cutsceneEmitter == null)
                return 0;

            TrackEmitter(active.cutsceneEmitter, Channel.Cutscene);
            return AkUnitySoundEngine.PostEvent((uint)cue, active.cutsceneEmitter);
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

        // Sound with a Surface switch (Snow / Floor): landings, dropped ornaments.
        internal static void PlaySurface(SoundCue cue, GameObject target, bool snow)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return;

            TrackEmitter(target, Channel.Effects);
            AkUnitySoundEngine.SetSwitch(SurfaceSwitch, snow ? SnowSurface : FloorSurface, target);
            AkUnitySoundEngine.PostEvent((uint)cue, target);
        }

        internal static void PlaySurfaceAt(SoundCue cue, Vector3 position, bool snow)
        {
            if (!Ready)
                return;

            var source = new GameObject(cue.ToString());
            source.transform.SetParent(active.transform);
            source.transform.position = position;
            PlaySurface(cue, source, snow);
            Destroy(source, 5f);
        }

        // Music: one 32-bar pass, then a random pause, then again. Music_Corruption (0..100) wears the "tape" out.
        // Called at the start of every night: the loop starts again from the top after a short breath.
        internal static void StartMusic()
        {
            if (active == null)
                return;
            EndChase();
            active.musicWanted = true;
            active.nextMusicTime = Time.time + MusicFirstDelay;
            if (Ready && active.musicPlaying && active.musicEmitter != null)
            {
                active.musicRestarting = true;
                AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicGameplayStop, active.musicEmitter);
            }
        }

        internal static void StopMusic()
        {
            if (active == null)
                return;
            active.musicWanted = false;
            EndChase();
            if (Ready && active.musicPlaying && active.musicEmitter != null)
                AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicGameplayStop, active.musicEmitter);
        }

        // Called every tick with whether the nutcracker is hunting the player.
        // Start: the night theme fades out (2 s) and Music_Chase fades in (0.5 s).
        // End: Music_Chase fades out (2.5 s) and the night theme comes back after a short pause.
        internal static void SetChase(bool on)
        {
            if (active == null)
                return;
            on |= active.debugChase;
            if (on == active.chasing)
                return;
            if (on)
            {
                if (!Ready || !active.musicWanted || active.musicEmitter == null)
                    return;
                active.chasing = true;
                active.chaseSince = Time.time;
                if (active.musicPlaying)
                {
                    active.musicRestarting = true;
                    // 4 s fade so the night theme dissolves under the chase instead of cutting off.
                    AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicGameplayStopSlow, active.musicEmitter);
                }
                TrackEmitter(active.musicEmitter, Channel.Ambience);
                AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicChase, active.musicEmitter);
                return;
            }
            if (Time.time - active.chaseSince < ChaseMinTime)
                return;
            EndChase();
            active.nextMusicTime = Time.time + Random.Range(MusicAfterChaseMin, MusicAfterChaseMax);
        }

        private static void EndChase()
        {
            if (active == null || !active.chasing)
                return;
            active.chasing = false;
            if (Ready && active.musicEmitter != null)
                AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicChaseStop, active.musicEmitter);
        }

        internal static void SetMusicCorruption(float value)
        {
            if (active == null)
                return;
            active.musicCorruption = Mathf.Clamp(value, 0f, 100f);
            if (Ready)
                AkUnitySoundEngine.SetRTPCValue(MusicCorruption,
                    active.debugCorruption >= 0f ? active.debugCorruption : active.musicCorruption);
        }

        private void Update()
        {
#if UNITY_EDITOR
            // F9 in the editor: force Music_Corruption 0 -> 50 -> 100 -> back to game time, to audition the tape wear.
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.f9Key.wasPressedThisFrame)
            {
                debugCorruption = debugCorruption < 0f ? 0f : debugCorruption < 100f ? debugCorruption + 50f : -1f;
                Debug.Log(debugCorruption < 0f ? "[GameAudio] Music_Corruption follows the clock" :
                    $"[GameAudio] Music_Corruption forced to {debugCorruption}");
                SetMusicCorruption(musicCorruption);
                if (musicWanted && !musicPlaying)
                    nextMusicTime = Time.time;
            }
            // F10 in the editor: force the chase music on/off without being spotted by the nutcracker.
            if (keyboard != null && keyboard.f10Key.wasPressedThisFrame)
            {
                debugChase = !debugChase;
                if (!debugChase)
                    chaseSince = -ChaseMinTime;
                Debug.Log(debugChase ? "[GameAudio] Chase music forced ON" : "[GameAudio] Chase music follows the nutcracker");
                SetChase(false);
            }
#endif
            if (!Ready || !musicWanted || musicPlaying || chasing || musicEmitter == null || Time.time < nextMusicTime)
                return;

            TrackEmitter(musicEmitter, Channel.Ambience);
            musicId = AkUnitySoundEngine.PostEvent((uint)SoundCue.MusicGameplay, musicEmitter,
                (uint)AkCallbackType.AK_EndOfEvent, OnMusicEnded, null);
            musicPlaying = musicId != 0;
            if (!musicPlaying)
                nextMusicTime = Time.time + 5f;
        }

        private void OnMusicEnded(object cookie, AkCallbackType type, AkCallbackInfo info)
        {
            musicPlaying = false;
            musicId = 0;
            if (!musicRestarting)
                nextMusicTime = Time.time + Random.Range(MusicGapMin, MusicGapMax);
            musicRestarting = false;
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
            float channelVolume = channel is Channel.Ambience or Channel.Cutscene ? ambienceVolume : effectsVolume;
            if (channel is Channel.QuietEffects or Channel.UiQuiet)
                channelVolume *= .4f;
            AkUnitySoundEngine.SetGameObjectOutputBusVolume(AkUnitySoundEngine.GetAkGameObjectID(target),
                ulong.MaxValue, masterVolume * (channel is Channel.Cutscene or Channel.Ui or Channel.UiQuiet ? 1f : gameplayVolume) * channelVolume);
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
                Stop(musicId);
                foreach (uint lampId in lampIds)
                    Stop(lampId);
                AkBankManager.UnloadBank(Bank);
            }
            active = null;
        }
    }
}
