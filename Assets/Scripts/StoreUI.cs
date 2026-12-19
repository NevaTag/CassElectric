using System;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the STORE panel: the side button on the HUD, the four part sections,
    // the buy buttons and the wallet readout. Parts are bought with the rider's
    // cash and the buffs they carry stack on top of the pause-menu settings.
    public class StoreUI : MonoBehaviour
    {
        public static StoreUI Instance { get; private set; }

        public static bool AnyModalOpen
        {
            get { return Instance != null && Instance.PanelOpen; }
        }

        [Serializable]
        public struct Row
        {
            public string id;
            public Text nameText;
            public Text effectText;
            public Text priceText;
            public Button buyButton;
            public Text buyLabel;
            public Image buyImage;
        }

        [Header("PANEL")]
        public GameObject panel;
        public Button openButton;
        public Button closeButton;
        public Text cashText;
        public Text statusText;
        public Text buildSummaryText;

        [Header("ROWS")]
        public Row[] rows;

        [Header("WALLET")]
        public CashLevelSystem wallet;

        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }

        int lastCash = -1;
        int lastOwnedCount = -1;

        void Awake()
        {
            Instance = this;
            if (panel != null) panel.SetActive(false);
            if (openButton != null) openButton.onClick.AddListener(TogglePanel);
            if (closeButton != null) closeButton.onClick.AddListener(ClosePanel);
            if (openButton != null) openButton.onClick.AddListener(GameAudio.PlayUiClick);
            if (closeButton != null) closeButton.onClick.AddListener(GameAudio.PlayUiClick);

            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    if (rows[i].buyButton == null) continue;
                    string id = rows[i].id;
                    rows[i].buyButton.onClick.AddListener(() => Buy(id));
                }
            }
            ScooterUpgrades.EnsureLoaded();
        }

        void OnEnable()
        {
            ScooterUpgrades.Changed += OnUpgradesChanged;
            GameSettings.Changed += OnUpgradesChanged;
            Refresh();
        }

        void OnDisable()
        {
            ScooterUpgrades.Changed -= OnUpgradesChanged;
            GameSettings.Changed -= OnUpgradesChanged;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnUpgradesChanged()
        {
            lastOwnedCount = -1;
            Refresh();
        }

        void Update()
        {
            if (!PanelOpen) return;
            int cash = ResolveWallet() != null ? ResolveWallet().Cash : 0;
            if (cash != lastCash) Refresh();
        }

        CashLevelSystem ResolveWallet()
        {
            if (wallet == null) wallet = FindFirstObjectByType<CashLevelSystem>();
            return wallet;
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
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            CassTextField.ClearFocus();
            if (panel != null) panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetStatus("PARTS FITTED STAY ON THE SCOOTER", new Color(1f, 1f, 1f, 0.7f));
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

        void Buy(string id)
        {
            string message;
            PurchaseResult result = ScooterUpgrades.Buy(id, ResolveWallet(), out message);
            switch (result)
            {
                case PurchaseResult.BOUGHT:
                    SetStatus(message, new Color(0.45f, 0.9f, 0.5f, 1f));
                    break;
                case PurchaseResult.ALREADY_OWNED:
                    SetStatus(message, new Color(1f, 0.72f, 0.3f, 1f));
                    break;
                case PurchaseResult.TOO_EXPENSIVE:
                    SetStatus(message, new Color(1f, 0.35f, 0.3f, 1f));
                    break;
                default:
                    SetStatus(message, new Color(1f, 0.35f, 0.3f, 1f));
                    break;
            }
            lastCash = -1;
            Refresh();
        }

        void SetStatus(string text, Color colour)
        {
            if (statusText == null) return;
            statusText.text = text;
            statusText.color = colour;
        }

        public void Refresh()
        {
            CashLevelSystem w = ResolveWallet();
            lastCash = w != null ? w.Cash : 0;
            lastOwnedCount = ScooterUpgrades.OwnedCount;

            if (cashText != null)
                cashText.text = "CASH  $" + lastCash.ToString("N0");

            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Row row = rows[i];
                    UpgradeItem item = ScooterUpgrades.Find(row.id);
                    if (item == null) continue;

                    bool owned = ScooterUpgrades.IsOwned(item.id);
                    if (row.nameText != null) row.nameText.text = item.name;
                    if (row.effectText != null) row.effectText.text = item.EffectLabel;

                    if (row.priceText != null)
                        row.priceText.text = owned ? "FITTED" : item.PriceLabel;

                    if (row.buyLabel != null) row.buyLabel.text = owned ? "OWNED" : "BUY";

                    if (row.buyButton != null)
                        row.buyButton.interactable = !owned && lastCash >= item.Price;

                    if (row.buyImage != null)
                        row.buyImage.color = owned
                            ? new Color(0.24f, 0.45f, 0.28f, 1f)
                            : (lastCash >= item.Price ? new Color(1f, 0.48f, 0.08f, 1f) : new Color(0.20f, 0.20f, 0.26f, 1f));
                }
            }

            if (buildSummaryText != null)
            {
                buildSummaryText.text =
                    "ACCEL +" + Mathf.RoundToInt(ScooterUpgrades.AccelerationBonus * 100f) + "%" +
                    "   SPEED +" + Mathf.RoundToInt(ScooterUpgrades.SpeedBonus * 100f) + "%" +
                    "   BRAKING +" + Mathf.RoundToInt(ScooterUpgrades.BrakeBonus * 100f) + "%" +
                    "   PARTS " + ScooterUpgrades.OwnedCount + "/" + ScooterUpgrades.Catalogue.Length;
            }
        }
    }
}
