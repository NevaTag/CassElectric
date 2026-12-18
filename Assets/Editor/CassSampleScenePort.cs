using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Photon.Voice.PUN;
using Photon.Voice.Unity;

namespace CassPrototype.EditorTools
{
    // Ports the CASS'S PROTOTYPE gameplay onto the user's existing
    // Assets/Scenes/SampleScene.unity without deleting any of their scene content.
    // Menu: CASS PROTOTYPE > Port To SampleScene. Also runs headless in batch mode
    // with -executeMethod CassPrototype.EditorTools.CassSampleScenePort.BuildAll.
    public static class CassSampleScenePort
    {
        const string SCENE_SAMPLE = "Assets/Scenes/SampleScene.unity";
        const string SCENE_LOADING = "Assets/Scenes/Loading.unity";
        const string FONT_PATH = "Assets/Fonts/gorilla-tag-font.otf";
        const string PLAYER_FBX = "Assets/player model.fbx";
        const string STICKMAN_MAT = "Assets/Materials/Cass/PLAYER_STICKMAN.mat";

        const float PLAYER_HEIGHT = 1.45f;
        const float EYE_HEIGHT = 1.37f;
        const float EYE_FORWARD = 0.14f;

        static readonly string[] SteerPartNames =
        {
            "BrakeLevelsstl1", "BrakeLevelsstl0011", "Foldinghingestl1", "FrontSwingarmMountstl1",
            "GripLstl1", "GripRstl1", "Handlebarstl1", "Lockpinstl1",
            "ScreenWithSteamstl1", "ScreenWithSteamstl0011", "Steringcolumnstl1", "Steringcolumnstl0011",
            "Tripletreehinge1"
        };

        static readonly string[] LoadingTips =
        {
            "TIP: PRESS E NEXT TO THE SCOOTER TO RIDE IT.",
            "TIP: HOLD SHIFT + W TO LIFT THE FRONT WHEEL - RELEASE W TO SETTLE IT BACK.",
            "TIP: S WHILE WHEELIEING DROPS THE FRONT WHEEL FAST. TOO MUCH THROTTLE LOOPS YOU OUT.",
            "TIP: 1 = ONE-HANDER, 2 = NO-HANDER, 3 = SWAP FEET. TRICKS CHARGE THE CASH MULTIPLIER.",
            "TIP: WHEELIES AND TRICKS FILL THE MULTIPLIER AND PAY XP. EVERY LEVEL NEEDS MORE XP.",
            "TIP: ESC OPENS THE MENU - CHANGE THEME AND TOP SPEED IN SETTINGS.",
            "TIP: PLAYER HEIGHT AND SOUND VOLUMES LIVE IN ESC > SETTINGS - THEY SAVE AUTOMATICALLY."
        };

