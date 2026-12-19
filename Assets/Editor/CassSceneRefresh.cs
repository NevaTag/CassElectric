using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CassPrototype.EditorTools
{
    // Applies the HUD / pause-menu / skybox / NPC-traffic half of the GTA-scale
    // update to SampleScene without touching the map roots or the spawn house:
    //   - rebuilds HUD_CANVAS from CassUIBuilder (new NPC CARS settings block)
    //   - pins the rescaled LightingOptions skybox + Snow slab in the saved scene
    //   - ensures the NPC_TRAFFIC root carries NpcTraffic wired to project materials
    public static class CassSceneRefresh
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string FontPath = "Assets/Fonts/gorilla-tag-font.otf";
        const string MatFolder = "Assets/Materials/Cass/Map";

        [MenuItem("CassPrototype/Refresh HUD + Traffic")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new System.Exception("SampleScene not found: " + ScenePath);

            GameObject guiGo = FindRoot(scene, "GUI");
            if (guiGo == null) throw new System.Exception("SampleScene has no GUI root.");

            Font font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null) Debug.LogWarning("[CASS] Font missing at " + FontPath);

            // Drop the previous generated HUD (root or nested) before rebuilding it.
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go == null) continue;
                if (go.name == "EVENT_SYSTEM" || go.name == "HUD_CANVAS")
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                Transform[] kids = go.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < kids.Length; i++)
                {
                    Transform t = kids[i];
                    if (t != null && (t.name == "EVENT_SYSTEM" || t.name == "HUD_CANVAS"))
                        Object.DestroyImmediate(t.gameObject);
                }
            }

            ScooterController scooter = Object.FindFirstObjectByType<ScooterController>();
            CashLevelSystem economy = Object.FindFirstObjectByType<CashLevelSystem>();
            PauseMenu pause = CassUIBuilder.BuildGameCanvas(font, scooter, economy, guiGo.transform);
            if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
                CassUIBuilder.BuildEventSystem();

            // Re-bind the scene-side owners to the fresh canvas components.
            CassNetwork net = Object.FindFirstObjectByType<CassNetwork>();
            CassNetworkUI ui = Object.FindFirstObjectByType<CassNetworkUI>();
            if (ui != null && net != null) { ui.network = net; EditorUtility.SetDirty(ui); }
            CassMinimap mini = Object.FindFirstObjectByType<CassMinimap>();
            PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
            if (mini != null)
            {
                mini.network = net;
                if (mini.player == null) mini.player = pc;
                EditorUtility.SetDirty(mini);
            }

            // Skybox root + winter snow slab, matching LightingController.Awake().
            GameObject lightingGo = FindRoot(scene, "LightingOptions");
            if (lightingGo != null)
            {
                Transform lighting = lightingGo.transform;
                lighting.localPosition = LightingController.AuthoredSkyboxPosition;
                lighting.localRotation = Quaternion.identity;
                lighting.localScale = LightingController.AuthoredSkyboxScale;
                Transform snow = lighting.GetComponentInChildren<Transform>(true);
                foreach (Transform t in lighting.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name == "Snow") { snow = t; break; }
                if (snow != null && snow.name == "Snow")
                {
                    float s = LightingController.AuthoredSkyboxScale.x;
                    float w = (CassWorldLayout.GroundXMax - CassWorldLayout.GroundXMin) + 40f;
                    float d = (CassWorldLayout.GroundZMax - CassWorldLayout.GroundZMin) + 40f;
                    snow.localPosition = new Vector3(0f, -0.03f, 0f);
                    snow.localScale = new Vector3(w / s, 0.1f / s, d / s);
                }
                EditorUtility.SetDirty(lighting);
            }

            NpcTraffic traffic = EnsureTraffic(scene);
            Debug.Log("[CASS] SCENE REFRESH pause=" + (pause != null) +
                      " storeUi=" + (Object.FindFirstObjectByType<StoreUI>() != null) +
                      " networkUi=" + (ui != null) +
                      " minimap=" + (mini != null) +
                      " traffic=" + (traffic != null) +
                      " trafficMats=" + (traffic != null && traffic.paintSourceMats != null && traffic.paintSourceMats.Length == NpcTraffic.PaintVariantCount) +
                      " lightingPos=" + (lightingGo != null ? lightingGo.transform.position.ToString("0.0") : "missing") +
                      " lightingScale=" + (lightingGo != null ? lightingGo.transform.localScale.x.ToString("0.0") : "missing"));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[CASS] SCENE REFRESH DONE");
        }

        static NpcTraffic EnsureTraffic(Scene scene)
        {
            GameObject go = FindRoot(scene, "NPC_TRAFFIC");
            if (go == null)
            {
                go = new GameObject("NPC_TRAFFIC");
                SceneManager.MoveGameObjectToScene(go, scene);
            }
            NpcTraffic traffic = go.GetComponent<NpcTraffic>();
            if (traffic == null) traffic = go.AddComponent<NpcTraffic>();

            string[] paintNames =
            {
                "ENV_PROP_CAR", "ENV_PROP_CAR_RED", "ENV_PROP_CAR_WHITE", "ENV_PROP_CAR_BLACK",
                "ENV_PROP_CAR_SILVER", "ENV_PROP_CAR_BLUE", "ENV_PROP_CAR_GREEN", "ENV_PROP_CAR_YELLOW",
                "ENV_PROP_CAR_ORANGE"
            };
            Material[] paints = new Material[paintNames.Length];
            bool allFound = true;
            for (int i = 0; i < paintNames.Length; i++)
            {
                paints[i] = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/" + paintNames[i] + ".mat");
                if (paints[i] == null) allFound = false;
            }
            traffic.paintSourceMats = allFound ? paints : null;
            traffic.glassSourceMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/ENV_PROP_GLASS.mat");
            traffic.tyreSourceMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/ENV_PROP_TYRE.mat");
            traffic.chromeSourceMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/ENV_PROP_CHROME.mat");
            traffic.lampSourceMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/ENV_PROP_LAMP.mat");
            traffic.tailSourceMat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/ENV_PROP_SIGN.mat");
            EditorUtility.SetDirty(traffic);
            return traffic;
        }

        static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go != null && go.name == name) return go;
            return null;
        }
    }
}
