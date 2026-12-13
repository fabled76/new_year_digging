using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Snowball
{
    internal enum GameAction
    {
        Forward, Backward, Left, Right, Jump, Crouch, Dig, Interact, Drop, Garland, Bucket,
        SlotOne, SlotTwo, SlotThree, SlotFour, Restart, Count
    }

    internal sealed class GameBindings
    {
        internal const int MouseLeft = -1;
        internal const int MouseRight = -2;
        internal const int MouseMiddle = -3;
        internal const int MouseBack = -4;
        internal const int MouseForward = -5;
        private const string Prefix = "Snowball.Input.";
        private static readonly Regex PromptKey = new(@"\b[EFBQR](?= {3})");
        private readonly int[] keys = new int[(int)GameAction.Count];
        internal int Version { get; private set; }
        private static readonly (string Name, int Primary, Key Alternate)[] Layout =
        {
            ("MOVE FORWARD", (int)Key.W, Key.None),
            ("MOVE BACK", (int)Key.S, Key.None),
            ("MOVE LEFT", (int)Key.A, Key.None),
            ("MOVE RIGHT", (int)Key.D, Key.None),
            ("JUMP", (int)Key.Space, Key.None),
            ("CROUCH", (int)Key.LeftCtrl, Key.RightCtrl),
            ("DIG / STRIKE", MouseLeft, Key.None),
            ("INTERACT / END NIGHT", (int)Key.E, Key.None),
            ("DROP ITEM", (int)Key.Q, Key.None),
            ("PLACE BULB / TOGGLE GUIDE", (int)Key.F, Key.None),
            ("REMOVE BUCKET", (int)Key.B, Key.None),
            ("SLOT 1", (int)Key.Digit1, Key.Numpad1),
            ("SLOT 2", (int)Key.Digit2, Key.Numpad2),
            ("SLOT 3", (int)Key.Digit3, Key.Numpad3),
            ("SLOT 4", (int)Key.Digit4, Key.Numpad4),
            ("RESTART NIGHT", (int)Key.R, Key.None)
        };

        internal GameBindings()
        {
            for (int i = 0; i < keys.Length; i++)
            {
                int saved = PlayerPrefs.GetInt(Prefix + (GameAction)i, Layout[i].Primary);
                keys[i] = Valid(saved) ? saved : Layout[i].Primary;
            }
        }

        internal bool Held(GameAction action) => Read(action, false);
        internal bool Pressed(GameAction action) => Read(action, true);
        internal string ActionName(GameAction action) => Layout[(int)action].Name;
        internal string BindingName(GameAction action, bool compact = false)
        {
            int key = keys[(int)action];
            return compact && key < 0 ? $"M{-key}" : Name(key);
        }

        internal string FormatHint(string text) => PromptKey.Replace(text, match => BindingName(match.Value[0] switch
        {
            'E' => GameAction.Interact,
            'F' => GameAction.Garland,
            'B' => GameAction.Bucket,
            'Q' => GameAction.Drop,
            _ => GameAction.Restart
        }, compact: true));

        internal bool Rebind(GameAction action, int key)
        {
            if (!Valid(key))
                return false;
            int index = (int)action;
            int previous = Array.IndexOf(keys, key);
            if (previous == index)
                return true;
            if (previous >= 0)
            {
                keys[previous] = keys[index];
                PlayerPrefs.SetInt(Prefix + (GameAction)previous, keys[previous]);
            }
            keys[index] = key;
            Version++;
            PlayerPrefs.SetInt(Prefix + action, key);
            PlayerPrefs.Save();
            return true;
        }

        internal void Reset()
        {
            Version++;
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = Layout[i].Primary;
                PlayerPrefs.DeleteKey(Prefix + (GameAction)i);
            }
            PlayerPrefs.Save();
        }

        private bool Read(GameAction action, bool pressed)
        {
            int index = (int)action;
            if (ReadButton(Control(keys[index]), pressed))
                return true;
            int alternate = (int)Layout[index].Alternate;
            return keys[index] == Layout[index].Primary && alternate != (int)Key.None &&
                Array.IndexOf(keys, alternate) < 0 && ReadButton(Control(alternate), pressed);
        }

        private static bool ReadButton(ButtonControl button, bool pressed) =>
            button != null && (pressed ? button.wasPressedThisFrame : button.isPressed);

        private static bool Valid(int key) =>
            (key >= MouseForward && key <= MouseLeft) ||
            (key > 0 && key != (int)Key.Escape && Enum.IsDefined(typeof(Key), key));

        private static ButtonControl Control(int key) => key switch
        {
            MouseLeft => Mouse.current?.leftButton,
            MouseRight => Mouse.current?.rightButton,
            MouseMiddle => Mouse.current?.middleButton,
            MouseBack => Mouse.current?.backButton,
            MouseForward => Mouse.current?.forwardButton,
            _ => Keyboard.current?[(Key)key]
        };

        private static string Name(int key) => key switch
        {
            MouseLeft => "MOUSE LEFT",
            MouseRight => "MOUSE RIGHT",
            MouseMiddle => "MOUSE MIDDLE",
            MouseBack => "MOUSE 4",
            MouseForward => "MOUSE 5",
            _ => KeyboardName((Key)key)
        };

        private static string KeyboardName(Key key)
        {
            string display = Control((int)key)?.displayName;
            if (!string.IsNullOrEmpty(display) && IsAscii(display))
                return display.ToUpperInvariant();
            if (key >= Key.Digit1 && key <= Key.Digit0)
                return ((key - Key.Digit1 + 1) % 10).ToString();
            return key.ToString().ToUpperInvariant();

            static bool IsAscii(string label)
            {
                foreach (char character in label)
                    if (character < 32 || character > 126)
                        return false;
                return true;
            }
        }
    }
}
