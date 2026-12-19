using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CassPrototype.EditorTools
{
    // Builds the bottom-left VICINITY radar widget under HUD_CANVAS:
    //   MINIMAP (panel, accent strip, header, circular RawImage MAP_VIEW, footer, M hint, CassMinimap)
    // plus the M-toggled full-city overlay:
    //   FULLMAP (dim backdrop, centered frame, header, hint, 1024x578 RawImage FULLMAP_VIEW, footer)
    // Both are inserted before ROOM_PANEL / PAUSE_MENU so those panels draw on top.
    // Called from CassUIBuilder.BuildGameCanvas and from CassPrototype > Rebuild Minimap HUD.
    public static class CassMinimapBuilder
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string FontPath = "Assets/Fonts/gorilla-tag-font.otf";
        const string MinimapName = "MINIMAP";
        const string FullMapName = "FULLMAP";

        [MenuItem("CassPrototype/Rebuild Minimap HUD")]
        public static void Install()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new System.Exception("SampleScene not found: " + ScenePath);

            Transform hud = FindHud(scene);
            if (hud == null) throw new System.Exception("HUD_CANVAS not found in SampleScene.");

            Font font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null) Debug.LogWarning("[CASS] Font missing at " + FontPath);

            RectTransform root = BuildInto(hud, font);

            CassMinimap mini = root != null ? root.GetComponent<CassMinimap>() : null;
            PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
            CassNetwork net = Object.FindFirstObjectByType<CassNetwork>();
            if (mini != null)
            {
                if (mini.player == null) mini.player = pc;
                mini.network = net;
                EditorUtility.SetDirty(mini);
            }
            if (net != null && pc != null && net.positionSource == null)
            {
                net.positionSource = pc.transform;
                EditorUtility.SetDirty(net);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[CASS] MINIMAP VALIDATION root=" + (root != null) +
                      " player=" + (mini != null && mini.player != null) +
                      " network=" + (mini != null && mini.network != null) +
                      " mapImage=" + (mini != null && mini.mapImage != null) +
                      " header=" + (mini != null && mini.headerText != null) +
                      " footer=" + (mini != null && mini.footerText != null) +
                      " fullRoot=" + (mini != null && mini.fullMapRoot != null) +
                      " fullImage=" + (mini != null && mini.fullMapImage != null) +
                      " fullFooter=" + (mini != null && mini.fullMapFooter != null) +
                      " fullHint=" + (mini != null && mini.fullMapHint != null) +
                      " positionSource=" + (net != null && net.positionSource != null) +
                      " sibling=" + (root != null ? root.GetSiblingIndex().ToString() : "?")); 
        }

        public static RectTransform BuildInto(Transform hudRoot, Font font)
        {
            if (hudRoot == null) return null;

            Transform old = hudRoot.Find(MinimapName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform oldFull = hudRoot.Find(FullMapName);
            if (oldFull != null) Object.DestroyImmediate(oldFull.gameObject);

            // Insert before the fullscreen social panels so they and the pause menu draw on top.
            int insertIndex = hudRoot.childCount;
            Transform roomPanel = hudRoot.Find("ROOM_PANEL");
            if (roomPanel != null) insertIndex = roomPanel.GetSiblingIndex();
            else
            {
                Transform pauseMenu = hudRoot.Find("PAUSE_MENU");
                if (pauseMenu != null) insertIndex = pauseMenu.GetSiblingIndex();
            }

            // ---------------- VICINITY radar widget ----------------
            RectTransform root = CassUIBuilder.NewRect(MinimapName, hudRoot);
            CassUIBuilder.Place(root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 46f), new Vector2(348f, 396f));
            if (insertIndex >= 0 && insertIndex < hudRoot.childCount) root.SetSiblingIndex(insertIndex);

            Image bg = CassUIBuilder.NewImage("BG", root, new Color(0.03f, 0.03f, 0.05f, 0.78f));
            CassUIBuilder.Stretch(bg.rectTransform, 0f, 0f, 0f, 0f);

            Image accent = CassUIBuilder.NewImage("ACCENT", root, CassUIBuilder.Orange);
            accent.rectTransform.anchorMin = new Vector2(0f, 0f);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.offsetMin = new Vector2(0f, 0f);
            accent.rectTransform.offsetMax = new Vector2(6f, 0f);

            Text header = CassUIBuilder.NewText("HEADER", root, "VICINITY", 18, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -8f), new Vector2(200f, 24f));

            Text keyHint = CassUIBuilder.NewText("MAP_KEY_HINT", root, "M: CITY MAP", 13, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleRight, font);
            CassUIBuilder.Place(keyHint.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -10f), new Vector2(140f, 20f));

            // Circular radar: the texture itself carries transparent corners and an orange rim.
            RectTransform viewRt = CassUIBuilder.NewRect("MAP_VIEW", root);
            CassUIBuilder.Place(viewRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -38f), new Vector2(320f, 320f));
            RawImage raw = viewRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.color = Color.white;

            Text footer = CassUIBuilder.NewText("FOOTER", root, "SOLO", 14, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 12f), new Vector2(200f, 18f));

            CassMinimap mini = root.gameObject.AddComponent<CassMinimap>();
            mini.mapImage = raw;
            mini.headerText = header;
            mini.footerText = footer;
            mini.player = Object.FindFirstObjectByType<PlayerController>();
            mini.network = Object.FindFirstObjectByType<CassNetwork>();
            mini.texWidth = 1024;
            mini.texHeight = 578;
            mini.radarSize = 320;
            mini.radarRadiusMeters = 70f;

            // ---------------- FULLMAP overlay (M) ----------------
            RectTransform fullRoot = CassUIBuilder.NewRect(FullMapName, hudRoot);
            CassUIBuilder.Stretch(fullRoot, 0f, 0f, 0f, 0f);
            fullRoot.SetSiblingIndex(Mathf.Min(root.GetSiblingIndex() + 1, hudRoot.childCount - 1));

            Image backdrop = CassUIBuilder.NewImage("BACKDROP", fullRoot, new Color(0.01f, 0.014f, 0.024f, 0.80f));
            CassUIBuilder.Stretch(backdrop.rectTransform, 0f, 0f, 0f, 0f);

            RectTransform panel = CassUIBuilder.NewRect("MAP_FRAME", fullRoot);
            CassUIBuilder.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 710f));
            Image panelBg = CassUIBuilder.NewImage("PANEL_BG", panel, new Color(0.035f, 0.04f, 0.055f, 0.95f));
            CassUIBuilder.Stretch(panelBg.rectTransform, 0f, 0f, 0f, 0f);
            Image panelAccent = CassUIBuilder.NewImage("PANEL_ACCENT", panel, CassUIBuilder.Orange);
            panelAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            panelAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            panelAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            panelAccent.rectTransform.offsetMin = new Vector2(0f, -5f);
            panelAccent.rectTransform.offsetMax = new Vector2(0f, 0f);

            Text fullHeader = CassUIBuilder.NewText("FULLMAP_HEADER", panel, "CITY MAP  -  FULL TERRITORY", 22, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(fullHeader.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -16f), new Vector2(620f, 30f));

            Text fullHint = CassUIBuilder.NewText("FULLMAP_HINT", panel, "M / ESC  CLOSE", 15, new Color(1f, 1f, 1f, 0.62f), TextAnchor.MiddleRight, font);
            CassUIBuilder.Place(fullHint.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -18f), new Vector2(320f, 26f));

            Image border = CassUIBuilder.NewImage("MAP_BORDER", panel, new Color(1f, 1f, 1f, 0.16f));
            CassUIBuilder.Place(border.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(1030f, 584f));

            RectTransform fullViewRt = CassUIBuilder.NewRect("FULLMAP_VIEW", panel);
            CassUIBuilder.Place(fullViewRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(1024f, 578f));
            RawImage fullRaw = fullViewRt.gameObject.AddComponent<RawImage>();
            fullRaw.raycastTarget = false;
            fullRaw.color = Color.white;

            Text fullFooter = CassUIBuilder.NewText("FULLMAP_FOOTER", panel, "SOLO", 15, new Color(1f, 1f, 1f, 0.66f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(fullFooter.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 18f), new Vector2(760f, 22f));

            mini.fullMapRoot = fullRoot.gameObject;
            mini.fullMapImage = fullRaw;
            mini.fullMapFooter = fullFooter;
            mini.fullMapHint = fullHint;
            fullRoot.gameObject.SetActive(false);
            return root;
        }

        static Transform FindHud(Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                    if (t.name == "HUD_CANVAS") return t;
            }
            return null;
        }
    }
}
