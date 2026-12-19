using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // CUSTOMISE panel controller. Runtime-clones every material on the scooter per part
    // so the source material assets are never touched, lets each part be recoloured and
    // switched between default ALBEDO and reflective METALLIC finish, and saves the
    // choice in PlayerPrefs. "ALL PARTS" edits every part at once; selecting a single
    // part overrides only that part. Sits on HUD_CANVAS beside CassNetworkUI.
    public class ScooterCustomise : MonoBehaviour
    {
        public const string PrefCustomised = "cass.scooter.custom.enabled";
        public const string PrefRed = "cass.scooter.custom.r";
        public const string PrefGreen = "cass.scooter.custom.g";
        public const string PrefBlue = "cass.scooter.custom.b";
        public const string PrefMetallic = "cass.scooter.custom.metallic";
        public const string PrefPartPrefix = "cass.scooter.part.";

        public const float MetallicLevel = 0.92f;
        public const float MetallicSmoothness = 0.86f;
        public static readonly Color MetallicDefaultColor = new Color(0.78f, 0.80f, 0.84f, 1f);

        // Part order drives both the persistent keys and the panel button rows.
        public static readonly string[] PartIds =
        {
            "frame", "stem", "handlebars", "grips", "levers", "display",
            "frontwheel", "rearwheel", "deck", "frontswingarm", "rearswingarm",
            "kickstand", "lockpin", "decal"
        };
        public static readonly string[] PartNames =
        {
            "FRAME", "STEM", "HANDLEBARS", "GRIPS", "LEVERS", "DISPLAY",
            "FRONT WHEEL", "REAR WHEEL", "DECK", "FRONT SWINGARM", "REAR SWINGARM",
            "KICKSTAND", "LOCK PIN", "SCOOTER DECAL"
        };
        static readonly string[][] PartPrefixes =
        {
            new[] { "framestl" },
            new[] { "steringcolumnstl", "stearingcolumnstl", "tripletreehinge", "foldinghingestl" },
            new[] { "handlebarstl" },
            new[] { "grip" },
            new[] { "brakelevel", "brakelever" },
            new[] { "screenwithsteam" },
            new[] { "frontwheel" },
            new[] { "rearwheel" },
            new[] { "deckmat" },
            new[] { "frontswingarm" },
            new[] { "rearswingarm" },
            new[] { "kickstand" },
            new[] { "lockpin" },
            new[] { "steringcolumnstl0011" }
        };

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
        public Text resetButtonLabel;
        public Slider redSlider;
        public Slider greenSlider;
        public Slider blueSlider;
        public Text redValueText;
        public Text greenValueText;
        public Text blueValueText;
        public Image colorPreview;
        public Text colorHexText;
        public Text statusText;
        public Text selectedPartText;
        public Button[] partButtons;
        public Text[] partButtonLabels;

        public bool PanelOpen { get { return panel != null && panel.activeSelf; } }
        public bool Customised { get { return SelectedCustomised; } }
        public bool MetallicMode { get { return SelectedMetallic; } }
        public Color SelectedColor { get { return selectedColor; } }
        public int RendererCount { get; private set; }
        public int MaterialCount { get { return entries.Count; } }
        public int PartCount { get { return parts.Count; } }
        public int SelectedPart { get { return selectedPart; } }
        public int UnassignedRenderers { get; private set; }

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

        class PartEntry
        {
            public string id;
            public string displayName;
            public int rendererCount;
            public readonly List<MaterialEntry> materials = new List<MaterialEntry>();
            public bool overrideOn;
            public bool overrideCustomised;
            public Color overrideColor = Color.white;
            public bool overrideMetallic;
        }

        readonly List<MaterialEntry> entries = new List<MaterialEntry>();
        readonly List<PartEntry> parts = new List<PartEntry>();
        readonly Dictionary<Renderer, int> rendererPart = new Dictionary<Renderer, int>();

        bool globalCustomised;
        bool globalMetallic;
        Color globalColor = Color.white;
        bool customised;
        bool metallicMode;
        Color selectedColor = Color.white;
        int selectedPart = -1; // -1 = ALL PARTS, otherwise index into parts

        public static string PartPrefKey(string partId, string suffix)
        {
            return PrefPartPrefix + partId + "." + suffix;
        }

        static void DeletePartPrefs(string partId)
        {
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "on"));
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "custom"));
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "r"));
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "g"));
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "b"));
            PlayerPrefs.DeleteKey(PartPrefKey(partId, "metallic"));
        }

        public static void DeleteAllPrefs()
        {
            PlayerPrefs.DeleteKey(PrefCustomised);
            PlayerPrefs.DeleteKey(PrefRed);
            PlayerPrefs.DeleteKey(PrefGreen);
            PlayerPrefs.DeleteKey(PrefBlue);
            PlayerPrefs.DeleteKey(PrefMetallic);
            for (int i = 0; i < PartIds.Length; i++) DeletePartPrefs(PartIds[i]);
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.on");
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.custom");
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.r");
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.g");
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.b");
            PlayerPrefs.DeleteKey(PrefPartPrefix + "other.metallic");
            PlayerPrefs.Save();
        }

        void Awake()
        {
            Instance = this;
            if (scooterRoot == null)
            {
                ScooterController sc = FindFirstObjectByType<ScooterController>();
                if (sc != null) scooterRoot = sc.transform;
            }
            if (panel != null) panel.SetActive(false);
            BuildMaterialInstances();
            LoadPreferences();
            WireUi();
            ApplyState();
            SyncSlidersFromSelection();
            RefreshUi();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].instance != null) Destroy(entries[i].instance);
            entries.Clear();
            parts.Clear();
            rendererPart.Clear();
        }

        void WireUi()
        {
            Hook(customiseButton, TogglePanel);
            Hook(closeButton, ClosePanel);
            Hook(finishButton, ToggleMetallic);
            Hook(resetButton, OnResetButtonClicked);

            if (partButtons != null)
            {
                for (int i = 0; i < partButtons.Length; i++)
                {
                    Button button = partButtons[i];
                    if (button == null) continue;
                    int partIndex = i == 0 ? -1 : i - 1;
                    button.onClick.AddListener(GameAudio.PlayUiClick);
                    button.onClick.AddListener(() => SelectPartIndex(partIndex));
                }
            }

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

        // Longest matching prefix wins, so the more specific SCOOTER DECAL
        // (steringcolumnstl0011) claims its renderer before the broader stem prefix
        // (steringcolumnstl) ever sees it, whatever order the parts are listed in.
        PartEntry MatchPart(string rendererName)
        {
            if (string.IsNullOrEmpty(rendererName)) return null;
            string lower = rendererName.ToLowerInvariant();
            PartEntry best = null;
            int bestLength = 0;
            for (int p = 0; p < parts.Count && p < PartPrefixes.Length; p++)
            {
                string[] prefixes = PartPrefixes[p];
                for (int i = 0; i < prefixes.Length; i++)
                {
                    string prefix = prefixes[i];
                    if (prefix.Length > bestLength && lower.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        best = parts[p];
                        bestLength = prefix.Length;
                    }
                }
            }
            return best;
        }

        void BuildMaterialInstances()
        {
            entries.Clear();
            parts.Clear();
            rendererPart.Clear();
            RendererCount = 0;
            UnassignedRenderers = 0;
            if (scooterRoot == null) return;

            for (int i = 0; i < PartIds.Length; i++)
                parts.Add(new PartEntry { id = PartIds[i], displayName = PartNames[i] });

            PartEntry misc = null;
            Dictionary<PartEntry, Dictionary<Material, Material>> partClones =
                new Dictionary<PartEntry, Dictionary<Material, Material>>();
            List<KeyValuePair<Renderer, PartEntry>> assigned = new List<KeyValuePair<Renderer, PartEntry>>();

            Renderer[] renderers = scooterRoot.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                if (renderer.GetComponentInParent<PlayerController>() != null) continue;

                Material[] source = renderer.sharedMaterials;
                if (source == null || source.Length == 0) continue;

                PartEntry part = MatchPart(renderer.name);
                if (part == null)
                {
                    if (misc == null)
                    {
                        misc = new PartEntry { id = "other", displayName = "OTHER" };
                        parts.Add(misc);
                    }
                    part = misc;
                    UnassignedRenderers++;
                }

                Dictionary<Material, Material> clones;
                if (!partClones.TryGetValue(part, out clones))
                {
                    clones = new Dictionary<Material, Material>();
                    partClones[part] = clones;
                }

                Material[] instanced = new Material[source.Length];
                for (int i = 0; i < source.Length; i++)
                {
                    Material mat = source[i];
                    if (mat == null) { instanced[i] = null; continue; }
                    Material clone;
                    if (!clones.TryGetValue(mat, out clone))
                    {
                        clone = new Material(mat);
                        clone.name = mat.name + " (" + part.displayName + " Custom)";
                        clones[mat] = clone;

                        MaterialEntry entry = new MaterialEntry();
                        entry.instance = clone;
                        entry.hasBaseColor = clone.HasProperty("_BaseColor") || clone.HasProperty("_Color");
                        entry.originalColor = ReadColor(mat, Color.white);
                        entry.hasMetallic = clone.HasProperty("_Metallic");
                        entry.originalMetallic = entry.hasMetallic ? mat.GetFloat("_Metallic") : 0f;
                        entry.hasSmoothness = clone.HasProperty("_Smoothness") || clone.HasProperty("_Glossiness");
                        entry.originalSmoothness = ReadSmoothness(mat, 0.5f);
                        entries.Add(entry);
                        part.materials.Add(entry);
                    }
                    instanced[i] = clone;
                }
                renderer.sharedMaterials = instanced;
                part.rendererCount++;
                RendererCount++;
                assigned.Add(new KeyValuePair<Renderer, PartEntry>(renderer, part));
            }

            for (int i = 0; i < assigned.Count; i++)
                rendererPart[assigned[i].Key] = parts.IndexOf(assigned[i].Value);
        }

        public int PartIndexForRenderer(Renderer renderer)
        {
            int index;
            if (renderer != null && rendererPart.TryGetValue(renderer, out index)) return index;
            return -1;
        }

        bool EffectiveCustomised(PartEntry part)
        {
            return part.overrideOn ? part.overrideCustomised : globalCustomised;
        }

        bool EffectiveMetallic(PartEntry part)
        {
            return part.overrideOn ? part.overrideMetallic : globalMetallic;
        }

        Color EffectiveColor(PartEntry part)
        {
            return part.overrideOn ? part.overrideColor : globalColor;
        }

        bool SelectedCustomised
        {
            get
            {
                if (selectedPart < 0 || selectedPart >= parts.Count) return globalCustomised;
                return EffectiveCustomised(parts[selectedPart]);
            }
        }

        bool SelectedMetallic
        {
            get
            {
                if (selectedPart < 0 || selectedPart >= parts.Count) return globalMetallic;
                return EffectiveMetallic(parts[selectedPart]);
            }
        }

        public void ApplyState()
        {
            for (int p = 0; p < parts.Count; p++)
            {
                PartEntry part = parts[p];
                bool partCustomised = EffectiveCustomised(part);
                bool partMetallic = EffectiveMetallic(part);
                Color partColor = EffectiveColor(part);

                for (int i = 0; i < part.materials.Count; i++)
                {
                    MaterialEntry entry = part.materials[i];
                    if (entry == null || entry.instance == null) continue;

                    Color baseColor;
                    if (partCustomised) baseColor = new Color(partColor.r, partColor.g, partColor.b, 1f);
                    else if (partMetallic) baseColor = MetallicDefaultColor;
                    else baseColor = entry.originalColor;

                    if (entry.hasBaseColor) WriteColor(entry.instance, baseColor);
                    if (entry.hasMetallic)
                        entry.instance.SetFloat("_Metallic", partMetallic ? MetallicLevel : entry.originalMetallic);
                    if (entry.hasSmoothness)
                        WriteSmoothness(entry.instance, partMetallic ? MetallicSmoothness : entry.originalSmoothness);
                }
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

        // ---------------- part selection ----------------

        public void SelectPartIndex(int index)
        {
            if (index < 0 || index >= parts.Count) index = -1;
            selectedPart = index;
            SyncSlidersFromSelection();
            RefreshUi();
        }

        public void SelectPartById(string id)
        {
            if (string.IsNullOrEmpty(id)) { SelectPartIndex(-1); return; }
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].id == id) { SelectPartIndex(i); return; }
            }
            SelectPartIndex(-1);
        }

        // ---------------- actions ----------------

        void OnColorSliderChanged(float _)
        {
            Color color = new Color(
                Mathf.Clamp01((redSlider != null ? redSlider.value : 255f) / 255f),
                Mathf.Clamp01((greenSlider != null ? greenSlider.value : 255f) / 255f),
                Mathf.Clamp01((blueSlider != null ? blueSlider.value : 255f) / 255f),
                1f);
            selectedColor = color;

            if (selectedPart < 0 || selectedPart >= parts.Count)
            {
                globalCustomised = true;
                globalColor = color;
                ClearAllPartOverrides(true);
            }
            else
            {
                PartEntry part = parts[selectedPart];
                bool wasOverride = part.overrideOn;
                bool inheritedMetallic = EffectiveMetallic(part);
                part.overrideOn = true;
                part.overrideCustomised = true;
                part.overrideColor = color;
                part.overrideMetallic = wasOverride ? part.overrideMetallic : inheritedMetallic;
            }

            ApplyState();
            SaveState();
            RefreshUi();
        }

        public void ToggleMetallic()
        {
            if (selectedPart < 0 || selectedPart >= parts.Count)
            {
                globalMetallic = !globalMetallic;
                ClearAllPartOverrides(true);
            }
            else
            {
                PartEntry part = parts[selectedPart];
                bool inheritedCustomised = EffectiveCustomised(part);
                bool inheritedMetallic = EffectiveMetallic(part);
                Color inheritedColor = EffectiveColor(part);
                part.overrideOn = true;
                part.overrideCustomised = inheritedCustomised;
                part.overrideColor = inheritedColor;
                part.overrideMetallic = !inheritedMetallic;
            }
            ApplyState();
            SaveState();
            SyncSlidersFromSelection();
            RefreshUi();
        }

        void OnResetButtonClicked()
        {
            if (selectedPart < 0) ResetCustomisation();
            else ResetSelectedPart();
        }

        public void ResetCustomisation()
        {
            globalCustomised = false;
            globalMetallic = false;
            globalColor = Color.white;
            selectedPart = -1;
            ClearAllPartOverrides(true);
            PlayerPrefs.DeleteKey(PrefCustomised);
            PlayerPrefs.DeleteKey(PrefRed);
            PlayerPrefs.DeleteKey(PrefGreen);
            PlayerPrefs.DeleteKey(PrefBlue);
            PlayerPrefs.DeleteKey(PrefMetallic);
            PlayerPrefs.Save();
            ApplyState();
            SyncSlidersFromSelection();
            RefreshUi();
        }

        public void ResetSelectedPart()
        {
            if (selectedPart < 0 || selectedPart >= parts.Count)
            {
                ResetCustomisation();
                return;
            }
            PartEntry part = parts[selectedPart];
            ClearPartOverride(part, true);
            PlayerPrefs.Save();
            ApplyState();
            SyncSlidersFromSelection();
            RefreshUi();
        }

        void ClearAllPartOverrides(bool deletePrefs)
        {
            for (int i = 0; i < parts.Count; i++) ClearPartOverride(parts[i], deletePrefs);
        }

        static void ClearPartOverride(PartEntry part, bool deletePrefs)
        {
            part.overrideOn = false;
            part.overrideCustomised = false;
            part.overrideMetallic = false;
            part.overrideColor = Color.white;
            if (deletePrefs) DeletePartPrefs(part.id);
        }

        public void SaveState()
        {
            PlayerPrefs.SetInt(PrefCustomised, globalCustomised ? 1 : 0);
            PlayerPrefs.SetFloat(PrefRed, globalColor.r);
            PlayerPrefs.SetFloat(PrefGreen, globalColor.g);
            PlayerPrefs.SetFloat(PrefBlue, globalColor.b);
            PlayerPrefs.SetInt(PrefMetallic, globalMetallic ? 1 : 0);
            for (int i = 0; i < parts.Count; i++)
            {
                PartEntry part = parts[i];
                if (!part.overrideOn)
                {
                    DeletePartPrefs(part.id);
                    continue;
                }
                PlayerPrefs.SetInt(PartPrefKey(part.id, "on"), 1);
                PlayerPrefs.SetInt(PartPrefKey(part.id, "custom"), part.overrideCustomised ? 1 : 0);
                PlayerPrefs.SetFloat(PartPrefKey(part.id, "r"), part.overrideColor.r);
                PlayerPrefs.SetFloat(PartPrefKey(part.id, "g"), part.overrideColor.g);
                PlayerPrefs.SetFloat(PartPrefKey(part.id, "b"), part.overrideColor.b);
                PlayerPrefs.SetInt(PartPrefKey(part.id, "metallic"), part.overrideMetallic ? 1 : 0);
            }
            PlayerPrefs.Save();
        }

        public void LoadSavedState()
        {
            LoadPreferences();
            ApplyState();
            SyncSlidersFromSelection();
            RefreshUi();
        }

        void LoadPreferences()
        {
            globalCustomised = PlayerPrefs.GetInt(PrefCustomised, 0) == 1;
            globalMetallic = PlayerPrefs.GetInt(PrefMetallic, 0) == 1;
            globalColor = new Color(
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefRed, 1f)),
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefGreen, 1f)),
                Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBlue, 1f)),
                1f);

            for (int i = 0; i < parts.Count; i++)
            {
                PartEntry part = parts[i];
                part.overrideOn = PlayerPrefs.GetInt(PartPrefKey(part.id, "on"), 0) == 1;
                part.overrideCustomised = PlayerPrefs.GetInt(PartPrefKey(part.id, "custom"), 0) == 1;
                part.overrideMetallic = PlayerPrefs.GetInt(PartPrefKey(part.id, "metallic"), 0) == 1;
                part.overrideColor = new Color(
                    Mathf.Clamp01(PlayerPrefs.GetFloat(PartPrefKey(part.id, "r"), 1f)),
                    Mathf.Clamp01(PlayerPrefs.GetFloat(PartPrefKey(part.id, "g"), 1f)),
                    Mathf.Clamp01(PlayerPrefs.GetFloat(PartPrefKey(part.id, "b"), 1f)),
                    1f);
            }
            if (selectedPart >= parts.Count) selectedPart = -1;

            customised = globalCustomised;
            metallicMode = globalMetallic;
            selectedColor = globalColor;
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
            StoreUI.ForceCloseAll();
            CosmeticsUI.ForceCloseAll();
            QuestsUI.ForceCloseAll();
            OwnerMenuUI.ForceCloseAll();
            CassTextField.ClearFocus();
            if (panel != null) panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ApplyState();
            SyncSlidersFromSelection();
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

        Color ComputeDisplayColor()
        {
            if (selectedPart < 0 || selectedPart >= parts.Count)
            {
                if (globalCustomised) return globalColor;
                if (globalMetallic) return MetallicDefaultColor;
                return Color.white;
            }
            PartEntry part = parts[selectedPart];
            if (EffectiveCustomised(part)) return EffectiveColor(part);
            if (EffectiveMetallic(part)) return MetallicDefaultColor;
            for (int i = 0; i < part.materials.Count; i++)
            {
                MaterialEntry entry = part.materials[i];
                if (entry != null && entry.hasBaseColor) return new Color(entry.originalColor.r, entry.originalColor.g, entry.originalColor.b, 1f);
            }
            return Color.white;
        }

        void SyncSlidersFromSelection()
        {
            selectedColor = ComputeDisplayColor();
            customised = SelectedCustomised;
            metallicMode = SelectedMetallic;
            SetSlider(redSlider, Mathf.Round(selectedColor.r * 255f));
            SetSlider(greenSlider, Mathf.Round(selectedColor.g * 255f));
            SetSlider(blueSlider, Mathf.Round(selectedColor.b * 255f));
        }

        static void SetSlider(Slider slider, float value)
        {
            if (slider != null) slider.SetValueWithoutNotify(value);
        }

        void RefreshButtonHighlight()
        {
            if (partButtons == null) return;
            for (int i = 0; i < partButtons.Length; i++)
            {
                Button button = partButtons[i];
                if (button == null) continue;
                int index = i == 0 ? -1 : i - 1;
                bool selected = index == selectedPart;
                Color normal = selected ? new Color(1f, 0.48f, 0.08f, 1f) : new Color(0.20f, 0.20f, 0.26f, 1f);
                ColorBlock cb = button.colors;
                cb.normalColor = normal;
                cb.selectedColor = normal;
                cb.highlightedColor = selected ? new Color(1f, 0.58f, 0.2f, 1f) : new Color(0.32f, 0.32f, 0.40f, 1f);
                cb.pressedColor = new Color(0.14f, 0.14f, 0.18f, 1f);
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                button.colors = cb;
                Graphic graphic = button.targetGraphic;
                if (graphic != null) graphic.color = normal;
            }
        }

        public void RefreshUi()
        {
            customised = SelectedCustomised;
            metallicMode = SelectedMetallic;
            bool hasPart = selectedPart >= 0 && selectedPart < parts.Count;

            int r = Mathf.RoundToInt(selectedColor.r * 255f);
            int g = Mathf.RoundToInt(selectedColor.g * 255f);
            int b = Mathf.RoundToInt(selectedColor.b * 255f);
            string hex = "#" + ColorUtility.ToHtmlStringRGB(new Color(selectedColor.r, selectedColor.g, selectedColor.b, 1f));

            if (redValueText != null) redValueText.text = r.ToString();
            if (greenValueText != null) greenValueText.text = g.ToString();
            if (blueValueText != null) blueValueText.text = b.ToString();
            if (colorPreview != null) colorPreview.color = new Color(selectedColor.r, selectedColor.g, selectedColor.b, 1f);
            if (colorHexText != null) colorHexText.text = hex;
            if (finishButtonLabel != null) finishButtonLabel.text = metallicMode ? "FINISH: METALLIC" : "FINISH: ALBEDO";
            if (selectedPartText != null)
                selectedPartText.text = hasPart ? "EDITING: " + parts[selectedPart].displayName : "EDITING: ALL PARTS";
            if (resetButtonLabel != null) resetButtonLabel.text = hasPart ? "RESET PART" : "RESET ALL";

            if (statusText != null)
            {
                string prefix;
                if (hasPart) prefix = parts[selectedPart].displayName + " - " + parts[selectedPart].rendererCount + " PARTS";
                else prefix = RendererCount + " PARTS";
                string colorNote;
                if (customised) colorNote = "CUSTOM COLOUR " + hex;
                else if (metallicMode) colorNote = "DEFAULT METAL COLOUR";
                else if (hasPart) colorNote = parts[selectedPart].overrideOn ? "CUSTOM PART" : "DEFAULT COLOUR (USES GLOBAL)";
                else colorNote = "DEFAULT COLOUR";
                statusText.text = prefix + " - " + (metallicMode ? "METALLIC FINISH" : "ALBEDO FINISH") + "\n" + colorNote;
            }
            RefreshButtonHighlight();
        }
    }
}
