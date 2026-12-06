using UnityEngine;
using UnityEngine.InputSystem;

namespace Snowball
{
    [RequireComponent(typeof(Camera), typeof(AudioSource))]
    [DisallowMultipleComponent]
    public sealed class SnowballPlayer : MonoBehaviour
    {
        private const float Speed = 3.8f;
        private const float Clearance = 0.38f;
        private const float Reach = 3.1f;
        private const float DigRadius = 1.08f;
        private const float DigInterval = 0.14f;

        [SerializeField] private Shader snowShader;
        [SerializeField] private Transform shovelGrip;

        private SnowVolume snow;
        private AudioSource audioSource;
        private AudioClip crunch;
        private Vector3 shovelRestPosition;
        private Quaternion shovelRestRotation;
        private float pitch, yaw, nextDig;
        private bool canDig;
        private GUIStyle titleStyle, controlsStyle;

        private void Start()
        {
            if (snowShader == null)
            {
                Debug.LogError("SnowballPlayer needs a snow surface shader.", this);
                enabled = false;
                return;
            }

            var view = GetComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.06f, 0.12f, 0.21f);
            view.nearClipPlane = 0.06f;
            view.farClipPlane = 90f;
            view.fieldOfView = 72f;
            view.useOcclusionCulling = false;

            audioSource = GetComponent<AudioSource>();
            crunch = MakeCrunch();
            if (shovelGrip != null)
                shovelGrip.GetLocalPositionAndRotation(out shovelRestPosition, out shovelRestRotation);
            snow = new SnowVolume(snowShader);
            ResetPlayer();
            SetCursor(true);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (snow == null || keyboard == null || mouse == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCursor(false);
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                    SetCursor(true);
                return;
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                snow.Reset();
                ResetPlayer();
                return;
            }

            Vector2 look = mouse.delta.ReadValue() * 0.13f;
            yaw = Mathf.Repeat(yaw + look.x, 360f);
            pitch = Mathf.Clamp(pitch - look.y, -89.9f, 89.9f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            canDig = snow.FindObstruction(transform.position, transform.forward, Reach, Clearance, out Vector3 hit);
            if (canDig && mouse.leftButton.isPressed && Time.time >= nextDig)
                Dig(hit);

            float forward = Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed);
            float strafe = Axis(keyboard.dKey.isPressed, keyboard.aKey.isPressed);
            float rise = Axis(keyboard.spaceKey.isPressed, keyboard.ctrlKey.isPressed);
            Vector3 direction = transform.forward * forward + transform.right * strafe + Vector3.up * rise;
            Move(Vector3.ClampMagnitude(direction, 1f) * (Speed * Mathf.Min(Time.deltaTime, 0.05f)));
        }

        private void Dig(Vector3 hit)
        {
            Vector3 direction = transform.forward;
            float back = Mathf.Min(0.72f, Vector3.Distance(transform.position, hit));
            snow.Carve(hit - direction * back, hit + direction * 0.52f, DigRadius);
            nextDig = Time.time + DigInterval;
            audioSource.pitch = Random.Range(0.89f, 1.12f);
            audioSource.PlayOneShot(crunch, 0.25f);
        }

        private void LateUpdate()
        {
            if (shovelGrip == null)
                return;

            float phase = Mathf.Clamp01(1f - (nextDig - Time.time) / DigInterval);
            float stroke = 4f * phase * (1f - phase);
            Vector3 position = shovelRestPosition + new Vector3(-0.008f, 0.004f, 0.018f) * stroke;
            Quaternion rotation = shovelRestRotation * Quaternion.Euler(9f * stroke, -5f * stroke, 0f);
            shovelGrip.SetLocalPositionAndRotation(position, rotation);
        }

