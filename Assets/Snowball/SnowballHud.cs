using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Snowball
{
    [DisallowMultipleComponent]
    public sealed class SnowballHud : MonoBehaviour
    {
        private const float SlotHeightIncrease = 30f;
        private const float SlotIconSize = 40f;
        private static readonly Color32 DigColor = new(238, 193, 139, 255);
        private static readonly Color32 ReticleColor = new(244, 237, 222, 230);
        private static readonly Color32 WarningColor = new(255, 138, 105, 255);

        [SerializeField] private TMP_Text clock;
        [SerializeField] private GameObject phaseHintPanel;
        [SerializeField] private TMP_Text phaseHint;
        [SerializeField] private TMP_Text ornaments;
        [SerializeField] private PsxHealthMonitor health;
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
        private int displayedTreeStage;
        private float phaseHintUntil;
        private int displayedOrnamentPoints = -1;
        private int displayedQuota = -1;
        private int displayedHealth = -1;
        private int dropHintSlot = -1;
        private float dropHintUntil;
        private RectTransform elevation;
        private Sprite compassSprite;
        private Image[] slotIcons;
        private Sprite[] itemIcons;
        private TMP_Text resultAction;
        private TMP_Text[] slotValues;
        private RectTransform promptFrame;
        private float promptMinWidth;

        private void Awake()
        {
            resultAction = resultPanel.transform.Find("Restart").GetComponent<TMP_Text>();
            promptFrame = (RectTransform)promptPanel.transform;
            promptMinWidth = promptFrame.rect.width;
            compassSprite = CreateCompassSprite();
            var directionImage = arrow.GetComponent<Image>();
            directionImage.sprite = compassSprite;
            directionImage.color = new Color32(214, 57, 41, 255);
            arrow.localScale = Vector3.one;
            elevation = Instantiate(arrow, radar);
            elevation.name = "Elevation";
            elevation.anchorMin = elevation.anchorMax = new Vector2(1f, .5f);
            elevation.sizeDelta = new Vector2(20f, 20f);
            elevation.GetComponent<Image>().color = new Color32(126, 223, 255, 255);
            if (slots.Length > 0)
                radar.anchoredPosition += Vector2.up * SlotHeightIncrease;

            itemIcons = Resources.LoadAll<Sprite>("Inventory Icons");
            slotIcons = new Image[slots.Length];
            slotValues = new TMP_Text[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                slotIcons[i] = CreateSlotIcon(slots[i].rectTransform, slotItems[i].rectTransform);
                slotValues[i] = CreateSlotValue(slots[i].rectTransform, slotItems[i]);
                UpdateSlotIcon(i, slotItems[i].text);
            }
        }

        internal void ShowDropHint(int slot)
        {
            dropHintSlot = slot;
            dropHintUntil = Time.unscaledTime + 2f;
        }

        internal void ClearDropHint() => dropHintSlot = -1;

        internal void Refresh(SnowballRun run, Transform view, bool captured, bool canDig, bool digging,
            string garlandInteraction, string garlandPlacement, float endNightProgress)
        {
            if (gameObject.activeSelf == run.Finale.Active)
                gameObject.SetActive(!run.Finale.Active);
            if (run.Finale.Active) return;
            int clockMinutes = run.ClockMinutes;
            if (displayedClockMinutes != clockMinutes)
            {
                displayedClockMinutes = clockMinutes;
                clock.text = $"{clockMinutes / 60:00}:{clockMinutes % 60:00}";
                clock.color = run.IsNearMidnight ? WarningColor : Color.white;
            }

            if (displayedOrnamentPoints != run.OrnamentPoints || displayedQuota != run.Quota)
            {
                displayedOrnamentPoints = run.OrnamentPoints;
                displayedQuota = run.Quota;
                ornaments.SetText("{0}/{1}", displayedOrnamentPoints, displayedQuota);
            }

            UpdatePhaseHint(run);
            if (health != null && displayedHealth != run.Health)
            {
                displayedHealth = run.Health;
                health.SetHealth(displayedHealth, SnowballRun.MaxHealth);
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

            string hint = string.Empty;
            if (!run.IsOver)
            {
                if (!captured)
                    hint = "CLICK TO RESUME";
                else if (endNightProgress >= 0f)
                    hint = $"HOLD E   END NIGHT   {Mathf.FloorToInt(endNightProgress * 10f) * 10}%";
                else
                    hint = run.CanEndNight ? run.ActionHint : garlandInteraction ?? run.ActionHint;
                if (captured && string.IsNullOrEmpty(hint))
                    hint = garlandPlacement ?? string.Empty;
            }
            promptPanel.SetActive(hint.Length != 0);
            if (prompt.text != hint)
            {
                prompt.text = hint;
                float textWidth = Mathf.Max(promptMinWidth - 14f, prompt.GetPreferredValues(hint).x);
                prompt.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth);
                promptFrame.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth + 14f);
            }

            resultPanel.SetActive(run.IsOver);
            if (!run.IsOver)
                return;

            resultTitle.text = run.HasWon ? "YOU SURVIVED" : "GAME OVER";
            resultTitle.color = run.HasWon ? DigColor : WarningColor;
            resultDetail.text = run.HasWon ? $"NIGHT {run.Night} COMPLETE" : run.IsDefeated ? "OUT OF HEALTH" : "THE TREE WOKE UP";
            resultAction.text = run.CanStartNextNight ? "ENTER   START NIGHT 2" : "R   RESTART";
        }

        private void UpdatePhaseHint(SnowballRun run)
        {
            if (phaseHintPanel == null || phaseHint == null)
                return;

            if (displayedTreeStage != run.TreeStage)
            {
                displayedTreeStage = run.TreeStage;
                phaseHintUntil = displayedTreeStage > 0 ? Time.unscaledTime + 4f : 0f;
                phaseHint.text = displayedTreeStage == 1 ? "THE TREE IS WAKING" : "THE TREE IS ENRAGED";
                phaseHint.color = displayedTreeStage == 1 ? DigColor : WarningColor;
            }
            phaseHintPanel.SetActive(!run.IsOver && Time.unscaledTime < phaseHintUntil);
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
                {
                    slotItems[i].text = item;
                    UpdateSlotIcon(i, item);
                }
                int points = run.SlotPoints(i);
                slotValues[i].gameObject.SetActive(points > 0);
                if (points > 0)
                    slotValues[i].SetText("+{0}", points);
            }
        }

        private TMP_Text CreateSlotValue(RectTransform slot, TMP_Text itemLabel)
        {
            TMP_Text value = Instantiate(itemLabel, slot);
            value.name = "Points";
            value.color = DigColor;
            value.alignment = TextAlignmentOptions.Right;
            RectTransform rect = value.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-9f, -4f);
            rect.sizeDelta = new Vector2(30f, 18f);
            value.gameObject.SetActive(false);
            return value;
        }

        private static Image CreateSlotIcon(RectTransform slot, RectTransform label)
        {
            float halfIncrease = SlotHeightIncrease * 0.5f;
            slot.sizeDelta += Vector2.up * SlotHeightIncrease;
            slot.anchoredPosition += Vector2.up * halfIncrease;
            label.anchoredPosition = new Vector2(label.anchoredPosition.x, -27f);
            if (slot.Find("Key") is RectTransform key)
                key.anchoredPosition += Vector2.up * halfIncrease;

            var icon = new GameObject("Item Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image))
                .GetComponent<UnityEngine.UI.Image>();
            icon.gameObject.layer = slot.gameObject.layer;
            icon.rectTransform.SetParent(slot, false);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = Vector2.one * 0.5f;
            icon.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            icon.rectTransform.sizeDelta = Vector2.one * SlotIconSize;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private void UpdateSlotIcon(int slot, string item)
        {
            Sprite icon = null;
            if (!string.IsNullOrEmpty(item))
            {
                foreach (Sprite candidate in itemIcons)
                {
                    if (!string.Equals(candidate.name, item, StringComparison.OrdinalIgnoreCase))
                        continue;

                    icon = candidate;
                    break;
                }
            }

            slotIcons[slot].sprite = icon;
            slotIcons[slot].enabled = icon != null;
        }

        private static Sprite CreateCompassSprite()
        {
            // Point right at zero rotation. The dark edge keeps the tip readable over the frame.
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
            {
                int dy = Mathf.Min(y, 15 - y);
                bool head = x >= 8 && x <= 7 + dy;
                bool shaft = x >= 1 && x < 8 && dy >= 6;
                bool outline = x <= 8 && dy >= 5 || x >= 7 && x <= 8 + dy;
                texture.SetPixel(x, y, head || shaft ? Color.white :
                    outline ? Color.black : Color.clear);
            }
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
        }

        private void OnDestroy()
        {
            if (compassSprite == null) return;
            Destroy(compassSprite.texture);
            Destroy(compassSprite);
        }

        private void UpdateRadar(SnowballRun run, Transform view, float animationTime)
        {
            bool visible = run.TryGetRadarReading(out Vector3 offset, out float distance);
            radar.gameObject.SetActive(visible);
            if (!visible)
                return;

            Vector3 bearing = Quaternion.Inverse(Quaternion.Euler(0f, view.eulerAngles.y, 0f)) * offset;
            float horizontal = new Vector2(bearing.x, bearing.z).magnitude;
            bool showHeight = Mathf.Abs(offset.y) > .35f;
            elevation.gameObject.SetActive(showHeight);
            arrow.gameObject.SetActive(horizontal > .25f || !showHeight);
            float angle = Mathf.Atan2(bearing.x, bearing.z) * Mathf.Rad2Deg;
            arrow.localRotation = Quaternion.Euler(0f, 0f, 90f - angle);
            if (showHeight)
            {
                float direction = Mathf.Sign(offset.y);
                float pulse = 2f * (1f - Mathf.Cos(animationTime * 6f));
                elevation.localRotation = Quaternion.Euler(0f, 0f, direction * 90f);
                elevation.anchoredPosition = new Vector2(-16f, -9f + direction * pulse);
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
