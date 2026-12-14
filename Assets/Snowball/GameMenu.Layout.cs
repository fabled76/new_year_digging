using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed partial class GameMenu
    {
        private static readonly Color Ink = new Color32(237, 228, 213, 255);
        private static readonly Color Accent = new Color32(236, 177, 130, 255);
        private static readonly Color Muted = new Color32(162, 151, 145, 255);
        private static readonly Color Panel = new Color32(18, 16, 17, 255);
        private static readonly Color ButtonFill = new Color32(32, 27, 28, 255);
        private static readonly Color Highlight = new Color32(93, 49, 44, 255);
        private static readonly Color Edge = new Color32(91, 73, 68, 255);
        private readonly Button[] sectionButtons = new Button[3];

        private void BuildNavigation(bool main)
        {
            float mainHeight = 330f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            mainHeight += 62f;
#endif
            panel = Center("Navigation", canvas.transform, new Vector2(476f, main ? mainHeight : 458f));
            var list = Column(panel, 12f);
            list.childAlignment = TextAnchor.MiddleCenter;
            string title = main ? Application.productName.Replace('_', ' ').ToUpperInvariant() : "PAUSED";
            Height(Label(title, panel, main ? 43 : 39, Accent).rectTransform, 78f);
            Button first = main ? MakeButton("START GAME", panel, StartGame) : MakeButton("RESUME", panel, () => Show(Page.Game));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (main)
                MakeButton("TEST NIGHT 2", panel, OpenNightTwoTest);
#endif
            MakeButton("SETTINGS", panel, OpenSettings);
            if (!main)
            {
                MakeButton("RESTART NIGHT", panel, Restart);
                MakeButton("MAIN MENU", panel, () => Show(Page.Main));
            }
            MakeButton("QUIT GAME", panel, Quit);
            events.SetSelectedGameObject(first.gameObject);
        }

        private void BuildSettings()
        {
            var card = Box("Settings panel", canvas.transform, Panel);
            panel = card.rectTransform;
            Center(panel, new Vector2(704f, 628f));
            Border(card);
            var list = Column(panel, 12f);
            list.padding = new RectOffset(26, 26, 18, 18);
            Height(Label("SETTINGS", panel, 35, Accent).rectTransform, 52f);

            RectTransform tabs = Rect("Tabs", panel);
            Height(tabs, 42f);
            var tabRow = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabRow.spacing = 10f;
            tabRow.childControlWidth = tabRow.childControlHeight = true;
            tabRow.childForceExpandWidth = tabRow.childForceExpandHeight = true;
            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
                sectionButtons[(int)tab] = MakeButton(tab.ToString().ToUpperInvariant(), tabs, () => ShowTab(tab), 42f);

            settingsArea = Rect("Settings content", panel);
            Height(settingsArea, 374f);
            captureStatus = Label("", panel, 12, Accent);
            Height(captureStatus.rectTransform, 20f);
            settingsBack = MakeButton("BACK", panel, () => Show(returnPage), 40f).gameObject;
            ShowTab(currentTab);
            events.SetSelectedGameObject(tabs.GetChild((int)currentTab).gameObject);
        }

        private void ShowTab(Tab tab)
        {
            currentTab = tab;
            for (int i = 0; i < sectionButtons.Length; i++)
            {
                ColorBlock colors = sectionButtons[i].colors;
                colors.normalColor = i == (int)tab ? Highlight : ButtonFill;
                sectionButtons[i].colors = colors;
            }
            if (tabContent != null)
            {
                tabContent.gameObject.SetActive(false);
                Object.Destroy(tabContent.gameObject);
            }
            bindingLabels.Clear();
            tabContent = Rect(tab.ToString(), settingsArea);
            Stretch(tabContent);
            RectTransform body = ScrollBody(tabContent);

            switch (tab)
            {
                case Tab.Controls:
                    SliderRow(body, "MOUSE SENSITIVITY", .03f, .40f, Settings.Sensitivity,
                        value => value.ToString("0.00"), Settings.SetSensitivity);
                    ChoiceRow(body, "INVERT Y", () => OnOff(Settings.InvertY), Settings.ToggleInvert);
                    var inventory = Row(body, "CYCLE INVENTORY");
                    var scrollBinding = Label("MOUSE WHEEL", inventory, 14f, Accent);
                    AnchorRight(scrollBinding.rectTransform, new Vector2(206f, 32f), -4f);
                    for (int i = 0; i < (int)GameAction.Count; i++)
                    {
                        GameAction action = (GameAction)i;
                        var button = ChoiceRow(body, Settings.Bindings.ActionName(action),
                            () => Settings.Bindings.BindingName(action), () => BeginBinding(action));
                        bindingLabels[action] = button.GetComponentInChildren<TMP_Text>();
                    }
                    MakeButton("RESET CONTROLS", body, () =>
                    {
                        Settings.ResetControls();
                        ShowTab(Tab.Controls);
                        events.SetSelectedGameObject(settingsBack);
                    }, 41f);
                    break;
                case Tab.Graphics:
                    ChoiceRow(body, "DISPLAY MODE", () => Settings.Fullscreen ? "FULLSCREEN" : "WINDOWED", Settings.ToggleFullscreen);
                    ChoiceRow(body, "RESOLUTION", () => $"{Settings.Resolution.x} X {Settings.Resolution.y}", CycleResolution);
                    ChoiceRow(body, "VSYNC", () => OnOff(Settings.Vsync), Settings.ToggleVsync);
                    ChoiceRow(body, "FRAME LIMIT", () => Settings.FrameRate <= 0 ? "UNLIMITED" : $"{Settings.FrameRate} FPS", CycleFrameRate);
                    ChoiceRow(body, "DYNAMIC SHADOWS", () => OnOff(Settings.Shadows), Settings.ToggleShadows);
                    ChoiceRow(body, "PSX SCREEN FILTER", () => OnOff(Settings.Psx), Settings.TogglePsx);
                    break;
                case Tab.Audio:
                    SliderRow(body, "MASTER VOLUME", 0f, 1f, Settings.Master, Percent, Settings.SetMaster);
                    SliderRow(body, "SOUND EFFECTS", 0f, 1f, Settings.Effects, Percent, Settings.SetEffects);
                    SliderRow(body, "AMBIENCE", 0f, 1f, Settings.Ambience, Percent, Settings.SetAmbience);
                    break;
            }
        }

        private void CycleResolution()
        {
            int current = 0;
            for (int i = 0; i < Settings.Resolutions.Count; i++)
                if (Settings.Resolutions[i] == Settings.Resolution)
                {
                    current = i;
                    break;
                }
            Settings.SetResolution(Settings.Resolutions[(current + 1) % Settings.Resolutions.Count]);
        }

        private void CycleFrameRate()
        {
            int[] rates = { -1, 30, 60, 120 };
            int current = Array.IndexOf(rates, Settings.FrameRate);
            Settings.SetFrameRate(rates[(current + 1) % rates.Length]);
        }

        private static string OnOff(bool value) => value ? "ON" : "OFF";
        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100f)}%";

        private Button ChoiceRow(RectTransform parent, string title, Func<string> value, Action change)
        {
            RectTransform row = Row(parent, title);
            TMP_Text readout = null;
            Button button = MakeButton(value(), row, () =>
            {
                change();
                if (readout != null)
                    readout.text = value();
            }, 32f);
            readout = button.GetComponentInChildren<TMP_Text>();
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
            rect.pivot = new Vector2(1f, .5f);
            rect.sizeDelta = new Vector2(206f, 32f);
            rect.anchoredPosition = new Vector2(-4f, 0f);
            return button;
        }

        private void SliderRow(RectTransform parent, string title, float min, float max, float current,
            Func<float, string> format, Action<float> change)
        {
            RectTransform row = Row(parent, title);
            var background = Box("Slider track", row, new Color32(53, 43, 45, 255));
            AnchorRight(background.rectTransform, new Vector2(135f, 8f), -73f);
            var sliderRoot = Rect("Slider", row);
            AnchorRight(sliderRoot, new Vector2(135f, 29f), -73f);
            var hit = sliderRoot.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            RectTransform motion = Rect("Handle travel", sliderRoot);
            Stretch(motion);
            motion.offsetMin = new Vector2(6f, 5f);
            motion.offsetMax = new Vector2(-6f, -5f);
            var knob = Box("Slider handle", motion, Accent);
            knob.rectTransform.sizeDelta = new Vector2(12f, 0f);
            var slider = sliderRoot.gameObject.AddComponent<Slider>();
            slider.targetGraphic = knob;
            slider.handleRect = knob.rectTransform;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = current;
            var value = Label(format(current), row, 14, Accent);
            AnchorRight(value.rectTransform, new Vector2(62f, 32f), -4f);
            AddHoverNote(sliderRoot.gameObject);
            slider.onValueChanged.AddListener(newValue =>
            {
                change(newValue);
                value.text = format(newValue);
            });
        }

        private RectTransform Row(RectTransform parent, string title)
        {
            var row = Box(title, parent, ButtonFill).rectTransform;
            Height(row, 43f);
            var label = Label(title, row, 15, Ink, TextAlignmentOptions.MidlineLeft);
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(12f, 0f);
            label.rectTransform.offsetMax = new Vector2(-214f, 0f);
            return row;
        }

        private RectTransform ScrollBody(RectTransform root)
        {
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            settingsScroll = scroll;
            var viewport = Box("Viewport", root, Panel).rectTransform;
            Stretch(viewport);
            viewport.offsetMax = new Vector2(-15f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Rows", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1f);
            content.sizeDelta = Vector2.zero;
            Column(content, 6f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            var track = Box("Scrollbar", root, ButtonFill);
            var trackRect = track.rectTransform;
            trackRect.anchorMin = new Vector2(1f, 0f);
            trackRect.anchorMax = Vector2.one;
            trackRect.pivot = new Vector2(1f, .5f);
            trackRect.sizeDelta = new Vector2(8f, 0f);
            var handle = Box("Scroll handle", trackRect, Accent);
            Stretch(handle.rectTransform);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scroll.verticalNormalizedPosition = 1f;
            return content;
        }

        private Button MakeButton(string text, Transform parent, Action action, float height = 50f)
        {
            var image = Box(text, parent, Color.white);
            Height(image.rectTransform, height);
            Border(image);
            var label = Label(text, image.transform, height < 38f ? 14 : 18, Ink);
            Stretch(label.rectTransform);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = new ColorBlock
            {
                normalColor = ButtonFill, highlightedColor = Highlight, selectedColor = Highlight,
                pressedColor = new Color32(129, 63, 54, 255), disabledColor = Edge,
                colorMultiplier = 1f, fadeDuration = .08f
            };
            button.onClick.AddListener(() =>
            {
                GameAudio.PlayUi(false);
                action();
            });
            AddHoverNote(button.gameObject);
            return button;
        }

        // A quiet note when the mouse moves onto a control.
        private static void AddHoverNote(GameObject target)
        {
            target.AddComponent<UiHoverNote>();
        }

        private TMP_Text Label(string text, Transform parent, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = Rect("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
                label.font = font;
            label.text = text;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
        }

        private static VerticalLayoutGroup Column(RectTransform rect, float spacing)
        {
            var list = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            list.childControlWidth = list.childControlHeight = true;
            list.childForceExpandWidth = true;
            list.childForceExpandHeight = false;
            list.spacing = spacing;
            return list;
        }

        private static Image Box(string name, Transform parent, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static void Border(Graphic graphic)
        {
            var outline = graphic.gameObject.AddComponent<Outline>();
            outline.effectColor = Edge;
            outline.effectDistance = Vector2.one;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static RectTransform Center(string name, Transform parent, Vector2 size)
        {
            var rect = Rect(name, parent);
            Center(rect, size);
            return rect;
        }

        private static void Center(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
        }

        private static void AnchorRight(RectTransform rect, Vector2 size, float offset)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
            rect.pivot = new Vector2(1f, .5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.right * offset;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void Height(RectTransform rect, float height)
        {
            var layout = rect.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;
        }
    }
}
