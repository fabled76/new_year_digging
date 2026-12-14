using UnityEngine;

namespace Snowball
{
    [DisallowMultipleComponent]
    internal sealed class MidnightRoom : MonoBehaviour
    {
        [SerializeField] private Transform chandelier;
        [SerializeField] private Transform shutter;
        [SerializeField] private Collider shutterCollider;
        [SerializeField] private Light chandelierLight;
        [SerializeField] private AudioSource toast;
        [SerializeField] private AudioSource effects;
        [SerializeField] private AudioClip chime;
        [SerializeField] private AudioClip fall;

        private const float NewYearRepeat = 14f; // New_Year_Sound is 10.8 s, ~3 s pause between passes
        private const float FallSeconds = .82f;
        private const float OpenSeconds = .64f;
        private Vector3 chandelierHome;
        private Quaternion chandelierRotation;
        private Vector3 shutterHome;
        private float lightIntensity;
        private float toastDelay;
        private float elapsed;
        private bool triggered;
        private bool impacted;
        private bool exitOpen;
        private uint newYearSound;

        internal bool Triggered => triggered;
        internal bool ExitOpen => exitOpen;

        private void Awake()
        {
            chandelier.GetLocalPositionAndRotation(out chandelierHome, out chandelierRotation);
            shutterHome = shutter.localPosition;
            lightIntensity = chandelierLight.intensity;
        }

        internal bool CanCollect(Vector3 playerFeet) => transform.InverseTransformPoint(playerFeet).y >= 1.46f;

        internal void ResetRoom()
        {
            triggered = false;
            impacted = false;
            exitOpen = false;
            elapsed = 0f;
            toastDelay = .9f;
            toast.Stop();
            GameAudio.Stop(newYearSound);
            newYearSound = 0;
            effects.Stop();
            chandelier.SetLocalPositionAndRotation(chandelierHome, chandelierRotation);
            shutter.localPosition = shutterHome;
            chandelierLight.intensity = lightIntensity;
            shutter.gameObject.SetActive(true);
            shutterCollider.enabled = true;
        }

        internal void TakeKeepsake()
        {
            if (triggered)
                return;

            triggered = true;
            toast.Stop();
            GameAudio.Stop(newYearSound);
            newYearSound = 0;
            effects.PlayOneShot(chime, GameAudio.UnityEffects);
        }

        private void Update() => Tick(Time.deltaTime);

        private void Tick(float delta)
        {
            if (!triggered)
            {
                toastDelay -= delta;
                if (toastDelay <= 0f)
                {
                    // Wwise New_Year_Sound replaces the generated toast; the old clip only plays if Wwise is not ready.
                    newYearSound = GameAudio.Play(SoundCue.NewYearSound, toast.gameObject);
                    if (newYearSound == 0)
                        toast.Play();
                    toastDelay = newYearSound != 0 ? NewYearRepeat : 6.4f;
                }
                return;
            }

            if (elapsed >= FallSeconds + OpenSeconds)
                return;

            elapsed += delta;
            float t = Mathf.Clamp01(elapsed / FallSeconds);
            chandelier.localPosition = chandelierHome + new Vector3(.20f * t, -2.91f * t * t, -.06f * t);
            chandelier.localRotation = chandelierRotation * Quaternion.Euler(12f * t, 19f * t, -27f * t);
            if (t < 1f)
                return;

            if (!impacted)
            {
                impacted = true;
                chandelierLight.intensity = lightIntensity * .26f;
                GameAudio.PlayAt(SoundCue.ChandelierFall, chandelier.position);
            }

            float open = Mathf.SmoothStep(0f, 1f, (elapsed - FallSeconds) / OpenSeconds);
            shutter.localPosition = shutterHome + Vector3.up * (2.12f * open);
            if (elapsed >= FallSeconds + OpenSeconds)
            {
                exitOpen = true;
                shutterCollider.enabled = false;
                shutter.gameObject.SetActive(false);
            }
        }
    }
}
