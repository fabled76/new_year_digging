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
        private const float QuotaHintSeconds = 5f;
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
        [SerializeField] private Sprite compassDirection;
        [SerializeField, HideInInspector] private Vector2 promptMinSize;
        [SerializeField, HideInInspector] private Vector2 resultMinSize;

        private int displayedClockMinutes = -1;
        private int displayedTreeStage;
        private float phaseHintUntil;
        private int displayedOrnamentPoints = -1;
        private int displayedQuota = -1;
        private bool displayedQuotaMet;
        private float quotaHintUntil;
        private int displayedHealth = -1;
        private int dropHintSlot = -1;
        private float dropHintUntil;
        private RectTransform elevation;
        private Sprite compassSprite;
        private Image[] slotIcons;
        private Sprite[] itemIcons;
        private TMP_Text resultAction;
        private TMP_Text resultStats;
        private TMP_Text resultReward;
        private NightReward displayedReward;
        private Vector2[] originalSlotPositions;
        private int displayedSlots;
        private TMP_Text[] slotValues;
        private RectTransform promptFrame;
        private RectTransform dropFrame;
        private Vector2 dropFramePosition;
        private RectTransform resultFrame;
        private Vector2 hintViewportSize;
        private bool widgetsReady;
        private bool resultFitted;
        internal TMP_FontAsset MenuFont => resultTitle.font;
        internal GameBindings Bindings { get; set; }
        private int displayedBindingVersion = -1;
        private TMP_Text[] slotKeys;

        private void Awake() => PrepareWidgets();

        private void PrepareWidgets()
        {
            if (widgetsReady)
                return;
            widgetsReady = true;
            resultAction = resultPanel.transform.Find("Restart").GetComponent<TMP_Text>();
            resultFrame = (RectTransform)resultPanel.transform;
            if (resultMinSize == Vector2.zero)
                resultMinSize = resultFrame.rect.size;
            resultStats = GetResultLabel("Night Statistics");
            resultReward = GetResultLabel("Night Two Gift");
            promptFrame = (RectTransform)promptPanel.transform;
            if (promptMinSize == Vector2.zero)
                promptMinSize = promptFrame.rect.size;
            if (dropHint != null)
            {
                dropFrame = dropHint.transform.parent.name == "Drop Hint Frame"
                    ? (RectTransform)dropHint.transform.parent : CreateDropFrame();
                dropFramePosition = dropFrame.anchoredPosition;
            }
            var directionImage = arrow.GetComponent<Image>();
            elevation = radar.Find("Elevation") as RectTransform;
            if (elevation == null)
            {
                if (compassDirection == null)
                    compassSprite = CreateCompassSprite();
                directionImage.sprite = compassDirection != null ? compassDirection : compassSprite;
                directionImage.color = new Color32(214, 57, 41, 255);
                arrow.localScale = Vector3.one;
                elevation = Instantiate(arrow, radar);
                elevation.name = "Elevation";
                elevation.anchorMin = elevation.anchorMax = new Vector2(1f, .5f);
                elevation.sizeDelta = new Vector2(20f, 20f);
                elevation.GetComponent<Image>().color = new Color32(126, 223, 255, 255);
                if (slots.Length > 0)
                    radar.anchoredPosition += Vector2.up * SlotHeightIncrease;
            }

            itemIcons = Resources.LoadAll<Sprite>("Inventory Icons");
            if (slots.Length == SnowballRun.SlotCount)
            {
                Image template = slots[^1];
                TMP_Text lastLabel = slotItems[^1];
                var extra = Instantiate(template, template.transform.parent);
                extra.name = "Slot 4";
                extra.rectTransform.anchoredPosition += template.rectTransform.anchoredPosition - slots[^2].rectTransform.anchoredPosition;
                extra.transform.Find("Key").GetComponent<TMP_Text>().text = "4";
                Array.Resize(ref slots, slots.Length + 1);
                Array.Resize(ref slotItems, slotItems.Length + 1);
                slots[^1] = extra;
                slotItems[^1] = extra.transform.Find(lastLabel.name).GetComponent<TMP_Text>();
                extra.gameObject.SetActive(false);
            }
            slotIcons = new Image[slots.Length];
            slotValues = new TMP_Text[slots.Length];
            slotKeys = new TMP_Text[slots.Length];
            originalSlotPositions = new Vector2[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                Transform icon = slots[i].transform.Find("Item Icon");
                slotIcons[i] = icon != null ? icon.GetComponent<Image>() :
                    CreateSlotIcon(slots[i].rectTransform, slotItems[i].rectTransform);
                Transform value = slots[i].transform.Find("Points");
                slotValues[i] = value != null ? value.GetComponent<TMP_Text>() :
                    CreateSlotValue(slots[i].rectTransform, slotItems[i]);
                slotKeys[i] = slots[i].transform.Find("Key")?.GetComponent<TMP_Text>();
                originalSlotPositions[i] = slots[i].rectTransform.anchoredPosition;
                UpdateSlotIcon(i, slotItems[i].text);
            }
        }

        private TMP_Text GetResultLabel(string label)
        {
            Transform existing = resultFrame.Find(label);
            if (existing != null)
                return existing.GetComponent<TMP_Text>();
            TMP_Text text = Instantiate(resultDetail, resultFrame);
            text.name = label;
            return text;
        }

        internal void ShowDropHint(int slot)
        {
            dropHintSlot = slot;
            dropHintUntil = Time.unscaledTime + 2f;
            if (dropHint != null && Bindings != null)
            {
                string text = Bindings.FormatHint("Q   DROP");
                if (dropHint.text != text)
                {
                    dropHint.text = text;
                    if (dropFrame != null)
                        FitHintFrame(dropFrame, Vector2.zero, 7f, dropHint);
                }
            }
        }

        internal void ClearDropHint() => dropHintSlot = -1;

        internal void ResetRoundHints()
        {
            ClearDropHint();
            displayedQuotaMet = false;
            quotaHintUntil = 0f;
            resultFitted = false;
            displayedTreeStage = -1;
        }

        internal void Refresh(SnowballRun run, Transform view, bool captured, bool canDig, bool digging,
            string garlandInteraction, string garlandPlacement, float endNightProgress)
        {
            if (gameObject.activeSelf == run.IsCinematic)
                gameObject.SetActive(!run.IsCinematic);
            if (run.IsCinematic) return;
            clock.transform.parent.gameObject.SetActive(!run.IsOver);
            ornaments.transform.parent.gameObject.SetActive(!run.IsOver);
            if (health != null)
                health.gameObject.SetActive(!run.IsOver);
            float now = Time.unscaledTime;
            Vector2 viewport = ((RectTransform)transform).rect.size;
            bool refitHints = viewport != hintViewportSize;
            hintViewportSize = viewport;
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

            if (displayedQuotaMet != run.QuotaMet)
            {
                displayedQuotaMet = run.QuotaMet;
                quotaHintUntil = displayedQuotaMet ? now + QuotaHintSeconds : 0f;
            }

            UpdatePhaseHint(run, now, refitHints);
            if (health != null && displayedHealth != run.Health)
            {
                displayedHealth = run.Health;
                health.SetHealth(displayedHealth, SnowballRun.MaxHealth);
            }

            UpdateRadar(run, view, now);
            UpdateHotbar(run);
            if (!captured || run.IsOver || run.ActiveSlot != dropHintSlot ||
                !run.CanDropHeldItem || now >= dropHintUntil)
                ClearDropHint();
            if (dropFrame != null)
            {
                if (refitHints)
                    FitHintFrame(dropFrame, Vector2.zero, 7f, dropHint);
                dropFrame.gameObject.SetActive(dropHintSlot >= 0);
            }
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
                    hint = garlandInteraction ?? run.ActionHint;
                if (captured && string.IsNullOrEmpty(hint))
                    hint = garlandPlacement ?? (now < quotaHintUntil ? "QUOTA MET   RETURN TO THE TREE" : string.Empty);
            }
            if (Bindings != null && hint.Length > 0)
                hint = Bindings.FormatHint(hint);
            promptPanel.SetActive(hint.Length != 0);
            if (prompt.text != hint || refitHints)
            {
                prompt.text = hint;
                if (hint.Length != 0)
                    FitHintFrame(promptFrame, promptMinSize, 7f, prompt);
            }
            PositionDropFrame();

            resultPanel.SetActive(run.IsOver);
            if (!run.IsOver)
            {
                resultFitted = false;
                return;
            }

            string action = run.CanStartNextNight ? "ENTER   START NIGHT 2" : Bindings?.FormatHint("R   RESTART") ?? "R   RESTART";
            if (resultFitted && !refitHints && displayedReward == run.SelectedReward && resultAction.text == action)
                return;

            resultTitle.text = run.HasWon ? "YOU SURVIVED" : "GAME OVER";
            resultTitle.color = run.HasWon ? DigColor : WarningColor;
            resultDetail.text = run.HasWon ? $"NIGHT {run.Night} COMPLETE" : run.IsDefeated ? "OUT OF HEALTH" : "THE TREE WOKE UP";
            resultStats.text = run.NightSummary;
            resultAction.text = action;
            resultReward.gameObject.SetActive(run.CanStartNextNight);
            displayedReward = run.SelectedReward;
            if (run.CanStartNextNight)
            {
                resultReward.text = FormatNightReward(run.UpcomingModifier, displayedReward, run.Surplus);
                FitHintFrame(resultFrame, resultMinSize, 16f, resultTitle, resultDetail, resultStats, resultReward, resultAction);
            }
            else
                FitHintFrame(resultFrame, resultMinSize, 16f, resultTitle, resultDetail, resultStats, resultAction);
            resultFitted = true;
        }

        private static string FormatNightReward(NightModifier modifier, NightReward reward, int surplus)
        {
            int cost = SecondNightRules.Cost(reward);
            int minimum = SecondNightRules.Cost(NightReward.Backpack);
            string pick = surplus >= minimum ? "UP / DOWN   SELECT GIFT" : $"GIFTS START AT {minimum} POINTS";
            return $"NIGHT 2   /   {SecondNightRules.Name(modifier)}\n{SecondNightRules.Name(reward)}\n" +
                $"COST {cost}   /   {surplus} POINTS AVAILABLE\n{pick}";
        }

