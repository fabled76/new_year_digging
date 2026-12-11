using UnityEngine;

namespace Snowball
{
    /// <summary>Keeps a looping event running while its object is active.</summary>
    [DisallowMultipleComponent]
    internal sealed class AudioLoop : MonoBehaviour
    {
        private string play;
        private string stop;
        private bool playing;
        private float nextTry;

        internal void Configure(string playEvent, string stopEvent)
        {
            play = playEvent;
            stop = stopEvent;
            TryStart();
        }

        private void OnEnable() => TryStart();

        private void Update()
        {
            if (!playing && Time.unscaledTime >= nextTry)
            {
                nextTry = Time.unscaledTime + 1f;
                TryStart();
            }
        }

        private void TryStart()
        {
            if (playing || string.IsNullOrEmpty(play) || !isActiveAndEnabled)
                return;
            playing = GameAudio.Post(play, gameObject) != 0;
        }

        private void OnDisable()
        {
            if (playing && AkUnitySoundEngine.IsInitialized())
                AkUnitySoundEngine.PostEvent(stop, gameObject);
            playing = false;
        }
    }
}
