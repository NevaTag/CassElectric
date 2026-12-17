using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // CUSTOMISE panel controller. Runtime-clones every material on the scooter so the
    // source material assets are never touched, recolours every part from RGB sliders,
    // toggles the finish between default ALBEDO and reflective METALLIC, and saves the
    // choice in PlayerPrefs. Sits on HUD_CANVAS beside CassNetworkUI.
    public class ScooterCustomise : MonoBehaviour
    {
        public const string PrefCustomised = "cass.scooter.custom.enabled";
        public const string PrefRed = "cass.scooter.custom.r";
        public const string PrefGreen = "cass.scooter.custom.g";
        public const string PrefBlue = "cass.scooter.custom.b";
        public const string PrefMetallic = "cass.scooter.custom.metallic";

        public const float MetallicLevel = 0.92f;
        public const float MetallicSmoothness = 0.86f;
        public static readonly Color MetallicDefaultColor = new Color(0.78f, 0.80f, 0.84f, 1f);

        public static ScooterCustomise Instance { get; private set; }
        public static bool AnyModalOpen { get { return Instance != null && Instance.PanelOpen; } }

        [Header("SCENE")]
        public Transform scooterRoot;

        [Header("UI")]
        public GameObject panel;
        public Button customiseButton;
        public Button closeButton;
        public Button finishButton;
        public Button resetButton;
        public Text finishButtonLabel;
        public Slider redSlider;
        public Slider greenSlider;
        public Slider blueSlider;
        public Text redValueText;
        public Text greenValueText;
        public Text blueValueText;
        public Image colorPreview;
        public Text colorHexText;
        public Text statusText;

        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }
        public bool Customised { get { return customised; } }
        public bool MetallicMode { get { return metallicMode; } }
        public Color SelectedColor { get { return selectedColor; } }
        public int RendererCount { get; private set; }
        public int MaterialCount { get { return entries.Count; } }

        class MaterialEntry
        {
            public Material instance;
            public Color originalColor;
            public float originalMetallic;
            public float originalSmoothness;
            public bool hasBaseColor;
            public bool hasMetallic;
            public bool hasSmoothness;
        }

        readonly List<MaterialEntry> entries = new List<MaterialEntry>();
        bool customised;
        bool metallicMode;
        Color selectedColor = Color.white;

        void Awake()
        {
            Instance = this;
            if (scooterRoot == null)
            {
                ScooterController sc = FindFirstObjectByType<ScooterController>();
                if (sc != null) scooterRoot = sc.transform;
            }
            if (panel != null) panel.SetActive(false);
            LoadPreferences();
            BuildMaterialInstances();
            WireUi();
            ApplyState();
            SyncSlidersFromColor();
            RefreshUi();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].instance != null) Destroy(entries[i].instance);
            entries.Clear();
        }

        void WireUi()
        {
            Hook(customiseButton, TogglePanel);
            Hook(closeButton, ClosePanel);
            Hook(finishButton, ToggleMetallic);
            Hook(resetButton, ResetCustomisation);

            SetupSlider(redSlider, OnColorSliderChanged);
            SetupSlider(greenSlider, OnColorSliderChanged);
            SetupSlider(blueSlider, OnColorSliderChanged);
        }

        static void SetupSlider(Slider slider, UnityEngine.Events.UnityAction<float> handler)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 255f;
            slider.wholeNumbers = true;
            slider.onValueChanged.AddListener(handler);
        }

        static void Hook(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.AddListener(GameAudio.PlayUiClick);
            button.onClick.AddListener(action);
        }

        // ---------------- materials ----------------

        void BuildMaterialInstances()
        {
            entries.Clear();
            RendererCount = 0;
            if (scooterRoot == null) return;

            Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
            Renderer[] renderers = scooterRoot.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                if (renderer.GetComponentInParent<PlayerController>() != null) continue;

                Material[] source = renderer.sharedMaterials;
                if (source == null || source.Length == 0) continue;

                Material[] instanced = new Material[source.Length];
                for (int i = 0; i < source.Length; i++)
                {
                    Material mat = source[i];
                    if (mat == null) { instanced[i] = null; continue; }
                    Material clone;
                    if (!clones.TryGetValue(mat, out clone))
                    {
                        clone = new Material(mat);
                        clone.name = mat.name + " (Custom)";
                        clones[mat] = clone;
                    }
                    instanced[i] = clone;
                }
                renderer.sharedMaterials = instanced;
                RendererCount++;
            }

            foreach (KeyValuePair<Material, Material> kv in clones)
            {
                Material src = kv.Key;
                Material clone = kv.Value;
                MaterialEntry entry = new MaterialEntry();
                entry.instance = clone;
                entry.hasBaseColor = clone.HasProperty("_BaseColor") || clone.HasProperty("_Color");
                entry.originalColor = ReadColor(src, Color.white);
                entry.hasMetallic = clone.HasProperty("_Metallic");
                entry.originalMetallic = entry.hasMetallic ? src.GetFloat("_Metallic") : 0f;
                entry.hasSmoothness = clone.HasProperty("_Smoothness") || clone.HasProperty("_Glossiness");
                entry.originalSmoothness = ReadSmoothness(src, 0.5f);
                entries.Add(entry);
            }
        }

        public void ApplyState()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                MaterialEntry entry = entries[i];
                if (entry == null || entry.instance == null) continue;

                Color baseColor;
                if (customised) baseColor = new Color(selectedColor.r, selectedColor.g, selectedColor.b, 1f);
                else if (metallicMode) baseColor = MetallicDefaultColor;
                else baseColor = entry.originalColor;

                if (entry.hasBaseColor) WriteColor(entry.instance, baseColor);
                if (entry.hasMetallic)
                    entry.instance.SetFloat("_Metallic", metallicMode ? MetallicLevel : entry.originalMetallic);
                if (entry.hasSmoothness)
                    WriteSmoothness(entry.instance, metallicMode ? MetallicSmoothness : entry.originalSmoothness);
            }
        }

        static Color ReadColor(Material m, Color fallback)
        {
            if (m == null) return fallback;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return fallback;
        }

        static void WriteColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        static float ReadSmoothness(Material m, float fallback)
        {
            if (m == null) return fallback;
            if (m.HasProperty("_Smoothness")) return m.GetFloat("_Smoothness");
            if (m.HasProperty("_Glossiness")) return m.GetFloat("_Glossiness");
            return fallback;
        }

        static void WriteSmoothness(Material m, float value)
        {
            if (m == null) return;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", value);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", value);
        }

        // ---------------- actions ----------------

        void OnColorSliderChanged(float _)
        {
            selectedColor = new Color(
                Mathf.Clamp01((redSlider != null ? redSlider.value : 255f) / 255f),
                Mathf.Clamp01((greenSlider != null ? greenSlider.value : 255f) / 255f),
                Mathf.Clamp01((blueSlider != null ? blueSlider.value : 255f) / 255f),
                1f);
            customised = true;
            ApplyState();
            SaveState();
            RefreshUi();
        }

        public void ToggleMetallic()
        {
            metallicMode = !metallicMode;
            ApplyState();
            SaveState();
            RefreshUi();
        }

        public void ResetCustomisation()
        {
            customised = false;
            metallicMode = false;
            selectedColor = Color.white;
            PlayerPrefs.DeleteKey(PrefCustomised);
            PlayerPrefs.DeleteKey(PrefRed);
            PlayerPrefs.DeleteKey(PrefGreen);
            PlayerPrefs.DeleteKey(PrefBlue);
            PlayerPrefs.DeleteKey(PrefMetallic);
            PlayerPrefs.Save();
            SyncSlidersFromColor();
            ApplyState();
            RefreshUi();
        }

        public void SaveState()
        {
            PlayerPrefs.SetInt(PrefCustomised, customised ? 1 : 0);
            PlayerPrefs.SetFloat(PrefRed, selectedColor.r);
            PlayerPrefs.SetFloat(PrefGreen, selectedColor.g);
            PlayerPrefs.SetFloat(PrefBlue, selectedColor.b);
            PlayerPrefs.SetInt(PrefMetallic, metallicMode ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void LoadSavedState()
        {
            LoadPreferences();
            ApplyState();
            SyncSlidersFromColor();
            RefreshUi();
        }

        void LoadPreferences()
        {
            customised = PlayerPrefs.GetInt(PrefCustomised, 0) == 1;
            metallicMode = PlayerPrefs.GetInt(PrefMetallic, 0) == 1;
            selectedColor = new Color(
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefRed, 1f)),
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefGreen, 1f)),
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBlue, 1f)),
                1f);
        }

        // ---------------- panel ----------------

        public void TogglePanel()
        {
            if (PanelOpen) ClosePanel();
            else OpenPanel();
        }

        public void OpenPanel()
        {
            if (CassNetworkUI.Instance != null) CassNetworkUI.Instance.ForceCloseModals();
            HudCustomiser.ForceCloseAll();
            CassTextField.ClearFocus();
            if (panel != null) panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ApplyState();
            SyncSlidersFromColor();
            RefreshUi();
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

        // ---------------- view refresh ----------------

        void SyncSlidersFromColor()
        {
            SetSlider(redSlider, Mathf.Round(selectedColor.r * 255f));
            SetSlider(greenSlider, Mathf.Round(selectedColor.g * 255f));
            SetSlider(blueSlider, Mathf.Round(selectedColor.b * 255f));
        }

        static void SetSlider(Slider slider, float value)
        {
            if (slider != null) slider.SetValueWithoutNotify(value);
        }

        public void RefreshUi()
        {
            int r = Mathf.RoundToInt(selectedColor.r * 255f);
            int g = Mathf.RoundToInt(selectedColor.g * 255f);
            int b = Mathf.RoundToInt(selectedColor.b * 255f);
            string hex = "#" + ColorUtility.ToHtmlStringRGB(selectedColor);

            if (redValueText != null) redValueText.text = r.ToString();
            if (greenValueText != null) greenValueText.text = g.ToString();
            if (blueValueText != null) blueValueText.text = b.ToString();
            if (colorPreview != null) colorPreview.color = new Color(selectedColor.r, selectedColor.g, selectedColor.b, 1f);
            if (colorHexText != null) colorHexText.text = hex;
            if (finishButtonLabel != null) finishButtonLabel.text = metallicMode ? "FINISH: METALLIC" : "FINISH: ALBEDO";
            if (statusText != null)
                statusText.text = RendererCount + " PARTS - " + (metallicMode ? "METALLIC FINISH" : "ALBEDO FINISH") + "\n" +
                                  (customised ? "CUSTOM COLOUR " + hex : "DEFAULT COLOUR");
        }
    }
}