#if UNITY_EDITOR
        public enum EditPreview { Gameplay, Garland, NightResults }

        public void ShowEditPreview(EditPreview preview)
        {
            if (Application.isPlaying)
                return;
            PrepareWidgets();
            bool results = preview == EditPreview.NightResults;
            bool garland = preview == EditPreview.Garland;
            clock.transform.parent.gameObject.SetActive(!results);
            ornaments.transform.parent.gameObject.SetActive(!results);
            clock.text = "20:00";
            clock.color = Color.white;
            ornaments.text = $"0/{RoundLayout.DefaultOrnamentPointQuota}";
            if (health != null)
            {
                health.gameObject.SetActive(!results);
                health.SetHealth(SnowballRun.MaxHealth, SnowballRun.MaxHealth);
            }
            if (phaseHintPanel != null)
                phaseHintPanel.SetActive(false);
            radar.gameObject.SetActive(!results);
            radarTarget.text = "ORNAMENT";
            radarDistance.text = "6.3 M";
            arrow.gameObject.SetActive(true);
            elevation.gameObject.SetActive(false);
            reticle.SetActive(!results);
            UpdateReticle(false, false);
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].gameObject.SetActive(!results && i < SnowballRun.SlotCount);
                slots[i].sprite = i == 0 ? slotSelected : slotIdle;
                slotItems[i].text = i == 0 ? "SHOVEL" : i == 1 ? "BELL" : "";
                UpdateSlotIcon(i, slotItems[i].text);
                slotValues[i].gameObject.SetActive(i == 1);
                if (i == 1)
                    slotValues[i].text = "+3";
            }
            if (dropFrame != null)
                dropFrame.gameObject.SetActive(false);

            promptPanel.SetActive(garland);
            prompt.text = Garland.HideGuideHint;
            if (garland)
                FitHintFrame(promptFrame, promptMinSize, 7f, prompt);
            resultPanel.SetActive(results);
            resultTitle.text = "YOU SURVIVED";
            resultTitle.color = DigColor;
            resultDetail.text = "NIGHT 1 COMPLETE";
            resultStats.text = "TIME PLAYED   06:35\nDISTANCE TRAVELLED   84 M\nDIGS   24\nDEEPEST POINT   8 M";
            resultReward.gameObject.SetActive(true);
            resultReward.text = FormatNightReward(NightModifier.Freeze, NightReward.Backpack, 7);
            resultAction.text = "ENTER   START NIGHT 2";
            if (results)
                FitHintFrame(resultFrame, resultMinSize, 16f, resultTitle, resultDetail, resultStats, resultReward, resultAction);
        }
