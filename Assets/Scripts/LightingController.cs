using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CassPrototype
{
    [Serializable]
    public class ThemeSetup
    {
        public TimeTheme theme;
        public bool fogEnabled = true;
        public Color fogColor = new Color(0.62f, 0.72f, 0.86f, 1f);
        public float fogDensity = 0.0025f;
        public Color ambientSky = new Color(0.55f, 0.66f, 0.84f, 1f);
        public Color ambientEquator = new Color(0.44f, 0.48f, 0.50f, 1f);
        public Color ambientGround = new Color(0.22f, 0.25f, 0.20f, 1f);

        // Legacy fields: the old CassPrototype scene builder still assigns these.
        // The SampleScene switcher toggles the scene's light groups instead.
        public Material skybox;
        public Color sunColor = Color.white;
        public float sunIntensity = 1.4f;
        public Vector3 sunEuler = new Vector3(46f, -30f, 0f);
        public float exposure = 1f;
    }

    // Theme switcher for SampleScene. The scene already owns three light groups
    // under LightingOptions (SkyLight / NightLight / WinterLight), each with its own
    // sky dome mesh, directional light and props. A switch disables all three groups
    // first, then enables only the selected one, points RenderSettings.sun at that
    // group's directional light and turns the global default skybox off so the
    // selected group's dome is the only sky. Fog + trilight ambient are layered on top.
    public class LightingController : MonoBehaviour
    {
        [Header("SCENE LIGHT GROUPS")]
        public GameObject dayGroup;
        public GameObject winterGroup;
        public GameObject nightGroup;

        // Legacy reference assigned by the old CassPrototype builder; unused here.
        public Light sun;

        [Header("GLOBAL SKY")]
        public bool disableGlobalSkybox = true;

        [Header("PER-THEME FOG / AMBIENT")]
        public ThemeSetup[] themes;

        Camera cam;

        // The sky dome groups were authored by hand and the dome only frames the map
        // when the LightingOptions root keeps this exact transform. Pinning it in code
        // means a scene save, a rebuild or a stray drag in the editor can never shrink
        // the sky back to unit scale.
        public static readonly Vector3 AuthoredSkyboxPosition = new Vector3(48f, -3.838f, -1.5457f);
        public static readonly Vector3 AuthoredSkyboxScale = new Vector3(1.6364f, 1.6364f, 1.6364f);

        void Awake()
        {
            transform.localPosition = AuthoredSkyboxPosition;
            transform.localRotation = Quaternion.identity;
            transform.localScale = AuthoredSkyboxScale;
        }

        void OnEnable() { GameSettings.Changed += ApplyCurrent; }
        void OnDisable() { GameSettings.Changed -= ApplyCurrent; }
        void Start() { ApplyCurrent(); }

        public void ApplyCurrent() { Apply(GameSettings.Theme); }

        public void Apply(TimeTheme theme)
        {
            // All groups off first, then the selected one on. This is what keeps the
            // previous theme's lights, sky dome and props from staying enabled.
            if (dayGroup != null) dayGroup.SetActive(false);
            if (winterGroup != null) winterGroup.SetActive(false);
            if (nightGroup != null) nightGroup.SetActive(false);

            GameObject active = null;
            if (theme == TimeTheme.DAY) active = dayGroup != null ? dayGroup : null;
            else if (theme == TimeTheme.WINTER) active = winterGroup != null ? winterGroup : null;
            else if (theme == TimeTheme.NIGHT) active = nightGroup != null ? nightGroup : null;
            if (active != null) active.SetActive(true);

            // The active group's directional light becomes the URP main light.
            Light activeSun = active != null ? FindDirectional(active.transform) : null;
            if (activeSun != null) RenderSettings.sun = activeSun;

            ThemeSetup setup = Find(theme);
            if (setup == null) return;

            RenderSettings.fog = setup.fogEnabled;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = setup.fogColor;
            RenderSettings.fogDensity = setup.fogDensity;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = setup.ambientSky;
            RenderSettings.ambientEquatorColor = setup.ambientEquator;
            RenderSettings.ambientGroundColor = setup.ambientGround;

            // The scene's skyboxes are huge dome meshes inside the LightingOptions
            // groups, not RenderSettings.skybox materials. Drop the default global
            // skybox and clear the camera to the theme colour so nothing from the
            // previous theme's sky can leak around the dome.
            if (disableGlobalSkybox)
            {
                RenderSettings.skybox = null;
                if (cam == null) cam = Camera.main;
                if (cam == null) cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = setup.fogColor;
                }
            }

            DynamicGI.UpdateEnvironment();
        }

        static Light FindDirectional(Transform root)
        {
            Light best = null;
            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null || l.type != LightType.Directional) continue;
                if (best == null || l.intensity > best.intensity) best = l;
            }
            return best;
        }

        ThemeSetup Find(TimeTheme theme)
        {
            if (themes == null) return null;
            for (int i = 0; i < themes.Length; i++)
            {
                if (themes[i] != null && themes[i].theme == theme) return themes[i];
            }
            return null;
        }
    }
}
