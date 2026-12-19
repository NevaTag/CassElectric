using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CassPrototype
{
    // Controls the HUD "HIDE GUI" button and the pause-menu CUSTOMISE GUI panel:
    // every HUD widget can be hidden/shown, resized 50-150% and nudged in X/Y,
    // all persisted to PlayerPrefs. F1 toggles the whole HUD (also persisted).
    public class HudCustomiser : MonoBehaviour
    {
        public const string PrefHudHidden = "cass.hud.hidden";
        public const string PrefPrefix = "cass.hud.";

        public const string IdRoom = "room";
        public const string IdChat = "chat";
        public const string IdVoice = "voice";
        public const string IdCustomise = "customise";
        public const string IdHideGui = "hidegui";
        public const string IdStore = "store";
        public const string IdCosmetics = "cosmetics";
        public const string IdQuests = "quests";
        public const string IdStats = "stats";
        public const string IdSpeedo = "speedo";
        public const string IdMinimap = "minimap";
        public const string IdHint = "hint";

        public static readonly string[] AllIds =
        {
            IdRoom, IdChat, IdVoice, IdCustomise, IdHideGui, IdStore, IdCosmetics, IdQuests,
            IdStats, IdSpeedo, IdMinimap, IdHint
        };

        public const float MIN_SCALE = 0.5f;
        public const float MAX_SCALE = 1.5f;
        public const float SCALE_STEP = 0.1f;
        public const float POS_STEP = 20f;
        public const float POS_LIMIT = 1200f;

        const string StatusDefault = "HIDE, RESIZE AND MOVE EACH HUD BUTTON - CHANGES SAVE AUTOMATICALLY - F1 TOGGLES ALL GUI";
        const string StatusHidden = "ALL GUI HIDDEN - PRESS F1 OR SHOW ALL GUI TO RESTORE";

        [Serializable]
        public class HudItem
        {
            public string id;
            public string displayName;
            public RectTransform target;
        }

        [Serializable]
        public class HudRow
        {
            public string id;
            public Button visibleButton;
            public Text visibleLabel;
            public Button sizeMinusButton;
            public Button sizePlusButton;
            public Text sizeValueText;
            public Button xMinusButton;
            public Button xPlusButton;
            public Text xValueText;
            public Button yMinusButton;
            public Button yPlusButton;
            public Text yValueText;
            public Button resetButton;
        }

        [Header("HUD ELEMENTS")]
        public List<HudItem> items = new List<HudItem>();

        [Header("HUD HIDE BUTTON")]
        public Button hudHideButton;

        [Header("CUSTOMISE PANEL")]
        public GameObject panel;
        public Button panelCloseButton;
        public Button panelDoneButton;
        public Button panelHideAllButton;
        public Text panelHideAllLabel;
        public Button panelResetAllButton;
        public Text panelStatusText;
        public List<HudRow> rows = new List<HudRow>();

        public static HudCustomiser Instance { get; private set; }
        public static bool AnyModalOpen { get { return Instance != null && Instance.PanelOpen; } }

        static bool s_PrefsLoaded;
        static bool s_Hidden;

        public static event Action Changed;

        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }

        public static bool HudHidden
        {
            get { EnsurePrefsLoaded(); return s_Hidden; }
        }

        class ItemState
        {
            public bool visible = true;
            public float scale = 1f;
            public Vector2 offset = Vector2.zero;
            public Vector2 basePos;
            public bool baseCaptured;
        }

        ItemState[] states;
        bool wired;
        bool f1Held;

        public static string VisibleKey(string id) { return PrefPrefix + id + ".on"; }
        public static string ScaleKey(string id) { return PrefPrefix + id + ".scale"; }
        public static string XKey(string id) { return PrefPrefix + id + ".x"; }
        public static string YKey(string id) { return PrefPrefix + id + ".y"; }

        static void EnsurePrefsLoaded()
        {
            if (s_PrefsLoaded) return;
            s_PrefsLoaded = true;
            s_Hidden = PlayerPrefs.GetInt(PrefHudHidden, 0) != 0;
        }

        public static void DeleteAllPrefs()
        {
            PlayerPrefs.DeleteKey(PrefHudHidden);
            for (int i = 0; i < AllIds.Length; i++)
            {
                string id = AllIds[i];
                PlayerPrefs.DeleteKey(VisibleKey(id));
                PlayerPrefs.DeleteKey(ScaleKey(id));
                PlayerPrefs.DeleteKey(XKey(id));
                PlayerPrefs.DeleteKey(YKey(id));
            }
            PlayerPrefs.Save();
            s_PrefsLoaded = false;
            s_Hidden = false;
        }

        public static void ReloadFromStorage()
        {
            s_PrefsLoaded = false;
            EnsurePrefsLoaded();
            if (Instance != null)
            {
                Instance.EnsureStates();
                Instance.LoadStatesFromPrefs();
                Instance.WireButtons();
                Instance.ApplyAll();
                Instance.RefreshPanel();
            }
            Changed?.Invoke();
        }

        public static void SetHudHidden(bool hidden)
        {
            EnsurePrefsLoaded();
            if (s_Hidden == hidden) return;
            s_Hidden = hidden;
            PlayerPrefs.SetInt(PrefHudHidden, hidden ? 1 : 0);
            PlayerPrefs.Save();
            if (Instance != null)
            {
                Instance.ApplyAll();
                Instance.RefreshPanel();
            }
            Changed?.Invoke();
        }

        public static void ToggleHudHidden()
        {
            SetHudHidden(!HudHidden);
        }

        public static void OpenForEditing()
        {
            if (Instance != null) Instance.OpenPanel();
        }

        public static bool CloseModalOnEscape()
        {
            if (Instance == null || !Instance.PanelOpen) return false;
            Instance.ClosePanel();
            return true;
        }

        public static void ForceCloseAll()
        {
            if (Instance != null && Instance.PanelOpen) Instance.ClosePanel();
        }

        void Awake()
        {
            Instance = this;
            if (panel != null) panel.SetActive(false);
            EnsurePrefsLoaded();
            EnsureStates();
            LoadStatesFromPrefs();
            WireButtons();
            ApplyAll();
            RefreshPanel();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (Keyboard.current == null) { f1Held = false; return; }
            bool now = Keyboard.current.f1Key.isPressed;
            if (now && !f1Held) ToggleHudHidden();
            f1Held = now;
        }

        void EnsureStates()
        {
            int count = items != null ? items.Count : 0;
            if (states == null || states.Length != count) states = new ItemState[count];
            for (int i = 0; i < count; i++)
            {
                if (states[i] == null) states[i] = new ItemState();
                HudItem item = items[i];
                if (item == null || item.target == null) continue;
                if (!states[i].baseCaptured)
                {
                    states[i].basePos = item.target.anchoredPosition;
                    states[i].baseCaptured = true;
                }
            }
        }

        void LoadStatesFromPrefs()
        {
            if (items == null || states == null) return;
            for (int i = 0; i < items.Count && i < states.Length; i++)
            {
                HudItem item = items[i];
                if (item == null) continue;
                ItemState st = states[i];
                st.visible = PlayerPrefs.GetInt(VisibleKey(item.id), 1) != 0;
                st.scale = Mathf.Clamp(PlayerPrefs.GetFloat(ScaleKey(item.id), 1f), MIN_SCALE, MAX_SCALE);
                float x = Mathf.Clamp(PlayerPrefs.GetFloat(XKey(item.id), 0f), -POS_LIMIT, POS_LIMIT);
                float y = Mathf.Clamp(PlayerPrefs.GetFloat(YKey(item.id), 0f), -POS_LIMIT, POS_LIMIT);
                st.offset = new Vector2(x, y);
            }
        }

        void WireButtons()
        {
            if (wired) return;
            wired = true;
            Hook(hudHideButton, ToggleHudHidden);
            Hook(panelCloseButton, ClosePanel);
            Hook(panelDoneButton, ClosePanel);
            Hook(panelHideAllButton, ToggleHudHidden);
            Hook(panelResetAllButton, ResetAll);
            if (rows == null) return;
            for (int r = 0; r < rows.Count; r++)
            {
                HudRow row = rows[r];
                if (row == null) continue;
                int index = IndexOfItem(row.id);
                if (index < 0) continue;
                int captured = index;
                Hook(row.visibleButton, () => ToggleVisible(captured));
                Hook(row.sizeMinusButton, () => NudgeScale(captured, -1));
                Hook(row.sizePlusButton, () => NudgeScale(captured, 1));
                Hook(row.xMinusButton, () => NudgePosition(captured, -POS_STEP, 0f));
                Hook(row.xPlusButton, () => NudgePosition(captured, POS_STEP, 0f));
                Hook(row.yMinusButton, () => NudgePosition(captured, 0f, -POS_STEP));
                Hook(row.yPlusButton, () => NudgePosition(captured, 0f, POS_STEP));
                Hook(row.resetButton, () => ResetItem(captured));
            }
        }

        static void Hook(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.AddListener(GameAudio.PlayUiClick);
            button.onClick.AddListener(action);
        }

        int IndexOfItem(string id)
        {
            if (items == null) return -1;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].id == id) return i;
            return -1;
        }

        HudRow FindRow(string id)
        {
            if (rows == null) return null;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] != null && rows[i].id == id) return rows[i];
            return null;
        }

        // ---------------- panel ----------------

        public void OpenPanel()
        {
            if (panel == null) return;
            if (CassNetworkUI.Instance != null) CassNetworkUI.Instance.ForceCloseModals();
            ScooterCustomise.ForceCloseAll();
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            OwnerMenuUI.ForceCloseAll();
            CassTextField.ClearFocus();
            panel.SetActive(true);
            RefreshPanel();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void ClosePanel()
        {
            if (panel != null) panel.SetActive(false);
            if (!PauseMenu.IsPaused)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        // ---------------- item mutations ----------------

        void ToggleVisible(int index)
        {
            if (!ValidIndex(index)) return;
            states[index].visible = !states[index].visible;
            SaveItem(index);
            ApplyAll();
            RefreshRow(index);
        }

        void NudgeScale(int index, int direction)
        {
            if (!ValidIndex(index)) return;
            float next = Mathf.Round((states[index].scale + direction * SCALE_STEP) * 10f) / 10f;
            states[index].scale = Mathf.Clamp(next, MIN_SCALE, MAX_SCALE);
            SaveItem(index);
            ApplyAll();
            RefreshRow(index);
        }

        void NudgePosition(int index, float dx, float dy)
        {
            if (!ValidIndex(index)) return;
            Vector2 next = states[index].offset + new Vector2(dx, dy);
            next.x = Mathf.Clamp(next.x, -POS_LIMIT, POS_LIMIT);
            next.y = Mathf.Clamp(next.y, -POS_LIMIT, POS_LIMIT);
            states[index].offset = next;
            SaveItem(index);
            ApplyAll();
            RefreshRow(index);
        }

        void ResetItem(int index)
        {
            if (!ValidIndex(index)) return;
            ResetItemState(index);
            SaveItem(index);
            ApplyAll();
            RefreshRow(index);
        }

        public void ResetAll()
        {
            EnsurePrefsLoaded();
            if (items != null && states != null)
            {
                for (int i = 0; i < items.Count && i < states.Length; i++)
                {
                    ResetItemState(i);
                    SaveItem(i);
                }
            }
            s_Hidden = false;
            PlayerPrefs.SetInt(PrefHudHidden, 0);
            PlayerPrefs.Save();
            ApplyAll();
            RefreshPanel();
            Changed?.Invoke();
        }

        void ResetItemState(int index)
        {
            states[index].visible = true;
            states[index].scale = 1f;
            states[index].offset = Vector2.zero;
        }

        bool ValidIndex(int index)
        {
            return states != null && index >= 0 && index < states.Length && items != null && index < items.Count;
        }

        void SaveItem(int index)
        {
            if (!ValidIndex(index)) return;
            string id = items[index].id;
            ItemState st = states[index];
            PlayerPrefs.SetInt(VisibleKey(id), st.visible ? 1 : 0);
            PlayerPrefs.SetFloat(ScaleKey(id), st.scale);
            PlayerPrefs.SetFloat(XKey(id), st.offset.x);
            PlayerPrefs.SetFloat(YKey(id), st.offset.y);
            PlayerPrefs.Save();
        }

        // ---------------- apply / refresh ----------------

        void ApplyAll()
        {
            if (items == null || states == null) return;
            EnsurePrefsLoaded();
            bool hidden = s_Hidden;
            for (int i = 0; i < items.Count && i < states.Length; i++)
            {
                HudItem item = items[i];
                if (item == null || item.target == null) continue;
                ItemState st = states[i];
                bool show = st.visible && !hidden;
                if (item.target.gameObject.activeSelf != show)
                    item.target.gameObject.SetActive(show);
                item.target.anchoredPosition = st.basePos + st.offset;
                item.target.localScale = new Vector3(st.scale, st.scale, 1f);
            }
        }

        public void RefreshPanel()
        {
            if (panelStatusText != null)
                panelStatusText.text = HudHidden ? StatusHidden : StatusDefault;
            if (panelHideAllLabel != null)
                panelHideAllLabel.text = HudHidden ? "SHOW ALL GUI" : "HIDE ALL GUI";
            if (items == null || states == null) return;
            for (int i = 0; i < items.Count && i < states.Length; i++)
                RefreshRow(i);
        }

        void RefreshRow(int index)
        {
            if (!ValidIndex(index)) return;
            HudItem item = items[index];
            HudRow row = FindRow(item.id);
            if (row == null) return;
            ItemState st = states[index];
            if (row.visibleLabel != null) row.visibleLabel.text = st.visible ? "HIDE" : "SHOW";
            if (row.sizeValueText != null) row.sizeValueText.text = Mathf.RoundToInt(st.scale * 100f) + "%";
            if (row.xValueText != null) row.xValueText.text = FormatOffset(st.offset.x);
            if (row.yValueText != null) row.yValueText.text = FormatOffset(st.offset.y);
        }

        static string FormatOffset(float value)
        {
            int rounded = Mathf.RoundToInt(value);
            return (rounded >= 0 ? "+" : "") + rounded;
        }
    }
}