        private void Move(Vector3 motion)
        {
            // Check the same field that produces the visible snow, then slide along blocked axes.
            Vector3 position = transform.position;
            if (CanOccupy(position + motion))
            {
                transform.position = position + motion;
                return;
            }

            Vector3 step = new Vector3(motion.x, 0f, 0f);
            if (CanOccupy(position + step))
                position += step;
            step = new Vector3(0f, motion.y, 0f);
            if (CanOccupy(position + step))
                position += step;
            step = new Vector3(0f, 0f, motion.z);
            if (CanOccupy(position + step))
                position += step;
            transform.position = position;
        }

        private bool CanOccupy(Vector3 position) =>
            position.sqrMagnitude < 30f * 30f && snow.Sample(position) >= Clearance;

        private void ResetPlayer()
        {
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            pitch = yaw = nextDig = 0f;
            canDig = false;
        }

        private static float Axis(bool positive, bool negative) =>
            (positive ? 1f : 0f) - (negative ? 1f : 0f);

        private static void SetCursor(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        private static AudioClip MakeCrunch()
        {
            const int sampleRate = 22050;
            var noise = new System.Random(892);
            var samples = new float[sampleRate / 8];
            float low = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float grain = (float)noise.NextDouble() * 2f - 1f;
                low += (grain - low) * 0.16f;
                float envelope = Mathf.Min(t * 45f, 1f) * Mathf.Pow(1f - t, 2.2f);
                float texture = 0.66f + 0.34f * Mathf.Cos(t * 61f);
                samples[i] = (low * 0.72f + grain * 0.12f) * envelope * texture;
            }

            AudioClip clip = AudioClip.Create("Snow crunch", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnGUI()
        {
            if (snow == null || Event.current.type != EventType.Repaint)
                return;

            titleStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 21, fontStyle = FontStyle.Bold, normal = { textColor = Color.white }
            };
            controlsStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 16, normal = { textColor = new Color(0.77f, 0.86f, 0.93f) }
            };

            bool captured = Cursor.lockState == CursorLockMode.Locked;
            Color previous = GUI.color;
            Fill(new Rect(16, 16, 245, captured ? 127 : 151), new Color(0.025f, 0.069f, 0.12f, 0.9f));
            Fill(new Rect(16, 16, 2, captured ? 127 : 151), new Color(0.42f, 0.82f, 0.93f));
            GUI.color = Color.white;
            GUI.Label(new Rect(29, 22, 195, 28), "Снежный шар", titleStyle);
            GUI.Label(new Rect(29, 53, 220, 22), "WASD  Движение", controlsStyle);
            GUI.Label(new Rect(29, 74, 220, 22), "Пробел / Ctrl  Вверх / вниз", controlsStyle);
            GUI.Label(new Rect(29, 95, 220, 22), "ЛКМ  Копать", controlsStyle);
            GUI.Label(new Rect(29, 116, 220, 22), "R  Заново     Esc  Курсор", controlsStyle);
            if (!captured)
                GUI.Label(new Rect(29, 139, 220, 22), "Щёлкни, чтобы продолжить", controlsStyle);
            else
            {
                float x = Mathf.Floor(Screen.width * 0.5f);
                float y = Mathf.Floor(Screen.height * 0.5f);
                Color ink = canDig ? new Color(0.66f, 0.96f, 1f) : new Color(1f, 1f, 1f, 0.72f);
                float spread = Time.time < nextDig ? 7f : 4f;
                Fill(new Rect(x - spread - 5, y, 5, 1), ink);
                Fill(new Rect(x + spread + 1, y, 5, 1), ink);
                Fill(new Rect(x, y - spread - 5, 1, 5), ink);
                Fill(new Rect(x, y + spread + 1, 1, 5), ink);
                Fill(new Rect(x, y, 1, 1), ink);
            }
            GUI.color = previous;
        }

        private static void Fill(Rect rectangle, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rectangle, Texture2D.whiteTexture);
        }

        private void OnDestroy()
        {
            if (snow == null)
                return;

            snow.Dispose();
            Destroy(crunch);
            SetCursor(false);
        }
    }
}
