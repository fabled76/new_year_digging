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
        private readonly System.Collections.Generic.List<uint> lampIds = new();
        internal static bool Ready => active != null && active.bankId != 0 && AkUnitySoundEngine.IsInitialized();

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

            ambienceId = Play(SoundCue.SnowAmbience, listener != null ? listener.gameObject : null);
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

            EnsureEmitter(target);
            return AkUnitySoundEngine.PostEvent((uint)cue, target);
        }

        internal static uint PlayQuietDig(GameObject target)
        {
            if (!Ready || target == null || !target.activeInHierarchy)
                return 0;

            EnsureEmitter(target);
            const ulong allListeners = ulong.MaxValue;
            if (AkUnitySoundEngine.SetGameObjectOutputBusVolume(AkUnitySoundEngine.GetAkGameObjectID(target),
                allListeners, .4f) != AKRESULT.AK_Success)
                return 0;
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

            EnsureEmitter(target);
            AkUnitySoundEngine.SetSwitch(SurfaceSwitch, snow ? SnowSurface : FloorSurface, target);
            AkUnitySoundEngine.PostEvent((uint)SoundCue.Footstep, target);
        }

        internal static void Stop(uint playingId)
        {
            if (playingId != 0 && AkUnitySoundEngine.IsInitialized())
                AkUnitySoundEngine.StopPlayingID(playingId, 120);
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