        [MenuItem("CASS PROTOTYPE/Port To SampleScene")]
        public static void BuildAll()
        {
            try
            {
                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Opening SampleScene...", 0.05f);
                Scene scene = EditorSceneManager.OpenScene(SCENE_SAMPLE, OpenSceneMode.Single);
                if (!scene.IsValid())
                    throw new System.Exception("Could not open " + SCENE_SAMPLE);

                GameObject playerGo = FindRoot(scene, "Player");
                if (playerGo != null && playerGo.GetComponent<CashLevelSystem>() != null)
                {
                    Debug.Log("[CASS] SampleScene already ported - nothing to do.");
                    return;
                }

                Font font = AssetDatabase.LoadAssetAtPath<Font>(FONT_PATH);
                if (font == null) Debug.LogWarning("[CASS] Font missing at " + FONT_PATH);

                GameObject scooterGo = FindRoot(scene, "Scooter");
                GameObject guiGo = FindRoot(scene, "GUI");
                GameObject lightingGo = FindRoot(scene, "LightingOptions");
                if (scooterGo == null) throw new System.Exception("SampleScene has no Scooter root.");
                if (playerGo == null) throw new System.Exception("SampleScene has no Player root.");

                CleanupGenerated(scene);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Wiring G4 scooter...", 0.2f);
                Vector3 deckCenter;
                float groundY;
                float rearZ;
                ScooterController scooter = PortScooter(scooterGo, out deckCenter, out groundY, out rearZ);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Placing player, model and camera...", 0.45f);
                CashLevelSystem economy;
                PlayerController pc = PortPlayer(playerGo, scooter, deckCenter, groundY, rearZ, out economy);

                EnsureGameAudio(scooterGo, economy);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Wiring lighting themes...", 0.65f);
                PortLighting(lightingGo);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Building HUD and pause menu...", 0.78f);
                Transform guiParent = guiGo != null ? guiGo.transform : null;
                if (guiGo != null) guiGo.SetActive(true);
                PauseMenu pause = CassUIBuilder.BuildGameCanvas(font, scooter, economy, guiParent);
                if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
                    CassUIBuilder.BuildEventSystem();
                WireNetwork(scene);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, SCENE_SAMPLE);
                Physics.SyncTransforms();
                LogValidation(playerGo, scooter, economy, pc, pause, scene);

                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Updating loading scene...", 0.9f);
                UpdateLoadingScene();

                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(SCENE_LOADING, true),
                    new EditorBuildSettingsScene(SCENE_SAMPLE, true)
                };
                PlayerSettings.productName = "CASS'S PROTOTYPE";
                AssetDatabase.SaveAssets();
                Debug.Log("[CASS] SAMPLE SCENE PORT COMPLETE");
            }
            catch (System.Exception e)
            {
                Debug.LogError("[CASS] PORT FAILED: " + e);
                throw;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ---------------- helpers ----------------

        static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        static void CleanupGenerated(Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go == null) continue;
                if (go.name == "EVENT_SYSTEM" || go.name == "HUD_CANVAS")
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && (t.name == "EVENT_SYSTEM" || t.name == "HUD_CANVAS"))
                        Object.DestroyImmediate(t.gameObject);
                }
            }
        }

        static void RemoveComponents<T>(GameObject go) where T : Component
        {
            foreach (T c in go.GetComponents<T>())
                if (c != null) Object.DestroyImmediate(c);
        }

        static Transform FindNamed(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static Bounds RendererBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs == null || rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        static Transform NewPivot(string name, Transform parent, Vector3 worldPos, Quaternion worldRot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        static float GroundYAt(Vector3 xz)
        {
            Physics.SyncTransforms();
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(xz.x, 40f, xz.z), Vector3.down, out hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            GameObject mapCube = GameObject.Find("Map/Cube");
            if (mapCube != null)
            {
                Collider c = mapCube.GetComponent<Collider>();
                if (c != null) return c.bounds.max.y;
            }
            return 0f;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static Material GetStickmanMaterial()
        {
            EnsureFolder("Assets/Materials/Cass");
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(STICKMAN_MAT);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, STICKMAN_MAT);
            }
            else if (mat.shader != sh) mat.shader = sh;

            Color c = new Color(0.62f, 0.65f, 0.70f, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            mat.color = c;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.34f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------- scooter ----------------

        static ScooterController PortScooter(GameObject scooterGo, out Vector3 deckCenter, out float groundY, out float rearZ)
        {
            Transform root = scooterGo.transform;
            Transform g4 = root.Find("G4");
            if (g4 == null) throw new System.Exception("Scooter/G4 not found.");

            RemoveComponents<ScooterController>(scooterGo);
            RemoveComponents<SuspensionVisual>(scooterGo);

            Transform frontPart = FindNamed(g4, "FrontWheelstl1");
            Transform rearPart = FindNamed(g4, "RearWheelstl1");
            Transform deckPart = FindNamed(g4, "Deckmatstl1");
            Transform columnPart = FindNamed(g4, "Steringcolumnstl1");
            if (frontPart == null || rearPart == null || deckPart == null || columnPart == null)
                throw new System.Exception("G4 parts missing: front=" + (frontPart != null) + " rear=" + (rearPart != null) +
                                           " deck=" + (deckPart != null) + " column=" + (columnPart != null));

            Physics.SyncTransforms();
            Bounds frontB = RendererBounds(frontPart.gameObject);
            Bounds rearB = RendererBounds(rearPart.gameObject);
            Bounds deckB = RendererBounds(deckPart.gameObject);
            Bounds columnB = RendererBounds(columnPart.gameObject);

            groundY = GroundYAt(deckB.center);
            deckCenter = new Vector3(deckB.center.x, groundY, deckB.center.z);
            rearZ = rearB.center.z;

            float frontRadius = Mathf.Max(0.05f, frontB.extents.y);
            float rearRadius = Mathf.Max(0.05f, rearB.extents.y);
            float rearBottomY = rearB.center.y - rearB.extents.y;
            float rise = Mathf.Max(0f, groundY - rearBottomY);
            Vector3 deckTop = new Vector3(deckB.center.x, deckB.max.y, deckB.center.z);

            // Detach the G4 tree first so the user's part layout keeps its exact world placement.
            g4.SetParent(null, true);

            // Root starts at deck centre on the ground; +Z faces the scooter's front (-Z world).
            // rideHeight lifts the root so the rear tyre rests exactly on the ground slab
            // (the scene's G4 was authored with the tyre bottom a hair below the grass top).
            root.position = deckCenter;
            root.rotation = Quaternion.Euler(0f, 180f, 0f);
            root.localScale = Vector3.one;
            Quaternion rootRot = root.rotation;

            Transform steering = NewPivot("STEERING_PIVOT", root, columnB.center, rootRot);
            Transform frontPivot = NewPivot("WHEEL_FRONT_PIVOT", steering, frontB.center, rootRot);
            Transform rearPivot = NewPivot("WHEEL_REAR_PIVOT", root, rearB.center, rootRot);
            Transform rideAnchor = NewPivot("RIDE_ANCHOR", root, deckTop, rootRot);

            HashSet<string> steerSet = new HashSet<string>(SteerPartNames);
            List<Transform> parts = new List<Transform>();
            for (int i = 0; i < g4.childCount; i++) parts.Add(g4.GetChild(i));

            foreach (Transform part in parts)
            {
                if (part == null) continue;
                string n = part.name;
                if (n == "FrontWheelstl1") part.SetParent(frontPivot, true);
                else if (n == "RearWheelstl1") part.SetParent(rearPivot, true);
                else if (steerSet.Contains(n)) part.SetParent(steering, true);
                else part.SetParent(root, true);
            }
            Object.DestroyImmediate(g4.gameObject);

            EnsureGripAnchors(root);

            ScooterController sc = scooterGo.AddComponent<ScooterController>();
            SuspensionVisual fS = scooterGo.AddComponent<SuspensionVisual>();
            fS.wheelPivot = frontPivot;
            fS.armPivot = null;
            fS.wheelRadius = frontRadius;
            fS.maxTravel = 0.045f;
            fS.armAngle = 0f;

            SuspensionVisual rS = scooterGo.AddComponent<SuspensionVisual>();
            rS.wheelPivot = rearPivot;
            rS.armPivot = null;
            rS.wheelRadius = rearRadius;
            rS.maxTravel = 0.05f;
            rS.armAngle = 0f;

            sc.steeringPivot = steering;
            sc.frontSuspension = fS;
            sc.rearSuspension = rS;
            sc.rideAnchor = rideAnchor;
            sc.frontWheelPivot = frontPivot;
            sc.rearWheelPivot = rearPivot;
            sc.frontWheelRadius = frontRadius;
            sc.rearWheelRadius = rearRadius;
            sc.rearAxleOffset = -root.InverseTransformPoint(rearB.center).z;
            sc.rideHeight = rise;
            sc.groundMask = 1;

            Debug.Log("[CASS] SCOOTER rootPos=" + root.position.ToString("0.000") + " yaw=" + root.eulerAngles.y.ToString("0.0") +
                      " groundY=" + groundY.ToString("0.0000") + " rise=" + rise.ToString("0.0000") +
                      " rearAxleOffset=" + sc.rearAxleOffset.ToString("0.000") +
                      " frontR=" + frontRadius.ToString("0.000") + " rearR=" + rearRadius.ToString("0.000") +
                      " steerPivot=" + steering.position.ToString("0.000") +
                      " deckTop=" + deckTop.ToString("0.000") +
                      " frontWheel=" + frontB.center.ToString("0.000") + " rearWheel=" + rearB.center.ToString("0.000"));
            return sc;
        }

        // ---------------- player + model + camera ----------------

        static PlayerController PortPlayer(GameObject playerGo, ScooterController scooter, Vector3 deckCenter, float groundY, float rearZ,
            out CashLevelSystem economy)
        {
            Transform pt = playerGo.transform;

            // Fresh player root: strip anything generated previously and detach children.
            for (int i = pt.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(pt.GetChild(i).gameObject);
            RemoveComponents<PlayerController>(playerGo);
            RemoveComponents<PlayerRig>(playerGo);
            RemoveComponents<PlayerCosmetics>(playerGo);
            RemoveComponents<CashLevelSystem>(playerGo);
            RemoveComponents<CharacterController>(playerGo);
            pt.SetParent(null, true);
            pt.position = Vector3.zero;
            pt.rotation = Quaternion.identity;
            pt.localScale = Vector3.one;

            // ---- stickman model (static mesh, no bones) ----
            GameObject wrapper = new GameObject("PLAYER_MODEL");
            wrapper.transform.SetParent(pt, false);
            wrapper.transform.localPosition = Vector3.zero;
            wrapper.transform.localRotation = Quaternion.identity;
            wrapper.transform.localScale = Vector3.one;

            EnsurePlayerModelReadable();

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_FBX);
            if (fbx != null)
            {
                GameObject align = new GameObject("MODEL_ALIGN");
                align.transform.SetParent(wrapper.transform, false);
                align.transform.localPosition = Vector3.zero;
                align.transform.localRotation = Quaternion.identity;
                align.transform.localScale = Vector3.one;

                GameObject inst = Object.Instantiate(fbx, align.transform, false);
                inst.name = "STICKMAN_MESH";
                Physics.SyncTransforms();

                // Work out which way the toes point from the mesh, then yaw so the model faces +Z.
                float yawFix = ComputeFacingYaw(align.transform, out string facingInfo);
                align.transform.localRotation = Quaternion.Euler(0f, yawFix, 0f);
                Physics.SyncTransforms();

                Bounds b = RendererBounds(wrapper);
                float scale = PLAYER_HEIGHT / Mathf.Max(0.001f, b.size.y);
                align.transform.localScale = Vector3.one * scale;
                Physics.SyncTransforms();

                Bounds b2 = RendererBounds(wrapper);
                Vector3 delta = new Vector3(-b2.center.x, -b2.min.y, -b2.center.z);
                align.transform.position += delta;
                Physics.SyncTransforms();

                Bounds b3 = RendererBounds(wrapper);
                Debug.Log("[CASS] PLAYER MODEL " + facingInfo + " yawFix=" + yawFix.ToString("0.0") +
                          " scale=" + scale.ToString("0.0000") +
                          " finalCenter=" + b3.center.ToString("0.000") + " finalSize=" + b3.size.ToString("0.000"));
                if (Mathf.Abs(yawFix) < 1f || Mathf.Abs(Mathf.Abs(yawFix) - 180f) < 1f)
                    Debug.LogWarning("[CASS] Player facing yaw looks ambiguous (" + yawFix.ToString("0.0") + ") - check the stickman's toes.");

                Material mat = GetStickmanMaterial();
                foreach (Renderer r in wrapper.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.receiveShadows = true;
                }
                foreach (Collider c in wrapper.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(c);
            }
            else
            {
                Debug.LogWarning("[CASS] " + PLAYER_FBX + " missing - using a capsule placeholder.");
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "PLAYER_PLACEHOLDER";
                fallback.transform.SetParent(wrapper.transform, false);
                fallback.transform.localPosition = new Vector3(0f, PLAYER_HEIGHT * 0.5f, 0f);
                fallback.transform.localScale = new Vector3(0.55f, PLAYER_HEIGHT * 0.5f, 0.55f);
                Object.DestroyImmediate(fallback.GetComponent<Collider>());
                fallback.GetComponent<Renderer>().sharedMaterial = GetStickmanMaterial();
            }

            PlayerRig rig = playerGo.AddComponent<PlayerRig>();
            rig.modelRoot = wrapper.transform;
            rig.leftGrip = FindNamed(scooter.transform, "GRIP_L");
            rig.rightGrip = FindNamed(scooter.transform, "GRIP_R");

            // Cosmetics rider: world-space Gorilla Tag tag above the head, MTB helmet
            // and skin tint applied to the stickman. Built at runtime from the catalogue.
            PlayerCosmetics cosmetics = playerGo.AddComponent<PlayerCosmetics>();
            cosmetics.modelRoot = wrapper.transform;
            cosmetics.tagFont = AssetDatabase.LoadAssetAtPath<Font>(FONT_PATH);

            CharacterController cc = playerGo.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, PLAYER_HEIGHT * 0.5f, 0f);
            cc.height = PLAYER_HEIGHT;
            cc.radius = 0.30f;
            cc.stepOffset = 0.30f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.03f;

            economy = playerGo.AddComponent<CashLevelSystem>();
            economy.scooter = scooter;
            economy.persist = true;
            economy.keyPrefix = "cass.";

            // ---- camera (reuse scene's Main Camera: URP data + AudioListener already on it) ----
            GameObject camGo = null;
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (c.CompareTag("MainCamera") || c.gameObject.name == "Main Camera")
                {
                    camGo = c.gameObject;
                    break;
                }
            }
            if (camGo == null)
            {
                camGo = new GameObject("Main Camera");
                camGo.AddComponent<Camera>();
            }
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(pt, false);
            camGo.transform.localPosition = new Vector3(0f, EYE_HEIGHT, EYE_FORWARD);
            camGo.transform.localRotation = Quaternion.identity;
            camGo.transform.localScale = Vector3.one;

            Camera cam = camGo.GetComponent<Camera>();
            if (cam == null) cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 72f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            if (camGo.GetComponent<AudioListener>() == null) camGo.AddComponent<AudioListener>();
            if (camGo.GetComponent<UniversalAdditionalCameraData>() == null) camGo.AddComponent<UniversalAdditionalCameraData>();

            PlayerController pc = playerGo.AddComponent<PlayerController>();
            pc.cameraTransform = camGo.transform;
            pc.rig = rig;
            pc.scooter = scooter;
            pc.rideAnchor = scooter.rideAnchor;
            pc.mouseSensitivity = 0.16f;
            pc.walkSpeed = 4.2f;
            pc.runSpeed = 6.4f;
            pc.interactDistance = 3.2f;
            pc.gravity = 22f;

            scooter.rig = rig;
            scooter.economy = economy;

            // Layer 2 (Ignore Raycast): the scooter's ground probe must never hit its rider.
            SetLayerRecursive(playerGo, 2);

            // ---- spawn: standing on the ground right behind the scooter, facing it ----
            Vector3 spawn = new Vector3(deckCenter.x, groundY + 0.08f, rearZ + 2.25f);
            pt.position = spawn;
            pt.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();

            Debug.Log("[CASS] PLAYER spawn=" + pt.position.ToString("0.000") + " yaw=" + pt.eulerAngles.y.ToString("0.0") +
                      " camLocal=" + camGo.transform.localPosition.ToString("0.000") +
                      " camTag=" + camGo.tag + " modelRoot=" + wrapper.transform.position.ToString("0.000") +
                      " distanceToScooter=" + Vector3.Distance(new Vector3(spawn.x, 0f, spawn.z), new Vector3(scooter.transform.position.x, 0f, scooter.transform.position.z)).ToString("0.00"));
            return pc;
        }

        // Finds the thin horizontal axis, compares how far the toes stick out from the
        // torso centre on each side, and returns the yaw that makes the toes face +Z.
        static float ComputeFacingYaw(Transform align, out string info)
        {
            List<Vector3> verts = new List<Vector3>();
            foreach (MeshFilter mf in align.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                Vector3[] vs = mesh.vertices;
                for (int i = 0; i < vs.Length; i++) verts.Add(m.MultiplyPoint3x4(vs[i]));
            }

            if (verts.Count == 0)
            {
                info = "no vertices";
                return -90f;
            }

            Bounds b = new Bounds(verts[0], Vector3.zero);
            for (int i = 1; i < verts.Count; i++) b.Encapsulate(verts[i]);

            bool thinIsX = b.size.x <= b.size.z;
            float minY = b.min.y;
            float h = Mathf.Max(0.001f, b.size.y);

            // Torso/head centre along the thin axis (mid-height band avoids arms/feet extremes).
            double midSum = 0; int midCount = 0;
            double footMin = double.MaxValue, footMax = double.MinValue;
            int footCount = 0;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 v = verts[i];
                float yn = (v.y - minY) / h;
                float c = thinIsX ? v.x : v.z;
                if (yn > 0.30f && yn < 0.72f) { midSum += c; midCount++; }
                if (yn < 0.10f)
                {
                    footCount++;
                    if (c < footMin) footMin = c;
                    if (c > footMax) footMax = c;
                }
            }

            float center = midCount > 0 ? (float)(midSum / midCount) : (thinIsX ? b.center.x : b.center.z);
            float extPos = footCount > 0 ? (float)footMax - center : 0f;
            float extNeg = footCount > 0 ? center - (float)footMin : 0f;
            Vector3 dir = thinIsX ? new Vector3(extPos >= extNeg ? 1f : -1f, 0f, 0f) : new Vector3(0f, 0f, extPos >= extNeg ? 1f : -1f);
            float yaw = -Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

            info = "rawSize=" + b.size.ToString("0.000") + " thinAxis=" + (thinIsX ? "X" : "Z") +
                   " midCenter=" + center.ToString("0.000") + " footMin=" + footMin.ToString("0.000") +
                   " footMax=" + footMax.ToString("0.000") + " extNeg=" + extNeg.ToString("0.000") +
                   " extPos=" + extPos.ToString("0.000") + " toeDir=" + dir.ToString("0");
            return yaw;
        }

        // ---------------- player model + grip anchors ----------------

        static void EnsurePlayerModelReadable()
        {
            ModelImporter importer = AssetImporter.GetAtPath(PLAYER_FBX) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                Debug.Log("[CASS] player model.fbx read/write enabled for static hand posing.");
            }
        }

        static void EnsureGripAnchors(Transform scooterRoot)
        {
            Transform steering = FindNamed(scooterRoot, "STEERING_PIVOT");
            if (steering == null)
            {
                Debug.LogWarning("[CASS] STEERING_PIVOT missing - no grip anchors.");
                return;
            }
            EnsureGripAnchor(steering, "GRIP_L", "GripLstl1");
            EnsureGripAnchor(steering, "GRIP_R", "GripRstl1");
            Physics.SyncTransforms();
        }

        static Transform EnsureGripAnchor(Transform steering, string anchorName, string sourceName)
        {
            Transform existing = steering.Find(anchorName);
            if (existing != null) return existing;

            Transform source = FindNamed(steering, sourceName);
            if (source == null)
            {
                Debug.LogWarning("[CASS] " + sourceName + " missing - " + anchorName + " not created.");
                return null;
            }

            Renderer r = source.GetComponentInChildren<Renderer>();
            Vector3 world = r != null ? r.bounds.center : source.position;
            Transform anchor = NewPivot(anchorName, steering, world, steering.rotation);
            Debug.Log("[CASS] GRIP ANCHOR " + anchorName + " world=" + world.ToString("0.000"));
            return anchor;
        }

        // ---------------- lighting ----------------

        static void PortLighting(GameObject lightingGo)
        {
            if (lightingGo == null)
            {
                Debug.LogWarning("[CASS] LightingOptions root not found - themes won't switch.");
                return;
            }
            RemoveComponents<LightingController>(lightingGo);
            LightingController lc = lightingGo.AddComponent<LightingController>();
            Transform t = lightingGo.transform;
            Transform day = t.Find("SkyLight");
            Transform winter = t.Find("WinterLight");
            Transform night = t.Find("NightLight");
            lc.dayGroup = day != null ? day.gameObject : null;
            lc.winterGroup = winter != null ? winter.gameObject : null;
            lc.nightGroup = night != null ? night.gameObject : null;

            if (day == null || winter == null || night == null)
                Debug.LogWarning("[CASS] Lighting groups missing: SkyLight=" + (day != null) + " WinterLight=" + (winter != null) + " NightLight=" + (night != null));

            lc.themes = new[]
            {
                new ThemeSetup
                {
                    theme = TimeTheme.DAY, fogEnabled = true,
                    fogColor = new Color(0.66f, 0.78f, 0.92f, 1f), fogDensity = 0.0028f,
                    ambientSky = new Color(0.58f, 0.70f, 0.88f, 1f),
                    ambientEquator = new Color(0.46f, 0.52f, 0.54f, 1f),
                    ambientGround = new Color(0.26f, 0.29f, 0.21f, 1f)
                },
                new ThemeSetup
                {
                    theme = TimeTheme.WINTER, fogEnabled = true,
                    fogColor = new Color(0.78f, 0.85f, 0.96f, 1f), fogDensity = 0.0065f,
                    ambientSky = new Color(0.66f, 0.76f, 0.92f, 1f),
                    ambientEquator = new Color(0.60f, 0.67f, 0.76f, 1f),
                    ambientGround = new Color(0.58f, 0.63f, 0.70f, 1f)
                },
                new ThemeSetup
                {
                    theme = TimeTheme.NIGHT, fogEnabled = true,
                    fogColor = new Color(0.02f, 0.025f, 0.06f, 1f), fogDensity = 0.0045f,
                    ambientSky = new Color(0.10f, 0.12f, 0.22f, 1f),
                    ambientEquator = new Color(0.055f, 0.065f, 0.12f, 1f),
                    ambientGround = new Color(0.02f, 0.025f, 0.035f, 1f)
                }
            };

            // Scene starts on DAY; LightingController re-applies the saved theme at runtime.
            if (day != null) day.gameObject.SetActive(true);
            if (winter != null) winter.gameObject.SetActive(false);
            if (night != null) night.gameObject.SetActive(false);
            Debug.Log("[CASS] LIGHTING groups wired: day=" + (day != null) + " winter=" + (winter != null) + " night=" + (night != null));
        }

        // ---------------- height + audio upgrade (for an already-ported SampleScene) ----------------

        static void EnsureGameAudio(GameObject scooterGo, CashLevelSystem economy)
        {
            GameAudio audio = scooterGo.GetComponent<GameAudio>();
            if (audio == null) audio = scooterGo.AddComponent<GameAudio>();
            audio.scooter = scooterGo.GetComponent<ScooterController>();
            audio.economy = economy;
            audio.outputTrim = 1f;
            EditorUtility.SetDirty(audio);
        }

        [MenuItem("CASS PROTOTYPE/Apply Height + Audio Upgrade")]
        public static void UpgradeScene()
        {
            try
            {
                EditorUtility.DisplayProgressBar("CASS PROTOTYPE", "Opening SampleScene...", 0.1f);
                Scene scene = EditorSceneManager.OpenScene(SCENE_SAMPLE, OpenSceneMode.Single);
                if (!scene.IsValid()) throw new System.Exception("Could not open " + SCENE_SAMPLE);

                GameObject playerGo = FindRoot(scene, "Player");
                GameObject scooterGo = FindRoot(scene, "Scooter");
                GameObject guiGo = FindRoot(scene, "GUI");
                if (playerGo == null || scooterGo == null)
                    throw new System.Exception("SampleScene has no Player/Scooter root.");

                CashLevelSystem economy = playerGo.GetComponent<CashLevelSystem>();
                ScooterController scooter = scooterGo.GetComponent<ScooterController>();
                if (economy == null || scooter == null)
                    throw new System.Exception("SampleScene is not ported yet - run 'Port To SampleScene' first.");

                Font font = AssetDatabase.LoadAssetAtPath<Font>(FONT_PATH);
                if (font == null) Debug.LogWarning("[CASS] Font missing at " + FONT_PATH);

                EnsurePlayerModelReadable();
                EnsureGripAnchors(scooterGo.transform);
                PlayerRig rig = playerGo.GetComponent<PlayerRig>();
                PlayerCosmetics cosmeticsUp = playerGo.GetComponent<PlayerCosmetics>();
                if (cosmeticsUp == null) cosmeticsUp = playerGo.AddComponent<PlayerCosmetics>();
                if (cosmeticsUp != null)
                {
                    cosmeticsUp.modelRoot = playerGo.transform.Find("PLAYER_MODEL");
                    cosmeticsUp.tagFont = font;
                    EditorUtility.SetDirty(cosmeticsUp);
                }
                if (rig != null)
                {
                    rig.leftGrip = FindNamed(scooterGo.transform, "GRIP_L");
                    rig.rightGrip = FindNamed(scooterGo.transform, "GRIP_R");
                    rig.legPoseLerp = 14f;
                    rig.legScaleMin = 0.55f;
                    rig.legScaleMax = 1.4f;
                    rig.stanceCrouch = 0.06f;
                    rig.stanceShiftBack = 0.12f;
                    rig.frontFootLocalX = -0.09f;
                    rig.frontFootLocalZ = 0.24f;
                    rig.rearFootLocalX = 0f;
                    rig.rearFootLocalY = 0.1655f;
                    rig.rearFootLocalZ = -0.547f;
                    rig.frontFootBallRadius = 0.0345f;
                    rig.wheelieHangAngle = 10f;
                    rig.wheelieHangOut = 0.5f;
                    rig.wheelieHangBack = 0.18f;
                    rig.wheelieHangScale = 0.96f;
                    EditorUtility.SetDirty(rig);
                }

                PlayerController pcUp = playerGo.GetComponent<PlayerController>();
                if (pcUp != null)
                {
                    pcUp.thirdPersonDistance = 3.1f;
                    pcUp.thirdPersonPivotScale = 0.92f;
                    pcUp.thirdPersonUp = 0.32f;
                    pcUp.thirdPersonShoulder = 0.35f;
                    pcUp.thirdPersonMinDist = 0.6f;
                    pcUp.thirdPersonLerp = 12f;
                    pcUp.thirdPersonMask = ~0;
                    EditorUtility.SetDirty(pcUp);
                }

                EnsureGameAudio(scooterGo, economy);

                // Rebuild generated UI so SETTINGS gets the height + volume sliders.
                CleanupGenerated(scene);
                Transform guiParent = guiGo != null ? guiGo.transform : null;
                if (guiGo != null) guiGo.SetActive(true);
                PauseMenu pause = CassUIBuilder.BuildGameCanvas(font, scooter, economy, guiParent);
                if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
                    CassUIBuilder.BuildEventSystem();
                CassNetwork net = WireNetwork(scene);
                CassNetworkUI netUi = Object.FindFirstObjectByType<CassNetworkUI>();
                PoliceManager police = EnsurePolice(scene, playerGo.GetComponent<PlayerController>(), scooter);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, SCENE_SAMPLE);
                Physics.SyncTransforms();

                Debug.Log("[CASS] NETWORK VALIDATION object=" + (net != null) + " ui=" + (netUi != null) +
                          " uiNetwork=" + (netUi != null && netUi.network != null) +
                          " voiceClient=" + (net != null && net.voiceClient != null) +
                          " recorder=" + (net != null && net.voiceRecorder != null) +
                          " speakerPrefab=" + (net != null && net.voiceClient != null && net.voiceClient.SpeakerPrefab != null) +
                          " photonId=" + (net != null ? net.photonAppId : "missing") +
                          " playfabId=" + (net != null ? net.playFabTitleId : "missing") +
                          " economyNetwork=" + (economy != null && economy.network == net) +
                          " cloudSaveInterval=" + (economy != null ? economy.cloudSaveInterval.ToString("0.0") : "missing"));

                Debug.Log("[CASS] UPGRADE VALIDATION gameAudio=" + (scooterGo.GetComponent<GameAudio>() != null) +
                          " heightSlider=" + (pause != null && pause.heightSlider != null) +
                          " heightValue=" + (pause != null && pause.heightValueText != null) +
                          " fovSlider=" + (pause != null && pause.fieldOfViewSlider != null) +
                          " fovValue=" + (pause != null && pause.fieldOfViewValueText != null) +
                          " stretchSlider=" + (pause != null && pause.stretchSlider != null) +
                          " stretchValue=" + (pause != null && pause.stretchValueText != null) +
                          " masterSlider=" + (pause != null && pause.masterSlider != null) +
                          " masterValue=" + (pause != null && pause.masterValueText != null) +
                          " ambienceSlider=" + (pause != null && pause.ambienceSlider != null) +
                          " scooterSlider=" + (pause != null && pause.scooterSlider != null) +
                          " sfxSlider=" + (pause != null && pause.sfxSlider != null) +
                          " hudStats=" + (Object.FindFirstObjectByType<HUDStatsUI>() != null) +
                          " speedSlider=" + (pause != null && pause.speedSlider != null) +
                          " accelSlider=" + (pause != null && pause.accelSlider != null) +
                          " brakeSlider=" + (pause != null && pause.brakeSlider != null) +
                          " policeButtons=" + (pause != null && pause.policeOffButton != null && pause.policeEasyButton != null &&
                              pause.policeMediumButton != null && pause.policeHardButton != null) +
                          " policeManager=" + (police != null) +
                          " meshReadable=" + (playerGo.GetComponentInChildren<MeshFilter>(true) != null &&
                              playerGo.GetComponentInChildren<MeshFilter>(true).sharedMesh != null &&
                              playerGo.GetComponentInChildren<MeshFilter>(true).sharedMesh.isReadable) +
                          " gripL=" + (FindNamed(scooterGo.transform, "GRIP_L") != null) +
                          " gripR=" + (FindNamed(scooterGo.transform, "GRIP_R") != null) +
                          " rigGrips=" + (rig != null && rig.leftGrip != null && rig.rightGrip != null) +
                          " thirdPersonDist=" + (pcUp != null ? pcUp.thirdPersonDistance.ToString("0.0") : "missing") +
                          " thirdPersonMask=" + (pcUp != null ? pcUp.thirdPersonMask.value : 0) +
                          " legStance=" + (rig != null ? rig.rearFootLocalZ.ToString("0.000") + "/" + rig.frontFootLocalZ.ToString("0.000") : "missing") +
                          " lighting=" + (Object.FindFirstObjectByType<LightingController>() != null) +
                          " pausePanel=" + (pause != null && pause.menuRoot != null && pause.menuRoot.transform.Find("PANEL") != null
                              ? ((RectTransform)pause.menuRoot.transform.Find("PANEL")).sizeDelta.x.ToString("0") + "x" +
                                ((RectTransform)pause.menuRoot.transform.Find("PANEL")).sizeDelta.y.ToString("0")
                              : "missing") +
                          " guiCustomise=" + (pause != null && pause.guiCustomiseButton != null && pause.guiHideButton != null &&
                              Object.FindFirstObjectByType<HudCustomiser>() != null) +
                          " cosmetics=" + (Object.FindFirstObjectByType<CosmeticsUI>() != null &&
                              playerGo.GetComponent<PlayerCosmetics>() != null) +
                          " quests=" + (Object.FindFirstObjectByType<QuestsUI>() != null &&
                              Object.FindFirstObjectByType<QuestsUI>().dailyCards != null &&
                              Object.FindFirstObjectByType<QuestsUI>().dailyCards.Length == Quests.DailySlots &&
                              Object.FindFirstObjectByType<QuestsUI>().allTimeCards != null &&
                              Object.FindFirstObjectByType<QuestsUI>().allTimeCards.Length == Quests.AllTimeLevels) +
                          " scoring=" + (FindRoot(scene, "GUI") != null));

                UpdateLoadingScene();
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(SCENE_LOADING, true),
                    new EditorBuildSettingsScene(SCENE_SAMPLE, true)
                };
                AssetDatabase.SaveAssets();
                Debug.Log("[CASS] HEIGHT + AUDIO UPGRADE COMPLETE");
            }
            catch (System.Exception e)
            {
                Debug.LogError("[CASS] UPGRADE FAILED: " + e);
                throw;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ---------------- police fleet root ----------------

        // Keeps a single POLICE root in SampleScene carrying PoliceManager; the manager
        // spawns/despawns the radio cars at runtime from GameSettings.PoliceMode.
        static PoliceManager EnsurePolice(Scene scene, PlayerController player, ScooterController scooter)
        {
            GameObject go = FindRoot(scene, "POLICE");
            if (go == null)
            {
                go = new GameObject("POLICE");
                SceneManager.MoveGameObjectToScene(go, scene);
            }
            PoliceManager pm = go.GetComponent<PoliceManager>();
            if (pm == null) pm = go.AddComponent<PoliceManager>();
            pm.player = player;
            pm.scooter = scooter;
            if (pm.economy == null) pm.economy = Object.FindFirstObjectByType<CashLevelSystem>();
            pm.unitCount = 4;
            pm.patrolKmh = GameSettings.POLICE_PATROL_KMH;
            pm.chaseMemory = 6f;
            pm.chaseSpeedTriggerKmh = GameSettings.POLICE_CHASE_TRIGGER_KMH;
            pm.detectRange = GameSettings.POLICE_DETECT_RANGE;
            pm.loseRange = GameSettings.POLICE_LOSE_RANGE;
            pm.speedMatchBonusKmh = GameSettings.POLICE_SPEED_MATCH_BONUS_KMH;
            pm.caughtWindow = GameSettings.POLICE_CAUGHT_WINDOW;
            pm.caughtPenalty = GameSettings.POLICE_CAUGHT_PENALTY;
            pm.caughtCooldownDuration = 3f;
            pm.riderHitRadius = 0.8f;
            pm.groundMask = 1;
            EditorUtility.SetDirty(pm);
            return pm;
        }

        // ---------------- networking (PlayFab + Photon PUN + Photon Voice) ----------------

        // Keeps the NETWORK root and its PunVoiceClient / Recorder / speaker template in
        // SampleScene, preserves any Photon / PlayFab ids already filled in, and wires the
        // CassNetworkUI on HUD_CANVAS to the CassNetwork component.
        static CassNetwork WireNetwork(Scene scene)
        {
            GameObject go = FindRoot(scene, "NETWORK");
            if (go == null)
            {
                go = new GameObject("NETWORK");
                SceneManager.MoveGameObjectToScene(go, scene);
            }

            CassNetwork net = go.GetComponent<CassNetwork>();
            if (net == null)
            {
                net = go.AddComponent<CassNetwork>();
                net.appVersion = "1.0";
                net.maxPlayersPerRoom = 8;
            }
            // Preserve any valid ids the user typed; replace blank/legacy placeholders with
            // the configured Photon + PlayFab ids so rebuilds never reset them.
            net.NormalizeIds();
            if (net.maxPlayersPerRoom < 2) net.maxPlayersPerRoom = 8;

            PunVoiceClient voice = go.GetComponent<PunVoiceClient>();
            if (voice == null) voice = go.AddComponent<PunVoiceClient>();
            Recorder recorder = go.GetComponent<Recorder>();
            if (recorder == null) recorder = go.AddComponent<Recorder>();
            voice.PrimaryRecorder = recorder;
            voice.UsePunAppSettings = true;
            voice.UsePunAuthValues = true;

            Transform tpl = go.transform.Find("VOICE_SPEAKER_PREFAB");
            if (tpl == null)
            {
                GameObject t = new GameObject("VOICE_SPEAKER_PREFAB");
                t.transform.SetParent(go.transform, false);
                AudioSource src = t.AddComponent<AudioSource>();
                src.spatialBlend = 0f;
                src.playOnAwake = false;
                src.loop = false;
                src.volume = 1f;
                t.AddComponent<Speaker>();
                tpl = t.transform;
            }
            voice.SpeakerPrefab = tpl.gameObject;
            net.voiceClient = voice;
            net.voiceRecorder = recorder;

            GameObject playerGo = FindRoot(scene, "Player");
            if (playerGo != null) net.positionSource = playerGo.transform;

            // Cloud progress sync: CashLevelSystem pushes/pulls through CassNetwork.
            CashLevelSystem economy = Object.FindFirstObjectByType<CashLevelSystem>();
            if (economy != null)
            {
                economy.network = net;
                economy.cloudSaveInterval = 5f;
                EditorUtility.SetDirty(economy);
            }

            CassMinimap minimap = Object.FindFirstObjectByType<CassMinimap>();
            if (minimap != null)
            {
                minimap.network = net;
                if (minimap.player == null && playerGo != null) minimap.player = playerGo.GetComponent<PlayerController>();
                EditorUtility.SetDirty(minimap);
            }

            CassNetworkUI ui = Object.FindFirstObjectByType<CassNetworkUI>();
            if (ui != null)
            {
                ui.network = net;
                EditorUtility.SetDirty(ui);
            }

            EditorUtility.SetDirty(net);
            EditorUtility.SetDirty(voice);
            EditorUtility.SetDirty(recorder);
            return net;
        }

        // ---------------- loading scene + build settings ----------------

        static void UpdateLoadingScene()
        {
            Scene loading = EditorSceneManager.OpenScene(SCENE_LOADING, OpenSceneMode.Single);
            LoadingScreen ls = Object.FindFirstObjectByType<LoadingScreen>();
            if (ls == null)
            {
                Debug.LogWarning("[CASS] LoadingScreen component missing in " + SCENE_LOADING);
                return;
            }
            ls.title = "CASS'S PROTOTYPE";
            ls.gameScene = "SampleScene";
            ls.duration = 7f;
            ls.holdAtFull = 0.35f;
            ls.tips = LoadingTips;
            EditorUtility.SetDirty(ls);
            EditorSceneManager.MarkSceneDirty(loading);
            EditorSceneManager.SaveScene(loading, SCENE_LOADING);
            Debug.Log("[CASS] LOADING scene points at gameScene=" + ls.gameScene + " duration=" + ls.duration + "s");
        }

        static void LogValidation(GameObject player, ScooterController sc, CashLevelSystem eco, PlayerController pc, PauseMenu pause, Scene scene)
        {
            Transform cam = pc != null ? pc.cameraTransform : null;
            Transform model = player.transform.Find("PLAYER_MODEL");
            Transform hud = GameObject.Find("GUI") != null ? GameObject.Find("GUI").transform.Find("HUD_CANVAS") : null;
            if (hud == null)
            {
                foreach (GameObject rootGo in scene.GetRootGameObjects())
                {
                    foreach (Transform t in rootGo.GetComponentsInChildren<Transform>(true))
                        if (t.name == "HUD_CANVAS") { hud = t; break; }
                    if (hud != null) break;
                }
            }

            string scooterParts = "";
            foreach (Transform t in sc.transform)
                scooterParts += t.name + "(" + t.childCount + ") ";

            Debug.Log("[CASS] VALIDATION" +
                      "\n  scene=" + scene.path +
                      "\n  player pos=" + player.transform.position.ToString("0.000") + " children=" + player.transform.childCount +
                      " CC=" + (player.GetComponent<CharacterController>() != null) +
                      " PC=" + (pc != null) + " rig=" + (player.GetComponent<PlayerRig>() != null) +
                      " economy=" + (eco != null) +
                      "\n  model wrapper=" + (model != null ? model.localPosition.ToString("0.000") + " rot=" + model.localEulerAngles.ToString("0.0") : "MISSING") +
                      "\n  camera local=" + (cam != null ? cam.localPosition.ToString("0.000") + " rot=" + cam.localEulerAngles.ToString("0.0") : "MISSING") +
                      " camParent=" + (cam != null ? cam.parent.name : "-") +
                      " fov=" + (cam != null ? cam.GetComponent<Camera>().fieldOfView.ToString("0.0") : "-") +
                      "\n  scooter pos=" + sc.transform.position.ToString("0.000") + " rot=" + sc.transform.eulerAngles.ToString("0.0") +
                      " rearAxle=" + sc.rearAxleOffset.ToString("0.000") + " rideHeight=" + sc.rideHeight.ToString("0.000") +
                      " frontR=" + sc.frontWheelRadius.ToString("0.000") + " rearR=" + sc.rearWheelRadius.ToString("0.000") +
                      " groundMask=" + sc.groundMask.value +
                      "\n  scooterChildren: " + scooterParts +
                      "\n  HUD=" + (hud != null) + (hud != null ? " children=" + hud.childCount + " hasHUDStats=" + (hud.GetComponent<HUDStatsUI>() != null) + " hasPause=" + (hud.GetComponent<PauseMenu>() != null) : "") +
                      "\n  pauseMenuRoot=" + (pause != null && pause.menuRoot != null ? pause.menuRoot.name : "MISSING") +
                      " speedSlider=" + (pause != null && pause.speedSlider != null) +
                      " fovSlider=" + (pause != null && pause.fieldOfViewSlider != null) +
                      " stretchSlider=" + (pause != null && pause.stretchSlider != null) +
                      " lighting=" + (Object.FindFirstObjectByType<LightingController>() != null) +
                      " eventSystem=" + (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() != null));
        }
    }
}
