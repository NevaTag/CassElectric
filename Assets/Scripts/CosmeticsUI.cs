using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the COSMETICS panel: TAGS / HATS / SKIN tabs, the owned/locked rows,
    // buy + equip buttons and the colour-wheel hue slider. Every row shows the item
    // id, which is also the PlayFab catalog item id used to grant it.
    public class CosmeticsUI : MonoBehaviour
    {
        public static CosmeticsUI Instance { get; private set; }

        public static bool AnyModalOpen
        {
            get { return Instance != null && Instance.PanelOpen; }
        }

        [Serializable]
        public struct Row
        {
            public string id;
            public Text nameText;
            public Text detailText;
            public Text idText;
            public Text stateText;
            public Button button;
            public Text buttonLabel;
            public Image buttonImage;
            public Image swatch;
        }

        [Header("PANEL")]
        public GameObject panel;
        public Button openButton;
        public Button closeButton;
        public Text cashText;
        public Text statusText;

        [Header("TABS")]
        public Button tagsTab;
        public Button hatsTab;
        public Button skinTab;
        public Image tagsTabImage;
        public Image hatsTabImage;
        public Image skinTabImage;
        public GameObject tagsContent;
        public GameObject hatsContent;
        public GameObject skinContent;

        [Header("ROWS")]
        public Row[] rows;

        [Header("COLOUR WHEEL")]
        public GameObject hueRow;
        public Slider hueSlider;
        public Image huePreview;
        public Text hueText;

        [Header("WALLET")]
        public CashLevelSystem wallet;
        CassNetwork network;

        public CosmeticSection ActiveSection { get; private set; } = CosmeticSection.TAGS;
        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }
        public int LastCash { get { return lastCash; } }
        public string LastAction { get; private set; } = "";

        int lastCash = -1;
        bool settingSlider;
        float grantRefreshTimer;

        void Awake()
        {
            Instance = this;
            if (panel != null) panel.SetActive(false);
            if (openButton != null) openButton.onClick.AddListener(TogglePanel);
            if (closeButton != null) closeButton.onClick.AddListener(ClosePanel);
            if (openButton != null) openButton.onClick.AddListener(GameAudio.PlayUiClick);
            if (closeButton != null) closeButton.onClick.AddListener(GameAudio.PlayUiClick);

            if (tagsTab != null) tagsTab.onClick.AddListener(() => SetTab(CosmeticSection.TAGS));
            if (hatsTab != null) hatsTab.onClick.AddListener(() => SetTab(CosmeticSection.HATS));
            if (skinTab != null) skinTab.onClick.AddListener(() => SetTab(CosmeticSection.SKIN));
            if (tagsTab != null) tagsTab.onClick.AddListener(GameAudio.PlayUiClick);
            if (hatsTab != null) hatsTab.onClick.AddListener(GameAudio.PlayUiClick);
            if (skinTab != null) skinTab.onClick.AddListener(GameAudio.PlayUiClick);

            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    if (rows[i].button == null) continue;
                    string id = rows[i].id;
                    rows[i].button.onClick.AddListener(() => Activate(id));
                }
            }
            if (hueSlider != null)
            {
                hueSlider.minValue = 0f;
                hueSlider.maxValue = 360f;
                hueSlider.wholeNumbers = true;
                hueSlider.onValueChanged.AddListener(OnHueSlider);
            }
            Cosmetics.EnsureLoaded();
        }

        void OnEnable()
        {
            Cosmetics.Changed += OnCosmeticsChanged;
            CashLevelSystem w = ResolveWallet();
            if (w != null) w.Popup += OnWalletPopup;
            Refresh();
        }

        void OnDisable()
        {
            Cosmetics.Changed -= OnCosmeticsChanged;
            CashLevelSystem w = ResolveWallet();
            if (w != null) w.Popup -= OnWalletPopup;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnWalletPopup(string label, Color color) { }

        void OnCosmeticsChanged()
        {
            if (PanelOpen) Refresh();
        }

        public void TogglePanel()
        {
            if (PanelOpen) ClosePanel();
            else OpenPanel();
        }

        public void OpenPanel()
        {
            if (CassNetworkUI.Instance != null) CassNetworkUI.Instance.ForceCloseModals();
            ScooterCustomise.ForceCloseAll();
            HudCustomiser.ForceCloseAll();
            StoreUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            OwnerMenuUI.ForceCloseAll();
            CassTextField.ClearFocus();
            if (panel != null) panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetStatus("EQUIP WHAT YOU OWN - BUY THE REST WITH CASH", new Color(1f, 1f, 1f, 0.7f));
            lastCash = -1;
            grantRefreshTimer = 0f;
            RefreshGrants();
            SetTab(ActiveSection);
            Refresh();
        }

        // Pulls PlayFab User Data grants (grantcash / grantcosmetics / owner) while
        // the panel is open so Game Manager grants land without a relog.
        void RefreshGrants()
        {
            CassNetwork net = ResolveNetwork();
            if (net != null) net.RequestGrants();
        }

        CassNetwork ResolveNetwork()
        {
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            return network;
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

        public void SetTab(CosmeticSection section)
        {
            ActiveSection = section;
            if (tagsContent != null) tagsContent.SetActive(section == CosmeticSection.TAGS);
            if (hatsContent != null) hatsContent.SetActive(section == CosmeticSection.HATS);
            if (skinContent != null) skinContent.SetActive(section == CosmeticSection.SKIN);
            PaintTab(tagsTabImage, section == CosmeticSection.TAGS);
            PaintTab(hatsTabImage, section == CosmeticSection.HATS);
            PaintTab(skinTabImage, section == CosmeticSection.SKIN);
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
            grantRefreshTimer += Time.unscaledDeltaTime;
            if (grantRefreshTimer >= 6f)
            {
                grantRefreshTimer = 0f;
                RefreshGrants();
            }
            CashLevelSystem w = ResolveWallet();
            int cash = w != null ? w.Cash : 0;
            if (cash != lastCash) Refresh();
        }

        CashLevelSystem ResolveWallet()
        {
            if (wallet == null) wallet = FindFirstObjectByType<CashLevelSystem>();
            return wallet;
        }

        void SetStatus(string text, Color color)
        {
            LastAction = text ?? "";
            if (statusText == null) return;
            statusText.text = text ?? "";
            statusText.color = color;
        }

        // Row button: equip/unequip when owned, otherwise buy when the item is for sale.
        public void Activate(string id)
        {
            CosmeticItem item = Cosmetics.Find(id);
            if (item == null)
            {
                SetStatus("UNKNOWN COSMETIC", new Color(1f, 0.35f, 0.3f, 1f));
                return;
            }
            if (Cosmetics.IsOwned(id))
            {
                bool wearing = Cosmetics.IsEquipped(id);
                Cosmetics.ToggleEquip(id);
                SetStatus((wearing ? "TOOK OFF " : "WEARING ") + item.name,
                    wearing ? new Color(1f, 0.72f, 0.3f, 1f) : new Color(0.45f, 0.9f, 0.5f, 1f));
            }
            else
            {
                string message;
                CosmeticBuyResult result = Cosmetics.Buy(id, ResolveWallet(), out message);
                if (result == CosmeticBuyResult.BOUGHT)
                {
                    // Local wallet + cloud User Data already own the item; when the
                    // title's legacy economy is enabled this also writes a PlayFab
                    // inventory ItemInstance and CS purchase record.
                    CassNetwork net = ResolveNetwork();
                    if (net == null || !net.PurchaseCosmetic(id, item.price))
                        message = message + " - SAVED TO CLOUD";
                }
                Color color = result == CosmeticBuyResult.BOUGHT
                    ? new Color(0.45f, 0.9f, 0.5f, 1f)
                    : (result == CosmeticBuyResult.TOO_EXPENSIVE
                        ? new Color(1f, 0.35f, 0.3f, 1f)
                        : new Color(1f, 0.72f, 0.3f, 1f));
                SetStatus(message, color);
            }
            lastCash = -1;
            Refresh();
        }

        void OnHueSlider(float value)
        {
            if (settingSlider) return;
            Cosmetics.WheelHue = Mathf.Repeat(value / 360f, 1f);
            Refresh();
        }

        public void Refresh()
        {
            CashLevelSystem w = ResolveWallet();
            lastCash = w != null ? w.Cash : 0;
            if (cashText != null)
                cashText.text = "CASH  $" + lastCash.ToString("N0", CultureInfo.InvariantCulture);

            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Row row = rows[i];
                    CosmeticItem item = Cosmetics.Find(row.id);
                    if (item == null) continue;

                    bool owned = Cosmetics.IsOwned(item.id);
                    bool equipped = Cosmetics.IsEquipped(item.id);
                    if (row.nameText != null) row.nameText.text = item.name;
                    if (row.detailText != null) row.detailText.text = item.detail;
                    if (row.idText != null) row.idText.text = "ID: " + item.id;

                    Color swatch = item.section == CosmeticSection.SKIN
                        ? (item.isColourWheel ? Color.HSVToRGB(Cosmetics.WheelHue, 0.78f, 0.95f) : item.skinColor)
                        : (item.section == CosmeticSection.TAGS ? item.colorA : new Color(0.14f, 0.15f, 0.18f, 1f));
                    if (row.swatch != null) row.swatch.color = swatch;

                    if (row.stateText != null)
                    {
                        row.stateText.text = equipped ? "WEARING" : (owned ? "OWNED" : (item.forSale ? item.PriceLabel : "LOCKED"));
                        row.stateText.color = equipped
                            ? new Color(0.45f, 0.9f, 0.5f, 1f)
                            : (owned ? new Color(1f, 0.72f, 0.3f, 1f) : new Color(1f, 1f, 1f, 0.62f));
                    }

                    if (row.buttonLabel != null)
                        row.buttonLabel.text = equipped ? "UNEQUIP" : (owned ? "EQUIP" : (item.forSale ? "BUY" : "LOCKED"));

                    if (row.button != null)
                        row.button.interactable = owned || (item.forSale && lastCash >= item.price);

                    if (row.buttonImage != null)
                        row.buttonImage.color = equipped
                            ? new Color(0.24f, 0.45f, 0.28f, 1f)
                            : (owned ? new Color(1f, 0.48f, 0.08f, 1f)
                                     : (item.forSale && lastCash >= item.price
                                         ? new Color(1f, 0.48f, 0.08f, 1f)
                                         : new Color(0.20f, 0.20f, 0.26f, 1f)));
                }
            }

            bool wheelOwned = Cosmetics.IsOwned(Cosmetics.IdColourWheel);
            if (hueRow != null) hueRow.SetActive(wheelOwned);
            if (hueSlider != null)
            {
                settingSlider = true;
                float deg = Mathf.Repeat(Cosmetics.WheelHue, 1f) * 360f;
                if (Mathf.Abs(hueSlider.value - deg) > 0.5f) hueSlider.value = deg;
                settingSlider = false;
            }
            if (huePreview != null)
                huePreview.color = Color.HSVToRGB(Cosmetics.WheelHue, 0.78f, 0.95f);
            if (hueText != null)
                hueText.text = "HUE " + Mathf.RoundToInt(Cosmetics.WheelHue * 360f).ToString(CultureInfo.InvariantCulture) + " DEG" +
                               (Cosmetics.IsEquipped(Cosmetics.IdColourWheel) ? "  -  COLOUR WHEEL WORN" : "  -  EQUIP COLOUR WHEEL TO WEAR IT");
        }
    }
}
