using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CassPrototype.EditorTools
{
    // One-click scene builder. Menu: CASS PROTOTYPE > Build Everything.
    // Also auto-runs once when the game scenes are missing (non-batch editor only).
    public static class CassPrototypeBuilder
    {
        const string SCENE_GAME = "Assets/Scenes/CassPrototype.unity";
        const string SCENE_LOADING = "Assets/Scenes/Loading.unity";
        const string FONT_PATH = "Assets/Fonts/gorilla-tag-font.otf";
        const string PLAYER_FBX = "Assets/Models/Player/Gilla_PlayerModel.fbx";
        const string PLAYER_ALBEDO = "Assets/Models/Player/Gilla_Albedo.png";
        const string SCOOTER_OBJ = "Assets/Models/Scooter/g4g4.obj";
        const string GRASS_TEX = "Assets/Skybox's/0285454305dd6008fd28ad16cb24c620.jpg";
        const string SKY_DAY = "Assets/Skybox's/sky_water_landscape.jpg";
        const string SKY_WINTER = "Assets/Skybox's/WinterForest_8k.jpg";
        const string SKY_NIGHT = "Assets/Skybox's/images (1).jpg";

        static Font s_Font;
        static Material s_Grass, s_Asphalt, s_Player, s_Rubber, s_Metal, s_Orange, s_Deck, s_Screen;

        [MenuItem("CASS PROTOTYPE/Build Everything")]
        public static void BuildAll()
        {
            try
            {
                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Loading assets...", 0.05f);
                s_Font = AssetDatabase.LoadAssetAtPath<Font>(FONT_PATH);
                if (s_Font == null) Debug.LogWarning("[CASS] Font missing at " + FONT_PATH);

                CreateMaterials();
                ThemeSetup[] themes = CreateThemes();

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Building game scene...", 0.25f);
                BuildGameScene(themes);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Building loading scene...", 0.75f);
                BuildLoadingScene();

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Saving project settings...", 0.92f);
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(SCENE_LOADING, true),
                    new EditorBuildSettingsScene(SCENE_GAME, true)
                };
                PlayerSettings.productName = "CASS'S PROTOTYPE";
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[CASS PROTOTYPE] BUILD COMPLETE - scenes: " + SCENE_LOADING + ", " + SCENE_GAME);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ---------------- materials ----------------

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static void ReplaceAsset(Material mat, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mat, path);
        }

        static Material Lit(Color color, Texture2D map = null, float metallic = 0f, float smoothness = 0.35f, Vector2? tiling = null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material mat = new Material(sh);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.color = color;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (map != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", map);
                mat.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            }
            return mat;
        }

        static void CreateMaterials()
        {
            EnsureFolder("Assets/Materials/Cass");

            Texture2D grass = AssetDatabase.LoadAssetAtPath<Texture2D>(GRASS_TEX);
            if (grass != null)
            {
                TextureImporter ti = AssetImporter.GetAtPath(GRASS_TEX) as TextureImporter;
                if (ti != null && ti.wrapMode != TextureWrapMode.Repeat)
                {
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.SaveAndReimport();
                }
            }
            s_Grass = Lit(new Color(0.72f, 0.78f, 0.70f, 1f), grass, 0f, 0.12f, new Vector2(48f, 48f));
            ReplaceAsset(s_Grass, "Assets/Materials/Cass/GROUND_GRASS.mat");

            s_Asphalt = Lit(new Color(0.16f, 0.16f, 0.18f, 1f), null, 0f, 0.22f);
            ReplaceAsset(s_Asphalt, "Assets/Materials/Cass/RAMP_ASPHALT.mat");

            Texture2D gilla = AssetDatabase.LoadAssetAtPath<Texture2D>(PLAYER_ALBEDO);
            s_Player = Lit(Color.white, gilla, 0f, 0.15f);
            ReplaceAsset(s_Player, "Assets/Materials/Cass/PLAYER_GILLA.mat");

            s_Rubber = Lit(new Color(0.045f, 0.045f, 0.05f, 1f), null, 0f, 0.25f);
            ReplaceAsset(s_Rubber, "Assets/Materials/Cass/SCOOTER_RUBBER.mat");

            s_Metal = Lit(new Color(0.52f, 0.54f, 0.58f, 1f), null, 0.8f, 0.62f);
            ReplaceAsset(s_Metal, "Assets/Materials/Cass/SCOOTER_METAL.mat");

            s_Orange = Lit(new Color(1f, 0.40f, 0.06f, 1f), null, 0.35f, 0.55f);
            ReplaceAsset(s_Orange, "Assets/Materials/Cass/SCOOTER_ORANGE.mat");

            s_Deck = Lit(new Color(0.07f, 0.07f, 0.08f, 1f), null, 0f, 0.5f);
            ReplaceAsset(s_Deck, "Assets/Materials/Cass/SCOOTER_DECK.mat");

            s_Screen = Lit(new Color(0.1f, 0.9f, 1f, 1f), null, 0f, 0.8f);
            if (s_Screen.HasProperty("_EmissionColor"))
            {
                s_Screen.EnableKeyword("_EMISSION");
                s_Screen.SetColor("_EmissionColor", new Color(0.1f, 0.8f, 1f) * 1.8f);
            }
            ReplaceAsset(s_Screen, "Assets/Materials/Cass/SCOOTER_SCREEN.mat");
        }

        static Material MakeSkybox(string theme, string texPath)
        {
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Shader sh = Shader.Find("Skybox/Panoramic");
            Material mat = new Material(sh);
            mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_Mapping")) mat.SetFloat("_Mapping", 1f);
            if (mat.HasProperty("_ImageType")) mat.SetFloat("_ImageType", 0f);
            if (mat.HasProperty("_Exposure")) mat.SetFloat("_Exposure", 1.15f);
            if (mat.HasProperty("_Tint")) mat.SetColor("_Tint", Color.white);
            if (mat.HasProperty("_Rotation")) mat.SetFloat("_Rotation", 0f);
            ReplaceAsset(mat, "Assets/LightingOptions/" + theme + "/Skybox_" + theme + ".mat");
            return mat;
        }

        static ThemeSetup[] CreateThemes()
        {
            EnsureFolder("Assets/LightingOptions");
            EnsureFolder("Assets/LightingOptions/DAY");
            EnsureFolder("Assets/LightingOptions/WINTER");
            EnsureFolder("Assets/LightingOptions/NIGHT");

            Material day = MakeSkybox("DAY", SKY_DAY);
            Material winter = MakeSkybox("WINTER", SKY_WINTER);
            Material night = MakeSkybox("NIGHT", SKY_NIGHT);

            ThemeSetup daySetup = new ThemeSetup
            {
                theme = TimeTheme.DAY,
                skybox = day,
                sunColor = new Color(1f, 0.96f, 0.86f, 1f),
                sunIntensity = 1.55f,
                sunEuler = new Vector3(48f, -30f, 0f),
                fogColor = new Color(0.65f, 0.76f, 0.90f, 1f),
                fogDensity = 0.0022f,
                ambientSky = new Color(0.55f, 0.68f, 0.86f, 1f),
                ambientEquator = new Color(0.45f, 0.50f, 0.52f, 1f),
                ambientGround = new Color(0.25f, 0.28f, 0.20f, 1f),
                exposure = 1f
            };

            ThemeSetup winterSetup = new ThemeSetup
            {
                theme = TimeTheme.WINTER,
                skybox = winter,
                sunColor = new Color(0.86f, 0.92f, 1f, 1f),
                sunIntensity = 1.25f,
                sunEuler = new Vector3(34f, 140f, 0f),
                fogColor = new Color(0.76f, 0.83f, 0.93f, 1f),
                fogDensity = 0.006f,
                ambientSky = new Color(0.62f, 0.72f, 0.88f, 1f),
                ambientEquator = new Color(0.56f, 0.63f, 0.72f, 1f),
                ambientGround = new Color(0.60f, 0.66f, 0.74f, 1f),
                exposure = 1.1f
            };

            ThemeSetup nightSetup = new ThemeSetup
            {
                theme = TimeTheme.NIGHT,
                skybox = night,
                sunColor = new Color(0.52f, 0.62f, 0.92f, 1f),
                sunIntensity = 0.34f,
                sunEuler = new Vector3(58f, -70f, 0f),
                fogColor = new Color(0.015f, 0.02f, 0.06f, 1f),
                fogDensity = 0.004f,
                ambientSky = new Color(0.06f, 0.08f, 0.16f, 1f),
                ambientEquator = new Color(0.03f, 0.04f, 0.08f, 1f),
                ambientGround = new Color(0.012f, 0.015f, 0.02f, 1f),
                exposure = 0.95f
            };

            return new[] { daySetup, winterSetup, nightSetup };
        }

        // ---------------- scene helpers ----------------

        static Bounds CalcBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static Transform FindDeep(Transform root, string exactName)
        {
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform r = FindDeep(root.GetChild(i), exactName);
                if (r != null) return r;
            }
            return null;
        }

        static Transform FindPartContaining(Transform root, string token, string excludeToken = null)
        {
            Transform best = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string lower = t.name.ToLowerInvariant();
                if (!lower.Contains(token)) continue;
                if (excludeToken != null && lower.Contains(excludeToken)) continue;
                if (t.GetComponent<Renderer>() != null) return t;
                if (best == null) best = t;
            }
            return best;
        }

        static List<Transform> FindAllContaining(Transform root, string[] tokens, string[] excludes = null)
        {
            List<Transform> found = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string lower = t.name.ToLowerInvariant();
                bool hit = false;
                foreach (string tok in tokens) if (lower.Contains(tok)) { hit = true; break; }
                if (!hit) continue;
                if (excludes != null)
                {
                    foreach (string ex in excludes) if (lower.Contains(ex)) { hit = false; break; }
                }
                if (hit && t.GetComponent<Renderer>() != null) found.Add(t);
            }
            return found;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        static GameObject MakeRamp(string name, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = pos;
            cube.transform.rotation = Quaternion.Euler(euler);
            cube.transform.localScale = scale;
            cube.GetComponent<Renderer>().sharedMaterial = s_Asphalt;
            return cube;
        }

        // ---------------- game scene ----------------

        static void BuildGameScene(ThemeSetup[] themes)
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- WORLD ---
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "GROUND";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            ground.GetComponent<Renderer>().sharedMaterial = s_Grass;

            MakeRamp("RAMP_KICKER", new Vector3(6f, 0.55f, 26f), new Vector3(-12f, 0f, 0f), new Vector3(5.5f, 0.4f, 8.5f));
            MakeRamp("RAMP_LANDING", new Vector3(6f, 0.55f, 49f), new Vector3(10f, 0f, 0f), new Vector3(7f, 0.4f, 10f));
            MakeRamp("RAMP_LEFT", new Vector3(-14f, 0.5f, 20f), new Vector3(0f, 25f, 11f), new Vector3(5f, 0.4f, 8f));
            MakeRamp("RAMP_BACK", new Vector3(-4f, 0.5f, -16f), new Vector3(-9f, 190f, 0f), new Vector3(6f, 0.4f, 9f));

            // --- SCOOTER ---
            ScooterController scooter = BuildScooter();

            // --- PLAYER ---
            GameObject player = BuildPlayer(scooter, out PlayerController pc, out PlayerRig rig);

            // --- LIGHTING ---
            GameObject sunGo = new GameObject("SUN");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sunGo.transform.rotation = Quaternion.Euler(48f, -30f, 0f);

            GameObject lightingGo = new GameObject("LightingOptions");
            LightingController lc = lightingGo.AddComponent<LightingController>();
            lc.sun = sun;
            lc.themes = themes;

            // --- UI ---
            CassUIBuilder.BuildGameCanvas(s_Font, scooter);
            CassUIBuilder.BuildEventSystem();

            EditorSceneManager.SaveScene(scene, SCENE_GAME);
            Debug.Log("[CASS PROTOTYPE] Game scene built. Player=" + player.name + " Scooter=" + scooter.name);
        }

        static ScooterController BuildScooter()
        {
            GameObject objAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SCOOTER_OBJ);
            GameObject scRoot = new GameObject("(Scooter)");
            scRoot.transform.position = Vector3.zero;
            scRoot.transform.rotation = Quaternion.identity;

            if (objAsset == null)
            {
                Debug.LogWarning("[CASS] Scooter model missing at " + SCOOTER_OBJ);
                ScooterController fallback = scRoot.AddComponent<ScooterController>();
                scRoot.transform.position = new Vector3(2.4f, 0f, 5f);
                return fallback;
            }

            GameObject model = Object.Instantiate(objAsset, scRoot.transform);
            model.name = "SCOOTER_MODEL";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            // normalize: target height 1.18 m
            Bounds b = CalcBounds(model);
            float factor = 1.18f / Mathf.Max(0.001f, b.size.y);
            model.transform.localScale = Vector3.one * factor;
            Physics.SyncTransforms();

            // source model faces -Z; flip so it faces +Z
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();

            b = CalcBounds(model);
            model.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
            Physics.SyncTransforms();

            // ---------- find named parts ----------
            Transform frontWheel = FindPartContaining(model.transform, "frontwheel");
            Transform rearWheel = FindPartContaining(model.transform, "rearwheel");
            Transform gripL = FindPartContaining(model.transform, "gripl");
            Transform gripR = FindPartContaining(model.transform, "gripr");
            Transform handlebar = FindPartContaining(model.transform, "handlebar");
            Transform column = FindPartContaining(model.transform, "steringcolumn");
            Transform frontArm = FindPartContaining(model.transform, "frontswingarm", "mount");
            Transform rearArm = FindPartContaining(model.transform, "rearswingarm", "hinge");
            Transform deck = FindPartContaining(model.transform, "deckmat");

            Debug.Log("[CASS] Scooter parts - frontWheel=" + (frontWheel != null) + " rearWheel=" + (rearWheel != null) +
                      " gripL=" + (gripL != null) + " gripR=" + (gripR != null) + " handlebar=" + (handlebar != null) +
                      " column=" + (column != null) + " frontArm=" + (frontArm != null) + " rearArm=" + (rearArm != null) +
                      " deck=" + (deck != null));

            // ---------- steering pivot ----------
            Transform steeringPivot = new GameObject("STEERING_PIVOT").transform;
            steeringPivot.SetParent(scRoot.transform, false);

            Vector3 steerPos = new Vector3(0f, 0.9f, 0.45f);
            if (column != null) steerPos = CalcBounds(column.gameObject).center;
            else if (handlebar != null)
            {
                Bounds hb = CalcBounds(handlebar.gameObject);
                steerPos = new Vector3(hb.center.x, hb.center.y - 0.35f, hb.center.z);
            }
            steeringPivot.position = steerPos;
            steeringPivot.rotation = Quaternion.identity;

            // steering group parts
            string[] steerTokens = { "steringcolumn", "steeringcolumn", "handlebar", "tripletree", "screenwithsteam", "brakeleve", "foldinghinge", "lockpin" };
            foreach (Transform part in FindAllContaining(model.transform, steerTokens))
            {
                if (part != null && !part.IsChildOf(steeringPivot)) part.SetParent(steeringPivot, true);
            }

            // grips: mesh + IK target empties
            Transform gripTargetL = new GameObject("GRIP_TARGET_L").transform;
            Transform gripTargetR = new GameObject("GRIP_TARGET_R").transform;
            gripTargetL.SetParent(steeringPivot, true);
            gripTargetR.SetParent(steeringPivot, true);
            if (gripL != null)
            {
                gripTargetL.position = CalcBounds(gripL.gameObject).center;
                if (!gripL.IsChildOf(steeringPivot)) gripL.SetParent(steeringPivot, true);
            }
            if (gripR != null)
            {
                gripTargetR.position = CalcBounds(gripR.gameObject).center;
                if (!gripR.IsChildOf(steeringPivot)) gripR.SetParent(steeringPivot, true);
            }

            // ---------- front wheel ----------
            float frontRadius = 0.135f;
            Transform frontWheelPivot = new GameObject("WHEEL_FRONT_PIVOT").transform;
            frontWheelPivot.SetParent(steeringPivot, true);
            if (frontWheel != null)
            {
                Bounds fb = CalcBounds(frontWheel.gameObject);
                frontWheelPivot.position = fb.center;
                frontWheelPivot.rotation = Quaternion.identity;
                frontRadius = Mathf.Max(0.04f, fb.extents.y);
                frontWheel.SetParent(frontWheelPivot, true);
            }
            else
            {
                frontWheelPivot.position = new Vector3(0f, 0.135f, 0.55f);
            }

            // ---------- rear wheel ----------
            float rearRadius = 0.135f;
            Transform rearWheelPivot = new GameObject("WHEEL_REAR_PIVOT").transform;
            rearWheelPivot.SetParent(scRoot.transform, true);
            if (rearWheel != null)
            {
                Bounds rb = CalcBounds(rearWheel.gameObject);
                rearWheelPivot.position = rb.center;
                rearWheelPivot.rotation = Quaternion.identity;
                rearRadius = Mathf.Max(0.04f, rb.extents.y);
                rearWheel.SetParent(rearWheelPivot, true);
            }
            else
            {
                rearWheelPivot.position = new Vector3(0f, 0.135f, -0.55f);
            }

            // ---------- suspension arms ----------
            Transform frontArmPivot = new GameObject("FRONT_ARM_PIVOT").transform;
            frontArmPivot.SetParent(scRoot.transform, true);
            frontArmPivot.rotation = Quaternion.identity;
            if (frontArm != null)
            {
                frontArmPivot.position = CalcBounds(frontArm.gameObject).center;
                frontArm.SetParent(frontArmPivot, true);
            }
            else frontArmPivot.position = frontWheelPivot.position;

            Transform rearArmPivot = new GameObject("REAR_ARM_PIVOT").transform;
            rearArmPivot.SetParent(scRoot.transform, true);
            rearArmPivot.rotation = Quaternion.identity;
            if (rearArm != null)
            {
                rearArmPivot.position = CalcBounds(rearArm.gameObject).center;
                rearArm.SetParent(rearArmPivot, true);
            }
            else rearArmPivot.position = rearWheelPivot.position;

            // ---------- ride anchor on the deck ----------
            Transform rideAnchor = new GameObject("RIDE_ANCHOR").transform;
            rideAnchor.SetParent(scRoot.transform, true);
            Vector3 deckTop = new Vector3(0f, 0.28f, 0f);
            if (deck != null)
            {
                Bounds db = CalcBounds(deck.gameObject);
                deckTop = new Vector3(db.center.x, db.max.y, db.center.z);
            }
            rideAnchor.position = deckTop;
            rideAnchor.rotation = Quaternion.identity;

            // ---------- materials by part name ----------
            foreach (MeshRenderer mr in scRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = mr.gameObject.name.ToLowerInvariant();
                Material mat = s_Metal;
                if (n.Contains("wheel") || n.Contains("grip") || n.Contains("kickstand")) mat = s_Rubber;
                else if (n.Contains("deckmat")) mat = s_Deck;
                else if (n.Contains("screen")) mat = s_Screen;
                else if (n.Contains("frame")) mat = s_Orange;
                else if (n.Contains("swingarm") || n.Contains("stering") || n.Contains("steering") || n.Contains("handlebar") ||
                         n.Contains("brake") || n.Contains("triple") || n.Contains("hinge") || n.Contains("lockpin")) mat = s_Metal;
                else mat = s_Orange;

                Material[] mats = new Material[mr.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                mr.sharedMaterials = mats;
            }

            // ---------- components ----------
            ScooterController sc = scRoot.AddComponent<ScooterController>();

            SuspensionVisual frontSusp = scRoot.AddComponent<SuspensionVisual>();
            frontSusp.wheelPivot = frontWheelPivot;
            frontSusp.armPivot = frontArmPivot;
            frontSusp.wheelRadius = frontRadius;
            frontSusp.maxTravel = 0.055f;
            frontSusp.armAngle = 8f;

            SuspensionVisual rearSusp = scRoot.AddComponent<SuspensionVisual>();
            rearSusp.wheelPivot = rearWheelPivot;
            rearSusp.armPivot = rearArmPivot;
            rearSusp.wheelRadius = rearRadius;
            rearSusp.maxTravel = 0.06f;
            rearSusp.armAngle = 9f;

            sc.steeringPivot = steeringPivot;
            sc.frontSuspension = frontSusp;
            sc.rearSuspension = rearSusp;
            sc.rideAnchor = rideAnchor;
            sc.groundMask = 1 << 0;

            // stash grip targets on a tiny holder component so BuildPlayer can wire the rig
            GripTargetHolder holder = scRoot.AddComponent<GripTargetHolder>();
            holder.left = gripTargetL;
            holder.right = gripTargetR;
            holder.rideAnchor = rideAnchor;

            // final placement
            scRoot.transform.position = new Vector3(2.4f, 0f, 5f);
            scRoot.transform.rotation = Quaternion.Euler(0f, -25f, 0f);
            return sc;
        }

        static GameObject BuildPlayer(ScooterController scooter, out PlayerController pc, out PlayerRig rig)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_FBX);
            GameObject root = new GameObject("(Player)");
            root.transform.position = new Vector3(0f, 0.02f, 0f);
            root.transform.rotation = Quaternion.identity;

            GameObject model = null;
            if (fbx != null)
            {
                model = Object.Instantiate(fbx, root.transform);
                model.name = "PLAYER_MODEL";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                Bounds b = CalcBounds(model);
                float factor = 1.45f / Mathf.Max(0.001f, b.size.y);
                model.transform.localScale = Vector3.one * factor;
                Physics.SyncTransforms();

                // Face +Z: the eyes sit on the front of the head, so their offset from the
                // head bone tells us which way the imported model looks. Flip if needed.
                Transform eyeProbeL = FindDeep(model.transform, "eye_L");
                Transform eyeProbeR = FindDeep(model.transform, "eye_R");
                Transform headProbe = FindDeep(model.transform, "head");
                float facingDot = 1f;
                if (eyeProbeL != null && eyeProbeR != null && headProbe != null)
                {
                    Vector3 face = (eyeProbeL.position + eyeProbeR.position) * 0.5f - headProbe.position;
                    face.y = 0f;
                    if (face.sqrMagnitude > 1e-6f) facingDot = Vector3.Dot(face.normalized, Vector3.forward);
                }
                if (facingDot < 0f)
                {
                    model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    Physics.SyncTransforms();
                }
                Debug.Log("[CASS] Player orientation: eyes-vs-head forward dot=" + facingDot.ToString("0.00") +
                          " -> flipped=" + (facingDot < 0f));

                b = CalcBounds(model);
                model.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
                Physics.SyncTransforms();

                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = s_Player;
                    r.sharedMaterials = mats;
                }
            }
            else
            {
                Debug.LogWarning("[CASS] Player model missing at " + PLAYER_FBX + " - building placeholder.");
                model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                model.name = "PLAYER_PLACEHOLDER";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = new Vector3(0f, 0.72f, 0f);
                model.transform.localScale = new Vector3(0.62f, 0.72f, 0.62f);
                Object.DestroyImmediate(model.GetComponent<Collider>());
                model.GetComponent<Renderer>().sharedMaterial = s_Player;
            }

            // Layer 2 = Ignore Raycast: keeps the ground probe on the scooter from hitting the rider.
            SetLayerRecursive(root, 2);

            // ---------- rig ----------
            rig = root.AddComponent<PlayerRig>();
            Transform mt = model.transform;
            rig.rootBone = FindDeep(mt, "root");
            rig.spine = FindDeep(mt, "spine");
            rig.neck = FindDeep(mt, "neck");
            rig.head = FindDeep(mt, "head");
            rig.shoulderL = FindDeep(mt, "shoulder_L");
            rig.upperArmL = FindDeep(mt, "upperarm_L");
            rig.lowerArmL = FindDeep(mt, "lowerarm_L");
            rig.handL = FindDeep(mt, "hand_L");
            rig.shoulderR = FindDeep(mt, "shoulder_R");
            rig.upperArmR = FindDeep(mt, "upperarm_R");
            rig.lowerArmR = FindDeep(mt, "lowerarm_R");
            rig.handR = FindDeep(mt, "hand_R");
            rig.thighL = FindDeep(mt, "thigh_L");
            rig.shinL = FindDeep(mt, "shin_L");
            rig.footL = FindDeep(mt, "foot_L");
            rig.thighR = FindDeep(mt, "thigh_R");
            rig.shinR = FindDeep(mt, "shin_R");
            rig.footR = FindDeep(mt, "foot_R");

            GripTargetHolder grips = scooter != null ? scooter.GetComponent<GripTargetHolder>() : null;
            if (grips != null)
            {
                rig.leftGrip = grips.left;
                rig.rightGrip = grips.right;
            }
            if (scooter != null) scooter.rig = rig;

            Debug.Log("[CASS] Rig bones - spine=" + (rig.spine != null) + " head=" + (rig.head != null) +
                      " upperArmL=" + (rig.upperArmL != null) + " upperArmR=" + (rig.upperArmR != null) +
                      " handL=" + (rig.handL != null) + " handR=" + (rig.handR != null) +
                      " thighL=" + (rig.thighL != null));

            // ---------- camera (first person, eye level) ----------
            Vector3 eyeWorld = new Vector3(0f, 1.12f, 0.1f);
            Transform eyeL = FindDeep(mt, "eye_L");
            Transform eyeR = FindDeep(mt, "eye_R");
            if (eyeL != null && eyeR != null)
                eyeWorld = (eyeL.position + eyeR.position) * 0.5f;
            else if (rig.head != null)
                eyeWorld = rig.head.position + Vector3.up * 0.08f;

            GameObject camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(eyeWorld.x - root.transform.position.x, eyeWorld.y - root.transform.position.y, eyeWorld.z - root.transform.position.z + 0.07f);
            camGo.transform.localRotation = Quaternion.identity;
            camGo.tag = "MainCamera";
            camGo.layer = 0;

            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 80f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            if (camGo.GetComponent<UniversalAdditionalCameraData>() == null)
                camGo.AddComponent<UniversalAdditionalCameraData>();

            // ---------- controller ----------
            CharacterController cc = root.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0.72f, 0f);
            cc.height = 1.45f;
            cc.radius = 0.32f;
            cc.stepOffset = 0.3f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.03f;

            pc = root.AddComponent<PlayerController>();
            pc.cameraTransform = camGo.transform;
            pc.rig = rig;
            pc.scooter = scooter;
            pc.rideAnchor = grips != null ? grips.rideAnchor : null;
            pc.mouseSensitivity = 0.16f;

            return root;
        }

        // ---------------- loading scene ----------------

        static void BuildLoadingScene()
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("LOADING_CAMERA");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.orthographic = true;
            camGo.tag = "MainCamera";
            if (camGo.GetComponent<UniversalAdditionalCameraData>() == null)
                camGo.AddComponent<UniversalAdditionalCameraData>();

            CassUIBuilder.BuildLoadingCanvas(s_Font);
            EditorSceneManager.SaveScene(scene, SCENE_LOADING);
            Debug.Log("[CASS PROTOTYPE] Loading scene built.");
        }
    }

    // Tiny carrier so the player builder can pick up the scooter's grip targets.
    public class GripTargetHolder : MonoBehaviour
    {
        public Transform left;
        public Transform right;
        public Transform rideAnchor;
    }

    // Auto-builds the prototype the first time the scripts import into the project,
    // but only when the scenes do not exist yet (never in batch mode).
    [InitializeOnLoad]
    public static class CassPrototypeAutoBoot
    {
        static CassPrototypeAutoBoot()
        {
            EditorApplication.delayCall += TryBuild;
        }

        static void TryBuild()
        {
            if (Application.isBatchMode) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists("Assets/Scenes/CassPrototype.unity")) return;
            CassPrototypeBuilder.BuildAll();
        }
    }
}
