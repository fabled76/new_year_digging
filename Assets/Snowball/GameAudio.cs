using UnityEngine;

namespace Snowball
{
    /// <summary>
    /// Thin wrapper around the Wwise Unity integration.
    /// Boots the sound engine, loads the "Main" SoundBank and posts events by name.
    /// Event names match the Wwise project (Play_X / Stop_X).
    /// </summary>
    internal static class GameAudio
    {
        private const string MainBank = "Main";
        private static bool bankLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            bankLoaded = false;
            if (Object.FindAnyObjectByType<AkInitializer>() == null)
                new GameObject("WwiseGlobal").AddComponent<AkInitializer>();

            Camera view = Camera.main;
            if (view != null)
            {
                Emitter(view.gameObject);
                if (!view.TryGetComponent(out AkAudioListener _))
                    view.gameObject.AddComponent<AkAudioListener>();
                // Unity audio stays on for the scene's own AudioSources (Midnight room), so keep a Unity listener too.
                AudioListener unityListener = Object.FindAnyObjectByType<AudioListener>();
                if (unityListener == null)
                    view.gameObject.AddComponent<AudioListener>();
                else
                    unityListener.enabled = true;
                Loop(view.gameObject, "Play_Amb_Snow_Loop", "Stop_Amb_Snow_Loop");
            }

            AttachLoop("Stove", "Play_Stove_Fire_Loop", "Stop_Stove_Fire_Loop");
            AttachLoop("Ornament - Clock", "Play_Clock_Tick_Loop", "Stop_Clock_Tick_Loop");
        }

        private static void AttachLoop(string objectName, string play, string stop)
        {
            foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate.name != objectName || !candidate.gameObject.scene.IsValid())
                    continue;
                Loop(candidate.gameObject, play, stop);
                return;
            }
            Debug.LogWarning($"[GameAudio] '{objectName}' not found, loop {play} skipped.");
        }

        private static void Loop(GameObject target, string play, string stop)
        {
            Emitter(target);
            AudioLoop loop = target.AddComponent<AudioLoop>();
            loop.Configure(play, stop);
        }

        internal static bool Ready
        {
            get
            {
                if (!AkUnitySoundEngine.IsInitialized())
                    return false;
                if (!bankLoaded)
                {
                    AkBankManager.LoadBank(MainBank, false, false);
                    bankLoaded = true;
                }
                return true;
            }
        }

        private static AkGameObj Emitter(GameObject target)
        {
            if (!target.TryGetComponent(out AkGameObj emitter))
                emitter = target.AddComponent<AkGameObj>();
            return emitter;
        }

        /// <summary>Plays an event on an object; the sound follows it.</summary>
        internal static uint Post(string eventName, GameObject target)
        {
            if (target == null || !target.activeInHierarchy || !Ready)
                return 0;
            Emitter(target).Register();
            return AkUnitySoundEngine.PostEvent(eventName, target);
        }

        /// <summary>Plays a one-shot at a point; use when the source object is about to disappear.</summary>
        internal static void PostAt(string eventName, Vector3 position, float lifetime = 4f)
        {
            if (!Ready)
                return;
            var point = new GameObject("Audio " + eventName);
            point.transform.position = position;
            Post(eventName, point);
            Object.Destroy(point, lifetime);
        }

        internal static void SetSwitch(string group, string state, GameObject target)
        {
            if (target == null || !target.activeInHierarchy || !Ready)
                return;
            Emitter(target).Register();
            AkUnitySoundEngine.SetSwitch(group, state, target);
        }
    }
}
