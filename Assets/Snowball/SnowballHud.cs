using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Snowball
{
    [DisallowMultipleComponent]
    public sealed class SnowballHud : MonoBehaviour
    {
        private static readonly Color32 DigColor = new(238, 193, 139, 255);
        private static readonly Color32 ReticleColor = new(244, 237, 222, 230);
        private static readonly Color32 WarningColor = new(255, 138, 105, 255);

        [SerializeField] private TMP_Text clock;
        [SerializeField] private TMP_Text ornaments;
        [SerializeField] private RectTransform radar;
        [SerializeField] private RectTransform arrow;
        [SerializeField] private TMP_Text radarTarget;
        [SerializeField] private TMP_Text radarDistance;
        [SerializeField] private GameObject reticle;
        [SerializeField] private Image[] reticleArms;
        [SerializeField] private GameObject promptPanel;
        [SerializeField] private TMP_Text prompt;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TMP_Text resultTitle;
        [SerializeField] private TMP_Text resultDetail;
        [SerializeField] private Image[] slots = System.Array.Empty<Image>();
        [SerializeField] private TMP_Text[] slotItems = System.Array.Empty<TMP_Text>();
        [SerializeField] private TMP_Text dropHint;
        [SerializeField] private Sprite slotIdle;
        [SerializeField] private Sprite slotSelected;

        private int displayedClockMinutes = -1;
        private int displayedOrnaments = -1;
        private int dropHintSlot = -1;
        private float dropHintUntil;
        private Vector2 arrowRestPosition;

        private void Awake() => arrowRestPosition = arrow.anchoredPosition;

        internal void ShowDropHint(int slot)
        {
            dropHintSlot = slot;
            dropHintUntil = Time.unscaledTime + 2f;
        }

        internal void ClearDropHint() => dropHintSlot = -1;

        internal void Refresh(SnowballRun run, Transform view, bool captured, bool canDig, bool digging)
        {
            int clockMinutes = run.ClockMinutes;
            if (displayedClockMinutes != clockMinutes)
            {
                displayedClockMinutes = clockMinutes;
                clock.text = $"{clockMinutes / 60:00}:{clockMinutes % 60:00}";
                clock.color = run.IsNearMidnight ? WarningColor : Color.white;
            }

            if (displayedOrnaments != run.Hung)
            {
                displayedOrnaments = run.Hung;
                ornaments.SetText("{0}/{1}", displayedOrnaments, run.Quota);
            }

            UpdateRadar(run, view, Time.unscaledTime);
            UpdateHotbar(run);
            if (!captured || run.IsOver || run.ActiveSlot != dropHintSlot ||
                !run.CanDropHeldItem || Time.unscaledTime >= dropHintUntil)
                ClearDropHint();
            if (dropHint != null)
                dropHint.gameObject.SetActive(dropHintSlot >= 0);
            reticle.SetActive(captured && !run.IsOver);
            if (reticle.activeSelf)
                UpdateReticle(canDig, digging);

            string hint = run.IsOver ? string.Empty : captured ? run.ActionHint : "CLICK TO RESUME";
            promptPanel.SetActive(hint.Length != 0);
            if (prompt.text != hint)
                prompt.text = hint;

            resultPanel.SetActive(run.IsOver);
            if (!run.IsOver)
                return;

            resultTitle.text = run.HasWon ? "YOU SURVIVED" : "GAME OVER";
            resultTitle.color = run.HasWon ? DigColor : WarningColor;
            resultDetail.text = run.HasWon ? "TREE DECORATED" : "THE TREE WOKE UP";
        }

        private void UpdateHotbar(SnowballRun run)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                Sprite frame = i == run.ActiveSlot ? slotSelected : slotIdle;
                if (slots[i].sprite != frame)
                    slots[i].sprite = frame;
                string item = run.SlotName(i);
                if (slotItems[i].text != item)
                    slotItems[i].text = item;
            }
        }

        private void UpdateRadar(SnowballRun run, Transform view, float animationTime)
        {
            bool visible = run.TryGetRadarReading(out Vector3 offset, out float distance);
            radar.gameObject.SetActive(visible);
            if (!visible)
                return;

            Vector3 bearing = Quaternion.Inverse(Quaternion.Euler(0f, view.eulerAngles.y, 0f)) * offset;
            float horizontal = new Vector2(bearing.x, bearing.z).magnitude;
            if (Mathf.Abs(offset.y) > Mathf.Max(.45f, horizontal))
            {
                float direction = Mathf.Sign(offset.y);
                float pulse = (1f - Mathf.Cos(animationTime * 10f)) * 3f;
                arrow.localRotation = Quaternion.Euler(0f, 0f, direction * 90f);
                arrow.anchoredPosition = arrowRestPosition + Vector2.up * (direction * pulse);
            }
            else
            {
                float angle = horizontal < .1f ? 0f : Mathf.Atan2(bearing.x, bearing.z) * Mathf.Rad2Deg;
                arrow.localRotation = Quaternion.Euler(0f, 0f, 90f - angle);
                arrow.anchoredPosition = arrowRestPosition;
            }

            string label = run.RadarLabel;
            if (radarTarget.text != label)
                radarTarget.text = label;
            radarDistance.SetText("{0:1} M", distance);
        }

        private void UpdateReticle(bool canDig, bool digging)
        {
            float radius = digging ? 10f : 7f;
            Color color = canDig ? DigColor : ReticleColor;
            reticleArms[0].rectTransform.anchoredPosition = new Vector2(-radius, 0f);
            reticleArms[1].rectTransform.anchoredPosition = new Vector2(radius, 0f);
            reticleArms[2].rectTransform.anchoredPosition = new Vector2(0f, radius);
            reticleArms[3].rectTransform.anchoredPosition = new Vector2(0f, -radius);
            foreach (Image arm in reticleArms)
                arm.color = color;
        }
    }
}
