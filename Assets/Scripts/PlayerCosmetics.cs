using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Per-vertex horizontal gradient for a UI Text (three stops). The Gorilla Tag
    // font stays in the Font field; only vertex colours are rewritten, so the
    // gradient works on every text and rebuilds whenever the text changes.
    [RequireComponent(typeof(Graphic))]
    public class GradientTextEffect : BaseMeshEffect
    {
        public Color colorA = Color.white;
        public Color colorB = Color.white;
        public Color colorC = Color.white;

        public void SetColors(Color a, Color b, Color c)
        {
            colorA = a;
            colorB = b;
            colorC = c;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh == null || vh.currentVertCount == 0) return;
            UIVertex vert = default;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vert, i);
                if (vert.position.x < minX) minX = vert.position.x;
                if (vert.position.x > maxX) maxX = vert.position.x;
            }
            float span = Mathf.Max(0.0001f, maxX - minX);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vert, i);
                float t = Mathf.Clamp01((vert.position.x - minX) / span);
                Color c = t < 0.5f
                    ? Color.Lerp(colorA, colorB, t * 2f)
                    : Color.Lerp(colorB, colorC, (t - 0.5f) * 2f);
                c.a = 1f;
                vert.color = c;
                vh.SetUIVertex(vert, i);
            }
        }
    }

    // Wears the equipped cosmetics on the 3D player model:
    //  - TAG: world-space canvas above the head in the Gorilla Tag font with the
    //    item's three-stop gradient (OWNER blue -> light blue -> white, WHEELIE
    //    LEGEND red -> white, etc.).
    //  - HAT: MTB helmet built from primitives parented under the model root.
    //  - SKIN: per-player material instance tinted to the equipped skin colour
    //    (colour wheel uses its live hue). The shared material asset is untouched.
    [DisallowMultipleComponent]
    public class PlayerCosmetics : MonoBehaviour
    {
        public Transform modelRoot;
        public Font tagFont;
        public float headTopLocalY = 1.45f;
        public float tagHeight = 0.30f;
        public float tagWorldScale = 0.0034f;

        const string HelmetName = "COSMETIC_MTB_HELMET";
        const string TagName = "COSMETIC_TAG_CANVAS";

        Transform cosmeticRoot;
        PlayerController controller;
        Canvas tagCanvas;
        Text tagText;
        GradientTextEffect tagGradient;
        Renderer[] tagRenderers;
        GameObject helmet;
        Renderer stickRenderer;
        Material stickMaterial;
        Color stickOriginalColor = Color.white;
        bool stickHasColor;

        string shownTag = "";
        bool shownTagActive;
        string shownHat = "";
        bool shownSkinApplied;
        Color shownSkin = Color.white;
        bool built;

        void Awake()
        {
            if (!Application.isPlaying) return;
            EnsureBuilt();
            Refresh(true);
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            Cosmetics.Changed += OnCosmeticsChanged;
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            Cosmetics.Changed -= OnCosmeticsChanged;
        }

        void OnDestroy()
        {
            if (stickMaterial != null)
            {
                if (Application.isPlaying) Destroy(stickMaterial);
                else DestroyImmediate(stickMaterial);
            }
        }

        void OnCosmeticsChanged()
        {
            Refresh(true);
        }

        public void EnsureBuilt()
        {
            if (built) return;
            built = true;

            if (modelRoot == null)
            {
                PlayerRig rig = GetComponent<PlayerRig>();
                if (rig != null) modelRoot = rig.modelRoot;
            }
            if (modelRoot == null)
            {
                Transform t = transform.Find("PLAYER_MODEL");
                modelRoot = t != null ? t : transform;
            }
            // Helmet is hidden while the camera sits in first person (blend < threshold).
            if (controller == null) controller = GetComponentInParent<PlayerController>();

            GameObject rootGo = new GameObject("COSMETIC_ROOT");
            cosmeticRoot = rootGo.transform;
            cosmeticRoot.SetParent(modelRoot, false);
            cosmeticRoot.localPosition = Vector3.zero;
            cosmeticRoot.localRotation = Quaternion.identity;
            cosmeticRoot.localScale = Vector3.one;

            BuildTag();
            BuildHelmet();
            ResolveStickRenderer();
        }

        void BuildTag()
        {
            GameObject go = new GameObject(TagName);
            go.transform.SetParent(cosmeticRoot, false);
            go.transform.localPosition = new Vector3(0f, headTopLocalY + tagHeight, 0f);
            go.transform.localRotation = Quaternion.identity;

            tagCanvas = go.AddComponent<Canvas>();
            tagCanvas.renderMode = RenderMode.WorldSpace;
            tagCanvas.sortingOrder = 20;
            RectTransform canvasRt = go.GetComponent<RectTransform>();
            if (canvasRt == null) canvasRt = go.AddComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(620f, 140f);
            go.transform.localScale = Vector3.one * tagWorldScale;

            GameObject textGo = new GameObject("TAG_TEXT");
            textGo.transform.SetParent(go.transform, false);
            tagText = textGo.AddComponent<Text>();
            tagText.font = ResolveFont();
            tagText.fontSize = 84;
            tagText.fontStyle = FontStyle.Bold;
            tagText.alignment = TextAnchor.MiddleCenter;
            tagText.horizontalOverflow = HorizontalWrapMode.Overflow;
            tagText.verticalOverflow = VerticalWrapMode.Overflow;
            tagText.raycastTarget = false;
            tagText.color = Color.white;
            RectTransform textRt = tagText.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            tagGradient = textGo.AddComponent<GradientTextEffect>();
            tagRenderers = go.GetComponentsInChildren<Renderer>(true);
            go.SetActive(false);
        }

        Font ResolveFont()
        {
            if (tagFont != null) return tagFont;
#if UNITY_EDITOR
            tagFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/gorilla-tag-font.otf");
#endif
            if (tagFont == null) tagFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return tagFont;
        }

        void BuildHelmet()
        {
            helmet = new GameObject(HelmetName);
            helmet.transform.SetParent(cosmeticRoot, false);
            helmet.transform.localPosition = Vector3.zero;
            helmet.transform.localRotation = Quaternion.identity;
            helmet.transform.localScale = Vector3.one;

            Material shell = NewMat(new Color(0.07f, 0.075f, 0.09f, 1f), 0.25f, 0.7f);
            Material accent = NewMat(new Color(1f, 0.48f, 0.08f, 1f), 0.1f, 0.6f);
            Material visor = NewMat(new Color(0.02f, 0.02f, 0.03f, 1f), 0.85f, 0.85f);

            // Shell (sphere squashed into an aero MTB dome)
            AddPart(PrimitiveType.Sphere, "SHELL", new Vector3(0f, helmetY(), 0.0f),
                new Vector3(0.36f, 0.27f, 0.42f), Quaternion.identity, shell);
            // Rear tail
            AddPart(PrimitiveType.Sphere, "REAR_TAIL", new Vector3(0f, helmetY() - 0.03f, -0.15f),
                new Vector3(0.26f, 0.16f, 0.26f), Quaternion.identity, shell);
            // Top ridge stripe
            AddPart(PrimitiveType.Cube, "STRIPE", new Vector3(0f, helmetY() + 0.115f, -0.02f),
                new Vector3(0.055f, 0.035f, 0.34f), Quaternion.Euler(-6f, 0f, 0f), accent);
            // Peak / visor
            AddPart(PrimitiveType.Cube, "PEAK", new Vector3(0f, helmetY() + 0.055f, 0.185f),
                new Vector3(0.33f, 0.028f, 0.16f), Quaternion.Euler(16f, 0f, 0f), accent);
            // Chin guard
            AddPart(PrimitiveType.Cube, "CHIN_GUARD", new Vector3(0f, helmetY() - 0.105f, 0.155f),
                new Vector3(0.30f, 0.085f, 0.12f), Quaternion.Euler(-8f, 0f, 0f), shell);
            // Goggle lens
            AddPart(PrimitiveType.Cube, "LENS", new Vector3(0f, helmetY() - 0.025f, 0.185f),
                new Vector3(0.27f, 0.075f, 0.035f), Quaternion.identity, visor);
            // Side vents
            AddPart(PrimitiveType.Cube, "VENT_L", new Vector3(-0.155f, helmetY() + 0.01f, -0.02f),
                new Vector3(0.03f, 0.06f, 0.18f), Quaternion.identity, accent);
            AddPart(PrimitiveType.Cube, "VENT_R", new Vector3(0.155f, helmetY() + 0.01f, -0.02f),
                new Vector3(0.03f, 0.06f, 0.18f), Quaternion.identity, accent);
            helmet.SetActive(false);
        }

        float helmetY() { return Mathf.Max(0.3f, headTopLocalY - 0.13f); }

        void AddPart(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            part.transform.SetParent(helmet.transform, false);
            part.transform.localPosition = pos;
            part.transform.localRotation = rot;
            part.transform.localScale = scale;
            MeshRenderer r = part.GetComponent<MeshRenderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        static Material NewMat(Color color, float metallic, float smoothness)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.name = "COSMETIC_RUNTIME";
            SetColor(m, color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            return m;
        }

        static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.color = c;
        }

        void ResolveStickRenderer()
        {
            Renderer[] all = modelRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (r == null) continue;
                if (r.gameObject.name == "STICKMAN_MESH")
                {
                    stickRenderer = r;
                    break;
                }
            }
            if (stickRenderer == null && all.Length > 0) stickRenderer = all[0];
            if (stickRenderer != null)
            {
                Material src = stickRenderer.sharedMaterial;
                if (src != null)
                {
                    stickMaterial = new Material(src);
                    stickMaterial.name = "PLAYER_SKIN_RUNTIME";
                    stickRenderer.sharedMaterial = stickMaterial;
                    if (stickMaterial.HasProperty("_BaseColor")) stickOriginalColor = stickMaterial.GetColor("_BaseColor");
                    else if (stickMaterial.HasProperty("_Color")) stickOriginalColor = stickMaterial.GetColor("_Color");
                    stickHasColor = stickMaterial.HasProperty("_BaseColor") || stickMaterial.HasProperty("_Color") || true;
                }
            }
            shownSkinApplied = false;
        }

        // Applies the equipped tag / helmet / skin. force re-applies even when the
        // equipped ids look unchanged (new material instance, gradient refresh).
        public void Refresh(bool force = false)
        {
            EnsureBuilt();

            string tagId = Cosmetics.ActiveTagId;
            string tagTxt = Cosmetics.ActiveTagText;
            bool tagOn = !string.IsNullOrEmpty(tagId) && !string.IsNullOrEmpty(tagTxt);
            if (force || tagOn != shownTagActive || tagTxt != shownTag)
            {
                shownTagActive = tagOn;
                shownTag = tagTxt;
                if (tagCanvas != null)
                {
                    tagCanvas.gameObject.SetActive(tagOn);
                    if (tagOn)
                    {
                        tagText.text = tagTxt;
                        Color a = Color.white, b = Color.white, c = Color.white;
                        Cosmetics.TryGetTagGradient(tagId, out a, out b, out c);
                        // Show the complete gradient across the text.
                        tagGradient.SetColors(a, b, c);
                        tagText.SetVerticesDirty();
                    }
                }
            }

            string hatId = Cosmetics.ActiveHatId;
            if (force || hatId != shownHat)
            {
                shownHat = hatId;
                ApplyHelmetVisibility();
            }

            bool skinOn = Cosmetics.HasActiveSkin;
            Color skin = skinOn ? Cosmetics.ActiveSkinColor : Color.white;
            bool skinChanged = force || skinOn != shownSkinApplied || !Approximately(skin, shownSkin);
            if (skinChanged && stickRenderer != null)
            {
                if (stickMaterial == null) ResolveStickRenderer();
                if (stickMaterial != null)
                {
                    Color use = skinOn ? skin : stickOriginalColor;
                    SetColor(stickMaterial, use);
                    if (stickMaterial.HasProperty("_BaseMap") && stickMaterial.GetTexture("_BaseMap") != null && skinOn)
                    {
                        // Lit materials tint the albedo map by _BaseColor; no texture swap needed.
                    }
                }
                shownSkinApplied = skinOn;
                shownSkin = skin;
            }
        }

        static bool Approximately(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f && Mathf.Abs(a.b - b.b) < 0.002f;
        }

        // First person is any camera blend below a quarter of the way to third person.
        // The helmet mesh would sit in front of the eye, so it only renders once the
        // camera has pulled out behind the rider.
        const float ThirdPersonShowBlend = 0.25f;

        bool FirstPersonCamera()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            return controller != null && controller.ThirdPersonBlend < ThirdPersonShowBlend;
        }

        void ApplyHelmetVisibility()
        {
            if (helmet == null) return;
            bool equipped = shownHat == Cosmetics.IdMtbHelmet;
            bool want = equipped && !FirstPersonCamera();
            if (helmet.activeSelf != want) helmet.SetActive(want);
        }

        void LateUpdate()
        {
            if (helmet != null) ApplyHelmetVisibility();
            if (tagCanvas == null || !tagCanvas.gameObject.activeSelf) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform ct = tagCanvas.transform;
            ct.rotation = cam.transform.rotation;
            Vector3 scale = modelRoot != null ? modelRoot.lossyScale : Vector3.one;
            float s = tagWorldScale / Mathf.Max(0.0001f, Mathf.Abs(scale.y));
            ct.localScale = new Vector3(s, s, s);
        }

        // Read-only accessors for the smoke test.
        public bool TagVisible { get { return tagCanvas != null && tagCanvas.gameObject.activeSelf; } }
        public string TagShownText { get { return tagText != null ? tagText.text : ""; } }
        public bool HelmetVisible { get { return helmet != null && helmet.activeSelf; } }
        // True when the helmet is the equipped hat, regardless of camera mode.
        public bool HelmetEquipped { get { return shownHat == Cosmetics.IdMtbHelmet; } }
        public bool HelmetHiddenFirstPerson { get { return HelmetEquipped && FirstPersonCamera(); } }
        public Color ActiveSkinColorApplied { get { return shownSkin; } }
        public bool SkinApplied { get { return shownSkinApplied; } }
    }
}
