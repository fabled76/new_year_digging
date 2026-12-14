using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed partial class GameMenu : IDisposable
    {
        private enum Page { Game, Main, Pause, Settings }
        private enum Tab { Controls, Graphics, Audio }
        private readonly GameObject canvas;
        private readonly EventSystem events;
        private readonly GameObject ownEventSystem;
        private readonly InputSystemUIInputModule inputModule;
        private readonly TMP_FontAsset font;
        private readonly Action beginGame, restartNight;
        private readonly Action<bool> captureCursor;
        private readonly Dictionary<GameAction, TMP_Text> bindingLabels = new();
        private readonly float gameTimeScale;
        private readonly Image backdrop;
        private readonly RawImage mainBackground;
        private RectTransform panel;
        private RectTransform settingsArea;
        private RectTransform tabContent;
        private ScrollRect settingsScroll;
        private GameObject lastSelection;
        private TMP_Text captureStatus;
        private GameObject settingsBack;
        private Page page, returnPage;
        private Tab currentTab;
        private GameAction? rebinding;
        private int captureFrame;
        private bool inputWasEnabled;
        private int restoreInputFrame = -1;

        internal GameSettings Settings { get; }
        internal bool BlocksGameplay => page != Page.Game;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Action NightTwoTest { private get; set; }
#endif

        internal GameMenu(Camera camera, TMP_FontAsset font, Action beginGame, Action restartNight, Action<bool> captureCursor)
        {
            this.font = font;
            this.beginGame = beginGame;
            this.restartNight = restartNight;
            this.captureCursor = captureCursor;
            gameTimeScale = Time.timeScale;
            Settings = new GameSettings(camera);
            canvas = new GameObject("Snowball Menus", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var surface = canvas.GetComponent<Canvas>();
            surface.renderMode = RenderMode.ScreenSpaceOverlay;
            surface.sortingOrder = 500;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1024f, 740f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            backdrop = Box("Backdrop", canvas.transform, Color.black);
            Stretch(backdrop.rectTransform);
            mainBackground = Rect("Main Menu Background", canvas.transform).gameObject.AddComponent<RawImage>();
            mainBackground.raycastTarget = false;
            mainBackground.texture = Resources.Load<Texture2D>("MainMenuBackground");
            if (mainBackground.texture != null)
            {
                var aspect = mainBackground.gameObject.AddComponent<AspectRatioFitter>();
                aspect.aspectRatio = (float)mainBackground.texture.width / mainBackground.texture.height;
                aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            }

            events = Object.FindFirstObjectByType<EventSystem>();
            if (events == null)
            {
                ownEventSystem = new GameObject("Snowball Menu Inputs", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events = ownEventSystem.GetComponent<EventSystem>();
            }
            inputModule = events.GetComponent<InputSystemUIInputModule>();
            Show(Page.Main);
        }

        internal bool UpdateInput()
        {
            if (restoreInputFrame >= 0 && Time.frameCount >= restoreInputFrame)
            {
                if (inputModule != null)
                    inputModule.enabled = inputWasEnabled;
                restoreInputFrame = -1;
            }
            var keyboard = Keyboard.current;
            if (rebinding.HasValue)
            {
                ReadBinding(keyboard);
                return true;
            }
            if (page == Page.Settings)
                RevealSelection();
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
                return BlocksGameplay;
            GameAudio.PlayUi(false);
            switch (page)
            {
                case Page.Game: Show(Page.Pause); break;
                case Page.Pause: Show(Page.Game); break;
                case Page.Settings: Show(returnPage); break;
            }
            // Do not feed Escape or the same frame's mouse movement to gameplay.
            return true;
        }

        private void Show(Page next)
        {
            if (rebinding.HasValue)
                EndBinding();
            if (page == Page.Settings)
                PlayerPrefs.Save();
            page = next;
            canvas.SetActive(BlocksGameplay);
            Time.timeScale = BlocksGameplay ? 0f : gameTimeScale;
            GameAudio.SetGameplayAudible(!BlocksGameplay);
            captureCursor(!BlocksGameplay);
            events.SetSelectedGameObject(null);
            if (panel != null)
            {
                panel.gameObject.SetActive(false);
                Object.Destroy(panel.gameObject);
                panel = null;
            }
            if (!BlocksGameplay)
                return;
            bool fromMain = next == Page.Main || (next == Page.Settings && returnPage == Page.Main);
            backdrop.color = fromMain ? Color.black : new Color(.015f, .013f, .014f, .87f);
            mainBackground.enabled = fromMain && mainBackground.texture != null;
            if (next == Page.Settings)
                BuildSettings();
            else
                BuildNavigation(next == Page.Main);
        }

        private void OpenSettings()
        {
            returnPage = page;
            Show(Page.Settings);
        }

        private void RevealSelection()
        {
            GameObject selection = events.currentSelectedGameObject;
            if (selection == lastSelection)
                return;
            lastSelection = selection;
            if (selection == null || settingsScroll == null ||
                !selection.transform.IsChildOf(settingsScroll.content) ||
                Mouse.current?.leftButton.wasPressedThisFrame == true)
                return;

            Canvas.ForceUpdateCanvases();
            RectTransform viewport = settingsScroll.viewport;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, selection.transform);
            float delta = bounds.min.y < viewport.rect.yMin ? viewport.rect.yMin - bounds.min.y :
                bounds.max.y > viewport.rect.yMax ? viewport.rect.yMax - bounds.max.y : 0f;
            RectTransform content = settingsScroll.content;
            float height = Mathf.Max(0f, content.rect.height - viewport.rect.height);
            settingsScroll.StopMovement();
            content.anchoredPosition = new Vector2(content.anchoredPosition.x,
                Mathf.Clamp(content.anchoredPosition.y + delta, 0f, height));
        }

        private void StartGame()
        {
            Show(Page.Game);
            beginGame();
        }

        private void Restart()
        {
            Show(Page.Game);
            restartNight();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OpenNightTwoTest()
        {
            Show(Page.Game);
            NightTwoTest?.Invoke();
        }
#endif

        private static void Quit()
        {
            PlayerPrefs.Save();
            Application.Quit();
        }

        private void BeginBinding(GameAction action)
        {
            rebinding = action;
            captureFrame = Time.frameCount;
            captureStatus.text = "PRESS A KEY OR MOUSE BUTTON   /   ESC CANCELS";
            if (inputModule != null)
            {
                inputWasEnabled = inputModule.enabled;
                inputModule.enabled = false;
            }
        }

        private void EndBinding()
        {
            rebinding = null;
            restoreInputFrame = Time.frameCount + 1;
            if (captureStatus != null)
                captureStatus.text = string.Empty;
            foreach (var (action, label) in bindingLabels)
                if (label != null)
                    label.text = Settings.Bindings.BindingName(action);
        }

        private void ReadBinding(Keyboard keyboard)
        {
            if (Time.frameCount <= captureFrame)
                return;
            if (keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                EndBinding();
                return;
            }
            if (keyboard != null)
                foreach (var key in keyboard.allKeys)
                    if (key.wasPressedThisFrame && Settings.Bindings.Rebind(rebinding.Value, (int)key.keyCode))
                    {
                        EndBinding();
                        return;
                    }
            var mouse = Mouse.current;
            int button = mouse == null ? 0 : mouse.leftButton.wasPressedThisFrame ? GameBindings.MouseLeft :
                mouse.rightButton.wasPressedThisFrame ? GameBindings.MouseRight :
                mouse.middleButton.wasPressedThisFrame ? GameBindings.MouseMiddle :
                mouse.backButton.wasPressedThisFrame ? GameBindings.MouseBack :
                mouse.forwardButton.wasPressedThisFrame ? GameBindings.MouseForward : 0;
            if (button != 0 && Settings.Bindings.Rebind(rebinding.Value, button))
                EndBinding();
        }

        public void Dispose()
        {
            if (rebinding.HasValue)
                EndBinding();
            if (restoreInputFrame >= 0 && inputModule != null)
                inputModule.enabled = inputWasEnabled;
            Settings.Dispose();
            Time.timeScale = gameTimeScale;
            GameAudio.SetGameplayAudible(true);
            if (ownEventSystem != null)
                Object.Destroy(ownEventSystem);
            Object.Destroy(canvas);
        }
    }
}
