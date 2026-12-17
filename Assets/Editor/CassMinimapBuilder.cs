using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CassPrototype.EditorTools
{
    // Builds the bottom-left CITY MAP widget under HUD_CANVAS:
    //   MINIMAP (panel, accent strip, header, map border, RawImage MAP_VIEW, footer, CassMinimap)
    // Inserted before ROOM_PANEL so room / chat / pause overlays draw above it.
    // Called from CassUIBuilder.BuildGameCanvas and from CassPrototype > Rebuild Minimap HUD.
    public static class CassMinimapBuilder
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string FontPath = "Assets/Fonts/gorilla-tag-font.otf";
        const string MinimapName = "MINIMAP";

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
                      " positionSource=" + (net != null && net.positionSource != null) +
                      " sibling=" + (root != null ? root.GetSiblingIndex().ToString() : "?"));
        }

        public static RectTransform BuildInto(Transform hudRoot, Font font)
        {
            if (hudRoot == null) return null;

            Transform old = hudRoot.Find(MinimapName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // Insert before the fullscreen social panels so they and the pause menu draw on top.
            int insertIndex = hudRoot.childCount;
            Transform roomPanel = hudRoot.Find("ROOM_PANEL");
            if (roomPanel != null) insertIndex = roomPanel.GetSiblingIndex();
            else
            {
                Transform pauseMenu = hudRoot.Find("PAUSE_MENU");
                if (pauseMenu != null) insertIndex = pauseMenu.GetSiblingIndex();
            }

            RectTransform root = CassUIBuilder.NewRect(MinimapName, hudRoot);
            CassUIBuilder.Place(root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 58f), new Vector2(574f, 308f));
            if (insertIndex >= 0 && insertIndex < hudRoot.childCount) root.SetSiblingIndex(insertIndex);

            Image bg = CassUIBuilder.NewImage("BG", root, new Color(0.03f, 0.03f, 0.05f, 0.78f));
            CassUIBuilder.Stretch(bg.rectTransform, 0f, 0f, 0f, 0f);

            Image accent = CassUIBuilder.NewImage("ACCENT", root, CassUIBuilder.Orange);
            accent.rectTransform.anchorMin = new Vector2(0f, 0f);
            accent.rectTransform.anchorMax = new Vector2(0f, 1f);
            accent.rectTransform.pivot = new Vector2(0f, 0.5f);
            accent.rectTransform.offsetMin = new Vector2(0f, 0f);
            accent.rectTransform.offsetMax = new Vector2(6f, 0f);

            Text header = CassUIBuilder.NewText("HEADER", root, "CITY MAP", 18, new Color(1f, 0.72f, 0.3f, 1f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -8f), new Vector2(260f, 24f));

            Image border = CassUIBuilder.NewImage("MAP_BORDER", root, new Color(1f, 1f, 1f, 0.14f));
            CassUIBuilder.Place(border.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(9f, -33f), new Vector2(556f, 252f));

            RectTransform viewRt = CassUIBuilder.NewRect("MAP_VIEW", root);
            CassUIBuilder.Place(viewRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -36f), new Vector2(550f, 246f));
            RawImage raw = viewRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.color = Color.white;

            Text footer = CassUIBuilder.NewText("FOOTER", root, "SOLO", 14, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, font);
            CassUIBuilder.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 8f), new Vector2(280f, 18f));

            CassMinimap mini = root.gameObject.AddComponent<CassMinimap>();
            mini.mapImage = raw;
            mini.headerText = header;
            mini.footerText = footer;
            mini.player = Object.FindFirstObjectByType<PlayerController>();
            mini.network = Object.FindFirstObjectByType<CassNetwork>();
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
