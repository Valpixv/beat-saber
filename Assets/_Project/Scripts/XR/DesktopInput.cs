using System.Text;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BoothSaber
{
    public enum DKey { Space, Enter, Backspace, Escape, F1, F2, Tab, P, LeftArrow, RightArrow, UpArrow, DownArrow }

    /// <summary>Mouse/keyboard for desktop testing and booth laptops. Works with either input backend.</summary>
    public static class DesktopInput
    {
        static readonly StringBuilder typed = new StringBuilder();
        static int typedFrame = -1;
        static bool hooked;
        static readonly StringBuilder pending = new StringBuilder();

        public static Vector2 MousePosition
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
                return Input.mousePosition;
#endif
            }
        }

        public static bool MouseHeld(int button)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; if (m == null) return false;
            return button == 0 ? m.leftButton.isPressed : button == 1 ? m.rightButton.isPressed : m.middleButton.isPressed;
#else
            return Input.GetMouseButton(button);
#endif
        }

        public static bool MouseDown(int button)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; if (m == null) return false;
            return button == 0 ? m.leftButton.wasPressedThisFrame : button == 1 ? m.rightButton.wasPressedThisFrame : m.middleButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(button);
#endif
        }

        public static bool KeyDown(DKey k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            switch (k)
            {
                case DKey.Space: return kb.spaceKey.wasPressedThisFrame;
                case DKey.Enter: return kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
                case DKey.Backspace: return kb.backspaceKey.wasPressedThisFrame;
                case DKey.Escape: return kb.escapeKey.wasPressedThisFrame;
                case DKey.F1: return kb.f1Key.wasPressedThisFrame;
                case DKey.F2: return kb.f2Key.wasPressedThisFrame;
                case DKey.Tab: return kb.tabKey.wasPressedThisFrame;
                case DKey.P: return kb.pKey.wasPressedThisFrame;
                case DKey.LeftArrow: return kb.leftArrowKey.wasPressedThisFrame;
                case DKey.RightArrow: return kb.rightArrowKey.wasPressedThisFrame;
                case DKey.UpArrow: return kb.upArrowKey.wasPressedThisFrame;
                case DKey.DownArrow: return kb.downArrowKey.wasPressedThisFrame;
            }
            return false;
#else
            switch (k)
            {
                case DKey.Space: return Input.GetKeyDown(KeyCode.Space);
                case DKey.Enter: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
                case DKey.Backspace: return Input.GetKeyDown(KeyCode.Backspace);
                case DKey.Escape: return Input.GetKeyDown(KeyCode.Escape);
                case DKey.F1: return Input.GetKeyDown(KeyCode.F1);
                case DKey.F2: return Input.GetKeyDown(KeyCode.F2);
                case DKey.Tab: return Input.GetKeyDown(KeyCode.Tab);
                case DKey.P: return Input.GetKeyDown(KeyCode.P);
                case DKey.LeftArrow: return Input.GetKeyDown(KeyCode.LeftArrow);
                case DKey.RightArrow: return Input.GetKeyDown(KeyCode.RightArrow);
                case DKey.UpArrow: return Input.GetKeyDown(KeyCode.UpArrow);
                case DKey.DownArrow: return Input.GetKeyDown(KeyCode.DownArrow);
            }
            return false;
#endif
        }

        /// <summary>Printable characters typed this frame (letters, digits, a few symbols).</summary>
        public static string TypedThisFrame
        {
            get
            {
                if (typedFrame == Time.frameCount) return typed.ToString();
                typedFrame = Time.frameCount;
                typed.Clear();
#if ENABLE_INPUT_SYSTEM
                if (!hooked && Keyboard.current != null)
                {
                    Keyboard.current.onTextInput += c => pending.Append(c);
                    hooked = true;
                }
                typed.Append(pending);
                pending.Clear();
#else
                typed.Append(Input.inputString);
#endif
                for (int i = typed.Length - 1; i >= 0; i--)
                {
                    char c = typed[i];
                    if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' || c == '@' || c == '+')) typed.Remove(i, 1);
                }
                return typed.ToString();
            }
        }

        /// <summary>Call once per frame early so typed text isn't lost between consumers.</summary>
        public static void Poll() { _ = TypedThisFrame; }
    }
}