#endif

        private void UpdatePhaseHint(SnowballRun run, float now, bool refit)
        {
            if (phaseHintPanel == null || phaseHint == null)
                return;

            if (displayedTreeStage != run.TreeStage)
            {
                displayedTreeStage = run.TreeStage;
                bool introduction = displayedTreeStage == 0 && run.Modifier != NightModifier.None;
                phaseHintUntil = displayedTreeStage > 0 || introduction ? now + 4f : 0f;
                phaseHint.text = displayedTreeStage switch
                {
                    0 when introduction => SecondNightRules.Name(run.Modifier),
                    1 => "THE TREE IS WAKING",
                    2 when run.TunnelsBlocked => "THE TREE IS ENRAGED\nSOME TUNNELS ARE BLOCKED",
                    2 => "THE TREE IS ENRAGED",
                    _ => string.Empty
                };
                phaseHint.color = displayedTreeStage == 1 ? DigColor : WarningColor;
                refit = true;
            }
            bool visible = !run.IsOver && now < phaseHintUntil;
            phaseHintPanel.SetActive(visible);
            if (visible && refit)
                FitHintFrame((RectTransform)phaseHintPanel.transform, new Vector2(0f, 33f), 12f, phaseHint);
        }

        private RectTransform CreateDropFrame()
        {
            var source = promptFrame.GetComponent<Image>();
            var frame = new GameObject("Drop Hint Frame", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            frame.gameObject.layer = dropHint.gameObject.layer;
            frame.sprite = source.sprite;
            frame.type = source.type;
            frame.color = source.color;
            frame.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            frame.raycastTarget = false;
            RectTransform text = dropHint.rectTransform;
            RectTransform rect = frame.rectTransform;
            rect.SetParent(text.parent, false);
            rect.anchorMin = text.anchorMin;
            rect.anchorMax = text.anchorMax;
            rect.pivot = text.pivot;
            dropFramePosition = rect.anchoredPosition = text.anchoredPosition;
            text.SetParent(rect, false);
            dropHint.gameObject.SetActive(true);
            rect.gameObject.SetActive(false);
            return rect;
        }

        private void PositionDropFrame()
        {
            if (dropFrame == null || !dropFrame.gameObject.activeSelf)
                return;

            dropFrame.anchoredPosition = dropFramePosition;
            if (!promptPanel.activeSelf)
                return;

            const float gap = 6f;
            Transform parent = dropFrame.parent;
            Vector3 promptMin = parent.InverseTransformPoint(promptFrame.TransformPoint(promptFrame.rect.min));
            Vector3 promptMax = parent.InverseTransformPoint(promptFrame.TransformPoint(promptFrame.rect.max));
            Vector3 dropMin = parent.InverseTransformPoint(dropFrame.TransformPoint(dropFrame.rect.min));
            Vector3 dropMax = parent.InverseTransformPoint(dropFrame.TransformPoint(dropFrame.rect.max));
            if (dropMax.x > promptMin.x && dropMin.x < promptMax.x &&
                dropMax.y > promptMin.y - gap && dropMin.y < promptMax.y)
                dropFrame.anchoredPosition += Vector2.up * (promptMin.y - gap - dropMax.y);
        }

        private void FitHintFrame(RectTransform frame, Vector2 minimum, float topPadding, params TMP_Text[] labels)
        {
            const float edge = 12f;
            const float horizontalPadding = 12f;
            const float bottomPadding = 7f;
            const float lineGap = 9f;
            Rect viewport = ((RectTransform)transform).rect;
            float frameX = transform.InverseTransformPoint(frame.position).x;
            float maxWidth = float.PositiveInfinity;
            if (frame.pivot.x > 0f)
                maxWidth = (frameX - viewport.xMin - edge) / frame.pivot.x;
            if (frame.pivot.x < 1f)
                maxWidth = Mathf.Min(maxWidth, (viewport.xMax - frameX - edge) / (1f - frame.pivot.x));

            float width = minimum.x;
            foreach (TMP_Text label in labels)
            {
                label.textWrappingMode = TextWrappingModes.NoWrap;
                width = Mathf.Max(width, Mathf.Ceil(label.GetPreferredValues(label.text, float.PositiveInfinity, float.PositiveInfinity).x)
                    + horizontalPadding * 2f);
            }
            width = Mathf.Min(width, Mathf.Max(maxWidth, horizontalPadding * 2f + 1f));
            float innerWidth = width - horizontalPadding * 2f;
            float stackHeight = lineGap * (labels.Length - 1);
            foreach (TMP_Text label in labels)
            {
                label.textWrappingMode = TextWrappingModes.Normal;
                float height = Mathf.Ceil(label.GetPreferredValues(label.text, innerWidth, float.PositiveInfinity).y) + 2f;
                RectTransform text = label.rectTransform;
                text.anchorMin = text.anchorMax = new Vector2(.5f, 1f);
                text.pivot = new Vector2(.5f, 1f);
                text.sizeDelta = new Vector2(innerWidth, height);
                stackHeight += height;
            }

            float contentHeight = topPadding + stackHeight + bottomPadding;
            float frameHeight = Mathf.Max(minimum.y, contentHeight);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, frameHeight);
            float top = topPadding + (frameHeight - contentHeight) * .5f;
            foreach (TMP_Text label in labels)
            {
                label.rectTransform.anchoredPosition = new Vector2(0f, -top);
                top += label.rectTransform.rect.height + lineGap;
            }
        }

        private void UpdateHotbar(SnowballRun run)
        {
            int visibleSlots = run.IsOver ? 0 : Mathf.Min(slots.Length, run.InventorySlots);
            if (Bindings != null && displayedBindingVersion != Bindings.Version)
            {
                displayedBindingVersion = Bindings.Version;
                for (int i = 0; i < slots.Length; i++)
                    if (slotKeys[i] != null)
                        slotKeys[i].text = Bindings.BindingName(GameAction.SlotOne + i, compact: true);
            }
            if (displayedSlots != visibleSlots)
            {
                displayedSlots = visibleSlots;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots.Length > SnowballRun.SlotCount)
                    {
                        Vector2 step = originalSlotPositions[2] - originalSlotPositions[1];
                        Vector2 original = originalSlotPositions[i];
                        slots[i].rectTransform.anchoredPosition = original - (visibleSlots > SnowballRun.SlotCount ? step * .5f : Vector2.zero);
                    }
                    slots[i].gameObject.SetActive(i < visibleSlots);
                }
            }
            for (int i = 0; i < visibleSlots; i++)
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
