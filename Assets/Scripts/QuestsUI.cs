using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the QUESTS panel: DAILY (3 slots, re-rolled every 24 h), WEEKLY (1
    // slot, re-rolled every 7 days) and ALL-TIME (5 levels per quest) tabs.
    public class QuestsUI : MonoBehaviour
    {
        public static QuestsUI Instance { get; private set; }

        public static bool AnyModalOpen
        {
            get { return Instance != null && Instance.PanelOpen; }
        }

        public enum Tab
        {
            DAILY = 0,
            WEEKLY = 1,
            ALLTIME = 2
        }

        [Serializable]
        public struct Card
        {
            public GameObject root;
            public Text title;
            public Text progress;
            public Text reward;
            public Text state;
            public Image barFill;
        }

        [Header("PANEL")]
        public GameObject panel;
        public Button openButton;
        public Button closeButton;
        public Text statusText;
        public Text cashText;

        [Header("TABS")]
        public Button dailyTab;
        public Button weeklyTab;
        public Button allTimeTab;
        public Image dailyTabImage;
        public Image weeklyTabImage;
        public Image allTimeTabImage;
        public GameObject dailyContent;
        public GameObject weeklyContent;
        public GameObject allTimeContent;

        [Header("CARDS")]
        public Card[] dailyCards;
        public Card weeklyCard;
        public Card[] allTimeCards;

        [Header("WALLET")]
        public CashLevelSystem wallet;

        public Tab ActiveTab { get; private set; } = Tab.DAILY;
        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }

        void Awake()
        {
            Instance = this;
            if (panel != null) panel.SetActive(false);
            if (openButton != null) openButton.onClick.AddListener(TogglePanel);
            if (closeButton != null) closeButton.onClick.AddListener(ClosePanel);
            if (openButton != null) openButton.onClick.AddListener(GameAudio.PlayUiClick);
            if (closeButton != null) closeButton.onClick.AddListener(GameAudio.PlayUiClick);
            if (dailyTab != null) dailyTab.onClick.AddListener(() => SetTab(Tab.DAILY));
            if (weeklyTab != null) weeklyTab.onClick.AddListener(() => SetTab(Tab.WEEKLY));
            if (allTimeTab != null) allTimeTab.onClick.AddListener(() => SetTab(Tab.ALLTIME));
            if (dailyTab != null) dailyTab.onClick.AddListener(GameAudio.PlayUiClick);
            if (weeklyTab != null) weeklyTab.onClick.AddListener(GameAudio.PlayUiClick);
            if (allTimeTab != null) allTimeTab.onClick.AddListener(GameAudio.PlayUiClick);
            Quests.EnsureLoaded();
        }

        void OnEnable()
        {
            Quests.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            Quests.Changed -= Refresh;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void TogglePanel()
        {
            if (PanelOpen) ClosePanel();
            else OpenPanel();
        }

        public void OpenPanel()
        {
            if (CassNetworkUI.Instance != null) CassNetworkUI.Instance.ForceCloseModals();
            OwnerMenuUI.ForceCloseAll();
            ScooterCustomise.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            CassTextField.ClearFocus();
            if (panel != null) panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (statusText != null)
            {
                statusText.text = "QUESTS PAY OUT AUTOMATICALLY - DAILY RESETS EVERY 24 H, WEEKLY EVERY 7 DAYS";
                statusText.color = new Color(1f, 1f, 1f, 0.6f);
            }
            SetTab(ActiveTab);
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
            if (Instance != null) Instance.ClosePanel();
        }

        public void SetTab(Tab tab)
        {
            ActiveTab = tab;
            if (dailyContent != null) dailyContent.SetActive(tab == Tab.DAILY);
            if (weeklyContent != null) weeklyContent.SetActive(tab == Tab.WEEKLY);
            if (allTimeContent != null) allTimeContent.SetActive(tab == Tab.ALLTIME);
            PaintTab(dailyTabImage, tab == Tab.DAILY);
            PaintTab(weeklyTabImage, tab == Tab.WEEKLY);
            PaintTab(allTimeTabImage, tab == Tab.ALLTIME);
            Refresh();
        }

        static void PaintTab(Image img, bool active)
        {
            if (img == null) return;
            img.color = active ? new Color(1f, 0.48f, 0.08f, 1f) : new Color(0.20f, 0.20f, 0.26f, 1f);
        }

        void Update()
        {
            if (!PanelOpen) return;
            CashLevelSystem w = ResolveWallet();
            if (cashText != null && w != null)
            {
                string cash = "CASH  $" + w.Cash.ToString("N0", CultureInfo.InvariantCulture);
                if (cashText.text != cash) cashText.text = cash;
            }
        }

        CashLevelSystem ResolveWallet()
        {
            if (wallet == null) wallet = FindFirstObjectByType<CashLevelSystem>();
            return wallet;
        }

        public void Refresh()
        {
            if (dailyCards != null)
            {
                QuestCard[] cards = Quests.GetDailyCards();
                for (int i = 0; i < dailyCards.Length; i++)
                {
                    Card ui = dailyCards[i];
                    bool show = i < cards.Length && cards[i].def != null;
                    if (ui.root != null) ui.root.SetActive(show);
                    if (!show) continue;
                    QuestCard c = cards[i];
                    PaintCard(ui, c.def.title, Quests.ProgressText(c.def.metric, c.progress, c.target),
                        "REWARD  " + c.def.RewardLabel, c.done ? "DONE" : "ACTIVE",
                        c.target > 0f ? c.progress / c.target : 0f, c.done);
                }
            }

            if (weeklyCard.root != null)
            {
                QuestCard wc = Quests.GetWeeklyCard();
                bool show = wc.def != null;
                weeklyCard.root.SetActive(show);
                if (show)
                {
                    PaintCard(weeklyCard, wc.def.title, Quests.ProgressText(wc.def.metric, wc.progress, wc.target),
                        "REWARD  " + wc.def.RewardLabel, wc.done ? "DONE - NEXT WEEK'S QUEST UNLOCKS AT WEEK RESET" : "THIS WEEK",
                        wc.target > 0f ? wc.progress / wc.target : 0f, wc.done);
                }
            }

            if (allTimeCards != null)
            {
                AllTimeCard[] at = Quests.GetAllTimeCards();
                for (int i = 0; i < allTimeCards.Length; i++)
                {
                    Card ui = allTimeCards[i];
                    bool show = i < at.Length && at[i].def != null;
                    if (ui.root != null) ui.root.SetActive(show);
                    if (!show) continue;
                    AllTimeCard c = at[i];
                    string state = c.maxed ? "MAXED 5/5" : "LEVEL " + (c.level + 1) + "/5";
                    string progress = c.maxed
                        ? "ALL 5 LEVELS COMPLETE"
                        : Quests.ProgressText(c.def.metric, c.current, c.target);
                    string reward;
                    if (c.maxed)
                    {
                        reward = string.IsNullOrEmpty(c.def.unlockCosmetic)
                            ? "ALL REWARDS CLAIMED"
                            : "TAG UNLOCKED: " + (Cosmetics.Find(c.def.unlockCosmetic) != null ? Cosmetics.Find(c.def.unlockCosmetic).name : c.def.unlockCosmetic);
                    }
                    else
                    {
                        int cash = c.def.levelCash != null && c.level < c.def.levelCash.Length ? c.def.levelCash[c.level] : 0;
                        reward = "NEXT: +$" + cash.ToString("N0", CultureInfo.InvariantCulture);
                        if (c.level == Quests.AllTimeLevels - 1 && !string.IsNullOrEmpty(c.def.unlockCosmetic))
                        {
                            CosmeticItem tag = Cosmetics.Find(c.def.unlockCosmetic);
                            reward += "  +  TAG: " + (tag != null ? tag.name : c.def.unlockCosmetic);
                        }
                    }
                    PaintCard(ui, c.def.title, progress, reward, state,
                        c.maxed ? 1f : (c.target > 0f ? c.current / c.target : 0f), c.maxed);
                }
            }

            CashLevelSystem w = ResolveWallet();
            if (cashText != null && w != null)
                cashText.text = "CASH  $" + w.Cash.ToString("N0", CultureInfo.InvariantCulture);
        }

        static void PaintCard(Card ui, string title, string progress, string reward, string state, float fill, bool done)
        {
            if (ui.title != null) ui.title.text = title;
            if (ui.progress != null) ui.progress.text = progress;
            if (ui.reward != null) ui.reward.text = reward;
            if (ui.state != null)
            {
                ui.state.text = state;
                ui.state.color = done ? new Color(0.45f, 0.9f, 0.5f, 1f) : new Color(1f, 0.72f, 0.3f, 1f);
            }
            if (ui.barFill != null)
            {
                ui.barFill.fillAmount = Mathf.Clamp01(fill);
                ui.barFill.color = done ? new Color(0.35f, 0.9f, 0.45f, 1f) : new Color(1f, 0.48f, 0.08f, 1f);
            }
        }
    }
}
