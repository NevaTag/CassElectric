using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the ROOM / CHAT / VOICE HUD buttons and the ROOM + CHAT panels.
    // Sits on HUD_CANVAS next to PauseMenu. While a panel is open (or a text field
    // is focused) gameplay input is blocked through BlocksGameplay and the cursor
    // is released for typing.
    public class CassNetworkUI : MonoBehaviour
    {
        public const int ChatVisibleLines = 13;

        public static CassNetworkUI Instance { get; private set; }
        public static bool AnyModalOpen
        {
            get
            {
                return (Instance != null && Instance.ModalOpen) || ScooterCustomise.AnyModalOpen || HudCustomiser.AnyModalOpen || StoreUI.AnyModalOpen || CosmeticsUI.AnyModalOpen || QuestsUI.AnyModalOpen || OwnerMenuUI.AnyModalOpen;
            }
        }
        public static bool BlocksGameplay
        {
            get { return AnyModalOpen || CassTextField.AnyFocused; }
        }

        [Header("NETWORK")]
        public CassNetwork network;

        [Header("HUD BUTTONS")]
        public Button roomButton;
        public Button chatButton;
        public Button voiceButton;
        public Text voiceButtonLabel;

        [Header("ROOM PANEL")]
        public GameObject roomPanel;
        public CassTextField roomField;
        public Button customRoomButton;
        public Button randomRoomButton;
        public Button leaveRoomButton;
        public Button roomCloseButton;
        public Text roomStatusText;
        public Text roomCodeText;
        public Text roomPlayersText;

        [Header("CHAT PANEL")]
        public GameObject chatPanel;
        public Text chatLogText;
        public CassTextField chatField;
        public Button chatSendButton;
        public Button chatCloseButton;

        public bool ModalOpen
        {
            get
            {
                return (roomPanel != null && roomPanel.activeSelf) ||
                       (chatPanel != null && chatPanel.activeSelf);
            }
        }

        readonly List<string> chatView = new List<string>();

        void Awake()
        {
            Instance = this;
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            OwnerMenuUI.EnsureInstance();

            if (roomPanel != null) roomPanel.SetActive(false);
            if (chatPanel != null) chatPanel.SetActive(false);

            Hook(roomButton, ToggleRoomPanel);
            Hook(chatButton, ToggleChatPanel);
            Hook(voiceButton, ToggleVoice);
            Hook(customRoomButton, JoinCustomFromField);
            Hook(randomRoomButton, JoinRandom);
            Hook(leaveRoomButton, LeaveRoom);
            Hook(roomCloseButton, ClosePanels);
            Hook(chatSendButton, SendChatNow);
            Hook(chatCloseButton, ClosePanels);

            if (roomField != null) roomField.onSubmit = OnRoomFieldSubmit;
            if (chatField != null) chatField.onSubmit = OnChatFieldSubmit;
        }

        void Start()
        {
            Subscribe();
            chatView.Clear();
            if (network != null)
            {
                int start = Mathf.Max(0, network.ChatLog.Count - 80);
                for (int i = start; i < network.ChatLog.Count; i++) chatView.Add(network.ChatLog[i]);
            }
            Refresh();
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (Instance == this) Instance = null;
        }

        void Subscribe()
        {
            if (network == null) return;
            network.StateChanged -= Refresh;
            network.StateChanged += Refresh;
            network.ChatLineAdded -= AppendChatLine;
            network.ChatLineAdded += AppendChatLine;
        }

        void Unsubscribe()
        {
            if (network == null) return;
            network.StateChanged -= Refresh;
            network.ChatLineAdded -= AppendChatLine;
        }

        void Hook(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.AddListener(GameAudio.PlayUiClick);
            button.onClick.AddListener(action);
        }

        // ---------------- panel open / close ----------------

        public void ToggleRoomPanel()
        {
            if (ModalOpen && roomPanel != null && roomPanel.activeSelf) ClosePanels();
            else OpenRoomPanel();
        }

        public void ToggleChatPanel()
        {
            if (ModalOpen && chatPanel != null && chatPanel.activeSelf) ClosePanels();
            else OpenChatPanel();
        }

        public void OpenRoomPanel()
        {
            CassTextField.ClearFocus();
            ScooterCustomise.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            OwnerMenuUI.ForceCloseAll();
            if (chatPanel != null) chatPanel.SetActive(false);
            if (roomPanel != null) roomPanel.SetActive(true);
            ReleaseCursor();
            Refresh();
        }

        public void OpenChatPanel()
        {
            CassTextField.ClearFocus();
            ScooterCustomise.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            OwnerMenuUI.ForceCloseAll();
            if (roomPanel != null) roomPanel.SetActive(false);
            if (chatPanel != null) chatPanel.SetActive(true);
            ReleaseCursor();
            RefreshChatLog();
            Refresh();
        }

        public void ClosePanels()
        {
            bool wasOpen = ModalOpen || CassTextField.AnyFocused;
            ForceCloseModals();
            if (wasOpen) LockCursorIfPlaying();
        }

        public void ForceCloseModals()
        {
            CassTextField.ClearFocus();
            OwnerMenuUI.ForceCloseAll();
            if (roomPanel != null) roomPanel.SetActive(false);
            if (chatPanel != null) chatPanel.SetActive(false);
        }

        // Called by PauseMenu.Update on ESC. Returns true when a social or customise panel consumed it.
        public static bool CloseModalOnEscape()
        {
            if (OwnerMenuUI.CloseModalOnEscape()) return true;
            if (CosmeticsUI.CloseModalOnEscape()) return true;
            if (QuestsUI.CloseModalOnEscape()) return true;
            if (StoreUI.CloseModalOnEscape()) return true;
            if (HudCustomiser.CloseModalOnEscape()) return true;
            if (ScooterCustomise.CloseModalOnEscape()) return true;
            if (Instance == null || !Instance.ModalOpen) return false;
            Instance.ClosePanels();
            return true;
        }

        public static void ForceCloseAll()
        {
            OwnerMenuUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            StoreUI.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            ScooterCustomise.ForceCloseAll();
            if (Instance != null) Instance.ForceCloseModals();
        }

        static void ReleaseCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        static void LockCursorIfPlaying()
        {
            if (PauseMenu.IsPaused) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // ---------------- actions ----------------

        public void JoinCustomFromField()
        {
            string raw = roomField != null ? roomField.Text : "";
            OnRoomFieldSubmit(raw);
        }

        void OnRoomFieldSubmit(string raw)
        {
            if (network == null) return;
            string code = CassNetwork.NormalizeRoomName(raw);
            network.JoinCustomRoom(code);
            if (!string.IsNullOrEmpty(code) && roomField != null) roomField.SetFocus(false);
            Refresh();
        }

        public void JoinRandom()
        {
            if (network == null) return;
            network.JoinRandomRoom();
            if (roomField != null) roomField.SetFocus(false);
            Refresh();
        }

        public void LeaveRoom()
        {
            if (network == null) return;
            network.LeaveRoom();
            Refresh();
        }

        public void SendChatNow()
        {
            if (chatField != null) OnChatFieldSubmit(chatField.Text);
        }

        void OnChatFieldSubmit(string raw)
        {
            if (network == null) return;
            if (network.SendChat(raw) && chatField != null) chatField.Clear();
        }

        public void ToggleVoice()
        {
            if (network == null) return;
            network.ToggleVoiceMute();
            Refresh();
        }

        // ---------------- view refresh ----------------

        public void Refresh()
        {
            if (network == null) return;

            if (voiceButtonLabel != null)
                voiceButtonLabel.text = network.VoiceMuted ? "VOICE: MUTED" : "VOICE: ON";

            if (roomStatusText != null)
            {
                string statusText = network.Status;
                if (!string.IsNullOrEmpty(network.CloudStatus) && network.CloudStatus != "OFFLINE")
                    statusText += "\nCLOUD: " + network.CloudStatus;
                if (network.LoginBlockedByPlayerCreation)
                    statusText += " - ENABLE ANONYMOUS LOGIN IN PLAYFAB > SETTINGS > API FEATURES";
                roomStatusText.text = statusText;
            }

            if (roomCodeText != null)
                roomCodeText.text = "ROOM CODE: " + (network.InRoom ? network.RoomCode : "—");

            if (roomPlayersText != null)
                roomPlayersText.text = network.BuildPlayerListText();

            if (leaveRoomButton != null)
                leaveRoomButton.interactable = network.InRoom;
        }

        void AppendChatLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            chatView.Add(line);
            while (chatView.Count > 80) chatView.RemoveAt(0);
            RefreshChatLog();
        }

        void RefreshChatLog()
        {
            if (chatLogText == null) return;
            int start = Mathf.Max(0, chatView.Count - ChatVisibleLines);
            chatLogText.text = string.Join("\n", chatView.GetRange(start, chatView.Count - start).ToArray());
        }
    }
}
