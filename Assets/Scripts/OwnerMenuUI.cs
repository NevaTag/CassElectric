using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Runtime-built owner console on HUD_CANVAS. Visible only while the logged-in
    // PlayFab id matches CassNetwork.OwnerPlayFabId; every action goes through
    // CassNetwork.SendOwnerAction so the same lock holds on the receiving clients.
    public class OwnerMenuUI : MonoBehaviour
    {
        public const int CashSmall = 1000;
        public const int CashMedium = 10000;
        public const int CashLarge = 100000;

        static readonly Color Orange = new Color(1f, 0.48f, 0.08f, 1f);
        static readonly Color PanelBg = new Color(0.06f, 0.06f, 0.09f, 0.97f);
        static readonly Color ButtonBg = new Color(0.20f, 0.20f, 0.26f, 1f);
        static readonly Color ButtonHi = new Color(0.32f, 0.32f, 0.40f, 1f);
        static readonly Color ButtonLo = new Color(0.14f, 0.14f, 0.18f, 1f);
        static readonly Color Dim = new Color(0f, 0f, 0f, 0.74f);

        struct OwnerTarget
        {
            public string name;
            public string playFabId;
            public int actorNumber;
        }

        public static OwnerMenuUI Instance { get; private set; }

        public static bool AnyModalOpen
        {
            get { return Instance != null && Instance.PanelOpen; }
        }

        public bool PanelOpen
        {
            get { return panel != null && panel.activeSelf; }
        }

        public CassNetwork network;
        public Button ownerButton;
        public Text ownerButtonLabel;
        public GameObject panel;
        public Text targetText;
        public Text cosmeticText;
        public Text partText;
        public Text statusText;
        public Text muteButtonLabel;
        public Button targetPrevButton;
        public Button targetNextButton;
        public Button cashSmallButton;
        public Button cashMediumButton;
        public Button cashLargeButton;
        public Button cosmeticPrevButton;
        public Button cosmeticNextButton;
        public Button grantCosmeticButton;
        public Button partPrevButton;
        public Button partNextButton;
        public Button grantPartButton;
        public Button kickButton;
        public Button banButton;
        public Button muteButton;
        public Button closeButton;

        readonly List<OwnerTarget> targets = new List<OwnerTarget>();
        int targetIndex;
        int cosmeticIndex;
        int partIndex;
        string statusMessage = "";
        bool built;
        bool subscribed;

        public int TargetIndex { get { return targetIndex; } }
        public int CosmeticIndex { get { return cosmeticIndex; } }
        public int PartIndex { get { return partIndex; } }
        public int TargetCount { get { return targets.Count; } }
        public string StatusMessage { get { return statusMessage; } }

        public static OwnerMenuUI EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject hud = GameObject.Find("HUD_CANVAS");
            if (hud == null) return null;
            OwnerMenuUI existing = hud.GetComponent<OwnerMenuUI>();
            if (existing != null) return existing;
            return hud.AddComponent<OwnerMenuUI>();
        }

        void Awake()
        {
            Instance = this;
            Init();
        }

        void OnDestroy()
        {
            if (network != null) network.StateChanged -= Refresh;
            if (Instance == this) Instance = null;
        }

        void Init()
        {
            if (built) return;
            built = true;
            Font font = ResolveFont();
            BuildUi(font);
            BindNetwork();
            statusMessage = "OWNER CONSOLE - SELECT A TARGET";
            Refresh();
        }

        void BindNetwork()
        {
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            if (network != null && !subscribed)
            {
                network.StateChanged += Refresh;
                subscribed = true;
            }
        }

        void Update()
        {
            // CassNetwork may awaken after the HUD canvas; latch onto it when it appears.
            if (network == null) BindNetwork();
        }

        static Font ResolveFont()
        {
            CassNetworkUI netUi = FindFirstObjectByType<CassNetworkUI>();
            if (netUi != null && netUi.voiceButtonLabel != null && netUi.voiceButtonLabel.font != null)
                return netUi.voiceButtonLabel.font;
            GameObject hud = GameObject.Find("HUD_CANVAS");
            if (hud != null)
            {
                Text any = hud.GetComponentInChildren<Text>(true);
                if (any != null && any.font != null) return any.font;
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ---------------- UI construction ----------------

        static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static RectTransform Stretch(RectTransform rt, float left, float top, float right, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image NewImage(string name, Transform parent, Color color)
        {
            RectTransform rt = NewRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text NewText(string name, Transform parent, string content, int size, Color color, TextAnchor align, Font font)
        {
            RectTransform rt = NewRect(name, parent);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeButton(string name, Transform parent, string label, Font font, int fontSize,
            Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, out Text labelText)
        {
            RectTransform rt = NewRect(name, parent);
            Place(rt, anchor, pivot, pos, size);

            Image img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = true;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = btn.colors;
            cb.normalColor = ButtonBg;
            cb.highlightedColor = ButtonHi;
            cb.pressedColor = ButtonLo;
            cb.selectedColor = ButtonBg;
            cb.disabledColor = new Color(0.12f, 0.12f, 0.14f, 0.6f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            btn.colors = cb;

            labelText = NewText(name + "_LABEL", rt, label, fontSize, Color.white, TextAnchor.MiddleCenter, font);
            Stretch(labelText.rectTransform, 6f, 4f, 6f, 4f);
            return btn;
        }

        static void Hook(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.AddListener(GameAudio.PlayUiClick);
            button.onClick.AddListener(action);
        }

        void BuildUi(Font font)
        {
            Transform root = transform;

            // HUD button: top-right under the social bar.
            Text ownerLabel;
            ownerButton = MakeButton("BTN_OWNER", root, "OWNER", font, 22,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -86f), new Vector2(170f, 50f), out ownerLabel);
            ownerButtonLabel = ownerLabel;
            Hook(ownerButton, TogglePanel);
            ownerButton.gameObject.SetActive(false);

            // Full-screen modal panel.
            panel = NewRect("OWNER_PANEL", root).gameObject;
            Stretch((RectTransform)panel.transform, 0f, 0f, 0f, 0f);

            Image dim = NewImage("DIM", panel.transform, Dim);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            dim.raycastTarget = true;

            Image box = NewImage("PANEL", panel.transform, PanelBg);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 820f));
            box.raycastTarget = true;

            Image accent = NewImage("ACCENT", box.transform, Orange);
            Place(accent.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(980f, 6f));

            Text title = NewText("TITLE", box.transform, "OWNER CONSOLE", 44, Color.white, TextAnchor.MiddleCenter, font);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(520f, 62f));

            Text ownerTag = NewText("OWNER_TAG", box.transform, "LOCKED TO " + CassNetwork.OwnerPlayFabId, 16,
                new Color(1f, 0.72f, 0.3f, 0.9f), TextAnchor.MiddleLeft, font);
            Place(ownerTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -28f), new Vector2(420f, 24f));

            Text closeLabel;
            closeButton = MakeButton("BTN_OWNER_CLOSE", box.transform, "X", font, 26,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(54f, 54f), out closeLabel);
            Hook(closeButton, ClosePanel);

            // Target selector row.
            Text targetLabel = NewText("TARGET_LABEL", box.transform, "TARGET", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(targetLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -102f), new Vector2(300f, 24f));

            targetText = NewText("TARGET_NAME", box.transform, "NO TARGET", 26, Color.white, TextAnchor.MiddleLeft, font);
            Place(targetText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -128f), new Vector2(558f, 44f));

            Text targetPrevLabel, targetNextLabel;
            targetPrevButton = MakeButton("BTN_TARGET_PREV", box.transform, "< TARGET", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(612f, -128f), new Vector2(150f, 48f), out targetPrevLabel);
            targetNextButton = MakeButton("BTN_TARGET_NEXT", box.transform, "TARGET >", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(774f, -128f), new Vector2(162f, 48f), out targetNextLabel);
            Hook(targetPrevButton, SelectPrevTarget);
            Hook(targetNextButton, SelectNextTarget);

            // Cash grants.
            Text cashLabel = NewText("CASH_LABEL", box.transform, "GRANT CASH", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(cashLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -196f), new Vector2(300f, 24f));

            Text cashSmallLabel, cashMediumLabel, cashLargeLabel;
            cashSmallButton = MakeButton("BTN_GRANT_CASH_1K", box.transform, "+$1,000", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -224f), new Vector2(212f, 54f), out cashSmallLabel);
            cashMediumButton = MakeButton("BTN_GRANT_CASH_10K", box.transform, "+$10,000", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(264f, -224f), new Vector2(212f, 54f), out cashMediumLabel);
            cashLargeButton = MakeButton("BTN_GRANT_CASH_100K", box.transform, "+$100,000", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(484f, -224f), new Vector2(212f, 54f), out cashLargeLabel);
            Hook(cashSmallButton, () => GrantCash(CashSmall));
            Hook(cashMediumButton, () => GrantCash(CashMedium));
            Hook(cashLargeButton, () => GrantCash(CashLarge));

            // Cosmetic grant row.
            Text cosmeticLabel = NewText("COSMETIC_LABEL", box.transform, "COSMETIC", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(cosmeticLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -300f), new Vector2(300f, 24f));

            cosmeticText = NewText("COSMETIC_NAME", box.transform, "-", 24, Color.white, TextAnchor.MiddleLeft, font);
            Place(cosmeticText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -326f), new Vector2(526f, 44f));

            Text cosmeticPrevLabel, cosmeticNextLabel, grantCosmeticLabel;
            cosmeticPrevButton = MakeButton("BTN_COSMETIC_PREV", box.transform, "<", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(580f, -326f), new Vector2(64f, 48f), out cosmeticPrevLabel);
            cosmeticNextButton = MakeButton("BTN_COSMETIC_NEXT", box.transform, ">", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(652f, -326f), new Vector2(64f, 48f), out cosmeticNextLabel);
            grantCosmeticButton = MakeButton("BTN_GRANT_COSMETIC", box.transform, "GRANT COSMETIC", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(724f, -326f), new Vector2(212f, 48f), out grantCosmeticLabel);
            Hook(cosmeticPrevButton, SelectPrevCosmetic);
            Hook(cosmeticNextButton, SelectNextCosmetic);
            Hook(grantCosmeticButton, GrantSelectedCosmetic);

            // Scooter part grant row.
            Text partLabel = NewText("PART_LABEL", box.transform, "SCOOTER PART", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(partLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -392f), new Vector2(300f, 24f));

            partText = NewText("PART_NAME", box.transform, "-", 24, Color.white, TextAnchor.MiddleLeft, font);
            Place(partText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -418f), new Vector2(526f, 44f));

            Text partPrevLabel, partNextLabel, grantPartLabel;
            partPrevButton = MakeButton("BTN_PART_PREV", box.transform, "<", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(580f, -418f), new Vector2(64f, 48f), out partPrevLabel);
            partNextButton = MakeButton("BTN_PART_NEXT", box.transform, ">", font, 26,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(652f, -418f), new Vector2(64f, 48f), out partNextLabel);
            grantPartButton = MakeButton("BTN_GRANT_PART", box.transform, "GRANT PART", font, 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(724f, -418f), new Vector2(212f, 48f), out grantPartLabel);
            Hook(partPrevButton, SelectPrevPart);
            Hook(partNextButton, SelectNextPart);
            Hook(grantPartButton, GrantSelectedPart);

            // Moderation row.
            Text modLabel = NewText("MOD_LABEL", box.transform, "MODERATION", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(modLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -484f), new Vector2(300f, 24f));

            Text kickLabel, banLabel;
            kickButton = MakeButton("BTN_OWNER_KICK", box.transform, "KICK", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -512f), new Vector2(212f, 54f), out kickLabel);
            banButton = MakeButton("BTN_OWNER_BAN", box.transform, "BAN", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(264f, -512f), new Vector2(212f, 54f), out banLabel);
            muteButton = MakeButton("BTN_OWNER_MUTE", box.transform, "MUTE", font, 24,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(484f, -512f), new Vector2(212f, 54f), out muteButtonLabel);
            Hook(kickButton, KickSelected);
            Hook(banButton, BanSelected);
            Hook(muteButton, ToggleMuteSelected);

            // Status readout.
            Text statusLabel = NewText("STATUS_LABEL", box.transform, "STATUS", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            Place(statusLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -590f), new Vector2(300f, 24f));

            statusText = NewText("OWNER_STATUS", box.transform, "", 21, new Color(1f, 0.78f, 0.4f, 1f), TextAnchor.UpperLeft, font);
            Place(statusText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -618f), new Vector2(892f, 160f));
            statusText.lineSpacing = 1.12f;

            panel.SetActive(false);
        }

        // ---------------- panel lifecycle ----------------

        public void TogglePanel()
        {
            if (PanelOpen) ClosePanel();
            else OpenPanel();
        }

        public void OpenPanel()
        {
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            if (network == null || !network.IsOwner || panel == null) return;
            if (CassNetworkUI.Instance != null) CassNetworkUI.Instance.ForceCloseModals();
            ScooterCustomise.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            CassTextField.ClearFocus();
            RebuildTargets();
            panel.transform.SetAsLastSibling();
            panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Refresh();
        }

        public void ClosePanel()
        {
            if (panel != null) panel.SetActive(false);
            if (!PauseMenu.IsPaused && !CassNetworkUI.AnyModalOpen && !CassTextField.AnyFocused)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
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

        // ---------------- target list ----------------

        void RebuildTargets()
        {
            string keepPf = "";
            int keepActor = 0;
            if (targets.Count > 0 && targetIndex >= 0 && targetIndex < targets.Count)
            {
                keepPf = targets[targetIndex].playFabId;
                keepActor = targets[targetIndex].actorNumber;
            }

            targets.Clear();
            if (network != null)
            {
                string localPf = !string.IsNullOrEmpty(network.PlayFabId) ? network.PlayFabId : PlayerPrefs.GetString(CassNetwork.PlayFabIdPrefKey, "");
                int localActor = PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                string localName = string.IsNullOrEmpty(network.LocalPlayerName) ? "YOU" : network.LocalPlayerName;
                targets.Add(new OwnerTarget
                {
                    name = localName + (localActor > 0 ? " (YOU)" : " (LOCAL)"),
                    playFabId = localPf,
                    actorNumber = localActor
                });

                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
                {
                    List<Photon.Realtime.Player> players = new List<Photon.Realtime.Player>(PhotonNetwork.CurrentRoom.Players.Values);
                    players.Sort((a, b) => (a != null ? a.ActorNumber : 0).CompareTo(b != null ? b.ActorNumber : 0));
                    for (int i = 0; i < players.Count; i++)
                    {
                        Photon.Realtime.Player p = players[i];
                        if (p == null || p.IsLocal) continue;
                        string nick = string.IsNullOrEmpty(p.NickName) ? ("PLAYER" + p.ActorNumber) : p.NickName;
                        targets.Add(new OwnerTarget
                        {
                            name = nick,
                            playFabId = network.GetPlayerPlayFabId(p),
                            actorNumber = p.ActorNumber
                        });
                    }
                }
            }

            int found = -1;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!string.IsNullOrEmpty(keepPf) &&
                    string.Equals(targets[i].playFabId, keepPf, StringComparison.OrdinalIgnoreCase))
                {
                    found = i;
                    break;
                }
                if (string.IsNullOrEmpty(keepPf) && keepActor > 0 && targets[i].actorNumber == keepActor)
                {
                    found = i;
                    break;
                }
            }
            if (found >= 0) targetIndex = found;
            if (targets.Count == 0) targetIndex = 0;
            else targetIndex = Mathf.Clamp(targetIndex, 0, targets.Count - 1);
        }

        OwnerTarget CurrentTarget
        {
            get
            {
                if (targets.Count == 0 || targetIndex < 0 || targetIndex >= targets.Count) return default(OwnerTarget);
                return targets[targetIndex];
            }
        }

        public void SelectPrevTarget()
        {
            RebuildTargets();
            if (targets.Count == 0) return;
            targetIndex = (targetIndex - 1 + targets.Count) % targets.Count;
            statusMessage = "TARGET: " + TargetLabel(CurrentTarget);
            Refresh();
        }

        public void SelectNextTarget()
        {
            RebuildTargets();
            if (targets.Count == 0) return;
            targetIndex = (targetIndex + 1) % targets.Count;
            statusMessage = "TARGET: " + TargetLabel(CurrentTarget);
            Refresh();
        }

        public void SelectPrevCosmetic()
        {
            int count = Mathf.Max(1, Cosmetics.Count);
            cosmeticIndex = (Mathf.Clamp(cosmeticIndex, 0, count - 1) - 1 + count) % count;
            Refresh();
        }

        public void SelectNextCosmetic()
        {
            int count = Mathf.Max(1, Cosmetics.Count);
            cosmeticIndex = (Mathf.Clamp(cosmeticIndex, 0, count - 1) + 1) % count;
            Refresh();
        }

        public void SelectPrevPart()
        {
            int count = ScooterUpgrades.Catalogue != null ? ScooterUpgrades.Catalogue.Length : 0;
            if (count <= 0) return;
            partIndex = (Mathf.Clamp(partIndex, 0, count - 1) - 1 + count) % count;
            Refresh();
        }

        public void SelectNextPart()
        {
            int count = ScooterUpgrades.Catalogue != null ? ScooterUpgrades.Catalogue.Length : 0;
            if (count <= 0) return;
            partIndex = (Mathf.Clamp(partIndex, 0, count - 1) + 1) % count;
            Refresh();
        }

        static string TargetLabel(OwnerTarget target)
        {
            string pf = string.IsNullOrEmpty(target.playFabId) ? "NO PLAYFAB ID" : target.playFabId;
            string actor = target.actorNumber > 0 ? " #" + target.actorNumber : "";
            return (string.IsNullOrEmpty(target.name) ? "PLAYER" : target.name) + "  [" + pf + "]" + actor;
        }

        // ---------------- owner actions ----------------

        bool RequireOwner()
        {
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            if (network == null || !network.IsOwner)
            {
                statusMessage = "OWNER LOCKED - PLAYFAB ID NOT AUTHORISED";
                Refresh();
                return false;
            }
            RebuildTargets();
            return true;
        }

        public void GrantCash(int amount)
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            if (string.IsNullOrEmpty(target.playFabId))
            {
                statusMessage = "TARGET NOT READY - NO PLAYFAB ID";
                Refresh();
                return;
            }
            bool ok = network.SendOwnerAction("grantcash", target.playFabId, null, amount, target.actorNumber);
            statusMessage = ok
                ? "CASH +$" + Mathf.Clamp(amount, 0, CassNetwork.MaxOwnerCashGrant).ToString("N0") + " -> " + TargetLabel(target)
                : "CASH GRANT REJECTED";
            Refresh();
        }

        public void GrantSelectedCosmetic()
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            CosmeticItem item = Cosmetics.Count > 0 ? Cosmetics.At(cosmeticIndex) : null;
            if (item == null) { statusMessage = "NO COSMETIC CATALOGUE"; Refresh(); return; }
            if (string.IsNullOrEmpty(target.playFabId)) { statusMessage = "TARGET NOT READY - NO PLAYFAB ID"; Refresh(); return; }
            bool ok = network.SendOwnerAction("grantcosmetic", target.playFabId, item.id, 0, target.actorNumber);
            statusMessage = ok
                ? "COSMETIC " + item.id + " -> " + TargetLabel(target)
                : "COSMETIC GRANT REJECTED";
            Refresh();
        }

        public void GrantSelectedPart()
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            UpgradeItem item = null;
            if (ScooterUpgrades.Catalogue != null && ScooterUpgrades.Catalogue.Length > 0)
                item = ScooterUpgrades.Catalogue[Mathf.Clamp(partIndex, 0, ScooterUpgrades.Catalogue.Length - 1)];
            if (item == null) { statusMessage = "NO PART CATALOGUE"; Refresh(); return; }
            if (string.IsNullOrEmpty(target.playFabId)) { statusMessage = "TARGET NOT READY - NO PLAYFAB ID"; Refresh(); return; }
            bool ok = network.SendOwnerAction("grantpart", target.playFabId, item.id, 0, target.actorNumber);
            statusMessage = ok
                ? "PART " + item.id + " -> " + TargetLabel(target)
                : "PART GRANT REJECTED";
            Refresh();
        }

        public void KickSelected()
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            if (string.IsNullOrEmpty(target.playFabId) && target.actorNumber <= 0)
            {
                statusMessage = "TARGET NOT READY";
                Refresh();
                return;
            }
            bool ok = network.SendOwnerAction("kick", target.playFabId, null, 0, target.actorNumber);
            statusMessage = ok ? "KICKED " + TargetLabel(target) : "KICK REJECTED";
            Refresh();
        }

        public void BanSelected()
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            if (string.IsNullOrEmpty(target.playFabId))
            {
                statusMessage = "TARGET NOT READY - NO PLAYFAB ID";
                Refresh();
                return;
            }
            bool ok = network.SendOwnerAction("ban", target.playFabId, null, 0, target.actorNumber);
            statusMessage = ok ? "BANNED " + TargetLabel(target) : "BAN REJECTED";
            Refresh();
        }

        public void ToggleMuteSelected()
        {
            if (!RequireOwner()) return;
            OwnerTarget target = CurrentTarget;
            if (string.IsNullOrEmpty(target.playFabId) && target.actorNumber <= 0)
            {
                statusMessage = "TARGET NOT READY";
                Refresh();
                return;
            }
            bool muted = network.IsMutedPlayFabId(target.playFabId) ||
                         (target.actorNumber > 0 && network.IsActorMuted(target.actorNumber));
            string action = muted ? "unmute" : "mute";
            bool ok = network.SendOwnerAction(action, target.playFabId, null, 0, target.actorNumber);
            statusMessage = ok
                ? (muted ? "UNMUTED " : "MUTED ") + TargetLabel(target)
                : (muted ? "UNMUTE REJECTED" : "MUTE REJECTED");
            Refresh();
        }

        // ---------------- refresh ----------------

        public void Refresh()
        {
            if (network == null) BindNetwork();
            bool owner = network != null && network.IsOwner;
            if (ownerButton != null && ownerButton.gameObject.activeSelf != owner)
                ownerButton.gameObject.SetActive(owner);
            if (!owner && panel != null && panel.activeSelf)
                panel.SetActive(false);
            if (panel == null || !panel.activeSelf) return;

            RebuildTargets();
            if (targetText != null)
                targetText.text = targets.Count > 0
                    ? TargetLabel(CurrentTarget) + "   (" + (targetIndex + 1) + "/" + targets.Count + ")"
                    : "NO TARGET";
            if (cosmeticText != null)
            {
                if (Cosmetics.Count > 0)
                {
                    CosmeticItem item = Cosmetics.At(Mathf.Clamp(cosmeticIndex, 0, Cosmetics.Count - 1));
                    cosmeticText.text = item.id + "  " + item.name + (Cosmetics.IsOwned(item.id) ? "  [OWNED]" : "");
                }
                else cosmeticText.text = "NO COSMETIC CATALOGUE";
            }
            if (partText != null)
            {
                if (ScooterUpgrades.Catalogue != null && ScooterUpgrades.Catalogue.Length > 0)
                {
                    UpgradeItem item = ScooterUpgrades.Catalogue[Mathf.Clamp(partIndex, 0, ScooterUpgrades.Catalogue.Length - 1)];
                    partText.text = item.id + "  " + item.name + (ScooterUpgrades.IsOwned(item.id) ? "  [OWNED]" : "");
                }
                else partText.text = "NO PART CATALOGUE";
            }
            if (muteButtonLabel != null && network != null)
            {
                OwnerTarget target = CurrentTarget;
                bool muted = network.IsMutedPlayFabId(target.playFabId) ||
                             (target.actorNumber > 0 && network.IsActorMuted(target.actorNumber));
                muteButtonLabel.text = muted ? "UNMUTE" : "MUTE";
            }
            if (statusText != null)
            {
                string line = !string.IsNullOrEmpty(statusMessage) ? statusMessage : "READY";
                if (network != null && !string.IsNullOrEmpty(network.LastOwnerAction))
                    line += "\nLAST: " + network.LastOwnerAction;
                if (network != null)
                    line += "\nAPPLIED " + network.OwnerActionsApplied + "  REJECTED " + network.RejectedOwnerEvents +
                            "  CASH " + network.OwnerCashGrants + "  COSMETICS " + network.OwnerCosmeticGrants +
                            "  PARTS " + network.OwnerPartGrants;
                statusText.text = line;
            }
        }
    }
}
