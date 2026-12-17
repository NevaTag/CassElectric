using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CassPrototype
{
    // Self-contained single-line text field driven straight off the Input System
    // Keyboard device. Used for room names and chat messages so typing works with
    // Input System only (no legacy input, no IMGUI event queue).
    // Click the field (Button) to focus. While focused, gameplay input is blocked
    // through CassNetworkUI.BlocksGameplay.
    public class CassTextField : MonoBehaviour
    {
        public Text textLabel;
        public Image caret;
        public string placeholder = "TYPE HERE";
        public int maxLength = 32;
        public bool uppercaseOnly = false;
        public bool submitOnEnter = true;
        public System.Action<string> onSubmit;

        public bool Focused { get; private set; }
        public string Text { get { return text; } }
        public static bool AnyFocused { get { return active != null && active.Focused; } }

        static CassTextField active;

        static readonly Key[] LetterKeys =
        {
            Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J, Key.K, Key.L, Key.M,
            Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T, Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z
        };
        static readonly char[] LowerChars =
        {
            'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm',
            'n', 'o', 'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z'
        };

        readonly bool[] letterHeld = new bool[26];
        readonly bool[] digitHeld = new bool[10];
        bool spaceHeld;
        bool backspaceHeld;
        bool enterHeld;
        bool numEnterHeld;
        bool minusHeld;
        bool periodHeld;
        bool commaHeld;
        bool slashHeld;

        string text = "";
        bool dirty = true;
        float blink;

        // The scene ships with a Button on the field root, but its onClick listeners
        // are runtime-only and never serialized. Wire focus here so a click actually
        // focuses the field in a built player (ROOM / CHAT were dead in WebGL).
        void Awake()
        {
            Button btn = GetComponent<Button>();
            if (btn == null) btn = gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            Image bg = GetComponent<Image>();
            if (bg != null) btn.targetGraphic = bg;
            btn.onClick.RemoveListener(FocusFromClick);
            btn.onClick.AddListener(FocusFromClick);
        }

        void FocusFromClick()
        {
            SetFocus(true);
        }

        void OnEnable()
        {
            dirty = true;
            Refresh();
        }

        void OnDisable()
        {
            if (Focused) SetFocus(false);
        }

        public void SetFocus(bool focus)
        {
            if (focus == Focused) return;
            if (focus)
            {
                if (active != null && active != this) active.SetFocus(false);
                active = this;
            }
            else if (active == this)
            {
                active = null;
            }

            Focused = focus;
            blink = 0f;
            ResetHeld();
            dirty = true;
            Refresh();
        }

        public static void ClearFocus()
        {
            if (active != null) active.SetFocus(false);
        }

        public void SetText(string value)
        {
            text = value ?? "";
            if (text.Length > maxLength) text = text.Substring(0, maxLength);
            dirty = true;
            Refresh();
        }

        public void Clear()
        {
            SetText("");
        }

        public void Submit()
        {
            if (onSubmit != null) onSubmit(text);
        }

        void Update()
        {
            if (dirty) Refresh();
            if (!Focused) return;

            blink += Time.unscaledDeltaTime;
            if (caret != null)
                caret.enabled = Mathf.Repeat(blink, 0.9f) < 0.55f;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

            for (int i = 0; i < LetterKeys.Length; i++)
            {
                bool held = kb[LetterKeys[i]].isPressed;
                if (held && !letterHeld[i])
                {
                    char c = LowerChars[i];
                    if (uppercaseOnly || shift) c = char.ToUpperInvariant(c);
                    TypeChar(c);
                }
                letterHeld[i] = held;
            }

            for (int i = 0; i < 10; i++)
            {
                Key key = i == 9 ? Key.Digit0 : (Key)((int)Key.Digit1 + i);
                bool held = kb[key].isPressed;
                if (held && !digitHeld[i])
                    TypeChar((char)('0' + ((i + 1) % 10)));
                digitHeld[i] = held;
            }

            if (Edge(kb.spaceKey.isPressed, ref spaceHeld)) TypeChar(' ');
            if (Edge(kb.minusKey.isPressed, ref minusHeld)) TypeChar(shift && !uppercaseOnly ? '_' : (shift ? '_' : '-'));
            if (Edge(kb.periodKey.isPressed, ref periodHeld)) TypeChar('.');
            if (Edge(kb.commaKey.isPressed, ref commaHeld)) TypeChar(',');
            if (Edge(kb.slashKey.isPressed, ref slashHeld)) TypeChar(shift ? '?' : '/');

            if (Edge(kb.backspaceKey.isPressed, ref backspaceHeld)) Backspace();

            bool enterDown = Edge(kb.enterKey.isPressed, ref enterHeld);
            bool numEnterDown = Edge(kb.numpadEnterKey.isPressed, ref numEnterHeld);
            if ((enterDown || numEnterDown) && submitOnEnter)
            {
                Submit();
                blink = 0f;
            }
        }

        static bool Edge(bool now, ref bool was)
        {
            bool fired = now && !was;
            was = now;
            return fired;
        }

        void TypeChar(char c)
        {
            if (text.Length >= Mathf.Max(1, maxLength)) return;
            if (uppercaseOnly) c = char.ToUpperInvariant(c);
            text += c;
            dirty = true;
        }

        void Backspace()
        {
            if (text.Length == 0) return;
            text = text.Substring(0, text.Length - 1);
            dirty = true;
        }

        void ResetHeld()
        {
            for (int i = 0; i < letterHeld.Length; i++) letterHeld[i] = false;
            for (int i = 0; i < digitHeld.Length; i++) digitHeld[i] = false;
            spaceHeld = false;
            backspaceHeld = false;
            enterHeld = false;
            numEnterHeld = false;
            minusHeld = false;
            periodHeld = false;
            commaHeld = false;
            slashHeld = false;
        }

        void Refresh()
        {
            dirty = false;
            if (textLabel != null)
            {
                if (string.IsNullOrEmpty(text))
                {
                    textLabel.text = placeholder;
                    textLabel.color = new Color(1f, 1f, 1f, 0.32f);
                }
                else
                {
                    textLabel.text = text;
                    textLabel.color = Color.white;
                }
            }

            if (caret != null)
            {
                caret.enabled = Focused;
                if (Focused)
                {
                    RectTransform box = (RectTransform)transform;
                    float maxX = Mathf.Max(0f, box.rect.width - 30f);
                    float width = 0f;
                    if (!string.IsNullOrEmpty(text) && textLabel != null)
                        width = Mathf.Min(textLabel.preferredWidth, maxX);
                    Vector2 p = caret.rectTransform.anchoredPosition;
                    p.x = 14f + width;
                    caret.rectTransform.anchoredPosition = p;
                }
            }
        }
    }
}
