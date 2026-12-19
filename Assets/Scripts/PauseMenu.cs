using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CassPrototype
{
    // ESC pause menu with SETTINGS / CONTROLS / QUIT tabs.
    // SETTINGS: theme (DAY / WINTER / NIGHT), max speed (10 - 200 KM/H),
    // player height (1.00 - 2.20 M), first-person FOV (60 - 120 deg),
    // stretch res (0 - 100%) and sound volumes (MASTER / AMBIENCE / SCOOTER / SOUND FX).
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsPaused { get; private set; }

        [Header("ROOT + TABS")]
        public GameObject menuRoot;
        public Button settingsTab;
        public Button controlsTab;
        public Button quitTab;
        public GameObject settingsPanel;
        public GameObject controlsPanel;
        public GameObject quitPanel;

        [Header("SETTINGS: THEME")]
        public Button dayButton;
        public Button winterButton;
        public Button nightButton;
        public Image dayImage;
        public Image winterImage;
        public Image nightImage;
        public Color selectedColor = new Color(1f, 0.48f, 0.08f, 1f);
        public Color normalColor = new Color(0.20f, 0.20f, 0.25f, 1f);

        [Header("SETTINGS: SPEED")]
        public Slider speedSlider;
        public Text speedValueText;

        [Header("SETTINGS: ACCELERATION / BRAKING")]
        public Slider accelSlider;
        public Text accelValueText;
        public Slider brakeSlider;
        public Text brakeValueText;

        [Header("SETTINGS: POLICE")]
        public Button policeOffButton;
        public Button policeEasyButton;
        public Button policeMediumButton;
        public Button policeHardButton;
        public Image policeOffImage;
        public Image policeEasyImage;
        public Image policeMediumImage;
        public Image policeHardImage;
        public Text policeModeText;

        [Header("SETTINGS: NPC CARS")]
        public Button npcOffButton;
        public Button npcPerformanceButton;
        public Button npcNormalButton;
        public Button npcBusyButton;
        public Image npcOffImage;
        public Image npcPerformanceImage;
        public Image npcNormalImage;
        public Image npcBusyImage;
        public Text npcCarsValueText;
        public Button npcCollisionsButton;
        public Image npcCollisionsImage;
        public Text npcCollisionsLabel;

        [Header("SETTINGS: PLAYER HEIGHT")]
        public Slider heightSlider;
        public Text heightValueText;

        [Header("SETTINGS: VIEW")]
        public Slider fieldOfViewSlider;
        public Text fieldOfViewValueText;
        public Slider stretchSlider;
        public Text stretchValueText;

        [Header("SETTINGS: SOUND")]
        public Slider masterSlider;
        public Text masterValueText;
        public Slider ambienceSlider;
        public Text ambienceValueText;
        public Slider scooterSlider;
        public Text scooterValueText;
        public Slider sfxSlider;
        public Text sfxValueText;

        [Header("SETTINGS: GUI")]
        public Button guiCustomiseButton;
        public Button guiHideButton;
        public Text guiHideButtonLabel;

        [Header("SETTINGS: ACCOUNT")]
        // Shows the player's PlayFab ID at the bottom of SETTINGS.
        public Text playFabIdText;

        [Header("QUIT")]
        public Button resumeButton;
        public Button quitButton;

        [Header("SIDEBAR: CREDITS + UPDATE LOG")]
        public GameObject sidebarRoot;
        public Text creditsText;
        public GameObject updateLogBody;
        public Button updateLogToggleButton;
        public Text updateLogToggleLabel;
        public Text updateLogText;
        public Text comingSoonText;

        CassNetwork network;

        void Awake()
        {
            IsPaused = false;
            Time.timeScale = 1f;
            if (menuRoot != null) menuRoot.SetActive(false);

            HookClick(settingsTab); HookClick(controlsTab); HookClick(quitTab);
            HookClick(dayButton); HookClick(winterButton); HookClick(nightButton);
            HookClick(policeOffButton); HookClick(policeEasyButton); HookClick(policeMediumButton); HookClick(policeHardButton);
            HookClick(npcOffButton); HookClick(npcPerformanceButton); HookClick(npcNormalButton); HookClick(npcBusyButton);
            HookClick(npcCollisionsButton);
            HookClick(resumeButton); HookClick(quitButton);
            HookClick(guiCustomiseButton); HookClick(guiHideButton);

            if (guiCustomiseButton != null) guiCustomiseButton.onClick.AddListener(HudCustomiser.OpenForEditing);
            if (guiHideButton != null) guiHideButton.onClick.AddListener(HudCustomiser.ToggleHudHidden);

            if (settingsTab != null) settingsTab.onClick.AddListener(() => ShowTab(0));
            if (controlsTab != null) controlsTab.onClick.AddListener(() => ShowTab(1));
            if (quitTab != null) quitTab.onClick.AddListener(() => ShowTab(2));

            if (dayButton != null) dayButton.onClick.AddListener(() => GameSettings.Theme = TimeTheme.DAY);
            if (winterButton != null) winterButton.onClick.AddListener(() => GameSettings.Theme = TimeTheme.WINTER);
            if (nightButton != null) nightButton.onClick.AddListener(() => GameSettings.Theme = TimeTheme.NIGHT);

            if (policeOffButton != null) policeOffButton.onClick.AddListener(() => GameSettings.PoliceMode = PoliceMode.OFF);
            if (policeEasyButton != null) policeEasyButton.onClick.AddListener(() => GameSettings.PoliceMode = PoliceMode.EASY);
            if (policeMediumButton != null) policeMediumButton.onClick.AddListener(() => GameSettings.PoliceMode = PoliceMode.MEDIUM);
            if (policeHardButton != null) policeHardButton.onClick.AddListener(() => GameSettings.PoliceMode = PoliceMode.HARD);

            if (npcOffButton != null) npcOffButton.onClick.AddListener(() => GameSettings.NpcCars = NpcCarMode.OFF);
            if (npcPerformanceButton != null) npcPerformanceButton.onClick.AddListener(() => GameSettings.NpcCars = NpcCarMode.PERFORMANCE);
            if (npcNormalButton != null) npcNormalButton.onClick.AddListener(() => GameSettings.NpcCars = NpcCarMode.NORMAL);
            if (npcBusyButton != null) npcBusyButton.onClick.AddListener(() => GameSettings.NpcCars = NpcCarMode.BUSY);
            if (npcCollisionsButton != null) npcCollisionsButton.onClick.AddListener(() => GameSettings.NpcCarCollisions = !GameSettings.NpcCarCollisions);

            if (speedSlider != null)
            {
                speedSlider.minValue = GameSettings.MIN_SPEED_KMH;
                speedSlider.maxValue = GameSettings.MAX_SPEED_KMH;
                speedSlider.wholeNumbers = true;
                speedSlider.SetValueWithoutNotify(GameSettings.MaxSpeedKmh);
                speedSlider.onValueChanged.AddListener(OnSpeedSlider);
            }

            SetupDriveSlider(accelSlider, GameSettings.AccelerationSetting, OnAccelSlider);
            SetupDriveSlider(brakeSlider, GameSettings.BrakingSetting, OnBrakeSlider);

            if (heightSlider != null)
            {
                heightSlider.minValue = GameSettings.MIN_HEIGHT_M;
                heightSlider.maxValue = GameSettings.MAX_HEIGHT_M;
                heightSlider.wholeNumbers = false;
                heightSlider.SetValueWithoutNotify(GameSettings.PlayerHeight);
                heightSlider.onValueChanged.AddListener(OnHeightSlider);
            }

            if (fieldOfViewSlider != null)
            {
                fieldOfViewSlider.minValue = GameSettings.MIN_FOV;
                fieldOfViewSlider.maxValue = GameSettings.MAX_FOV;
                fieldOfViewSlider.wholeNumbers = true;
                fieldOfViewSlider.SetValueWithoutNotify(GameSettings.FieldOfView);
                fieldOfViewSlider.onValueChanged.AddListener(OnFieldOfViewSlider);
            }

            if (stretchSlider != null)
            {
                stretchSlider.minValue = GameSettings.MIN_STRETCH;
                stretchSlider.maxValue = GameSettings.MAX_STRETCH;
                stretchSlider.wholeNumbers = true;
                stretchSlider.SetValueWithoutNotify(GameSettings.StretchRes);
                stretchSlider.onValueChanged.AddListener(OnStretchSlider);
            }

            SetupVolumeSlider(masterSlider, GameSettings.MasterVolume, OnMasterSlider);
            SetupVolumeSlider(ambienceSlider, GameSettings.AmbienceVolume, OnAmbienceSlider);
            SetupVolumeSlider(scooterSlider, GameSettings.ScooterVolume, OnScooterSlider);
            SetupVolumeSlider(sfxSlider, GameSettings.SfxVolume, OnSfxSlider);

            if (resumeButton != null) resumeButton.onClick.AddListener(() => SetPaused(false));
            if (quitButton != null) quitButton.onClick.AddListener(QuitGame);
            if (updateLogToggleButton != null)
                updateLogToggleButton.onClick.AddListener(() => GameSettings.UpdateLogVisible = !GameSettings.UpdateLogVisible);

            RefreshAll();
        }

        void OnEnable()
        {
            GameSettings.Changed += RefreshAll;
            HudCustomiser.Changed += RefreshGuiButtons;
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            if (network != null) network.StateChanged += RefreshAccount;
        }

        void OnDisable()
        {
            GameSettings.Changed -= RefreshAll;
            HudCustomiser.Changed -= RefreshGuiButtons;
            if (network != null) network.StateChanged -= RefreshAccount;
        }

        void OnDestroy()
        {
            if (network != null) network.StateChanged -= RefreshAccount;
            IsPaused = false;
            Time.timeScale = 1f;
        }

        bool escHeldLast;

        void Update()
        {
            // Edge-tracked from isPressed: ESC closes the full map first, then modals, then toggles pause.
            bool escHeld = Keyboard.current != null && Keyboard.current.escapeKey.isPressed;
            if (escHeld && !escHeldLast)
            {
                if (CassMinimap.AnyFullMapOpen) { CassMinimap.CloseAnyFullMap(); }
                else if (CassNetworkUI.CloseModalOnEscape()) { }
                else SetPaused(!IsPaused);
            }
            escHeldLast = escHeld;
        }

        void HookClick(Button button)
        {
            if (button != null) button.onClick.AddListener(GameAudio.PlayUiClick);
        }

        void SetupDriveSlider(Slider slider, float current, UnityEngine.Events.UnityAction<float> handler)
        {
            if (slider == null) return;
            slider.minValue = GameSettings.MIN_DRIVE;
            slider.maxValue = GameSettings.MAX_DRIVE;
            slider.wholeNumbers = true;
            slider.SetValueWithoutNotify(Mathf.Round(current));
            slider.onValueChanged.AddListener(handler);
        }

        void SetupVolumeSlider(Slider slider, float current01, UnityEngine.Events.UnityAction<float> handler)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.wholeNumbers = true;
            slider.SetValueWithoutNotify(Mathf.Round(current01 * 100f));
            slider.onValueChanged.AddListener(handler);
        }

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (menuRoot != null) menuRoot.SetActive(paused);
            if (paused)
            {
                CassNetworkUI.ForceCloseAll();
                CassTextField.ClearFocus();
                ShowTab(0);
                RefreshAll();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                HudCustomiser.ForceCloseAll();
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        void ShowTab(int index)
        {
            if (settingsPanel != null) settingsPanel.SetActive(index == 0);
            if (controlsPanel != null) controlsPanel.SetActive(index == 1);
            if (quitPanel != null) quitPanel.SetActive(index == 2);
        }

        // ---- settings handlers ----

        void OnSpeedSlider(float value)
        {
            GameSettings.MaxSpeedKmh = Mathf.Round(value);
            RefreshSpeedLabel();
        }

        void OnAccelSlider(float value)
        {
            GameSettings.AccelerationSetting = Mathf.Round(value);
            RefreshDriveLabels();
        }

        void OnBrakeSlider(float value)
        {
            GameSettings.BrakingSetting = Mathf.Round(value);
            RefreshDriveLabels();
        }

        void OnHeightSlider(float value)
        {
            GameSettings.PlayerHeight = value;
            RefreshHeightLabel();
        }

        void OnFieldOfViewSlider(float value)
        {
            GameSettings.FieldOfView = Mathf.Round(value);
            RefreshViewLabels();
        }

        void OnStretchSlider(float value)
        {
            GameSettings.StretchRes = Mathf.Round(value);
            RefreshViewLabels();
        }

        void OnMasterSlider(float value) { GameSettings.MasterVolume = value / 100f; RefreshVolumeLabels(); }
        void OnAmbienceSlider(float value) { GameSettings.AmbienceVolume = value / 100f; RefreshVolumeLabels(); }
        void OnScooterSlider(float value) { GameSettings.ScooterVolume = value / 100f; RefreshVolumeLabels(); }
        void OnSfxSlider(float value) { GameSettings.SfxVolume = value / 100f; RefreshVolumeLabels(); }

        public void RefreshAll()
        {
            RefreshThemeButtons();
            RefreshSpeedLabel();
            RefreshDriveLabels();
            RefreshPoliceButtons();
            RefreshNpcCarButtons();
            RefreshHeightLabel();
            RefreshViewLabels();
            RefreshVolumeLabels();
            RefreshUpdateLog();
            RefreshGuiButtons();
            RefreshAccount();
            SyncSliders();
        }

        // PlayFab ID footer in SETTINGS; refreshes on login / account switch.
        void RefreshAccount()
        {
            if (playFabIdText == null) return;
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            string id = network != null ? network.PlayFabId : "";
            playFabIdText.text = string.IsNullOrEmpty(id) ? "PLAYFAB ID: NOT CONNECTED" : "PLAYFAB ID: " + id;
        }

        void RefreshGuiButtons()
        {
            if (guiHideButtonLabel != null)
                guiHideButtonLabel.text = HudCustomiser.HudHidden ? "SHOW GUI" : "HIDE GUI";
        }

        void RefreshUpdateLog()
        {
            bool visible = GameSettings.UpdateLogVisible;
            if (updateLogBody != null) updateLogBody.SetActive(visible);
            if (updateLogToggleLabel != null) updateLogToggleLabel.text = visible ? "HIDE" : "SHOW";
            if (creditsText != null) creditsText.gameObject.SetActive(true);
            if (sidebarRoot != null) sidebarRoot.SetActive(true);
        }

        void SyncSliders()
        {
            if (speedSlider != null) speedSlider.SetValueWithoutNotify(GameSettings.MaxSpeedKmh);
            if (accelSlider != null) accelSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.AccelerationSetting));
            if (brakeSlider != null) brakeSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.BrakingSetting));
            if (heightSlider != null) heightSlider.SetValueWithoutNotify(GameSettings.PlayerHeight);
            if (fieldOfViewSlider != null) fieldOfViewSlider.SetValueWithoutNotify(GameSettings.FieldOfView);
            if (stretchSlider != null) stretchSlider.SetValueWithoutNotify(GameSettings.StretchRes);
            if (masterSlider != null) masterSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.MasterVolume * 100f));
            if (ambienceSlider != null) ambienceSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.AmbienceVolume * 100f));
            if (scooterSlider != null) scooterSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.ScooterVolume * 100f));
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.SfxVolume * 100f));
        }

        void RefreshSpeedLabel()
        {
            if (speedValueText != null)
                speedValueText.text = Mathf.RoundToInt(GameSettings.MaxSpeedKmh) + " KM/H";
        }

        void RefreshDriveLabels()
        {
            if (accelValueText != null) accelValueText.text = Mathf.RoundToInt(GameSettings.AccelerationSetting).ToString();
            if (brakeValueText != null) brakeValueText.text = Mathf.RoundToInt(GameSettings.BrakingSetting).ToString();
        }

        void RefreshPoliceButtons()
        {
            PoliceMode m = GameSettings.PoliceMode;
            if (policeOffImage != null) policeOffImage.color = m == PoliceMode.OFF ? selectedColor : normalColor;
            if (policeEasyImage != null) policeEasyImage.color = m == PoliceMode.EASY ? selectedColor : normalColor;
            if (policeMediumImage != null) policeMediumImage.color = m == PoliceMode.MEDIUM ? selectedColor : normalColor;
            if (policeHardImage != null) policeHardImage.color = m == PoliceMode.HARD ? selectedColor : normalColor;
            if (policeModeText != null) policeModeText.text = GameSettings.PoliceModeLabel(m);
        }

        void RefreshNpcCarButtons()
        {
            NpcCarMode m = GameSettings.NpcCars;
            if (npcOffImage != null) npcOffImage.color = m == NpcCarMode.OFF ? selectedColor : normalColor;
            if (npcPerformanceImage != null) npcPerformanceImage.color = m == NpcCarMode.PERFORMANCE ? selectedColor : normalColor;
            if (npcNormalImage != null) npcNormalImage.color = m == NpcCarMode.NORMAL ? selectedColor : normalColor;
            if (npcBusyImage != null) npcBusyImage.color = m == NpcCarMode.BUSY ? selectedColor : normalColor;
            if (npcCarsValueText != null) npcCarsValueText.text = GameSettings.NpcCarModeLabel(m);
            if (npcCollisionsLabel != null)
                npcCollisionsLabel.text = "NPC COLLISIONS: " + (GameSettings.NpcCarCollisions ? "ON" : "OFF");
            if (npcCollisionsImage != null)
                npcCollisionsImage.color = GameSettings.NpcCarCollisions ? selectedColor : normalColor;
        }

        void RefreshHeightLabel()
        {
            if (heightValueText != null)
                heightValueText.text = GameSettings.PlayerHeight.ToString("0.00") + " M";
        }

        void RefreshViewLabels()
        {
            if (fieldOfViewValueText != null)
                fieldOfViewValueText.text = Mathf.RoundToInt(GameSettings.FieldOfView).ToString();
            if (stretchValueText != null)
            {
                int stretch = Mathf.RoundToInt(GameSettings.StretchRes);
                stretchValueText.text = stretch <= 0 ? "OFF" : stretch + "%";
            }
        }

        void RefreshVolumeLabels()
        {
            if (masterValueText != null) masterValueText.text = Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%";
            if (ambienceValueText != null) ambienceValueText.text = Mathf.RoundToInt(GameSettings.AmbienceVolume * 100f) + "%";
            if (scooterValueText != null) scooterValueText.text = Mathf.RoundToInt(GameSettings.ScooterVolume * 100f) + "%";
            if (sfxValueText != null) sfxValueText.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";
        }

        void RefreshThemeButtons()
        {
            TimeTheme t = GameSettings.Theme;
            if (dayImage != null) dayImage.color = t == TimeTheme.DAY ? selectedColor : normalColor;
            if (winterImage != null) winterImage.color = t == TimeTheme.WINTER ? selectedColor : normalColor;
            if (nightImage != null) nightImage.color = t == TimeTheme.NIGHT ? selectedColor : normalColor;
        }

        void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
