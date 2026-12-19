using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace CassPrototype.EditorTools
{
    // Builds every canvas: game HUD (speedometer + cash/level/XP + controls hint),
    // ESC pause menu with SETTINGS / CONTROLS / QUIT tabs (theme, drive, camera
    // FOV + stretch res, volumes), and the loading screen.
    // All texts use the Gorilla Tag font. Everything is real scene objects so it can
    // be edited by hand in the Scene view.
    public static class CassUIBuilder
    {
        public static readonly Color Orange = new Color(1f, 0.48f, 0.08f, 1f);
        public static readonly Color PanelBg = new Color(0.06f, 0.06f, 0.09f, 0.97f);
        public static readonly Color ButtonGray = new Color(0.20f, 0.20f, 0.26f, 1f);
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.74f);

        struct SocialHudRefs
        {
            public Button roomButton;
            public Button chatButton;
            public Button voiceButton;
            public Button customiseButton;
            public Button hideGuiButton;
        }

        // ---------- helpers ----------

        public static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float left, float top, float right, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image NewImage(string name, Transform parent, Color color)
        {
            RectTransform rt = NewRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text NewText(string name, Transform parent, string content, int size, Color color, TextAnchor align, Font font)
        {
            RectTransform rt = NewRect(name, parent);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeButton(string name, Transform parent, string label, Font font, int fontSize,
            Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, out Text labelText, bool tintTransition)
        {
            RectTransform rt = NewRect(name, parent);
            Place(rt, anchor, pivot, pos, size);

            Image img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = true;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            if (tintTransition)
            {
                btn.transition = Selectable.Transition.ColorTint;
                ColorBlock cb = btn.colors;
                cb.normalColor = ButtonGray;
                cb.highlightedColor = new Color(0.32f, 0.32f, 0.40f, 1f);
                cb.pressedColor = new Color(0.14f, 0.14f, 0.18f, 1f);
                cb.selectedColor = ButtonGray;
                cb.disabledColor = new Color(0.12f, 0.12f, 0.14f, 0.6f);
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                btn.colors = cb;
            }
            else
            {
                btn.transition = Selectable.Transition.None;
                img.color = ButtonGray;
            }

            labelText = NewText(name + "_LABEL", rt, label, fontSize, Color.white, TextAnchor.MiddleCenter, font);
            Stretch(labelText.rectTransform, 6f, 4f, 6f, 4f);
            return btn;
        }

        static Canvas MakeCanvas(string name, int order, Transform parent = null)
        {
            GameObject go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static void BuildEventSystem()
        {
            GameObject es = new GameObject("EVENT_SYSTEM");
            es.AddComponent<EventSystem>();
            InputSystemUIInputModule module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        // A labelled slider row: caption left, value right, slider below.
        static Slider MakeSettingSlider(string name, string labelText, Transform parent, float x, float rowTop, float width,
            float min, float max, bool wholeNumbers, float value, Font font, out Text label, out Text valueText)
        {
            label = NewText(name + "_LABEL", parent, labelText, 22, Color.white, TextAnchor.MiddleLeft, font);
            Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, rowTop), new Vector2(width - 150f, 26f));

            valueText = NewText(name + "_VALUE", parent, "", 22, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(valueText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + width - 150f, rowTop), new Vector2(150f, 26f));

            RectTransform rt = NewRect(name, parent);
            Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, rowTop - 30f), new Vector2(width, 26f));
            Slider slider = rt.gameObject.AddComponent<Slider>();

            Image bg = NewImage("BACKGROUND", rt, new Color(0.16f, 0.16f, 0.20f, 1f));
            bg.rectTransform.anchorMin = new Vector2(0f, 0.38f);
            bg.rectTransform.anchorMax = new Vector2(1f, 0.62f);
            bg.rectTransform.offsetMin = Vector2.zero;
            bg.rectTransform.offsetMax = Vector2.zero;

            RectTransform handleArea = NewRect("HANDLE_SLIDE_AREA", rt);
            Stretch(handleArea, 0f, 0f, 0f, 0f);

            Image handleImg = NewImage("HANDLE", handleArea, Orange);
            handleImg.rectTransform.sizeDelta = new Vector2(22f, 30f);
            handleImg.raycastTarget = true;

            slider.handleRect = handleImg.rectTransform;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            slider.value = value;
            return slider;
        }

        // Dark single-line text field used by the ROOM and CHAT panels.
        static CassTextField MakeTextField(string name, Transform parent, string placeholderText, int maxLength,
            bool uppercaseOnly, Font font, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, out Image bgImage)
        {
            RectTransform rt = NewRect(name, parent);
            Place(rt, anchor, pivot, pos, size);

            bgImage = rt.gameObject.AddComponent<Image>();
            bgImage.color = new Color(0.13f, 0.13f, 0.17f, 1f);
            bgImage.raycastTarget = true;
            rt.gameObject.AddComponent<RectMask2D>();

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImage;
            btn.transition = Selectable.Transition.None;

            Text label = NewText("TEXT", rt, placeholderText, 24, new Color(1f, 1f, 1f, 0.32f), TextAnchor.MiddleLeft, font);
            label.supportRichText = false;
            Stretch(label.rectTransform, 14f, 6f, 14f, 6f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Truncate;

            Image caret = NewImage("CARET", rt, Orange);
            Place(caret.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(3f, 30f));

            CassTextField field = rt.gameObject.AddComponent<CassTextField>();
            field.textLabel = label;
            field.caret = caret;
            field.placeholder = placeholderText;
            field.maxLength = maxLength;
            field.uppercaseOnly = uppercaseOnly;
            field.submitOnEnter = true;
            btn.onClick.AddListener(() => field.SetFocus(true));
            return field;
        }

        // ROOM button -> ROOM panel (custom name + random 4-letter code + player list + leave),
        // CHAT button -> CHAT panel (log + text field + send), VOICE button -> mute toggle,
        // CUSTOMISE button -> paint + albedo/metallic finish panel for every scooter part.
        static SocialHudRefs BuildSocialUI(Canvas canvas, Font font, ScooterController scooter)
        {
            Transform root = canvas.transform;
            Text label;

            // ----- HUD BUTTONS (top-right) -----
            RectTransform bar = NewRect("SOCIAL_BAR", root);
            Place(bar, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(906f, 54f));

            Button roomBtn = MakeButton("BTN_ROOM", bar, "ROOM", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(162f, 54f), out label, true);
            Button chatBtn = MakeButton("BTN_CHAT", bar, "CHAT", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(170f, 0f), new Vector2(162f, 54f), out label, true);
            Button voiceBtn = MakeButton("BTN_VOICE", bar, "VOICE: ON", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(340f, 0f), new Vector2(180f, 54f), out Text voiceLabel, true);
            Button customiseBtn = MakeButton("BTN_CUSTOMISE", bar, "CUSTOMISE", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(528f, 0f), new Vector2(200f, 54f), out label, true);
            Button hideGuiBtn = MakeButton("BTN_HIDE_GUI", bar, "HIDE GUI", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(736f, 0f), new Vector2(170f, 54f), out label, true);

            // ----- ROOM PANEL -----
            RectTransform room = NewRect("ROOM_PANEL", root);
            Stretch(room, 0f, 0f, 0f, 0f);

            Image roomDim = NewImage("DIM", room, Dim);
            Stretch(roomDim.rectTransform, 0f, 0f, 0f, 0f);
            roomDim.raycastTarget = true;

            Image roomBox = NewImage("PANEL", room, PanelBg);
            Place(roomBox.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 700f));
            roomBox.raycastTarget = true;

            Text roomTitle = NewText("TITLE", roomBox.transform, "ROOM", 56, Color.white, TextAnchor.MiddleCenter, font);
            Place(roomTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(420f, 70f));

            Button roomClose = MakeButton("ROOM_CLOSE", roomBox.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            Text nameLabel = NewText("ROOM_NAME_LABEL", roomBox.transform, "ROOM NAME", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(nameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -110f), new Vector2(400f, 26f));

            Image roomFieldBg;
            CassTextField roomField = MakeTextField("ROOM_INPUT", roomBox.transform, "TYPE A ROOM NAME", CassNetwork.MaxRoomNameLength, true, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -140f), new Vector2(580f, 62f), out roomFieldBg);

            Button customBtn = MakeButton("BTN_CUSTOM_ROOM", roomBox.transform, "CUSTOM ROOM", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(640f, -140f), new Vector2(296f, 62f), out label, true);

            Button randomBtn = MakeButton("BTN_RANDOM_ROOM", roomBox.transform, "RANDOM ROOM (4 LETTERS)", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -216f), new Vector2(580f, 62f), out label, true);

            Button leaveBtn = MakeButton("BTN_LEAVE_ROOM", roomBox.transform, "LEAVE ROOM", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(640f, -216f), new Vector2(296f, 62f), out label, true);
            leaveBtn.interactable = false;

            Text roomStatus = NewText("ROOM_STATUS", roomBox.transform, "OFFLINE", 22, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.UpperLeft, font);
            Place(roomStatus.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -294f), new Vector2(892f, 64f));
            roomStatus.lineSpacing = 1.1f;

            Text roomCode = NewText("ROOM_CODE", roomBox.transform, "ROOM CODE: —", 42, Color.white, TextAnchor.MiddleLeft, font);
            Place(roomCode.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -360f), new Vector2(892f, 54f));

            Text playersLabel = NewText("PLAYERS_LABEL", roomBox.transform, "PLAYERS", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(playersLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -424f), new Vector2(400f, 26f));

            Text playersText = NewText("ROOM_PLAYERS", roomBox.transform, "NOT IN A ROOM", 24, Color.white, TextAnchor.UpperLeft, font);
            Place(playersText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -456f), new Vector2(892f, 150f));
            playersText.lineSpacing = 1.15f;

            Text roomHint = NewText("ROOM_HINT", roomBox.transform, "CUSTOM ROOM JOINS OR CREATES THE EXACT NAME - SHARE THE CODE SO OTHERS CAN JOIN", 16,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(roomHint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(44f, 16f), new Vector2(892f, 24f));

            // ----- CHAT PANEL -----
            RectTransform chat = NewRect("CHAT_PANEL", root);
            Stretch(chat, 0f, 0f, 0f, 0f);

            Image chatDim = NewImage("DIM", chat, Dim);
            Stretch(chatDim.rectTransform, 0f, 0f, 0f, 0f);
            chatDim.raycastTarget = true;

            Image chatBox = NewImage("PANEL", chat, PanelBg);
            Place(chatBox.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 660f));
            chatBox.raycastTarget = true;

            Text chatTitle = NewText("TITLE", chatBox.transform, "CHAT", 56, Color.white, TextAnchor.MiddleCenter, font);
            Place(chatTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(420f, 70f));

            Button chatClose = MakeButton("CHAT_CLOSE", chatBox.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            Image logBg = NewImage("CHAT_LOG_BG", chatBox.transform, new Color(0.09f, 0.09f, 0.12f, 1f));
            Place(logBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -104f), new Vector2(892f, 392f));
            logBg.raycastTarget = true;
            logBg.gameObject.AddComponent<RectMask2D>();

            Text chatLog = NewText("CHAT_LOG", logBg.transform, "", 21, Color.white, TextAnchor.UpperLeft, font);
            Stretch(chatLog.rectTransform, 14f, 10f, 14f, 10f);
            chatLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            chatLog.verticalOverflow = VerticalWrapMode.Truncate;
            chatLog.lineSpacing = 1.12f;

            Image chatFieldBg;
            CassTextField chatField = MakeTextField("CHAT_INPUT", chatBox.transform, "TYPE A MESSAGE...", CassNetwork.MaxChatLength, false, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -514f), new Vector2(716f, 62f), out chatFieldBg);
            chatField.textLabel.fontSize = 22;

            Button chatSend = MakeButton("BTN_CHAT_SEND", chatBox.transform, "SEND", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(776f, -514f), new Vector2(160f, 62f), out label, true);

            Text chatHint = NewText("CHAT_HINT", chatBox.transform, "CLICK THE BOX TO TYPE - ENTER TO SEND - ESC TO CLOSE", 16,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(chatHint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(44f, 16f), new Vector2(892f, 24f));

            // ----- CUSTOMISE PANEL -----
            RectTransform customise = NewRect("CUSTOMISE_PANEL", root);
            Stretch(customise, 0f, 0f, 0f, 0f);

            Image customiseDim = NewImage("DIM", customise, Dim);
            Stretch(customiseDim.rectTransform, 0f, 0f, 0f, 0f);
            customiseDim.raycastTarget = true;

            Image customiseBox = NewImage("PANEL", customise, PanelBg);
            Place(customiseBox.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 840f));
            customiseBox.raycastTarget = true;

            Text customiseTitle = NewText("TITLE", customiseBox.transform, "CUSTOMISE", 56, Color.white, TextAnchor.MiddleCenter, font);
            Place(customiseTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(520f, 70f));

            Button customiseClose = MakeButton("CUSTOMISE_CLOSE", customiseBox.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            Text customiseHint = NewText("CUSTOMISE_HINT", customiseBox.transform,
                "PICK A PART OR ALL PARTS - RECOLOUR + CHOOSE ALBEDO OR METALLIC FINISH - CHANGES SAVE AUTOMATICALLY", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(customiseHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -94f), new Vector2(1160f, 24f));

            Text partsHeader = NewText("PARTS_HEADER", customiseBox.transform, "SCOOTER PART", 17,
                new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleLeft, font);
            Place(partsHeader.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -114f), new Vector2(360f, 22f));

            int partButtonCount = ScooterCustomise.PartIds.Length + 1;
            Button[] partButtons = new Button[partButtonCount];
            Text[] partButtonLabels = new Text[partButtonCount];
            for (int i = 0; i < partButtonCount; i++)
            {
                string partId = i == 0 ? "all" : ScooterCustomise.PartIds[i - 1];
                string partName = i == 0 ? "ALL PARTS" : ScooterCustomise.PartNames[i - 1];
                Text partLabel;
                partButtons[i] = MakeButton("BTN_PART_" + partId.ToUpperInvariant(), customiseBox.transform, partName, font, 19,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -138f - i * 43f), new Vector2(360f, 37f),
                    out partLabel, true);
                partButtonLabels[i] = partLabel;
            }

            Text selectedPart = NewText("SELECTED_PART", customiseBox.transform, "EDITING: ALL PARTS", 30, Color.white,
                TextAnchor.MiddleLeft, font);
            Place(selectedPart.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450f, -126f), new Vector2(740f, 42f));

            Text redLabel, redValue, greenLabel, greenValue, blueLabel, blueValue;
            Slider redSlider = MakeSettingSlider("CUSTOM_RED", "RED", customiseBox.transform, 450f, -200f, 460f,
                0f, 255f, true, 255f, font, out redLabel, out redValue);
            Slider greenSlider = MakeSettingSlider("CUSTOM_GREEN", "GREEN", customiseBox.transform, 450f, -285f, 460f,
                0f, 255f, true, 255f, font, out greenLabel, out greenValue);
            Slider blueSlider = MakeSettingSlider("CUSTOM_BLUE", "BLUE", customiseBox.transform, 450f, -370f, 460f,
                0f, 255f, true, 255f, font, out blueLabel, out blueValue);

            Text previewLabel = NewText("PREVIEW_LABEL", customiseBox.transform, "COLOUR PREVIEW", 18,
                new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(previewLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(950f, -200f), new Vector2(250f, 26f));

            Image previewBorder = NewImage("PREVIEW_BORDER", customiseBox.transform, new Color(0.16f, 0.16f, 0.20f, 1f));
            Place(previewBorder.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(950f, -232f), new Vector2(250f, 130f));
            Image colorPreview = NewImage("COLOR_PREVIEW", previewBorder.transform, Color.white);
            Stretch(colorPreview.rectTransform, 4f, 4f, 4f, 4f);

            Text colorHex = NewText("COLOR_HEX", customiseBox.transform, "#FFFFFF", 30, Color.white, TextAnchor.MiddleLeft, font);
            Place(colorHex.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(950f, -372f), new Vector2(250f, 40f));

            Text finishButtonLabel;
            Button finishBtn = MakeButton("BTN_CUSTOMISE_FINISH", customiseBox.transform, "FINISH: ALBEDO", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450f, -470f), new Vector2(360f, 64f), out finishButtonLabel, true);

            Text finishHint = NewText("FINISH_HINT", customiseBox.transform,
                "ALBEDO - DEFAULT PAINTED LOOK\nMETALLIC - REFLECTIVE METAL FINISH", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(finishHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(830f, -470f), new Vector2(370f, 64f));
            finishHint.lineSpacing = 1.15f;

            Text resetLabel;
            Button resetBtn = MakeButton("BTN_CUSTOMISE_RESET", customiseBox.transform, "RESET ALL", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450f, -560f), new Vector2(360f, 56f), out resetLabel, true);

            Text customiseStatus = NewText("CUSTOMISE_STATUS", customiseBox.transform, "", 16,
                new Color(1f, 1f, 1f, 0.6f), TextAnchor.UpperLeft, font);
            Place(customiseStatus.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450f, -640f), new Vector2(740f, 120f));
            customiseStatus.lineSpacing = 1.15f;

            ScooterCustomise customiseUi = canvas.gameObject.AddComponent<ScooterCustomise>();
            customiseUi.scooterRoot = scooter != null ? scooter.transform : null;
            customiseUi.panel = customise.gameObject;
            customiseUi.customiseButton = customiseBtn;
            customiseUi.closeButton = customiseClose;
            customiseUi.finishButton = finishBtn;
            customiseUi.finishButtonLabel = finishButtonLabel;
            customiseUi.resetButton = resetBtn;
            customiseUi.resetButtonLabel = resetLabel;
            customiseUi.redSlider = redSlider;
            customiseUi.greenSlider = greenSlider;
            customiseUi.blueSlider = blueSlider;
            customiseUi.redValueText = redValue;
            customiseUi.greenValueText = greenValue;
            customiseUi.blueValueText = blueValue;
            customiseUi.colorPreview = colorPreview;
            customiseUi.colorHexText = colorHex;
            customiseUi.statusText = customiseStatus;
            customiseUi.selectedPartText = selectedPart;
            customiseUi.partButtons = partButtons;
            customiseUi.partButtonLabels = partButtonLabels;

            CassNetworkUI ui = canvas.gameObject.AddComponent<CassNetworkUI>();
            ui.roomButton = roomBtn;
            ui.chatButton = chatBtn;
            ui.voiceButton = voiceBtn;
            ui.voiceButtonLabel = voiceLabel;
            ui.roomPanel = room.gameObject;
            ui.roomField = roomField;
            ui.customRoomButton = customBtn;
            ui.randomRoomButton = randomBtn;
            ui.leaveRoomButton = leaveBtn;
            ui.roomCloseButton = roomClose;
            ui.roomStatusText = roomStatus;
            ui.roomCodeText = roomCode;
            ui.roomPlayersText = playersText;
            ui.chatPanel = chat.gameObject;
            ui.chatLogText = chatLog;
            ui.chatField = chatField;
            ui.chatSendButton = chatSend;
            ui.chatCloseButton = chatClose;

            room.gameObject.SetActive(false);
            chat.gameObject.SetActive(false);
            customise.gameObject.SetActive(false);

            SocialHudRefs refs = new SocialHudRefs();
            refs.roomButton = roomBtn;
            refs.chatButton = chatBtn;
            refs.voiceButton = voiceBtn;
            refs.customiseButton = customiseBtn;
            refs.hideGuiButton = hideGuiBtn;
            return refs;
        }

        static RectTransform BuildGuiCustomisePanel(Transform root, Font font,
            List<HudCustomiser.HudRow> rows, out Button closeButton, out Button doneButton,
            out Button hideAllButton, out Text hideAllLabel, out Button resetAllButton, out Text statusText)
        {
            RectTransform panel = NewRect("GUI_CUSTOMISE_PANEL", root);
            Stretch(panel, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", panel, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image box = NewImage("PANEL", panel, PanelBg);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 840f));
            box.raycastTarget = true;

            Image accent = NewImage("ACCENT", box.transform, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1100f, 6f));

            Text title = NewText("TITLE", box.transform, "CUSTOMISE GUI", 52, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(620f, 70f));

            closeButton = MakeButton("GUI_CUSTOMISE_CLOSE", box.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out Text label, true);

            Text hint = NewText("GUI_CUSTOMISE_HINT", box.transform,
                "HIDE, RESIZE AND MOVE EACH HUD BUTTON - CHANGES SAVE AUTOMATICALLY - F1 TOGGLES ALL GUI", 15,
                new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft, font);
            Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -94f), new Vector2(980f, 24f));

            string[] headers = { "HUD BUTTON", "HIDE / SHOW", "SIZE", "X OFFSET", "Y OFFSET", "RESET" };
            float[] headX = { 44f, 240f, 360f, 540f, 728f, 920f };
            float[] headW = { 190f, 104f, 164f, 172f, 172f, 120f };
            for (int h = 0; h < headers.Length; h++)
            {
                Text col = NewText("GUI_COL_" + h, box.transform, headers[h], 13, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter, font);
                Place(col.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(headX[h], -120f), new Vector2(headW[h], 20f));
            }

            string[] ids =
            {
                HudCustomiser.IdRoom, HudCustomiser.IdChat, HudCustomiser.IdVoice, HudCustomiser.IdCustomise, HudCustomiser.IdHideGui,
                HudCustomiser.IdStore, HudCustomiser.IdCosmetics, HudCustomiser.IdQuests, HudCustomiser.IdStats, HudCustomiser.IdSpeedo,
                HudCustomiser.IdMinimap, HudCustomiser.IdHint
            };
            string[] names =
            {
                "ROOM BUTTON", "CHAT BUTTON", "VOICE BUTTON", "CUSTOMISE BUTTON", "HIDE GUI BUTTON",
                "STORE BUTTON", "COSMETICS BUTTON", "QUESTS BUTTON", "STATS / CASH", "SPEEDOMETER",
                "MINIMAP", "CONTROLS HINT"
            };

            for (int i = 0; i < ids.Length; i++)
            {
                RectTransform row = NewRect("GUI_ROW_" + ids[i], box.transform);
                Place(row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -138f - i * 46f), new Vector2(1100f, 42f));

                Text nameText = NewText("NAME", row, names[i], 19, Color.white, TextAnchor.MiddleLeft, font);
                Place(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -1f), new Vector2(190f, 42f));

                Text visLabel;
                Button visBtn = MakeButton("BTN_VISIBLE", row, "HIDE", font, 16,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(240f, 0f), new Vector2(104f, 42f), out visLabel, true);

                Button sizeMinus = MakeButton("BTN_SIZE_MINUS", row, "-", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360f, 0f), new Vector2(40f, 42f), out label, true);
                Text sizeValue = NewText("SIZE_VALUE", row, "100%", 17, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleCenter, font);
                Place(sizeValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(404f, 0f), new Vector2(76f, 42f));
                Button sizePlus = MakeButton("BTN_SIZE_PLUS", row, "+", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(484f, 0f), new Vector2(40f, 42f), out label, true);

                Button xMinus = MakeButton("BTN_X_MINUS", row, "-", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(540f, 0f), new Vector2(40f, 42f), out label, true);
                Text xValue = NewText("X_VALUE", row, "+0", 17, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleCenter, font);
                Place(xValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(584f, 0f), new Vector2(84f, 42f));
                Button xPlus = MakeButton("BTN_X_PLUS", row, "+", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(672f, 0f), new Vector2(40f, 42f), out label, true);

                Button yMinus = MakeButton("BTN_Y_MINUS", row, "-", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(728f, 0f), new Vector2(40f, 42f), out label, true);
                Text yValue = NewText("Y_VALUE", row, "+0", 17, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleCenter, font);
                Place(yValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(772f, 0f), new Vector2(84f, 42f));
                Button yPlus = MakeButton("BTN_Y_PLUS", row, "+", font, 22,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(860f, 0f), new Vector2(40f, 42f), out label, true);

                Button resetBtn = MakeButton("BTN_RESET", row, "RESET", font, 16,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(920f, 0f), new Vector2(120f, 42f), out label, true);

                HudCustomiser.HudRow rowRefs = new HudCustomiser.HudRow();
                rowRefs.id = ids[i];
                rowRefs.visibleButton = visBtn;
                rowRefs.visibleLabel = visLabel;
                rowRefs.sizeMinusButton = sizeMinus;
                rowRefs.sizePlusButton = sizePlus;
                rowRefs.sizeValueText = sizeValue;
                rowRefs.xMinusButton = xMinus;
                rowRefs.xPlusButton = xPlus;
                rowRefs.xValueText = xValue;
                rowRefs.yMinusButton = yMinus;
                rowRefs.yPlusButton = yPlus;
                rowRefs.yValueText = yValue;
                rowRefs.resetButton = resetBtn;
                rows.Add(rowRefs);
            }

            statusText = NewText("GUI_CUSTOMISE_STATUS", box.transform, "HIDE, RESIZE AND MOVE EACH HUD BUTTON - CHANGES SAVE AUTOMATICALLY - F1 TOGGLES ALL GUI",
                14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(statusText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -700f), new Vector2(400f, 46f));
            statusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            statusText.lineSpacing = 1.1f;

            hideAllButton = MakeButton("BTN_GUI_HIDE_ALL", box.transform, "HIDE ALL GUI", font, 18,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(452f, -704f), new Vector2(196f, 46f), out hideAllLabel, true);
            resetAllButton = MakeButton("BTN_GUI_RESET_ALL", box.transform, "RESET ALL", font, 18,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(658f, -704f), new Vector2(170f, 46f), out label, true);
            doneButton = MakeButton("BTN_GUI_DONE", box.transform, "DONE", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(838f, -704f), new Vector2(218f, 46f), out label, true);
            return panel;
        }

        // ---------- game HUD + pause menu ----------

        public static PauseMenu BuildGameCanvas(Font font, ScooterController scooter, CashLevelSystem economy = null, Transform parent = null)
        {
            Canvas canvas = MakeCanvas("HUD_CANVAS", 10, parent);
            Transform root = canvas.transform;

            // ----- CASH / MULTIPLIER / LEVEL / XP (top-left) -----
            RectTransform stats = NewRect("STATS_PANEL", root);
            Place(stats, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(480f, 176f));

            Image statsBg = NewImage("BG", stats, new Color(0.03f, 0.03f, 0.05f, 0.72f));
            Stretch(statsBg.rectTransform, 0f, 0f, 0f, 0f);

            Image statsAccent = NewImage("ACCENT", stats, Orange);
            Place(statsAccent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(6f, 176f));

            Text cashLabel = NewText("CASH_LABEL", stats, "CASH", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(cashLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -12f), new Vector2(220f, 24f));

            Text cashValue = NewText("CASH_VALUE", stats, "$0", 44, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            Place(cashValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -32f), new Vector2(260f, 52f));

            Text levelLabel = NewText("LEVEL_LABEL", stats, "LEVEL", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(levelLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -96f), new Vector2(92f, 24f));

            Text levelValue = NewText("LEVEL_VALUE", stats, "1", 34, Color.white, TextAnchor.MiddleLeft, font);
            Place(levelValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(104f, -90f), new Vector2(160f, 40f));

            Text multLabel = NewText("MULT_LABEL", stats, "MULTIPLIER", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(multLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -12f), new Vector2(176f, 24f));

            Text multValue = NewText("MULT_VALUE", stats, "x1.0", 36, new Color(1f, 0.92f, 0.55f, 1f), TextAnchor.MiddleLeft, font);
            Place(multValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -32f), new Vector2(176f, 46f));

            Image multBarBg = NewImage("MULT_BAR_BG", stats, new Color(0.15f, 0.15f, 0.19f, 1f));
            Place(multBarBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -86f), new Vector2(164f, 14f));

            Image multBarFill = NewImage("MULT_BAR_FILL", multBarBg.transform, Orange);
            Stretch(multBarFill.rectTransform, 2f, 2f, 2f, 2f);
            multBarFill.type = Image.Type.Filled;
            multBarFill.fillMethod = Image.FillMethod.Horizontal;
            multBarFill.fillAmount = 0f;

            Text multHint = NewText("MULT_HINT", stats, "WHEELIE + TRICKS CHARGE IT", 13, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft, font);
            Place(multHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -105f), new Vector2(176f, 20f));

            Image xpBarBg = NewImage("XP_BAR_BG", stats, new Color(0.15f, 0.15f, 0.19f, 1f));
            Place(xpBarBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -138f), new Vector2(436f, 18f));

            Image xpBarFill = NewImage("XP_BAR_FILL", xpBarBg.transform, new Color(0.35f, 0.9f, 0.45f, 1f));
            Stretch(xpBarFill.rectTransform, 2f, 2f, 2f, 2f);
            xpBarFill.type = Image.Type.Filled;
            xpBarFill.fillMethod = Image.FillMethod.Horizontal;
            xpBarFill.fillAmount = 0f;

            Text xpText = NewText("XP_TEXT", stats, "XP  0 / 100", 15, Color.white, TextAnchor.MiddleCenter, font);
            Place(xpText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -137f), new Vector2(436f, 20f));

            // ----- CENTRE POPUP (BIG TRICKS / LEVEL UP / LOOPED OUT) -----
            Text popupText = NewText("POPUP_TEXT", root, "", 46, new Color(1f, 1f, 1f, 0f), TextAnchor.MiddleCenter, font);
            Place(popupText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1100f, 80f));
            Shadow popupShadow = popupText.gameObject.AddComponent<Shadow>();
            popupShadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            popupShadow.effectDistance = new Vector2(3f, -3f);

            HUDStatsUI statsUi = canvas.gameObject.AddComponent<HUDStatsUI>();
            statsUi.economy = economy;
            statsUi.cashText = cashValue;
            statsUi.multiplierText = multValue;
            statsUi.levelText = levelValue;
            statsUi.xpText = xpText;
            statsUi.multiplierBar = multBarFill;
            statsUi.xpBar = xpBarFill;
            statsUi.popupText = popupText;

            // ----- SPEEDOMETER (own child object, drag it anywhere) -----
            RectTransform speedo = NewRect("SPEEDOMETER", root);
            Place(speedo, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 36f), new Vector2(380f, 186f));
            speedo.gameObject.AddComponent<SpeedometerUI>();

            Image bg = NewImage("BG", speedo, new Color(0.03f, 0.03f, 0.05f, 0.72f));
            Stretch(bg.rectTransform, 0f, 0f, 0f, 0f);

            Image accent = NewImage("ACCENT", speedo, Orange);
            Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(6f, 186f));

            Text maxText = NewText("MAX_SPEED", speedo, "MAX 70 KM/H", 18, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            Place(maxText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -14f), new Vector2(280f, 26f));

            Text valueText = NewText("SPEED_VALUE", speedo, "0", 96, Color.white, TextAnchor.MiddleRight, font);
            Place(valueText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -34f), new Vector2(280f, 104f));

            Text unitText = NewText("SPEED_UNIT", speedo, "KM/H", 22, new Color(1f, 1f, 1f, 0.8f), TextAnchor.MiddleRight, font);
            Place(unitText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(160f, 26f));

            Image bar = NewImage("SPEED_BAR", speedo, Orange);
            Place(bar.rectTransform, new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(-28f, 12f));
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(1f, 0f);
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;
            bar.fillAmount = 0f;

            SpeedometerUI speedoUi = speedo.GetComponent<SpeedometerUI>();
            speedoUi.scooter = scooter;
            speedoUi.speedValueText = valueText;
            speedoUi.speedUnitText = unitText;
            speedoUi.maxSpeedText = maxText;
            speedoUi.speedBar = bar;

            // ----- CONTROLS HINT -----
            Text hint = NewText("CONTROLS_HINT", root,
                "E - MOUNT   W A S D - RIDE / STEER   SHIFT + W - WHEELIE   SPACE - JUMP   G - LOOK BACK   S - DROP FRONT   1-4 - TRICKS   ALT / . / / - FREE MOUSE   V - THIRD PERSON   ESC - MENU",
                17, new Color(1f, 1f, 1f, 0.72f), TextAnchor.MiddleLeft, font);
            Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 22f), new Vector2(1800f, 30f));

            // ----- ROOM / CHAT / VOICE / CUSTOMISE (HUD buttons + panels; built before PAUSE MENU so pause sits on top) -----
            SocialHudRefs social = BuildSocialUI(canvas, font, scooter);

            // ----- CITY MAP (bottom-left; inserted ahead of the social panels) -----
            CassMinimapBuilder.BuildInto(canvas.transform, font);

            // ----- STORE: side button on the right edge + the upgrade panel -----
            StoreUI.Row[] storeRows;
            Button storeSideBtn, storeCloseBtn;
            Text storeCashText, storeStatusText, storeBuildText;
            RectTransform storePanel = BuildStorePanel(root, font, out storeRows, out storeSideBtn,
                out storeCloseBtn, out storeCashText, out storeStatusText, out storeBuildText);

            StoreUI storeUi = canvas.gameObject.AddComponent<StoreUI>();
            storeUi.panel = storePanel.gameObject;
            storeUi.openButton = storeSideBtn;
            storeUi.closeButton = storeCloseBtn;
            storeUi.cashText = storeCashText;
            storeUi.statusText = storeStatusText;
            storeUi.buildSummaryText = storeBuildText;
            storeUi.rows = storeRows;
            storeUi.wallet = economy;

            // ----- COSMETICS + QUESTS: side buttons under STORE + their panels -----
            CosmeticsUI cosmeticsUi = BuildCosmeticsPanel(root, font, economy);
            QuestsUI questsUi = BuildQuestsPanel(root, font, economy);

            // ----- PAUSE MENU (hidden by default) -----
            RectTransform pm = NewRect("PAUSE_MENU", root);
            Stretch(pm, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", pm, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image panel = NewImage("PANEL", pm, PanelBg);
            // Taller than the original 880 so the NPC CARS section fits below POLICE
            // without crowding the PlayFab ID footer.
            Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1360f, 980f));
            panel.raycastTarget = true;

            Image panelAccent = NewImage("ACCENT", panel.transform, Orange);
            Place(panelAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(1360f, 6f));

            Text title = NewText("TITLE", panel.transform, "PAUSED", 72, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(620f, 88f));

            Text label;
            Button settingsTab = MakeButton("TAB_SETTINGS", panel.transform, "SETTINGS", font, 28,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-350f, -134f), new Vector2(320f, 64f), out label, true);
            Button controlsTab = MakeButton("TAB_CONTROLS", panel.transform, "CONTROLS", font, 28,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -134f), new Vector2(320f, 64f), out label, true);
            Button quitTab = MakeButton("TAB_QUIT", panel.transform, "QUIT", font, 28,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(350f, -134f), new Vector2(320f, 64f), out label, true);

            // --- SETTINGS PANEL ---
            // Wide 1248 x 614 content area under the tabs, laid out in three 384 px columns:
            //   top row - theme (DAY / WINTER / NIGHT) across the full width
            //   left    - drive: max speed, acceleration, braking, then FOV + stretch res
            //   mid     - rider height + police difficulty (OFF / EASY / MEDIUM / HARD)
            //   right   - sound volumes (MASTER / AMBIENCE / SCOOTER / SOUND FX)
            RectTransform settings = NewRect("SETTINGS_PANEL", panel.transform);
            Stretch(settings, 56f, 222f, 56f, 44f);

            const float colLeft = 14f;
            const float colMid = 432f;
            const float colRight = 850f;
            const float colWidth = 384f;

            Text themeLabel = NewText("THEME_LABEL", settings, "THEME", 26, Color.white, TextAnchor.MiddleLeft, font);
            Place(themeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colLeft, -2f), new Vector2(340f, 30f));

            Button dayBtn = MakeButton("BTN_DAY", settings, "DAY", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colLeft, -42f), new Vector2(colWidth, 52f), out label, false);
            Button winterBtn = MakeButton("BTN_WINTER", settings, "WINTER", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -42f), new Vector2(colWidth, 52f), out label, false);
            Button nightBtn = MakeButton("BTN_NIGHT", settings, "NIGHT", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colRight, -42f), new Vector2(colWidth, 52f), out label, false);

            Text speedLabel, speedValue, heightLabel, heightValue;
            Text accelLabel, accelValue, brakeLabel, brakeValue;
            Text masterLabel, masterValue, ambienceLabel, ambienceValue, scooterLabel, scooterValue, sfxLabel, sfxValue;

            // Left column: drive feel.
            Slider slider = MakeSettingSlider("SPEED_SLIDER", "MAX SPEED", settings, colLeft, -118f, colWidth,
                GameSettings.MIN_SPEED_KMH, GameSettings.MAX_SPEED_KMH, true, GameSettings.MaxSpeedKmh, font,
                out speedLabel, out speedValue);
            speedValue.text = Mathf.RoundToInt(GameSettings.MaxSpeedKmh) + " KM/H";

            Slider accelSlider = MakeSettingSlider("ACCEL_SLIDER", "ACCELERATION", settings, colLeft, -202f, colWidth,
                GameSettings.MIN_DRIVE, GameSettings.MAX_DRIVE, true, GameSettings.AccelerationSetting, font,
                out accelLabel, out accelValue);
            accelValue.text = Mathf.RoundToInt(GameSettings.AccelerationSetting).ToString();

            Slider brakeSlider = MakeSettingSlider("BRAKE_SLIDER", "BRAKING", settings, colLeft, -286f, colWidth,
                GameSettings.MIN_DRIVE, GameSettings.MAX_DRIVE, true, GameSettings.BrakingSetting, font,
                out brakeLabel, out brakeValue);
            brakeValue.text = Mathf.RoundToInt(GameSettings.BrakingSetting).ToString();

            Text driveHint = NewText("DRIVE_HINT", settings, "40 = DEFAULT   70 = STOCK FEEL   10 = SLOWEST", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(driveHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colLeft, -372f), new Vector2(colWidth, 24f));

            // Left column bottom: first-person FOV (60 - 120 deg) + stretched res.
            Slider fieldOfViewSlider = MakeSettingSlider("FOV_SLIDER", "FIELD OF VIEW", settings, colLeft, -414f, colWidth,
                GameSettings.MIN_FOV, GameSettings.MAX_FOV, true, GameSettings.FieldOfView, font,
                out Text fovLabel, out Text fovValue);
            fovValue.text = Mathf.RoundToInt(GameSettings.FieldOfView).ToString();

            Slider stretchSlider = MakeSettingSlider("STRETCH_SLIDER", "STRETCH RES", settings, colLeft, -498f, colWidth,
                GameSettings.MIN_STRETCH, GameSettings.MAX_STRETCH, true, GameSettings.StretchRes, font,
                out Text stretchLabel, out Text stretchValue);
            stretchValue.text = GameSettings.StretchRes <= 0.5f ? "OFF" : Mathf.RoundToInt(GameSettings.StretchRes) + "%";

            Text viewHint = NewText("VIEW_HINT", settings, "FOV 60 - 120   -   STRETCH 0 = NATIVE, 100 = 4:3", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(viewHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colLeft, -572f), new Vector2(colWidth, 24f));

            // Middle column: rider height, then police difficulty.
            Slider heightSlider = MakeSettingSlider("HEIGHT_SLIDER", "PLAYER HEIGHT", settings, colMid, -118f, colWidth,
                GameSettings.MIN_HEIGHT_M, GameSettings.MAX_HEIGHT_M, false, GameSettings.PlayerHeight, font,
                out heightLabel, out heightValue);
            heightValue.text = GameSettings.PlayerHeight.ToString("0.00") + " M";

            Text heightHint = NewText("HEIGHT_HINT", settings, "SCALES RIDER, EYE LEVEL AND HITBOX", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(heightHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -152f), new Vector2(colWidth, 24f));

            Text policeLabel = NewText("POLICE_LABEL", settings, "POLICE", 26, Color.white, TextAnchor.MiddleLeft, font);
            Place(policeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -206f), new Vector2(220f, 30f));

            Text policeModeValue = NewText("POLICE_VALUE", settings, GameSettings.PoliceModeLabel(GameSettings.PoliceMode), 24,
                new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(policeModeValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + colWidth - 120f, -206f), new Vector2(120f, 30f));

            Button policeOffBtn = MakeButton("BTN_POLICE_OFF", settings, "OFF", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -244f), new Vector2(186f, 50f), out label, false);
            Button policeEasyBtn = MakeButton("BTN_POLICE_EASY", settings, "EASY", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + 198f, -244f), new Vector2(186f, 50f), out label, false);
            Button policeMediumBtn = MakeButton("BTN_POLICE_MEDIUM", settings, "MEDIUM", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -304f), new Vector2(186f, 50f), out label, false);
            Button policeHardBtn = MakeButton("BTN_POLICE_HARD", settings, "HARD", font, 22,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + 198f, -304f), new Vector2(186f, 50f), out label, false);

            Text policeHint = NewText("POLICE_HINT", settings,
                "OFF - NO COPS\nEASY 50   MEDIUM 80   HARD 120 KM/H CAPS + ROADBLOCKS\nCHASES 45+ KM/H - CAR TOUCH CRASHES - 3S TO GET BACK ON OR -$1,000", 13,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperLeft, font);
            Place(policeHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -368f), new Vector2(colWidth, 62f));
            policeHint.lineSpacing = 1.1f;

            // Middle column bottom: NPC CARS density + collisions toggle, then the
            // player's PlayFab ID (bottom of SETTINGS).
            Text npcLabel = NewText("NPC_CARS_LABEL", settings, "NPC CARS", 26, Color.white, TextAnchor.MiddleLeft, font);
            Place(npcLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -458f), new Vector2(220f, 30f));

            Text npcModeValue = NewText("NPC_CARS_VALUE", settings, GameSettings.NpcCarModeLabel(GameSettings.NpcCars), 24,
                new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(npcModeValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + colWidth - 170f, -458f), new Vector2(170f, 30f));

            Button npcOffBtn = MakeButton("BTN_NPC_OFF", settings, "OFF", font, 21,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -492f), new Vector2(186f, 44f), out label, false);
            Button npcPerfBtn = MakeButton("BTN_NPC_PERFORMANCE", settings, "PERFORMANCE", font, 21,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + 198f, -492f), new Vector2(186f, 44f), out label, false);
            Button npcNormalBtn = MakeButton("BTN_NPC_NORMAL", settings, "NORMAL", font, 21,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -540f), new Vector2(186f, 44f), out label, false);
            Button npcBusyBtn = MakeButton("BTN_NPC_BUSY", settings, "BUSY", font, 21,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid + 198f, -540f), new Vector2(186f, 44f), out label, false);

            Button npcCollisionsBtn = MakeButton("BTN_NPC_COLLISIONS", settings,
                "NPC COLLISIONS: " + (GameSettings.NpcCarCollisions ? "ON" : "OFF"), font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -588f), new Vector2(colWidth, 40f),
                out Text npcCollisionsLabel, true);

            Text accountLabel = NewText("ACCOUNT_LABEL", settings, "PLAYFAB ID", 15,
                new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleLeft, font);
            Place(accountLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -636f), new Vector2(colWidth, 22f));

            Text accountValue = NewText("ACCOUNT_ID", settings, "PLAYFAB ID: -", 19, Color.white, TextAnchor.MiddleLeft, font);
            Place(accountValue.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colMid, -658f), new Vector2(colWidth, 30f));
            accountValue.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Right column: sound volumes (0 - 100%).
            Slider masterSlider = MakeSettingSlider("SLIDER_MASTER", "MASTER VOLUME", settings, colRight, -118f, colWidth,
                0f, 100f, true, Mathf.Round(GameSettings.MasterVolume * 100f), font, out masterLabel, out masterValue);
            Slider ambienceSlider = MakeSettingSlider("SLIDER_AMBIENCE", "AMBIENCE", settings, colRight, -202f, colWidth,
                0f, 100f, true, Mathf.Round(GameSettings.AmbienceVolume * 100f), font, out ambienceLabel, out ambienceValue);
            Slider scooterSlider = MakeSettingSlider("SLIDER_SCOOTER", "SCOOTER SOUNDS", settings, colRight, -286f, colWidth,
                0f, 100f, true, Mathf.Round(GameSettings.ScooterVolume * 100f), font, out scooterLabel, out scooterValue);
            Slider sfxSlider = MakeSettingSlider("SLIDER_SFX", "SOUND FX", settings, colRight, -370f, colWidth,
                0f, 100f, true, Mathf.Round(GameSettings.SfxVolume * 100f), font, out sfxLabel, out sfxValue);

            Text soundHint = NewText("SOUND_HINT", settings, "ALL VOLUMES SAVE AUTOMATICALLY", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(soundHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colRight, -456f), new Vector2(colWidth, 24f));

            // Right column bottom: CUSTOMISE GUI panel + HIDE GUI quick toggle.
            Button guiCustomiseBtn = MakeButton("BTN_GUI_CUSTOMISE", settings, "CUSTOMISE GUI", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colRight, -492f), new Vector2(colWidth, 52f), out label, true);
            Button guiHideBtn = MakeButton("BTN_GUI_HIDE", settings, "HIDE GUI", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(colRight, -552f), new Vector2(colWidth, 46f), out Text guiHideLabel, true);

            masterValue.text = Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%";
            ambienceValue.text = Mathf.RoundToInt(GameSettings.AmbienceVolume * 100f) + "%";
            scooterValue.text = Mathf.RoundToInt(GameSettings.ScooterVolume * 100f) + "%";
            sfxValue.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";

            // --- CONTROLS PANEL ---
            RectTransform controls = NewRect("CONTROLS_PANEL", panel.transform);
            Stretch(controls, 56f, 222f, 56f, 44f);
            Text controlsText = NewText("CONTROLS_TEXT", controls,
                "W A S D - MOVE / DRIVE / STEER / BRAKE\n" +
                "SHIFT + W - WHEELIE LIFT - ONCE LIFTED, HOLD W ALONE TO KEEP IT UP\n" +
                "S - REAR BRAKE, SLAMS THE FRONT DOWN\n" +
                "LOOP-OVER: PAST THE BALANCE POINT THE BIKE FLIPS AND YOU CRASH\n" +
                "CRASHES CUT THE MULTIPLIER AND LOCK CONTROLS BRIEFLY - HARD WALL HITS CRASH TOO\n" +
                "POLICE ONLY CHASE ABOVE 45 KM/H - A POLICE CAR TOUCHING YOU CRASHES YOU\n" +
                "CRASHED WITH COPS ON YOU? GET BACK ON WITH W WITHIN 3 SECONDS OR LOSE $1,000\n" +
                "E - MOUNT / DISMOUNT SCOOTER\n" +
                "SPACE - JUMP THE SCOOTER - LIGHTER WHILE RISING, HEAVIER ON THE WAY DOWN\n" +
                "V - TOGGLE THIRD PERSON / FIRST PERSON\n" +
                "G (HOLD) - SNAP THE CAMERA BACKWARDS - RELEASE TO LOOK FORWARD AGAIN\n" +
                "ALT / . / / - FREE MOUSE FOR CHAT / ROOMS / STORE - PRESS AGAIN TO LOOK\n" +
                "1 - ONE-HANDER (2.2x CAP)   2 - NO-HANDER (2.5x CAP)   3 - SWAP FEET (STANCE)\n" +
                "4 - HANDLEBAR STAND (CLIMB ON THE BARS, T-POSE BALANCE, STILL STEER WITH W A S D)\n" +
                "SWAP FEET CHANGES YOUR STANCE AND STACKS WITH ONE-HANDER / NO-HANDER\n" +
                "PAY: 10 KM/H = $0.50/S, 100 KM/H = $3/S, FLAT ABOVE - WHEELIE MULTIPLIER ON TOP\n" +
                "TRICKS + WHEELIES CHARGE THE MULTIPLIER AND XP - IT CAPS AT 2.0x BASE\n" +
                "ESC - PAUSE MENU (THEME, SPEED, ACCEL, BRAKING, POLICE, HEIGHT, VOLUMES)",
                26, Color.white, TextAnchor.UpperLeft, font);
            Stretch(controlsText.rectTransform, 8f, 8f, 8f, 8f);
            controlsText.lineSpacing = 1.22f;

            // --- QUIT PANEL ---
            RectTransform quit = NewRect("QUIT_PANEL", panel.transform);
            Stretch(quit, 56f, 222f, 56f, 44f);
            Button resumeBtn = MakeButton("BTN_RESUME", quit, "RESUME", font, 34,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(440f, 84f), out label, true);
            Button quitBtn = MakeButton("BTN_QUITGAME", quit, "QUIT GAME", font, 34,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(440f, 84f), out label, true);

            // --- SIDEBAR: CREDITS + hidable UPDATE LOG beside the main pause panel ---
            RectTransform sidebar = NewRect("PAUSE_SIDEBAR", pm);
            Place(sidebar, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(252f, 880f));

            Image sidebarBg = NewImage("BG", sidebar, PanelBg);
            Stretch(sidebarBg.rectTransform, 0f, 0f, 0f, 0f);
            sidebarBg.raycastTarget = true;

            Image sidebarAccent = NewImage("ACCENT", sidebar, Orange);
            Place(sidebarAccent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(252f, 6f));

            Text creditsHeader = NewText("CREDITS_HEADER", sidebar, "CREDITS", 24, Orange, TextAnchor.MiddleLeft, font);
            Place(creditsHeader.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -22f), new Vector2(220f, 30f));

            Text creditsText = NewText("CREDITS_TEXT", sidebar, "CASS - DEVELOPER AND OWNER", 22, Color.white, TextAnchor.UpperLeft, font);
            Place(creditsText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -58f), new Vector2(220f, 78f));
            creditsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            creditsText.lineSpacing = 1.05f;

            Image sidebarRule = NewImage("RULE", sidebar, new Color(1f, 1f, 1f, 0.14f));
            Place(sidebarRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -150f), new Vector2(220f, 2f));

            Text updateHeader = NewText("UPDATE_LOG_HEADER", sidebar, "UPDATE LOG", 24, Orange, TextAnchor.MiddleLeft, font);
            Place(updateHeader.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -170f), new Vector2(150f, 30f));

            Button updateToggleBtn = MakeButton("BTN_UPDATE_TOGGLE", sidebar, "HIDE", font, 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(166f, -166f), new Vector2(70f, 34f), out Text updateToggleLabel, true);

            RectTransform updateBody = NewRect("UPDATE_LOG_BODY", sidebar);
            Place(updateBody, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -208f), new Vector2(220f, 640f));

            Text updatesText = NewText("UPDATES_TEXT", updateBody,
                "v0.7 - GTA-SCALE CITY + TRAFFIC\n" +
                "- HIGHWAYS, CURVED PARKWAY, OLD TOWN, INDUSTRIAL\n" +
                "- BOARDED-UP DEALERSHIP EAST OF THE HOUSE\n" +
                "- NEW + CLASSIC CAR MODELS, ENV TEXTURES ON EVERYTHING\n" +
                "- SKYBOX RESCALED TO COVER THE BIGGER MAP\n" +
                "- NPC CARS: OFF / PERFORMANCE / NORMAL / BUSY\n" +
                "- NPC COLLISIONS TOGGLE IN SETTINGS\n\n" +
                "v0.6 - CASH STORE + CITY GROWTH\n" +
                "- STORE: CONTROLLERS, BATTERIES, MOTORS, BRAKES\n" +
                "- PARTS STACK ON YOUR SETTINGS + SAVE TO PLAYFAB\n" +
                "- CASH SYNCS TO PLAYFAB AS THE CS CURRENCY\n" +
                "- WEST + SOUTH DISTRICTS, LAMPS, TREES, CARS\n" +
                "- / ALSO FREES THE MOUSE\n\n" +
                "v0.5 - ROAD & MAP UPDATE\n" +
                "- REALLY LONG STRAIGHT HIGHWAY EAST\n" +
                "- HAIRPIN TURN REJOINS THE TOWN\n" +
                "- BUMPY OFF-ROAD HILLS + JUMPS\n" +
                "- ALL TOWN ROADS WIDENED\n" +
                "- NEXT UP: SURRON'S, PITBIKES, MORE E-SCOOTERS\n\n" +
                "v0.4 - CUSTOMISE + ROOMS\n" +
                "- SCOOTER COLOUR + METALLIC FINISH\n" +
                "- ROOM CHAT, VOICE + CLOUD PROGRESS\n\n" +
                "v0.3 - POLICE + TRICKS\n" +
                "- WHEELIES, TRICKS, HANDLEBAR STAND\n" +
                "- POLICE CHASES + FINES\n\n" +
                "v0.2 - ECONOMY + STUNTS\n" +
                "- SPEED PAYOUT + WHEELIE MULTIPLIER\n" +
                "- CITY MAP + LOADING SCREEN",
                13, new Color(1f, 1f, 1f, 0.86f), TextAnchor.UpperLeft, font);
            Place(updatesText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(220f, 420f));
            updatesText.horizontalOverflow = HorizontalWrapMode.Wrap;
            updatesText.lineSpacing = 1.08f;

            Text comingTitle = NewText("COMING_SOON_TITLE", updateBody, "COMING SOON", 20, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            Place(comingTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -448f), new Vector2(220f, 28f));

            Text comingSoonText = NewText("COMING_SOON_TEXT", updateBody, "SURRON'S, PITBIKES,\nMORE E-SCOOTERS", 21, Color.white, TextAnchor.UpperLeft, font);
            Place(comingSoonText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -482f), new Vector2(220f, 82f));
            comingSoonText.horizontalOverflow = HorizontalWrapMode.Wrap;
            comingSoonText.lineSpacing = 1.18f;

            Text sidebarFooter = NewText("SIDEBAR_FOOTER", sidebar, "PLAYER SETTINGS SAVE AUTOMATICALLY", 11,
                new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter, font);
            Place(sidebarFooter.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(228f, 20f));

            // --- PauseMenu component lives on the always-active canvas; menuRoot starts hidden ---
            PauseMenu pause = canvas.gameObject.AddComponent<PauseMenu>();
            pause.menuRoot = pm.gameObject;
            pause.settingsTab = settingsTab;
            pause.controlsTab = controlsTab;
            pause.quitTab = quitTab;
            pause.settingsPanel = settings.gameObject;
            pause.controlsPanel = controls.gameObject;
            pause.quitPanel = quit.gameObject;
            pause.dayButton = dayBtn;
            pause.winterButton = winterBtn;
            pause.nightButton = nightBtn;
            pause.dayImage = dayBtn.targetGraphic as Image;
            pause.winterImage = winterBtn.targetGraphic as Image;
            pause.nightImage = nightBtn.targetGraphic as Image;
            pause.selectedColor = Orange;
            pause.normalColor = ButtonGray;
            pause.speedSlider = slider;
            pause.speedValueText = speedValue;
            pause.accelSlider = accelSlider;
            pause.accelValueText = accelValue;
            pause.brakeSlider = brakeSlider;
            pause.brakeValueText = brakeValue;
            pause.policeOffButton = policeOffBtn;
            pause.policeEasyButton = policeEasyBtn;
            pause.policeMediumButton = policeMediumBtn;
            pause.policeHardButton = policeHardBtn;
            pause.policeOffImage = policeOffBtn.targetGraphic as Image;
            pause.policeEasyImage = policeEasyBtn.targetGraphic as Image;
            pause.policeMediumImage = policeMediumBtn.targetGraphic as Image;
            pause.policeHardImage = policeHardBtn.targetGraphic as Image;
            pause.policeModeText = policeModeValue;
            pause.npcOffButton = npcOffBtn;
            pause.npcPerformanceButton = npcPerfBtn;
            pause.npcNormalButton = npcNormalBtn;
            pause.npcBusyButton = npcBusyBtn;
            pause.npcOffImage = npcOffBtn.targetGraphic as Image;
            pause.npcPerformanceImage = npcPerfBtn.targetGraphic as Image;
            pause.npcNormalImage = npcNormalBtn.targetGraphic as Image;
            pause.npcBusyImage = npcBusyBtn.targetGraphic as Image;
            pause.npcCarsValueText = npcModeValue;
            pause.npcCollisionsButton = npcCollisionsBtn;
            pause.npcCollisionsImage = npcCollisionsBtn.targetGraphic as Image;
            pause.npcCollisionsLabel = npcCollisionsLabel;
            pause.heightSlider = heightSlider;
            pause.heightValueText = heightValue;
            pause.fieldOfViewSlider = fieldOfViewSlider;
            pause.fieldOfViewValueText = fovValue;
            pause.stretchSlider = stretchSlider;
            pause.stretchValueText = stretchValue;
            pause.masterSlider = masterSlider;
            pause.masterValueText = masterValue;
            pause.ambienceSlider = ambienceSlider;
            pause.ambienceValueText = ambienceValue;
            pause.scooterSlider = scooterSlider;
            pause.scooterValueText = scooterValue;
            pause.sfxSlider = sfxSlider;
            pause.sfxValueText = sfxValue;
            pause.resumeButton = resumeBtn;
            pause.quitButton = quitBtn;
            pause.sidebarRoot = sidebar.gameObject;
            pause.creditsText = creditsText;
            pause.updateLogBody = updateBody.gameObject;
            pause.updateLogToggleButton = updateToggleBtn;
            pause.updateLogToggleLabel = updateToggleLabel;
            pause.updateLogText = updatesText;
            pause.comingSoonText = comingSoonText;
            pause.guiCustomiseButton = guiCustomiseBtn;
            pause.guiHideButton = guiHideBtn;
            pause.guiHideButtonLabel = guiHideLabel;
            pause.playFabIdText = accountValue;

            // --- CUSTOMISE GUI PANEL (topmost overlay opened from pause SETTINGS) ---
            List<HudCustomiser.HudRow> guiRows = new List<HudCustomiser.HudRow>();
            Button guiCloseBtn, guiDoneBtn, guiHideAllBtn, guiResetAllBtn;
            Text guiHideAllLabel, guiStatusText;
            RectTransform guiCustomise = BuildGuiCustomisePanel(root, font, guiRows,
                out guiCloseBtn, out guiDoneBtn, out guiHideAllBtn, out guiHideAllLabel, out guiResetAllBtn, out guiStatusText);

            HudCustomiser hudCustom = canvas.gameObject.AddComponent<HudCustomiser>();
            List<HudCustomiser.HudItem> hudItems = new List<HudCustomiser.HudItem>();
            hudItems.Add(MakeHudItem(HudCustomiser.IdRoom, "ROOM", social.roomButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdChat, "CHAT", social.chatButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdVoice, "VOICE", social.voiceButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdCustomise, "CUSTOMISE", social.customiseButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdHideGui, "HIDE GUI", social.hideGuiButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdStore, "STORE", storeSideBtn.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdCosmetics, "COSMETICS", cosmeticsUi.openButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdQuests, "QUESTS", questsUi.openButton.transform as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdStats, "STATS", stats));
            hudItems.Add(MakeHudItem(HudCustomiser.IdSpeedo, "SPEEDOMETER", speedo));
            hudItems.Add(MakeHudItem(HudCustomiser.IdMinimap, "MINIMAP", root.Find("MINIMAP") as RectTransform));
            hudItems.Add(MakeHudItem(HudCustomiser.IdHint, "CONTROLS HINT", hint.rectTransform));
            hudCustom.items = hudItems;
            hudCustom.hudHideButton = social.hideGuiButton;
            hudCustom.panel = guiCustomise.gameObject;
            hudCustom.panelCloseButton = guiCloseBtn;
            hudCustom.panelDoneButton = guiDoneBtn;
            hudCustom.panelHideAllButton = guiHideAllBtn;
            hudCustom.panelHideAllLabel = guiHideAllLabel;
            hudCustom.panelResetAllButton = guiResetAllBtn;
            hudCustom.panelStatusText = guiStatusText;
            hudCustom.rows = guiRows;
            guiCustomise.gameObject.SetActive(false);

            pm.gameObject.SetActive(false);
            return pause;
        }

        // ---------- STORE panel + side button ----------

        static RectTransform BuildStorePanel(Transform root, Font font,
            out StoreUI.Row[] rows, out Button sideButton, out Button closeButton,
            out Text cashText, out Text statusText, out Text buildSummary)
        {
            Text label;

            // Side button: right edge of the HUD, clear of the speedometer.
            sideButton = MakeButton("BTN_STORE", root, "STORE", font, 24,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 96f), new Vector2(156f, 64f), out label, true);

            RectTransform panelRoot = NewRect("STORE_PANEL", root);
            Stretch(panelRoot, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", panelRoot, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image box = NewImage("PANEL", panelRoot, PanelBg);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 880f));
            box.raycastTarget = true;

            Image accent = NewImage("ACCENT", box.transform, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1240f, 6f));

            Text title = NewText("TITLE", box.transform, "STORE", 60, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(360f, 72f));

            Text subtitle = NewText("SUBTITLE", box.transform,
                "UPGRADES STACK ON TOP OF YOUR SETTINGS - PAY WITH THE CASH YOU EARN RIDING", 15,
                new Color(1f, 1f, 1f, 0.52f), TextAnchor.MiddleCenter, font);
            Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(1000f, 24f));

            cashText = NewText("CASH_TEXT", box.transform, "CASH  $0", 30, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(cashText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-92f, -26f), new Vector2(460f, 40f));

            closeButton = MakeButton("STORE_CLOSE", box.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            // Two columns of part rows: CONTROLLER / BATTERY / BRAKES on the left,
            // MOTOR on the right, with the cash + sync notes under it.
            const float colW = 560f;
            List<StoreUI.Row> list = new List<StoreUI.Row>();
            UpgradeSection[] leftSections = { UpgradeSection.CONTROLLER, UpgradeSection.BATTERY, UpgradeSection.BRAKES };
            UpgradeSection[] rightSections = { UpgradeSection.MOTOR };

            BuildStoreColumn(box.transform, font, list, leftSections, 40f, -118f, colW);
            BuildStoreColumn(box.transform, font, list, rightSections, 640f, -118f, colW);

            Text infoHeader = NewText("INFO_HEADER", box.transform, "HOW PARTS WORK", 22, Orange, TextAnchor.MiddleLeft, font);
            Place(infoHeader.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(640f, -408f), new Vector2(400f, 26f));

            Image infoRule = NewImage("INFO_RULE", box.transform, new Color(1f, 1f, 1f, 0.12f));
            Place(infoRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(770f, -420f), new Vector2(430f, 2f));

            Text infoBody = NewText("INFO_BODY", box.transform,
                "PARTS ARE PERMANENT AND STACK TOGETHER\n" +
                "ACCEL / SPEED / BRAKING BUFFS APPLY ON TOP OF THE\n" +
                "SETTINGS SLIDERS IN THE PAUSE MENU\n\n" +
                "EARN CASH: 10 KM/H = $0.50/S, 100 KM/H = $3.00/S\n" +
                "WHEELIE MULTIPLIER STACKS ON TOP OF THE PAY RATE\n\n" +
                "CASH SYNCS TO PLAYFAB AS CURRENCY " + CassPrototype.CassNetwork.CashCurrencyCode + "\n" +
                "PARTS SAVE WITH YOUR PLAYFAB ACCOUNT TOO",
                15, new Color(1f, 1f, 1f, 0.72f), TextAnchor.UpperLeft, font);
            Place(infoBody.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(640f, -442f), new Vector2(560f, 220f));
            infoBody.lineSpacing = 1.16f;

            rows = list.ToArray();

            Image footerRule = NewImage("FOOTER_RULE", box.transform, new Color(1f, 1f, 1f, 0.14f));
            Place(footerRule.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 74f), new Vector2(1160f, 2f));

            buildSummary = NewText("BUILD_SUMMARY", box.transform, "", 18, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            Place(buildSummary.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(700f, 30f));

            statusText = NewText("STORE_STATUS", box.transform, "", 18, Color.white, TextAnchor.MiddleRight, font);
            Place(statusText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 30f), new Vector2(620f, 30f));

            panelRoot.gameObject.SetActive(false);
            return panelRoot;
        }

        static void BuildStoreColumn(Transform parent, Font font, List<StoreUI.Row> rows,
            UpgradeSection[] sections, float x, float yStart, float width)
        {
            float y = yStart;
            for (int s = 0; s < sections.Length; s++)
            {
                UpgradeSection section = sections[s];
                Text header = NewText("SECTION_" + section, parent, ScooterUpgrades.SectionLabel(section), 22, Orange, TextAnchor.MiddleLeft, font);
                Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(220f, 26f));

                Image rule = NewImage("RULE_" + section, parent, new Color(1f, 1f, 1f, 0.12f));
                Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 140f, y - 12f), new Vector2(width - 140f, 2f));

                y -= 30f;
                for (int i = 0; i < ScooterUpgrades.Catalogue.Length; i++)
                {
                    UpgradeItem item = ScooterUpgrades.Catalogue[i];
                    if (item.section != section) continue;

                    Image strip = NewImage("ROW_" + item.id, parent, new Color(1f, 1f, 1f, 0.045f));
                    Place(strip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 66f));

                    StoreUI.Row row = new StoreUI.Row();
                    row.id = item.id;

                    row.nameText = NewText("NAME_" + item.id, parent, item.name, 19, Color.white, TextAnchor.MiddleLeft, font);
                    Place(row.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 12f, y + 2f), new Vector2(284f, 26f));
                    row.nameText.horizontalOverflow = HorizontalWrapMode.Overflow;

                    row.effectText = NewText("EFFECT_" + item.id, parent, item.EffectLabel, 13, new Color(1f, 0.72f, 0.3f, 0.92f), TextAnchor.MiddleLeft, font);
                    Place(row.effectText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 12f, y - 26f), new Vector2(410f, 20f));

                    row.priceText = NewText("PRICE_" + item.id, parent, item.PriceLabel, 18, new Color(1f, 1f, 1f, 0.9f), TextAnchor.MiddleRight, font);
                    Place(row.priceText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 300f, y - 12f), new Vector2(122f, 26f));

                    row.buyButton = MakeButton("BTN_BUY_" + item.id, parent, "BUY", font, 20,
                        new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 432f, y - 8f), new Vector2(116f, 50f), out Text buyLabel, true);
                    row.buyLabel = buyLabel;
                    row.buyImage = row.buyButton.targetGraphic as Image;

                    rows.Add(row);
                    y -= 72f;
                }
                y -= 8f;
            }
        }

        static HudCustomiser.HudItem MakeHudItem(string id, string displayName, RectTransform target)
        {
            HudCustomiser.HudItem item = new HudCustomiser.HudItem();
            item.id = id;
            item.displayName = displayName;
            item.target = target;
            return item;
        }

        // ---------- COSMETICS panel (side button + TAGS / HATS / SKIN tabs) ----------

        static CosmeticsUI BuildCosmeticsPanel(Transform root, Font font, CashLevelSystem economy)
        {
            Text label;

            Button sideButton = MakeButton("BTN_COSMETICS", root, "COSMETICS", font, 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 24f), new Vector2(156f, 64f), out label, true);

            RectTransform panelRoot = NewRect("COSMETICS_PANEL", root);
            Stretch(panelRoot, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", panelRoot, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image box = NewImage("PANEL", panelRoot, PanelBg);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 880f));
            box.raycastTarget = true;

            Image accent = NewImage("ACCENT", box.transform, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1240f, 6f));

            Text title = NewText("TITLE", box.transform, "COSMETICS", 60, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(420f, 72f));

            Text subtitle = NewText("SUBTITLE", box.transform,
                "TAGS GO ABOVE YOUR HEAD - HATS AND SKINS GO ON YOUR RIDER - EVERY ROW SHOWS ITS PLAYFAB ITEM ID", 15,
                new Color(1f, 1f, 1f, 0.52f), TextAnchor.MiddleCenter, font);
            Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(1100f, 24f));

            Text cashText = NewText("CASH_TEXT", box.transform, "CASH  $0", 30, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(cashText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-92f, -26f), new Vector2(460f, 40f));

            Button closeButton = MakeButton("COSMETICS_CLOSE", box.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            // ----- tabs -----
            Button tagsTab = MakeButton("TAB_COS_TAGS", box.transform, "TAGS", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-280f, -112f), new Vector2(260f, 48f), out label, true);
            Button hatsTab = MakeButton("TAB_COS_HATS", box.transform, "HATS", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(260f, 48f), out label, true);
            Button skinTab = MakeButton("TAB_COS_SKIN", box.transform, "SKIN", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(280f, -112f), new Vector2(260f, 48f), out label, true);
            Image tagsTabImg = tagsTab.targetGraphic as Image;
            Image hatsTabImg = hatsTab.targetGraphic as Image;
            Image skinTabImg = skinTab.targetGraphic as Image;

            RectTransform tagsContent = NewRect("COS_TAGS_CONTENT", box.transform);
            Place(tagsContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 580f));
            RectTransform hatsContent = NewRect("COS_HATS_CONTENT", box.transform);
            Place(hatsContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 580f));
            RectTransform skinContent = NewRect("COS_SKIN_CONTENT", box.transform);
            Place(skinContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 580f));

            List<CosmeticsUI.Row> rows = new List<CosmeticsUI.Row>();
            CosmeticItem[] tags = Cosmetics.ItemsInSection(CosmeticSection.TAGS);
            for (int i = 0; i < tags.Length; i++)
                rows.Add(BuildCosmeticRow(tagsContent, font, tags[i], i % 2 == 0 ? 40f : 640f, -8f - (i / 2) * 72f, 560f));
            CosmeticItem[] hats = Cosmetics.ItemsInSection(CosmeticSection.HATS);
            for (int i = 0; i < hats.Length; i++)
                rows.Add(BuildCosmeticRow(hatsContent, font, hats[i], 40f, -8f - i * 72f, 560f));
            CosmeticItem[] skins = Cosmetics.ItemsInSection(CosmeticSection.SKIN);
            for (int i = 0; i < skins.Length; i++)
                rows.Add(BuildCosmeticRow(skinContent, font, skins[i], i % 2 == 0 ? 40f : 640f, -8f - (i / 2) * 72f, 560f));

            // ----- colour wheel hue row (only shown once the colour wheel is owned) -----
            RectTransform hueRt = NewRect("COS_HUE_ROW", skinContent);
            Place(hueRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -454f), new Vector2(1160f, 72f));
            Image hueBg = NewImage("BG", hueRt, new Color(1f, 1f, 1f, 0.05f));
            Stretch(hueBg.rectTransform, 0f, 0f, 0f, 0f);

            Text hueTitle = NewText("HUE_TITLE", hueRt, "COLOUR WHEEL", 20, Color.white, TextAnchor.MiddleLeft, font);
            Place(hueTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -8f), new Vector2(300f, 26f));
            Text hueSub = NewText("HUE_SUB", hueRt, "SLIDE TO ANY COLOUR - EQUIP THE COLOUR WHEEL SKIN TO WEAR IT", 12,
                new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft, font);
            Place(hueSub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -36f), new Vector2(420f, 20f));

            Slider hueSlider = MakeHueSlider(hueRt, font, new Vector2(430f, -24f), new Vector2(380f, 30f));

            Image huePreview = NewImage("HUE_PREVIEW", hueRt, new Color(0.2f, 0.6f, 1f, 1f));
            Place(huePreview.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(832f, -16f), new Vector2(40f, 40f));

            Text hueText = NewText("HUE_TEXT", hueRt, "HUE 0 DEG", 15, new Color(1f, 1f, 1f, 0.78f), TextAnchor.MiddleLeft, font);
            Place(hueText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(884f, -24f), new Vector2(264f, 26f));
            hueText.horizontalOverflow = HorizontalWrapMode.Wrap;

            Text statusText = NewText("COSMETICS_STATUS", box.transform, "", 18, Color.white, TextAnchor.MiddleLeft, font);
            Place(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(660f, 30f));
            statusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            Text footerHint = NewText("COSMETICS_FOOTER", box.transform,
                "PLAYFAB: GRANT THE ITEM ID ON ANY ROW  |  CURRENCY CODE " + CassNetwork.CashCurrencyCode, 15,
                new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleRight, font);
            Place(footerHint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 30f), new Vector2(560f, 30f));

            panelRoot.gameObject.SetActive(false);

            CosmeticsUI ui = root.gameObject.AddComponent<CosmeticsUI>();
            ui.panel = panelRoot.gameObject;
            ui.openButton = sideButton;
            ui.closeButton = closeButton;
            ui.cashText = cashText;
            ui.statusText = statusText;
            ui.tagsTab = tagsTab;
            ui.hatsTab = hatsTab;
            ui.skinTab = skinTab;
            ui.tagsTabImage = tagsTabImg;
            ui.hatsTabImage = hatsTabImg;
            ui.skinTabImage = skinTabImg;
            ui.tagsContent = tagsContent.gameObject;
            ui.hatsContent = hatsContent.gameObject;
            ui.skinContent = skinContent.gameObject;
            ui.rows = rows.ToArray();
            ui.hueRow = hueRt.gameObject;
            ui.hueSlider = hueSlider;
            ui.huePreview = huePreview;
            ui.hueText = hueText;
            ui.wallet = economy;
            return ui;
        }

        static CosmeticsUI.Row BuildCosmeticRow(Transform parent, Font font, CosmeticItem item,
            float x, float y, float width)
        {
            Image strip = NewImage("COS_ROW_" + item.id, parent, new Color(1f, 1f, 1f, 0.045f));
            Place(strip.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 66f));

            CosmeticsUI.Row row = new CosmeticsUI.Row();
            row.id = item.id;

            Image swatch = NewImage("COS_SWATCH_" + item.id, parent, Color.white);
            Place(swatch.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 10f, y - 13f), new Vector2(12f, 40f));
            row.swatch = swatch;

            row.nameText = NewText("COS_NAME_" + item.id, parent, item.name, 18, Color.white, TextAnchor.MiddleLeft, font);
            Place(row.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 30f, y - 2f), new Vector2(290f, 24f));
            row.nameText.horizontalOverflow = HorizontalWrapMode.Overflow;

            row.detailText = NewText("COS_DETAIL_" + item.id, parent, item.detail, 11, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft, font);
            Place(row.detailText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 30f, y - 24f), new Vector2(320f, 16f));
            row.detailText.horizontalOverflow = HorizontalWrapMode.Overflow;

            row.idText = NewText("COS_ID_" + item.id, parent, "ID: " + item.id, 11, new Color(1f, 0.72f, 0.3f, 0.75f), TextAnchor.MiddleLeft, font);
            Place(row.idText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 30f, y - 42f), new Vector2(320f, 16f));
            row.idText.horizontalOverflow = HorizontalWrapMode.Overflow;

            row.stateText = NewText("COS_STATE_" + item.id, parent, "LOCKED", 14, new Color(1f, 1f, 1f, 0.62f), TextAnchor.MiddleRight, font);
            Place(row.stateText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 340f, y - 19f), new Vector2(104f, 24f));

            Button btn = MakeButton("BTN_COS_" + item.id, parent, "LOCKED", font, 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 450f, y - 11f), new Vector2(102f, 44f), out Text btnLabel, true);
            row.button = btn;
            row.buttonLabel = btnLabel;
            row.buttonImage = btn.targetGraphic as Image;
            return row;
        }

        static Slider MakeHueSlider(Transform parent, Font font, Vector2 pos, Vector2 size)
        {
            RectTransform rt = NewRect("COS_HUE_SLIDER", parent);
            Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size);

            Image track = NewImage("TRACK", rt, new Color(1f, 1f, 1f, 0.16f));
            Stretch(track.rectTransform, 0f, size.y * 0.5f - 4f, 0f, size.y * 0.5f - 4f);

            RectTransform handleRt = NewRect("HANDLE", rt);
            handleRt.anchorMin = new Vector2(0f, 0f);
            handleRt.anchorMax = new Vector2(0f, 1f);
            handleRt.pivot = new Vector2(0.5f, 0.5f);
            handleRt.sizeDelta = new Vector2(22f, 0f);
            handleRt.anchoredPosition = Vector2.zero;
            Image handleImg = handleRt.gameObject.AddComponent<Image>();
            handleImg.color = Orange;
            handleImg.raycastTarget = true;

            Slider slider = rt.gameObject.AddComponent<Slider>();
            slider.fillRect = null;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = slider.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1f, 0.86f, 0.7f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            cb.selectedColor = Color.white;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.06f;
            slider.colors = cb;
            return slider;
        }

        // ---------- QUESTS panel (side button + DAILY / WEEKLY / ALL-TIME tabs) ----------

        static QuestsUI BuildQuestsPanel(Transform root, Font font, CashLevelSystem economy)
        {
            Text label;

            Button sideButton = MakeButton("BTN_QUESTS", root, "QUESTS", font, 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, -48f), new Vector2(156f, 64f), out label, true);

            RectTransform panelRoot = NewRect("QUESTS_PANEL", root);
            Stretch(panelRoot, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", panelRoot, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image box = NewImage("PANEL", panelRoot, PanelBg);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 880f));
            box.raycastTarget = true;

            Image accent = NewImage("ACCENT", box.transform, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1240f, 6f));

            Text title = NewText("TITLE", box.transform, "QUESTS", 60, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(360f, 72f));

            Text subtitle = NewText("SUBTITLE", box.transform,
                "DAILY: 3 QUESTS, NEW EVERY 24 H  |  WEEKLY: 1 QUEST, NEW EVERY WEEK  |  ALL-TIME: 5 LEVELS EACH", 15,
                new Color(1f, 1f, 1f, 0.52f), TextAnchor.MiddleCenter, font);
            Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(1150f, 24f));

            Text cashText = NewText("CASH_TEXT", box.transform, "CASH  $0", 30, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(cashText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-92f, -26f), new Vector2(460f, 40f));

            Button closeButton = MakeButton("QUESTS_CLOSE", box.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out label, true);

            // ----- tabs -----
            Button dailyTab = MakeButton("TAB_QUESTS_DAILY", box.transform, "DAILY", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-280f, -112f), new Vector2(260f, 48f), out label, true);
            Button weeklyTab = MakeButton("TAB_QUESTS_WEEKLY", box.transform, "WEEKLY", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(260f, 48f), out label, true);
            Button allTimeTab = MakeButton("TAB_QUESTS_ALLTIME", box.transform, "ALL-TIME", font, 22,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(280f, -112f), new Vector2(260f, 48f), out label, true);
            Image dailyTabImg = dailyTab.targetGraphic as Image;
            Image weeklyTabImg = weeklyTab.targetGraphic as Image;
            Image allTimeTabImg = allTimeTab.targetGraphic as Image;

            RectTransform dailyContent = NewRect("QUESTS_DAILY_CONTENT", box.transform);
            Place(dailyContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 600f));
            RectTransform weeklyContent = NewRect("QUESTS_WEEKLY_CONTENT", box.transform);
            Place(weeklyContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 600f));
            RectTransform allTimeContent = NewRect("QUESTS_ALLTIME_CONTENT", box.transform);
            Place(allTimeContent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -172f), new Vector2(1240f, 600f));

            QuestsUI.Card[] dailyCards = new QuestsUI.Card[Quests.DailySlots];
            for (int i = 0; i < dailyCards.Length; i++)
                dailyCards[i] = BuildQuestCard(dailyContent, font, "QUEST_DAILY_" + i, 40f, -6f - i * 138f, 1160f, 126f);

            QuestsUI.Card weeklyCard = BuildQuestCard(weeklyContent, font, "QUEST_WEEKLY", 40f, -6f, 1160f, 126f);
            Text weekNote = NewText("QUESTS_WEEK_NOTE", weeklyContent,
                "ONE WEEKLY QUEST PER WEEK - FINISH IT AND THE NEXT ONE ARRIVES AT THE WEEK RESET", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(weekNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -150f), new Vector2(1150f, 24f));

            QuestsUI.Card[] allCards = new QuestsUI.Card[Quests.AllTimeLevels];
            for (int i = 0; i < allCards.Length; i++)
                allCards[i] = BuildQuestCard(allTimeContent, font, "QUEST_ALLTIME_" + i, 40f, -4f - i * 96f, 1160f, 88f);
            Text allNote = NewText("QUESTS_ALLTIME_NOTE", allTimeContent,
                "5 LEVELS PER ALL-TIME QUEST - EVERY LEVEL PAYS CASH - FINISHING A QUEST UNLOCKS ITS TAG", 15,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, font);
            Place(allNote.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -492f), new Vector2(1150f, 24f));

            Text statusText = NewText("QUESTS_STATUS", box.transform, "", 17, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(1160f, 30f));
            statusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            panelRoot.gameObject.SetActive(false);

            QuestsUI ui = root.gameObject.AddComponent<QuestsUI>();
            ui.panel = panelRoot.gameObject;
            ui.openButton = sideButton;
            ui.closeButton = closeButton;
            ui.cashText = cashText;
            ui.statusText = statusText;
            ui.dailyTab = dailyTab;
            ui.weeklyTab = weeklyTab;
            ui.allTimeTab = allTimeTab;
            ui.dailyTabImage = dailyTabImg;
            ui.weeklyTabImage = weeklyTabImg;
            ui.allTimeTabImage = allTimeTabImg;
            ui.dailyContent = dailyContent.gameObject;
            ui.weeklyContent = weeklyContent.gameObject;
            ui.allTimeContent = allTimeContent.gameObject;
            ui.dailyCards = dailyCards;
            ui.weeklyCard = weeklyCard;
            ui.allTimeCards = allCards;
            ui.wallet = economy;
            return ui;
        }

        static QuestsUI.Card BuildQuestCard(Transform parent, Font font, string name, float x, float y, float width, float height)
        {
            Image bg = NewImage(name + "_BG", parent, new Color(1f, 1f, 1f, 0.05f));
            Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, height));

            Image accent = NewImage(name + "_ACCENT", parent, Orange);
            Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(5f, height));

            QuestsUI.Card card = new QuestsUI.Card();
            card.root = bg.gameObject;

            card.title = NewText(name + "_TITLE", parent, "", 22, Color.white, TextAnchor.MiddleLeft, font);
            Place(card.title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 18f, y - 6f), new Vector2(560f, 28f));
            card.title.horizontalOverflow = HorizontalWrapMode.Overflow;

            card.state = NewText(name + "_STATE", parent, "", 16, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleRight, font);
            Place(card.state.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + width - 330f, y - 8f), new Vector2(312f, 24f));
            card.state.horizontalOverflow = HorizontalWrapMode.Overflow;

            card.progress = NewText(name + "_PROGRESS", parent, "", 15, new Color(1f, 1f, 1f, 0.82f), TextAnchor.MiddleLeft, font);
            Place(card.progress.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 18f, y - 38f), new Vector2(520f, 22f));
            card.progress.horizontalOverflow = HorizontalWrapMode.Overflow;

            card.reward = NewText(name + "_REWARD", parent, "", 15, new Color(1f, 0.72f, 0.3f, 0.92f), TextAnchor.MiddleRight, font);
            Place(card.reward.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + width - 470f, y - 38f), new Vector2(452f, 22f));
            card.reward.horizontalOverflow = HorizontalWrapMode.Overflow;

            Image barBg = NewImage(name + "_BAR_BG", parent, new Color(1f, 1f, 1f, 0.12f));
            Place(barBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + 18f, y - height + 16f), new Vector2(width - 36f, 10f));

            Image barFill = NewImage(name + "_BAR_FILL", barBg.transform, Orange);
            Stretch(barFill.rectTransform, 0f, 0f, 0f, 0f);
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            barFill.fillAmount = 0f;
            card.barFill = barFill;
            return card;
        }

        // ---------- loading scene ----------

        public static LoadingScreen BuildLoadingCanvas(Font font)
        {
            Canvas canvas = MakeCanvas("LOADING_CANVAS", 10);
            Transform root = canvas.transform;

            Image bg = NewImage("BG", root, new Color(0.02f, 0.02f, 0.03f, 1f));
            Stretch(bg.rectTransform, 0f, 0f, 0f, 0f);
            bg.raycastTarget = true;

            Text title = NewText("TITLE", root, "CASS'S PROTOTYPE", 120, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1600f, 150f));

            Image accent = NewImage("ACCENT", root, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -306f), new Vector2(460f, 8f));

            Text subtitle = NewText("SUBTITLE", root, "SCOOTER PROTOTYPE BUILD", 26, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleCenter, font);
            Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -336f), new Vector2(800f, 34f));

            Image barBg = NewImage("BAR_BG", root, new Color(0.14f, 0.14f, 0.18f, 1f));
            Place(barBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 216f), new Vector2(1100f, 34f));

            Image fill = NewImage("BAR_FILL", barBg.transform, Orange);
            Stretch(fill.rectTransform, 4f, 4f, 4f, 4f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0f;

            Text percent = NewText("PERCENT", root, "0%", 28, Color.white, TextAnchor.MiddleCenter, font);
            Place(percent.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 262f), new Vector2(200f, 36f));

            Text tip = NewText("TIP", root, "TIP: PRESS E NEXT TO THE SCOOTER TO RIDE IT.", 22, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter, font);
            Place(tip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 334f), new Vector2(1600f, 40f));

            LoadingScreen ls = canvas.gameObject.AddComponent<LoadingScreen>();
            ls.titleText = title;
            ls.tipText = tip;
            ls.percentText = percent;
            ls.fillBar = fill;
            ls.title = "CASS'S PROTOTYPE";
            ls.gameScene = "SampleScene";
            ls.duration = 7f;
            ls.holdAtFull = 0.35f;
            return ls;
        }
    }
}
