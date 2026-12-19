using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PlayFab.ClientModels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace CassPrototype.EditorTools
{
    // Temporary batch smoke test. Drives MonoBehaviour Update methods directly
    // because batchmode never ticks the player loop in play mode.
    public static class CassPlaySmokeTest
    {
        static int stage;
        static float stageTime;
        static float startTime;
        static int failures;
        static Keyboard kb;
        static Mouse mouse;
        static PlayerController pc;
        static ScooterController sc;
        static CashLevelSystem eco;
        static LightingController lc;
        static PauseMenu pause;
        static HUDStatsUI hud;
        static PlayerRig rig; static GameAudio audio; static int StepDebug;
        static CassNetwork net; static CassNetworkUI netUi; static ScooterCustomise custom;
        static CassMinimap mini;
        static CassScooterSpawner spawner;
        static HudCustomiser hudCustom;
        static PoliceManager police;
        static GameObject[] envRoots;

        static MethodInfo pcUpdate, scUpdate, rigUpdate, hudUpdate, toggleMount, scToggleTrick, scAwardTrick, audioUpdate, textUpdate, miniUpdate, netUpdate, netHandlePosition, hudCustomUpdate, spawnerSync;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Loading.unity", OpenSceneMode.Single);
            LoadingScreen loadCheck = Object.FindFirstObjectByType<LoadingScreen>();
            Check(loadCheck != null && loadCheck.gameScene == "SampleScene" && loadCheck.duration >= 5f && loadCheck.duration <= 10f,
                "loading screen 5-10s 0-100 duration=" + (loadCheck != null ? loadCheck.duration.ToString("0.0") : "missing") + "s");
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            CassNetwork.AutoConnectEnabled = false; // batch smoke never dials live Photon / PlayFab
            ScooterCustomise.DeleteAllPrefs();
            HudCustomiser.DeleteAllPrefs();
            ScooterUpgrades.ClearAll();
            PlayerPrefs.DeleteKey(CassNetwork.CashMirrorPrefKey);
            PlayerPrefs.Save();
            stage = 0; stageTime = 0f; failures = 0;
            startTime = (float)EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
            Debug.Log("[SMOKE] requested play mode");
        }

        static void Check(bool cond, string msg)
        {
            if (cond) Debug.Log("[SMOKE] PASS " + msg);
            else { failures++; Debug.LogError("[SMOKE] FAIL " + msg); }
        }

        static void SetField(object obj, string name, object value)
        {
            FieldInfo f = obj.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) f.SetValue(obj, value);
        }

        // Puts the scooter at a known wheelie angle mid-attempt so trick checks stay deterministic.
        static void SetWheelie(float deg)
        {
            SetField(sc, "wheelieDeg", deg);
            SetField(sc, "wheelieRate", 0f);
            SetField(sc, "loopout", false);
            SetField(sc, "lockout", false);
            SetField(sc, "wheelieAnnounced", false);
            SetField(sc, "wheelieLatched", false);
        }

        static void SetStage(int s)
        {
            stage = s;
            stageTime = (float)EditorApplication.timeSinceStartup;
        }

        static void InvokeArgs(MethodInfo mi, object target, params object[] args)
        {
            try { mi.Invoke(target, args); }
            catch (TargetInvocationException e) { Check(false, "exception in " + mi.Name + ": " + e.InnerException); }
        }

        static void Invoke(MethodInfo mi, object target)
        {
            try { mi.Invoke(target, null); }
            catch (TargetInvocationException e) { Check(false, "exception in " + mi.Name + ": " + e.InnerException); }
        }

        // Advances the game deterministically: queue input, process InputSystem,
        // run Physics sync + Update on the gameplay scripts for n frames at 60 Hz.
        static void Step(int frames, KeyboardState? ks = null, MouseState? ms = null)
        {
            if (ks.HasValue) InputSystem.QueueStateEvent(kb, ks.Value);
            if (ms.HasValue) InputSystem.QueueStateEvent(mouse, ms.Value);
            for (int i = 0; i < frames; i++)
            {
                if (i == 0) InputSystem.Update();
                Physics.SyncTransforms();
                Invoke(pcUpdate, pc);
                Invoke(scUpdate, sc);
                Invoke(rigUpdate, rig);
                Physics.SyncTransforms();
            }
        }

        static void Tick()
        {
            float now = (float)EditorApplication.timeSinceStartup;
            if (now - startTime > 90f)
            {
                Debug.LogError("[SMOKE] TIMEOUT at stage " + stage);
                failures++;
                Finish();
                return;
            }

            if (stage == 99)
            {
                if (!EditorApplication.isPlaying)
                {
                    EditorApplication.update -= Tick;
                    Debug.Log("[SMOKE] DONE failures=" + failures);
                    EditorApplication.Exit(failures == 0 ? 0 : 1);
                }
                return;
            }

            if (!EditorApplication.isPlaying) return; if (Time.captureDeltaTime == 0f) Time.captureDeltaTime = 1f / 60f;

            if (pc == null)
            {
                if (now - startTime < 2.5f || Time.deltaTime < 0.015f) return; // let real frames tick so captureDeltaTime applies
                pc = Object.FindFirstObjectByType<PlayerController>();
                sc = Object.FindFirstObjectByType<ScooterController>();
                eco = Object.FindFirstObjectByType<CashLevelSystem>();
                lc = Object.FindFirstObjectByType<LightingController>();
                pause = Object.FindFirstObjectByType<PauseMenu>();
                hud = Object.FindFirstObjectByType<HUDStatsUI>();
                rig = Object.FindFirstObjectByType<PlayerRig>();
                audio = Object.FindFirstObjectByType<GameAudio>();
                pcUpdate = typeof(PlayerController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                scUpdate = typeof(ScooterController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                rigUpdate = typeof(PlayerRig).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                hudUpdate = typeof(HUDStatsUI).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                toggleMount = typeof(PlayerController).GetMethod("ToggleMount", BindingFlags.NonPublic | BindingFlags.Instance);
                scToggleTrick = typeof(ScooterController).GetMethod("ToggleArmTrick", BindingFlags.NonPublic | BindingFlags.Instance);
                scAwardTrick = typeof(ScooterController).GetMethod("AwardTrick", BindingFlags.NonPublic | BindingFlags.Instance);
                audioUpdate = typeof(GameAudio).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                net = Object.FindFirstObjectByType<CassNetwork>();
                netUi = Object.FindFirstObjectByType<CassNetworkUI>();
                custom = Object.FindFirstObjectByType<ScooterCustomise>();
                hudCustom = Object.FindFirstObjectByType<HudCustomiser>();
                mini = Object.FindFirstObjectByType<CassMinimap>();
                textUpdate = typeof(CassTextField).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                miniUpdate = typeof(CassMinimap).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                netUpdate = typeof(CassNetwork).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                netHandlePosition = typeof(CassNetwork).GetMethod("HandlePositionEvent", BindingFlags.NonPublic | BindingFlags.Instance);
                hudCustomUpdate = typeof(HudCustomiser).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                spawner = Object.FindFirstObjectByType<CassScooterSpawner>();
                spawnerSync = typeof(CassScooterSpawner).GetMethod("SyncFromNetwork", BindingFlags.NonPublic | BindingFlags.Instance);
                kb = InputSystem.AddDevice<Keyboard>("TestKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("TestMouse");
                // clean economy for deterministic numbers
                PlayerPrefs.DeleteKey("cass.cash"); PlayerPrefs.DeleteKey("cass.level"); PlayerPrefs.DeleteKey("cass.xp");
                eco.ResetProgress();
                GameSettings.PlayerHeight = 1.45f;
                Debug.Log("[SMOKE] dt at script start=" + Time.deltaTime.ToString("0.0000"));
                try { RunScript(); } catch (System.Exception e) { Check(false, "RunScript threw: " + e); Finish(); }
                return;
            }
        }

        static void RunScript()
        {
            // Deterministic settings baseline; PlayerPrefs may hold values from earlier runs.
            GameSettings.MaxSpeedKmh = GameSettings.DEFAULT_SPEED_KMH;
            GameSettings.AccelerationSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.BrakingSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.PoliceMode = PoliceMode.OFF;
            GameSettings.Theme = TimeTheme.DAY;
            GameSettings.PlayerHeight = GameSettings.DEFAULT_HEIGHT_M;
            GameSettings.FieldOfView = GameSettings.DEFAULT_FOV;
            GameSettings.StretchRes = GameSettings.DEFAULT_STRETCH;
            Cosmetics.ClearAll();
            Quests.ClearAll();
            PlayerPrefs.DeleteKey(CassNetwork.OwnerFlagPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.CashMirrorPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.BanListPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.MuteListPrefKey);
            PlayerPrefs.DeleteKey(Cosmetics.WheelHueKey);
            PlayerPrefs.Save();
            net.LoadModerationLists();
            GameSettings.MasterVolume = GameSettings.DEFAULT_MASTER_VOLUME;
            GameSettings.AmbienceVolume = GameSettings.DEFAULT_AMBIENCE_VOLUME;
            GameSettings.ScooterVolume = GameSettings.DEFAULT_SCOOTER_VOLUME;
            GameSettings.SfxVolume = GameSettings.DEFAULT_SFX_VOLUME;
            GameSettings.UpdateLogVisible = true;
            GameSettings.NpcCars = NpcCarMode.OFF;
            GameSettings.NpcCarCollisions = true;
            HudCustomiser.DeleteAllPrefs();
            HudCustomiser.ReloadFromStorage();
            police = Object.FindFirstObjectByType<PoliceManager>();
            if (police != null) police.ApplyMode();
            Check(police != null && police.ActiveUnits == 0, "police OFF clears the fleet before driving tests");
            // The legacy driving blocks were calibrated on the bare ground cube; park the baked
            // map geometry here and bring it back for the map-environment checks at the end.
            SetEnvActive(false);
            Check(pc != null && sc != null && eco != null && lc != null && hud != null && rig != null,
                "components found pc/sc/eco/lc/hud/rig");
            Check(pc.cameraTransform != null && pc.cameraTransform.parent == pc.transform, "camera parented to Player");
            Check(pc.cameraTransform.localPosition.y > 1.2f, "camera eye height local=" + pc.cameraTransform.localPosition.ToString("0.00"));
            Check(pc.cameraTransform.GetComponent<Camera>().fieldOfView > 65f, "camera fov=" + pc.cameraTransform.GetComponent<Camera>().fieldOfView);
            Check(pc.transform.position.y > 0.01f && pc.transform.position.y < 0.5f, "player on ground y=" + pc.transform.position.y.ToString("0.000"));
            Check(pc.GetComponent<CharacterController>().enabled, "CharacterController enabled on foot");
            Check(rig.modelRoot != null && rig.modelRoot.name == "PLAYER_MODEL", "rig.modelRoot points to PLAYER_MODEL");
            Check(rig.modelRoot.GetComponentsInChildren<Renderer>(true).Length >= 1, "stickman renderers present=" + rig.modelRoot.GetComponentsInChildren<Renderer>(true).Length);
            Check(rig.rootBone == null && rig.head == null, "no Gilla bones wired (static stickman)");
            Check(rig.HandsReady, "static hand pose ready (readable mesh, 2 arm islands)");
            Check(rig.leftGrip != null && rig.rightGrip != null, "GRIP_L / GRIP_R anchors wired to PlayerRig");
            Check(rig.LegsReady, "static leg stance ready (2 leg islands + foot balls)");
            Check(audio != null && audio.HasClips && audioUpdate != null, "GameAudio wired with procedural clips");

            // ---- third person toggle (V) on foot ----
            Step(1, new KeyboardState(Key.V));
            Check(pc.ThirdPerson, "V toggles third person on foot");
            Step(30, new KeyboardState());
            Check(pc.ThirdPersonBlend > 0.9f, "third person blend settles " + pc.ThirdPersonBlend.ToString("0.00"));
            Check(pc.cameraTransform.localPosition.z < -1.5f, "third person camera pulls behind player z=" + pc.cameraTransform.localPosition.z.ToString("0.00"));
            Check(pc.cameraTransform.localPosition.y > 1.5f, "third person camera lifts above pivot y=" + pc.cameraTransform.localPosition.y.ToString("0.00"));
            Check(Vector3.Dot(pc.transform.position - pc.cameraTransform.position, pc.cameraTransform.forward) > 0f, "third person camera looks at player");
            Camera viewCam = pc.cameraTransform.GetComponent<Camera>();
            float fovThirdPerson = viewCam.fieldOfView;
            Check(Mathf.Abs(fovThirdPerson - GameSettings.FieldOfView) < 0.01f,
                "third person keeps the FOV setting fov=" + fovThirdPerson.ToString("0.0"));
            GameSettings.FieldOfView = 100f;
            Step(2, new KeyboardState());
            Check(Mathf.Abs(viewCam.fieldOfView - 100f) < 0.01f,
                "FOV slider drives the camera in third person fov=" + viewCam.fieldOfView.ToString("0.0"));
            GameSettings.FieldOfView = GameSettings.DEFAULT_FOV;
            Step(2, new KeyboardState());
            Check(Mathf.Abs(viewCam.fieldOfView - GameSettings.DEFAULT_FOV) < 0.01f,
                "FOV restored in third person fov=" + viewCam.fieldOfView.ToString("0.0"));
            Step(1, new KeyboardState(Key.V));
            Check(!pc.ThirdPerson, "V toggles back to first person");
            Step(30, new KeyboardState());
            Check(pc.ThirdPersonBlend <= 0f && Mathf.Abs(pc.cameraTransform.localPosition.z - pc.baseEyeForward) < 0.02f, "first person eye restored z=" + pc.cameraTransform.localPosition.z.ToString("0.00"));

            // ---- on-foot Space jump: launch, gravity arc, landing, modal + pause latches ----
            CharacterController footCc = pc.GetComponent<CharacterController>();
            Step(6, new KeyboardState());
            float footBaseY = pc.transform.position.y;
            Check(footCc.enabled && footCc.isGrounded && !pc.IsMounted, "on-foot player grounded with CharacterController enabled");
            Step(1, new KeyboardState(Key.Space));
            float footLaunchDY = pc.transform.position.y - footBaseY;
            Check(footLaunchDY > 0.05f, "Space launches the on-foot player y=+" + footLaunchDY.ToString("0.00"));
            float footPeak = pc.transform.position.y;
            for (int i = 0; i < 20; i++)
            {
                Step(1, new KeyboardState(Key.Space));
                footPeak = Mathf.Max(footPeak, pc.transform.position.y);
            }
            Check(footPeak > footBaseY + 0.8f, "on-foot jump climbs under its own arc peak=" + (footPeak - footBaseY).ToString("0.00") + "m");
            int footLandFrame = -1;
            for (int i = 1; i <= 90; i++)
            {
                Step(1, new KeyboardState(Key.Space));
                if (footCc.isGrounded && pc.transform.position.y <= footBaseY + 0.06f) { footLandFrame = i; break; }
            }
            Check(footLandFrame >= 0, "gravity pulls the on-foot player back down frames=" + footLandFrame);
            Step(8, new KeyboardState(Key.Space));
            Check(footCc.isGrounded && Mathf.Abs(pc.transform.position.y - footBaseY) < 0.06f,
                "held Space does not re-jump the grounded player y=" + (pc.transform.position.y - footBaseY).ToString("0.000"));
            Step(3, new KeyboardState());

            // Modal typing: Space held then released inside ROOM must clear the latch for the next press.
            netUi.OpenRoomPanel();
            Step(2, new KeyboardState(Key.Space));
            Check(netUi.roomPanel.activeSelf && CassNetworkUI.BlocksGameplay && Mathf.Abs(pc.transform.position.y - footBaseY) < 0.06f,
                "Space while ROOM panel is open does not jump y=" + (pc.transform.position.y - footBaseY).ToString("0.000"));
            netUi.ClosePanels();
            Step(4, new KeyboardState());
            Step(1, new KeyboardState(Key.Space));
            Check(pc.transform.position.y > footBaseY + 0.05f,
                "first Space after closing the modal jumps again y=+" + (pc.transform.position.y - footBaseY).ToString("0.00"));
            Step(80, new KeyboardState());
            Check(footCc.isGrounded && Mathf.Abs(pc.transform.position.y - footBaseY) < 0.06f,
                "on-foot player lands after the modal-latch jump y=" + (pc.transform.position.y - footBaseY).ToString("0.000"));

            // Space held through the modal close must not fire a jump on the first free frame.
            netUi.OpenRoomPanel();
            Step(1, new KeyboardState());
            Step(1, new KeyboardState(Key.Space));
            netUi.ClosePanels();
            Step(3, new KeyboardState(Key.Space));
            Check(footCc.isGrounded && Mathf.Abs(pc.transform.position.y - footBaseY) < 0.06f,
                "Space held through closing the modal does not jump y=" + (pc.transform.position.y - footBaseY).ToString("0.000"));
            Step(3, new KeyboardState());

            // Pause: Space pressed and released while paused must not swallow the next on-foot jump.
            pause.SetPaused(true);
            Step(2, new KeyboardState(Key.Space));
            Step(2, new KeyboardState());
            pause.SetPaused(false);
            Step(2, new KeyboardState());
            Step(1, new KeyboardState(Key.Space));
            Check(pc.transform.position.y > footBaseY + 0.05f,
                "first Space after pause resumes the on-foot jump y=+" + (pc.transform.position.y - footBaseY).ToString("0.00"));
            Step(80, new KeyboardState());
            Check(footCc.isGrounded && Mathf.Abs(pc.transform.position.y - footBaseY) < 0.06f,
                "on-foot player grounded after the pause jump y=" + (pc.transform.position.y - footBaseY).ToString("0.000"));

            // scooter resting: rear tyre on ground
            Transform rearPivot = sc.rearWheelPivot;
            float minY = 999f;
            foreach (Renderer r in rearPivot.GetComponentsInChildren<Renderer>(true)) minY = Mathf.Min(minY, r.bounds.min.y);
            Check(Mathf.Abs(minY - sc.GroundHeight) < 0.04f, "rear tyre on ground minY=" + minY.ToString("0.000") + " groundY=" + sc.GroundHeight.ToString("0.000"));
            Transform frontPivot = sc.frontWheelPivot;
            float fminY = 999f;
            foreach (Renderer r in frontPivot.GetComponentsInChildren<Renderer>(true)) fminY = Mathf.Min(fminY, r.bounds.min.y);
            Check(Mathf.Abs(fminY - sc.GroundHeight) < 0.04f, "front tyre on ground minY=" + fminY.ToString("0.000"));


            // ---- mount (E path calls ToggleMount) ----
            // Rider spawns inside the house, G4 sits in garage bay 0: walk up to it first.
            pc.transform.position = sc.transform.position + new Vector3(1.5f, 0.08f, 0f);
            Physics.SyncTransforms();
            Step(2, new KeyboardState());
            Invoke(toggleMount, pc);
            Step(2, new KeyboardState());
            Check(pc.IsMounted && pc.transform.parent == sc.rideAnchor, "E mounts player onto RIDE_ANCHOR parent=" + (pc.transform.parent != null ? pc.transform.parent.name : "null"));
            Check(pc.transform.localPosition.sqrMagnitude < 0.0001f, "mounted player at deck local zero");
            Check(sc.IsMounted, "scooter IsMounted");
            Step(3, new KeyboardState());
            Check(!pc.GetComponent<CharacterController>().enabled, "CharacterController disabled while mounted");

            // ---- Space jumps the scooter: launch, rise, heavier fall, land ----
            Step(10, new KeyboardState());
            float jumpBaseY = sc.GroundHeight;
            Check(sc.IsGrounded && !sc.IsAirborne, "scooter grounded before the jump");
            Step(1, new KeyboardState(Key.Space));
            Check(sc.IsAirborne && !sc.IsGrounded, "Space launches the scooter into the air");
            float jumpPeak = sc.GroundHeight;
            for (int i = 0; i < 20; i++)
            {
                Step(1, new KeyboardState(Key.Space));
                jumpPeak = Mathf.Max(jumpPeak, sc.GroundHeight);
            }
            Check(jumpPeak > jumpBaseY + 0.5f, "jump climbs off the ground peak=" + (jumpPeak - jumpBaseY).ToString("0.00") + "m");
            Step(60, new KeyboardState());
            Check(!sc.IsAirborne && sc.IsGrounded && Mathf.Abs(sc.GroundHeight - jumpBaseY) < 0.05f,
                "scooter lands back on the ground after the jump groundY=" + sc.GroundHeight.ToString("0.000"));
            Check(!sc.IsCrashed, "landing the jump does not crash");

            // ---- third person while mounted ----
            Step(1, new KeyboardState(Key.V));
            Check(pc.ThirdPerson, "V toggles third person while mounted");
            Step(45, new KeyboardState());
            Check(pc.ThirdPersonBlend > 0.9f, "mounted third person blend " + pc.ThirdPersonBlend.ToString("0.00"));
            Check(pc.cameraTransform.localPosition.z < -1.5f, "mounted third person camera behind z=" + pc.cameraTransform.localPosition.z.ToString("0.00"));
            Step(1, new KeyboardState(Key.V));
            Step(45, new KeyboardState());
            Check(!pc.ThirdPerson && pc.ThirdPersonBlend <= 0f, "V returns to first person while mounted");

            // ---- mounted camera free-look ----
            float camYaw0 = pc.cameraTransform.localEulerAngles.y;
            Step(10, new KeyboardState(), new MouseState { delta = new Vector2(120f, 30f) });
            float camYaw1 = pc.cameraTransform.localEulerAngles.y;
            float camPitch = pc.cameraTransform.localEulerAngles.x;
            if (camYaw1 > 180f) camYaw1 -= 360f;
            if (camPitch > 180f) camPitch -= 360f;
            Check(Mathf.Abs(camYaw1) > 5f, "mounted mouse X turns camera localYaw=" + camYaw1.ToString("0.0"));
            Check(Mathf.Abs(camPitch) > 1f, "mounted mouse Y pitches camera localPitch=" + camPitch.ToString("0.0"));

            // ---- ALT frees the mouse for chat / rooms without moving the camera ----
            SetField(pc, "lookYaw", 0f);
            SetField(pc, "pitch", 0f);
            SetField(pc, "lookIdle", 0f);
            pc.cameraTransform.localRotation = Quaternion.identity;
            Step(1, new KeyboardState());
            float freeCamYaw = pc.cameraTransform.localEulerAngles.y;
            float freeCamPitch = pc.cameraTransform.localEulerAngles.x;
            Step(1, new KeyboardState(Key.LeftAlt));
            Check(pc.CursorFree, "ALT toggles the cursor free for chat / rooms");
            Step(1, new KeyboardState());
            Step(10, new KeyboardState(), new MouseState { delta = new Vector2(160f, 45f) });
            Check(pc.CursorFree &&
                  Mathf.Abs(Mathf.DeltaAngle(freeCamYaw, pc.cameraTransform.localEulerAngles.y)) < 0.01f &&
                  Mathf.Abs(Mathf.DeltaAngle(freeCamPitch, pc.cameraTransform.localEulerAngles.x)) < 0.01f,
                "ALT free mouse: mouse movement does not turn the camera yaw=" + pc.cameraTransform.localEulerAngles.y.ToString("0.00"));
            Step(1, new KeyboardState(Key.LeftAlt));
            Check(!pc.CursorFree, "ALT again locks the mouse back to camera look");
            Step(1, new KeyboardState());
            float relockYaw = pc.cameraTransform.localEulerAngles.y;
            Step(10, new KeyboardState(), new MouseState { delta = new Vector2(80f, 0f) });
            Check(Mathf.Abs(Mathf.DeltaAngle(relockYaw, pc.cameraTransform.localEulerAngles.y)) > 3f,
                "mouse look resumes after ALT relock yaw=" + pc.cameraTransform.localEulerAngles.y.ToString("0.0"));

            // ---- . also frees the mouse, same toggle as ALT ----
            Step(1, new KeyboardState());
            Step(1, new KeyboardState(Key.Period));
            Check(pc.CursorFree, ". toggles the cursor free like ALT");
            Step(1, new KeyboardState());
            float dotFreeYaw = pc.cameraTransform.localEulerAngles.y;
            Step(10, new KeyboardState(), new MouseState { delta = new Vector2(140f, 0f) });
            Check(pc.CursorFree && Mathf.Abs(Mathf.DeltaAngle(dotFreeYaw, pc.cameraTransform.localEulerAngles.y)) < 0.01f,
                ". free mouse leaves the camera alone");
            Step(1, new KeyboardState(Key.Period));
            Check(!pc.CursorFree, ". again relocks the mouse");
            Step(1, new KeyboardState());

            // ---- / also frees the mouse, same toggle as ALT and . ----
            Step(1, new KeyboardState(Key.Slash));
            Check(pc.CursorFree, "/ toggles the cursor free like ALT and .");
            Step(1, new KeyboardState());
            float slashFreeYaw = pc.cameraTransform.localEulerAngles.y;
            Step(10, new KeyboardState(), new MouseState { delta = new Vector2(140f, 0f) });
            Check(pc.CursorFree && Mathf.Abs(Mathf.DeltaAngle(slashFreeYaw, pc.cameraTransform.localEulerAngles.y)) < 0.01f,
                "/ free mouse leaves the camera alone");
            Step(1, new KeyboardState(Key.Slash));
            Check(!pc.CursorFree, "/ again relocks the mouse");
            Step(1, new KeyboardState());

            // ---- hold G snaps the view 180 deg backwards, release restores forward ----
            Vector3 fwdBeforeG = pc.cameraTransform.forward;
            Step(1, new KeyboardState(Key.G));
            Check(pc.LookBack, "holding G turns the camera backwards");
            Check(Vector3.Dot(pc.cameraTransform.forward, fwdBeforeG) < -0.9f,
                "G look-back snaps 180 deg instantly dot=" + Vector3.Dot(pc.cameraTransform.forward, fwdBeforeG).ToString("0.000") +
                " yaw=" + pc.cameraTransform.localEulerAngles.y.ToString("0"));
            Step(1, new KeyboardState());
            Check(!pc.LookBack && Vector3.Dot(pc.cameraTransform.forward, fwdBeforeG) > 0.9f,
                "releasing G restores the forward view dot=" + Vector3.Dot(pc.cameraTransform.forward, fwdBeforeG).ToString("0.000"));
            Step(1, new KeyboardState());

            // ---- hands land on the handlebar grips ----
            Step(45, new KeyboardState());
            Check(rig.HandAOnBars && rig.HandBOnBars, "both hands on bars while mounted");
            float handAGrip = Mathf.Min(Vector3.Distance(rig.HandAWorld, rig.leftGrip.position), Vector3.Distance(rig.HandAWorld, rig.rightGrip.position));
            float handBGrip = Mathf.Min(Vector3.Distance(rig.HandBWorld, rig.leftGrip.position), Vector3.Distance(rig.HandBWorld, rig.rightGrip.position));
            Check(handAGrip < 0.10f && handBGrip < 0.10f, "hand tips on grips distA=" + handAGrip.ToString("0.000") + " distB=" + handBGrip.ToString("0.000"));

            // ---- staggered foot stance: front foot on deck, rear foot on the foot rest ----
            Check(rig.FrontFootOnDeck && rig.RearFootOnRest && !rig.FrontLegHanging, "stance active: front on deck, rear on foot rest");
            float frontDeckDist = Vector3.Distance(rig.FrontFootWorld, rig.DeckFootTarget);
            float rearRestDist = Vector3.Distance(rig.RearFootWorld, rig.RestFootTarget);
            Check(frontDeckDist < 0.03f && rearRestDist < 0.03f, "feet planted distFront=" + frontDeckDist.ToString("0.000") + " distRear=" + rearRestDist.ToString("0.000"));
            Check(rig.DeckFootTarget.z < rig.RestFootTarget.z, "front foot is forward of rear foot dz=" + (rig.DeckFootTarget.z - rig.RestFootTarget.z).ToString("0.00"));
            Check(Mathf.Abs(rig.DeckFootTarget.y - (pc.transform.position.y + 0.0345f)) < 0.02f &&
                  Mathf.Abs(rig.RestFootTarget.y - (pc.transform.position.y + 0.1655f)) < 0.02f,
                "deck target y=" + rig.DeckFootTarget.y.ToString("0.000") + " rest target y=" + rig.RestFootTarget.y.ToString("0.000") + " rootY=" + pc.transform.position.y.ToString("0.000"));
            Check(Mathf.Abs(rig.RearFootWorld.x - sc.transform.position.x) < 0.03f, "rear foot centred on the foot rest x=" + rig.RearFootWorld.x.ToString("0.000") + " scooterX=" + sc.transform.position.x.ToString("0.000"));

            // ---- accelerate + wheelie ----
            // Default drive is 40 (slower than the 70 stock), so give the scooter
            // enough runway to clear wheelieMinSpeed before testing the lift.
            Step(120, new KeyboardState(Key.W));
            Check(sc.CurrentKmh > 12f, "W accelerates speed=" + sc.CurrentKmh.ToString("0.0") + " km/h");

            // shift + W lifts the front
            float maxTheta = 0f;
            float maxSpeed = 0f;
            bool sawHang = false;
            float maxDeckGap = 0f;
            float maxRearDrift = 0f;
            for (int i = 0; i < 40; i++)
            {
                Step(1, new KeyboardState(Key.W, Key.LeftShift));
                maxTheta = Mathf.Max(maxTheta, sc.WheelieAngle);
                maxSpeed = Mathf.Max(maxSpeed, sc.CurrentKmh);
                if (rig.FrontLegHanging)
                {
                    sawHang = true;
                    maxDeckGap = Mathf.Max(maxDeckGap, Vector3.Distance(rig.FrontFootWorld, rig.DeckFootTarget));
                    maxRearDrift = Mathf.Max(maxRearDrift, Vector3.Distance(rig.RearFootWorld, rig.RestFootTarget));
                }
            }
            Check(maxTheta > 20f, "Shift+W lifts front wheel theta=" + maxTheta.ToString("0.0") + " deg speed=" + maxSpeed.ToString("0.0") + " km/h");
            Check(sawHang, "wheelie makes the deck leg hang off");
            Check(maxDeckGap > 0.15f, "hanging foot leaves the deck gap=" + maxDeckGap.ToString("0.000"));
            Check(maxRearDrift < 0.05f, "rear foot stays planted on the rest during wheelie drift=" + maxRearDrift.ToString("0.000"));
            Check(eco.Multiplier > 1.05f, "wheelie charges multiplier x" + eco.Multiplier.ToString("0.00"));
            Check(eco.Cash + eco.PendingCash > 0f && eco.Xp > 0f, "wheelie pays cash=" + (eco.Cash + eco.PendingCash).ToString("0.00") + " xp=" + eco.Xp.ToString("0.0"));
            Check(Mathf.Approximately(CashLevelSystem.DEFAULT_MULTIPLIER_CAP, 2.0f) &&
                  Mathf.Approximately(CashLevelSystem.ONE_HANDER_MULTIPLIER_CAP, 2.2f) &&
                  Mathf.Approximately(CashLevelSystem.NO_HANDER_MULTIPLIER_CAP, 2.5f),
                "multiplier caps defined: default 2.0x / one-hander 2.2x / no-hander 2.5x");
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.DEFAULT_MULTIPLIER_CAP),
                "default multiplier cap is 2.0x got x" + eco.MultiplierCap.ToString("0.00"));
            Check(eco.Multiplier <= CashLevelSystem.DEFAULT_MULTIPLIER_CAP + 0.001f,
                "wheelie multiplier stays under the default 2.0x cap x" + eco.Multiplier.ToString("0.00"));

            // trick: 1 -> one-hander while wheelieing (cap rises to 2.2x)
            float heatBeforeTrick = eco.Heat;
            int cashBeforeTrick = eco.Cash;
            InvokeArgs(scToggleTrick, sc, ArmPose.ONE_HANDER, "ONE-HANDER", 1.0f);
            Step(2, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.Arms == ArmPose.ONE_HANDER, "1 toggles ONE_HANDER arm pose");
            Step(4, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.HandAOnBars && !rig.HandBOnBars, "one-hander keeps one hand on the bars");
            Check(eco.Heat > heatBeforeTrick + 0.2f, "one-hander adds multiplier heat " + heatBeforeTrick.ToString("0.00") + " -> " + eco.Heat.ToString("0.00"));
            Check(eco.Cash > cashBeforeTrick, "one-hander pays trick cash " + cashBeforeTrick + " -> " + eco.Cash);
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.ONE_HANDER_MULTIPLIER_CAP),
                "one-hander raises multiplier cap to 2.2x got x" + eco.MultiplierCap.ToString("0.00"));
            Check(eco.Heat <= eco.MultiplierCap - 1f + 0.001f,
                "one-hander heat clamped to its 2.2x cap heat=" + eco.Heat.ToString("0.00"));
            Check(rig.modelRoot.localRotation != Quaternion.identity || Time.frameCount == 0, "modelRoot poses for trick rot=" + rig.modelRoot.localEulerAngles.ToString("0.0"));

            // 2 -> no-hander (cap rises to 2.5x)
            InvokeArgs(scToggleTrick, sc, ArmPose.NO_HANDER, "NO-HANDER", 1.6f);
            Step(2, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.Arms == ArmPose.NO_HANDER, "2 toggles NO_HANDER");
            Step(4, new KeyboardState(Key.W, Key.LeftShift));
            Check(!rig.HandAOnBars && !rig.HandBOnBars, "no-hander takes both hands off the bars");
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.NO_HANDER_MULTIPLIER_CAP),
                "no-hander raises multiplier cap to 2.5x got x" + eco.MultiplierCap.ToString("0.00"));
            Check(eco.Heat <= eco.MultiplierCap - 1f + 0.001f,
                "no-hander heat clamped to its 2.5x cap heat=" + eco.Heat.ToString("0.00") + " mult=x" + eco.Multiplier.ToString("0.00"));

            // 3 -> feet swap: stance flips, adds zero heat / cash / cap, overlaps no-hander.
            SetWheelie(30f);
            float heatBeforeFeet = eco.Heat;
            int cashBeforeFeet = eco.Cash;
            float capBeforeFeet = eco.MultiplierCap;
            rig.ToggleFeetSwap();
            Check(rig.FeetSwapped, "3 toggles FeetSwapped");
            Check(Mathf.Approximately(eco.Heat, heatBeforeFeet) && eco.Cash == cashBeforeFeet &&
                  Mathf.Approximately(eco.MultiplierCap, capBeforeFeet),
                "feet swap adds no heat, cash or multiplier cap heat=" + heatBeforeFeet.ToString("0.00") + "->" + eco.Heat.ToString("0.00") +
                " cash=" + cashBeforeFeet + "->" + eco.Cash + " cap=x" + eco.MultiplierCap.ToString("0.00"));
            Step(2, new KeyboardState(Key.W, Key.LeftShift));
            float swapYaw = rig.modelRoot.localRotation.eulerAngles.y;
            Check(Mathf.Abs(Mathf.DeltaAngle(0f, swapYaw)) < 20f, "feet swap does not spin the model, stance swaps instead yaw=" + swapYaw.ToString("0.00"));
            Step(10, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.FeetSwapped && rig.StanceActive && rig.FrontLegHanging && rig.RearFootOnRest && !rig.DeckLegIsLeft,
                "feet swap flips the wheelie stance: right leg takes the deck role (hanging), left leg stays on the rest");
            float swapDeckGap = Vector3.Distance(rig.RightFootWorld, rig.DeckFootTarget);
            float swapRestDist = Vector3.Distance(rig.LeftFootWorld, rig.RestFootTarget);
            Check(swapDeckGap > 0.15f && swapRestDist < 0.04f,
                "swapped feet in wheelie: right hangs off deck gap=" + swapDeckGap.ToString("0.000") + " left planted on rest=" + swapRestDist.ToString("0.000"));
            Check(!rig.HandAOnBars && !rig.HandBOnBars, "feet swap overlaps no-hander: hands stay off the bars");
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.NO_HANDER_MULTIPLIER_CAP),
                "feet swap keeps the no-hander 2.5x cap got x" + eco.MultiplierCap.ToString("0.00"));

            // overlap the other way: one-hander while feet are still swapped.
            InvokeArgs(scToggleTrick, sc, ArmPose.ONE_HANDER, "ONE-HANDER", 1.0f);
            Step(2, new KeyboardState(Key.W, Key.LeftShift));
            Step(6, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.Arms == ArmPose.ONE_HANDER && rig.HandAOnBars && !rig.HandBOnBars && rig.FeetSwapped &&
                  rig.StanceActive && !rig.DeckLegIsLeft,
                "one-hander overlaps feet swap (one hand on bars + swapped stance)");
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.ONE_HANDER_MULTIPLIER_CAP),
                "one-hander + feet swap cap is 2.2x got x" + eco.MultiplierCap.ToString("0.00"));
            Check(eco.Heat <= CashLevelSystem.ONE_HANDER_MULTIPLIER_CAP - 1f + 0.001f,
                "one-hander + feet swap heat clamped to 1.2 heat=" + eco.Heat.ToString("0.00"));

            // arms back to normal: both hands on bars, stance stays swapped, cap back to 2.0x.
            InvokeArgs(scToggleTrick, sc, ArmPose.ONE_HANDER, "ONE-HANDER", 1.0f);
            Step(2, new KeyboardState(Key.W, Key.LeftShift));
            Check(rig.Arms == ArmPose.NORMAL && rig.HandAOnBars && rig.HandBOnBars && rig.FeetSwapped &&
                  rig.StanceActive && !rig.DeckLegIsLeft,
                "normal arms overlap swapped stance (both hands on bars + swapped legs)");
            Check(Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.DEFAULT_MULTIPLIER_CAP),
                "normal arms drop cap back to 2.0x got x" + eco.MultiplierCap.ToString("0.00"));
            Step(1, new KeyboardState(Key.W, Key.LeftShift, Key.Digit3));
            Check(!rig.FeetSwapped && rig.DeckLegIsLeft, "3 toggles feet swap back (left leg takes the deck role) swapped=" + rig.FeetSwapped);
            Step(2, new KeyboardState(Key.W, Key.LeftShift));

            // release W (keep Shift): gravity drops front
            float thetaBeforeRelease = sc.WheelieAngle;
            for (int i = 0; i < 45; i++) Step(1, new KeyboardState(Key.LeftShift));
            Check(sc.WheelieAngle < thetaBeforeRelease - 3f, "releasing W lets front fall " + thetaBeforeRelease.ToString("0.0") + " -> " + sc.WheelieAngle.ToString("0.0"));

            // Shift+W lift again, S rear brake slams down
            for (int i = 0; i < 30; i++) Step(1, new KeyboardState(Key.W, Key.LeftShift));
            float lifted = sc.WheelieAngle;
            for (int i = 0; i < 20; i++) Step(1, new KeyboardState(Key.S, Key.LeftShift));
            Check(lifted > 10f && sc.WheelieAngle < lifted - 5f, "S while Shift slams front down " + lifted.ToString("0.0") + " -> " + sc.WheelieAngle.ToString("0.0"));

            // ---- shift latch: once Shift+W lifts the front, W alone keeps it up ----
            Step(2, new KeyboardState());
            SetWheelie(0f);
            Step(90, new KeyboardState(Key.W));
            bool latchedNow = false;
            float latchTheta = 0f;
            for (int i = 0; i < 45; i++)
            {
                Step(1, new KeyboardState(Key.W, Key.LeftShift));
                if (sc.WheelieLatched)
                {
                    latchedNow = true;
                    latchTheta = sc.WheelieAngle;
                    break;
                }
            }
            Check(latchedNow && latchTheta > 8f, "Shift+W latches the wheelie theta=" + latchTheta.ToString("0.0"));
            float minLatchTheta = 999f;
            for (int i = 0; i < 25; i++)
            {
                Step(1, new KeyboardState(Key.W));
                minLatchTheta = Mathf.Min(minLatchTheta, sc.WheelieAngle);
            }
            float heldTheta = sc.WheelieAngle;
            Check(sc.WheelieLatched && heldTheta > 8f && minLatchTheta > latchTheta - 6f,
                "releasing Shift keeps the wheelie up on W alone min=" + minLatchTheta.ToString("0.0") + " now=" + heldTheta.ToString("0.0"));
            for (int i = 0; i < 50; i++) Step(1, new KeyboardState());
            Check(!sc.WheelieLatched && sc.WheelieAngle < heldTheta - 5f,
                "releasing W drops the latched wheelie " + heldTheta.ToString("0.0") + " -> " + sc.WheelieAngle.ToString("0.0"));

            // steering turns the scooter and steering pivot
            Step(10, new KeyboardState(Key.W));
            float yawBefore = sc.transform.eulerAngles.y;
            for (int i = 0; i < 45; i++) Step(1, new KeyboardState(Key.W, Key.D));
            Check(Mathf.Abs(Mathf.DeltaAngle(yawBefore, sc.transform.eulerAngles.y)) > 15f, "D steers yaw " + yawBefore.ToString("0") + " -> " + sc.transform.eulerAngles.y.ToString("0"));
            Check(Mathf.Abs(sc.steeringPivot.localEulerAngles.y) > 5f || sc.steeringPivot.localEulerAngles.y > 355f, "steering pivot turns=" + sc.steeringPivot.localEulerAngles.y.ToString("0.0"));

            // ---- 4: HANDLEBAR STAND - climb on the bars, T-pose balance, keep riding ----
            Step(2, new KeyboardState());
            SetWheelie(0f);
            InvokeArgs(scToggleTrick, sc, ArmPose.ONE_HANDER, "ONE-HANDER", 1.0f);
            Step(2, new KeyboardState(Key.W));
            Check(rig.Arms == ArmPose.ONE_HANDER, "one-hander set before the handlebar stand");
            float hbSpeedBefore = sc.CurrentKmh;
            Step(1, new KeyboardState(Key.W, Key.Digit4));
            Step(1, new KeyboardState(Key.W));
            Check(rig.HandlebarStand && sc.HandlebarStandActive, "4 toggles HANDLEBAR STAND");
            Check(rig.Arms == ArmPose.NORMAL && Mathf.Approximately(eco.MultiplierCap, CashLevelSystem.DEFAULT_MULTIPLIER_CAP),
                "handlebar stand clears arm tricks and returns the 2.0x base cap got x" + eco.MultiplierCap.ToString("0.00"));
            Step(70, new KeyboardState(Key.W));
            Vector3 hbRoot = pc.transform.localPosition;
            Check(hbRoot.y > 1.15f && hbRoot.z > 0.20f, "rider climbs onto the handlebars local=" + hbRoot.ToString("0.00"));
            Check(rig.ArmsInTPose && !rig.HandAOnBars && !rig.HandBOnBars, "handlebar stand holds a T-pose balance");
            Check(!rig.FrontFootOnDeck && !rig.RearFootOnRest && rig.StanceActive, "handlebar stand lifts both feet off the deck and rest");
            Vector3 feetMid = (rig.LeftFootWorld + rig.RightFootWorld) * 0.5f;
            Vector3 barsMid = (rig.leftGrip.position + rig.rightGrip.position) * 0.5f;
            Check(Vector3.Distance(feetMid, barsMid) < 0.09f, "both feet stand on the handlebar gap=" + Vector3.Distance(feetMid, barsMid).ToString("0.000"));
            Check(sc.CurrentKmh > hbSpeedBefore + 2f, "scooter still accelerates under the handlebar stand " + hbSpeedBefore.ToString("0.0") + " -> " + sc.CurrentKmh.ToString("0.0") + " km/h");
            Vector3 hbPos = sc.transform.position;
            float hbYaw = sc.transform.eulerAngles.y;
            Step(30, new KeyboardState(Key.W, Key.D));
            float hbMoved = Vector3.Distance(new Vector3(hbPos.x, 0f, hbPos.z), new Vector3(sc.transform.position.x, 0f, sc.transform.position.z));
            Check(hbMoved > 0.5f, "handlebar stand keeps the scooter moving moved=" + hbMoved.ToString("0.00") + "m");
            Check(Mathf.Abs(Mathf.DeltaAngle(hbYaw, sc.transform.eulerAngles.y)) > 8f,
                "handlebar stand still steers yaw=" + hbYaw.ToString("0") + " -> " + sc.transform.eulerAngles.y.ToString("0"));
            Check(Mathf.Abs(rig.HandlebarLeanDeg) > 1f || Mathf.Abs(rig.HandlebarShiftLocal.x) > 0.03f,
                "rider balances with acceleration / steering lean=" + rig.HandlebarLeanDeg.ToString("0.0") + " shift=" + rig.HandlebarShiftLocal.ToString("0.00"));
            Step(1, new KeyboardState(Key.W, Key.Digit4));
            Step(1, new KeyboardState(Key.W));
            Check(!rig.HandlebarStand, "4 toggles HANDLEBAR STAND off");
            Step(80, new KeyboardState(Key.W));
            Check(pc.transform.localPosition.sqrMagnitude < 0.0005f, "rider climbs back down to the deck local=" + pc.transform.localPosition.ToString("0.000"));
            Check(rig.HandAOnBars && rig.HandBOnBars && !rig.ArmsInTPose && rig.FrontFootOnDeck && rig.RearFootOnRest,
                "handlebar stand off restores hands on bars and feet on deck / rest");

            // loop-out: full throttle with Shift held until past loopOutAngle, then the
            // bike keeps going over the balance point, goes down, slides, and recovers.
            Step(2, new KeyboardState());
            SetWheelie(0f);
            int crashesBeforeLoop = sc.CrashCount;
            bool sawLoop = false;
            bool heatCutOnLoop = false;
            float thetaPeak = 0f;
            float heatPrev = eco.Heat;
            float heatBeforeLoop = eco.Heat;
            float heatAtLoop = eco.Heat;
            float degAtCrash = 0f;
            bool sawLoopCrash = false;
            float heatAtCrash = 0f;
            int cashAtCrash = 0;
            for (int i = 0; i < 400; i++)
            {
                heatPrev = eco.Heat;
                Step(1, new KeyboardState(Key.W, Key.LeftShift));
                thetaPeak = Mathf.Max(thetaPeak, sc.WheelieAngle);
                if (!sawLoop && sc.IsLoopingOut)
                {
                    sawLoop = true;
                    heatBeforeLoop = heatPrev;
                    heatAtLoop = eco.Heat;
                    heatCutOnLoop = eco.Heat < heatPrev - 0.001f;
                }
                if (sc.IsCrashed)
                {
                    sawLoopCrash = true;
                    degAtCrash = sc.WheelieAngle;
                    heatAtCrash = eco.Heat;
                    cashAtCrash = eco.Cash;
                    break;
                }
            }
            Check(sawLoop, "full throttle eventually loops out peak theta=" + thetaPeak.ToString("0.0"));
            Check(sawLoop && heatCutOnLoop, "loop out cuts multiplier heat " + heatBeforeLoop.ToString("0.00") + " -> " + heatAtLoop.ToString("0.00"));
            Check(sawLoopCrash && degAtCrash >= sc.loopCrashAngle - 0.5f,
                "loop-over carries past the balance point to the crash angle theta=" + degAtCrash.ToString("0.0") + " crashAngle=" + sc.loopCrashAngle.ToString("0.0"));
            Check(sc.CrashCount == crashesBeforeLoop + 1, "loop-over increments CrashCount " + crashesBeforeLoop + " -> " + sc.CrashCount);
            Check(sc.IsCrashed && rig.Crashed, "crash state drives the rider down and locks controls");
            float crashKmhStart = sc.CurrentKmh;
            float crashRollPeak = 0f;
            float crashLateralPeak = 0f;
            float crashPitchPeak = 0f;
            for (int i = 0; i < 20; i++)
            {
                Step(1, new KeyboardState(Key.W));
                crashRollPeak = Mathf.Max(crashRollPeak, Mathf.Abs(sc.CrashRoll));
                crashLateralPeak = Mathf.Max(crashLateralPeak, Mathf.Abs(sc.CrashLateralSpeed));
                crashPitchPeak = Mathf.Max(crashPitchPeak, sc.CrashPitch);
            }
            Check(crashPitchPeak > sc.crashPitchDeg,
                "crash impact kicks the nose down past the rest pitch peak=" + crashPitchPeak.ToString("0.0") + " rest=" + sc.crashPitchDeg.ToString("0.0"));
            Check(sc.IsCrashed && sc.CurrentKmh < crashKmhStart,
                "throttle ignored during crash slide, speed bleeds " + crashKmhStart.ToString("0.0") + " -> " + sc.CurrentKmh.ToString("0.0"));
            Check(crashRollPeak > sc.crashRollDeg + 2f,
                "crash roll kicks past the rest angle before settling peak=" + crashRollPeak.ToString("0.0") + " rest=" + sc.crashRollDeg.ToString("0.0"));
            Check(crashLateralPeak > 0.4f, "crash impact skids the scooter sideways lateral=" + crashLateralPeak.ToString("0.00") + "m/s");
            Check(!rig.StanceActive && !rig.HandAOnBars && !rig.HandBOnBars, "crashed rider drops stance and hangs arms");
            float crashRollNow = Mathf.Abs(Mathf.DeltaAngle(0f, rig.modelRoot.localRotation.eulerAngles.z));
            Check(crashRollNow > 25f, "crashed rider model slumps sideways roll=" + crashRollNow.ToString("0.0"));
            Check(eco.Cash == cashAtCrash, "no cash paid while crashed cash=" + cashAtCrash + " -> " + eco.Cash);
            int recoverFrames = 0;
            while ((sc.IsCrashed || sc.IsRecovering) && recoverFrames++ < 600)
            {
                Step(1, new KeyboardState());
                crashRollPeak = Mathf.Max(crashRollPeak, Mathf.Abs(sc.CrashRoll));
            }
            Check(!sc.IsCrashed && !sc.IsRecovering, "crash recovers after slide + upright blend frames=" + recoverFrames);
            Check(Mathf.Abs(sc.CrashRoll) < 0.01f && sc.WheelieAngle < 0.5f,
                "bike upright after recovery roll=" + sc.CrashRoll.ToString("0.00") + " theta=" + sc.WheelieAngle.ToString("0.00"));
            Check(!rig.Crashed, "rider released from crash pose after recovery");
            Check(eco.Heat <= heatAtCrash + 0.0001f && (heatAtCrash < 0.05f || eco.Heat < heatAtCrash),
                "multiplier cools while down heat=" + heatAtCrash.ToString("0.00") + " -> " + eco.Heat.ToString("0.00"));
            Step(40, new KeyboardState());
            Check(rig.FrontFootOnDeck && rig.RearFootOnRest && !rig.FrontLegHanging && rig.StanceActive,
                "after crash recovery front foot returns to deck, rear stays on rest");
            Check(Vector3.Distance(rig.FrontFootWorld, rig.DeckFootTarget) < 0.04f && Vector3.Distance(rig.RearFootWorld, rig.RestFootTarget) < 0.04f,
                "planted feet after settle front=" + Vector3.Distance(rig.FrontFootWorld, rig.DeckFootTarget).ToString("0.000") + " rear=" + Vector3.Distance(rig.RearFootWorld, rig.RestFootTarget).ToString("0.000"));

            // Planted swapped stance on the ground: right leg on the deck, left leg on the rest.
            rig.ToggleFeetSwap();
            Step(40, new KeyboardState());
            Check(rig.FeetSwapped && rig.StanceActive && rig.FrontFootOnDeck && rig.RearFootOnRest && !rig.FrontLegHanging && !rig.DeckLegIsLeft,
                "planted swapped stance: right leg on the deck, left leg on the rest");
            float swDeckDist = Vector3.Distance(rig.RightFootWorld, rig.DeckFootTarget);
            float swRestDist = Vector3.Distance(rig.LeftFootWorld, rig.RestFootTarget);
            Check(swDeckDist < 0.04f && swRestDist < 0.04f,
                "planted swapped feet right->deck=" + swDeckDist.ToString("0.000") + " left->rest=" + swRestDist.ToString("0.000"));
            rig.ToggleFeetSwap();
            Step(40, new KeyboardState());
            Check(!rig.FeetSwapped && rig.FrontFootOnDeck && rig.RearFootOnRest && rig.DeckLegIsLeft,
                "feet swap back restores left leg on deck, right leg on rest");

            // ---- level pacing: XP required grows each level ----
            float need1 = CashLevelSystem.XpNeeded(1), need2 = CashLevelSystem.XpNeeded(2), need5 = CashLevelSystem.XpNeeded(5), need10 = CashLevelSystem.XpNeeded(10);
            Check(Mathf.Approximately(need1, 100f) && need2 > need1 && need5 > need2 && need10 > need5,
                "XP curve grows: L1=" + need1 + " L2=" + need2 + " L5=" + need5 + " L10=" + need10);
            int lvl0 = eco.Level;
            int guard = 0;
            while (eco.Level == lvl0 && guard++ < 2600) eco.TickRide(1f / 60f, 100f / 3.6f, 19.44f, 38f, true, 1.6f);
            Check(eco.Level > lvl0, "wheelie+trick XP levels up " + lvl0 + " -> " + eco.Level + " pendingXp=" + eco.Xp.ToString("0.0") + " frames=" + guard);
            RunOnce(hudUpdate, hud);
            Check(hud.cashText.text.StartsWith("$") && hud.cashText.text != "$0", "HUD cash text=" + hud.cashText.text);
            Check(hud.levelText.text == eco.Level.ToString(), "HUD level text=" + hud.levelText.text);
            Check(hud.multiplierText.text.StartsWith("x"), "HUD multiplier text=" + hud.multiplierText.text);
            Check(hud.xpText.text.Contains("/"), "HUD xp text=" + hud.xpText.text);
            RunOnce(hudUpdate, hud);
            Check(hud.popupText.text.Length > 0, "HUD popup shows last event text='" + hud.popupText.text + "'");

            // ---- payout model: speed pays per second, wheelie multiplier on top ----
            Check(Mathf.Abs(CashLevelSystem.CashPerSecondAt(10f) - 0.5f) < 0.001f &&
                  Mathf.Abs(CashLevelSystem.CashPerSecondAt(55f) - 1.75f) < 0.001f &&
                  Mathf.Abs(CashLevelSystem.CashPerSecondAt(100f) - 3f) < 0.001f &&
                  Mathf.Abs(CashLevelSystem.CashPerSecondAt(140f) - 3f) < 0.001f &&
                  CashLevelSystem.CashPerSecondAt(0f) == 0f && CashLevelSystem.CashPerSecondAt(9.99f) == 0f,
                "payout curve $0 <10 km/h, $0.50 @10, $1.75 @55, $3.00 @100+, flat above: " +
                CashLevelSystem.CashPerSecondAt(10f).ToString("0.00") + "/" + CashLevelSystem.CashPerSecondAt(55f).ToString("0.00") + "/" +
                CashLevelSystem.CashPerSecondAt(100f).ToString("0.00") + "/" + CashLevelSystem.CashPerSecondAt(140f).ToString("0.00"));
            eco.ResetProgress();
            eco.SetMultiplierCap(CashLevelSystem.DEFAULT_MULTIPLIER_CAP);
            Check(eco.Cash == 0 && Mathf.Approximately(eco.Multiplier, 1f), "payout test starts clean at 0 cash and 1x");
            // 2 seconds at 10 km/h, no wheelie, 1x: $1.00 total.
            eco.TickRide(1f, 10f / 3.6f, 19.44f, 0f, false, 0f);
            eco.TickRide(1f, 10f / 3.6f, 19.44f, 0f, false, 0f);
            Check(eco.Cash == 1 && Mathf.Abs(eco.Xp - 0.6f) < 0.01f, "no-wheelie 10 km/h pays $0.50/s: cash=" + eco.Cash + " xp=" + eco.Xp.ToString("0.00"));
            // 1 second at 100 km/h: +$3.00.
            eco.TickRide(1f, 100f / 3.6f, 19.44f, 0f, false, 0f);
            Check(eco.Cash == 4, "no-wheelie 100 km/h pays $3.00/s: cash=" + eco.Cash);
            // Wheelie at the no-hander cap (2.5x) multiplies the same speed base.
            eco.SetMultiplierCap(CashLevelSystem.NO_HANDER_MULTIPLIER_CAP);
            SetField(eco, "<Heat>k__BackingField", CashLevelSystem.NO_HANDER_MULTIPLIER_CAP - 1f);
            Check(Mathf.Abs(eco.CurrentCashPerSecond(100f) - 7.5f) < 0.001f && Mathf.Abs(eco.CurrentCashPerSecond(10f) - 1.25f) < 0.001f,
                "wheelie multiplier on top: 100 km/h x2.5=$7.50/s, 10 km/h=$1.25/s");
            int cashBeforeMult = eco.Cash;
            eco.TickRide(1f, 100f / 3.6f, 19.44f, 35f, true, 0f);
            eco.TickRide(1f, 100f / 3.6f, 19.44f, 35f, true, 0f);
            Check(eco.Cash - cashBeforeMult == 15 && Mathf.Abs(eco.Multiplier - 2.5f) < 0.01f,
                "wheelie at 100 km/h x2.5 pays $7.50/s (+$15 over 2s) got +$" + (eco.Cash - cashBeforeMult) + " mult=x" + eco.Multiplier.ToString("0.00"));
            // Below 10 km/h there is no payout even at 2.5x.
            int cashBelow = eco.Cash;
            eco.TickRide(1f, 9f / 3.6f, 19.44f, 35f, true, 0f);
            Check(eco.Cash == cashBelow, "below 10 km/h pays nothing: cash=" + eco.Cash);
            eco.ResetProgress();
            eco.SetMultiplierCap(CashLevelSystem.DEFAULT_MULTIPLIER_CAP);
            SetField(eco, "<Heat>k__BackingField", 0f);

            // ---- money save: cash/level/xp are written to PlayerPrefs and load back ----
            eco.ResetProgress();
            eco.TickRide(1f, 100f / 3.6f, 19.44f, 0f, false, 0f);
            int savedCash = eco.Cash;
            int savedLevel = eco.Level;
            float savedXp = eco.Xp;
            Check(savedCash == 3 && PlayerPrefs.GetInt("cass.cash", -1) == savedCash &&
                  PlayerPrefs.GetInt("cass.level", -1) == savedLevel &&
                  Mathf.Abs(PlayerPrefs.GetFloat("cass.xp", -1f) - savedXp) < 0.01f,
                "money tick-save writes cash/level/xp to PlayerPrefs cash=" + PlayerPrefs.GetInt("cass.cash", -1) +
                " level=" + PlayerPrefs.GetInt("cass.level", -1) + " xp=" + PlayerPrefs.GetFloat("cass.xp", -1f).ToString("0.00"));
            SetField(eco, "<Cash>k__BackingField", 0);
            SetField(eco, "<Level>k__BackingField", 1);
            SetField(eco, "<Xp>k__BackingField", 0f);
            eco.Load();
            Check(eco.Cash == savedCash && eco.Level == savedLevel && Mathf.Abs(eco.Xp - savedXp) < 0.01f,
                "money Load restores cash/level/xp cash=" + eco.Cash + " level=" + eco.Level + " xp=" + eco.Xp.ToString("0.00"));
            eco.ResetProgress();
            eco.SetMultiplierCap(CashLevelSystem.DEFAULT_MULTIPLIER_CAP);

            // ---- audio: scooter + ambience mix follows settings ----
            GameSettings.MasterVolume = 0.80f; GameSettings.AmbienceVolume = 0.60f; GameSettings.ScooterVolume = 0.70f; GameSettings.SfxVolume = 0.80f;
            for (int i = 0; i < 4000; i++) RunOnce(audioUpdate, audio);
            Check(audio.CurrentEngineVolume > 0.05f, "scooter motor audible while mounted vol=" + audio.CurrentEngineVolume.ToString("0.000"));
            Check(audio.CurrentRoadVolume > 0.03f, "scooter road hiss audible vol=" + audio.CurrentRoadVolume.ToString("0.000"));
            Check(audio.CurrentAmbienceVolume > 0.10f, "ambience bed audible vol=" + audio.CurrentAmbienceVolume.ToString("0.000"));
            GameSettings.ScooterVolume = 0f;
            for (int i = 0; i < 1200; i++) RunOnce(audioUpdate, audio);
            Check(audio.CurrentEngineVolume < 0.01f && audio.CurrentAmbienceVolume > 0.10f, "scooter slider 0% mutes scooter only engine=" + audio.CurrentEngineVolume.ToString("0.000") + " amb=" + audio.CurrentAmbienceVolume.ToString("0.000"));
            GameSettings.ScooterVolume = 0.70f;
            GameSettings.MasterVolume = 0f;
            for (int i = 0; i < 4000; i++) RunOnce(audioUpdate, audio);
            Check(audio.CurrentEngineVolume < 0.01f && audio.CurrentAmbienceVolume < 0.02f, "master slider 0% mutes everything engine=" + audio.CurrentEngineVolume.ToString("0.000") + " amb=" + audio.CurrentAmbienceVolume.ToString("0.000"));
            GameSettings.MasterVolume = 0.80f;
            for (int i = 0; i < 4000; i++) RunOnce(audioUpdate, audio);
            Check(audio.CurrentEngineVolume > 0.05f && audio.CurrentAmbienceVolume > 0.10f, "restoring volumes brings audio back");
            System.Reflection.FieldInfo[] clipFields = { typeof(GameAudio).GetField("wheelieClip", BindingFlags.NonPublic | BindingFlags.Instance), typeof(GameAudio).GetField("trickClip", BindingFlags.NonPublic | BindingFlags.Instance), typeof(GameAudio).GetField("loopOutClip", BindingFlags.NonPublic | BindingFlags.Instance), typeof(GameAudio).GetField("crashClip", BindingFlags.NonPublic | BindingFlags.Instance), typeof(GameAudio).GetField("levelUpClip", BindingFlags.NonPublic | BindingFlags.Instance), typeof(GameAudio).GetField("clickClip", BindingFlags.NonPublic | BindingFlags.Instance) };
            bool allClips = true; foreach (var f in clipFields) if (f == null || f.GetValue(audio) == null) allClips = false;
            Check(allClips, "sfx one-shot clips built (wheelie/trick/loopout/crash/levelup/click)");
            MethodInfo onCue = typeof(GameAudio).GetMethod("OnCue", BindingFlags.NonPublic | BindingFlags.Instance);
            bool cueOk = true;
            foreach (SfxCue cue in new[] { SfxCue.WHEELIE_START, SfxCue.TRICK, SfxCue.LOOP_OUT, SfxCue.CRASH, SfxCue.LEVEL_UP })
            { try { onCue.Invoke(audio, new object[] { cue }); } catch { cueOk = false; } }
            Check(cueOk, "sfx cues fire without error");

            // ---- dismount ----
            // Smoke driving wanders far across the map; reset the scooter to spawn ground first.
            Vector3 spawnGround = CassSpawnLayout.GarageSlotGround(0);
            SetField(sc, "groundPos", spawnGround);
            SetField(sc, "yaw", 180f);
            SetField(sc, "steerInput", 0f);
            SetField(sc, "steerVisual", 0f);
            SetField(sc, "wheelieDeg", 0f);
            SetField(sc, "wheelieRate", 0f);
            SetField(sc, "leanRoll", 0f);
            SetField(sc, "verticalVelocity", 0f);
            SetField(sc, "grounded", true);
            SetField(sc, "loopout", false);
            SetField(sc, "lockout", false);
            SetField(sc, "wheelieAnnounced", false);
            SetField(sc, "wheelieLatched", false);
            SetField(sc, "crashed", false);
            SetField(sc, "recovering", false);
            SetField(sc, "crashTimer", 0f);
            SetField(sc, "recoverTimer", 0f);
            SetField(sc, "crashRoll", 0f);
            SetField(sc, "crashSide", 1);
            SetField(sc, "crashRollVel", 0f);
            SetField(sc, "crashPitch", 0f);
            SetField(sc, "crashPitchVel", 0f);
            SetField(sc, "crashLateral", 0f);
            SetField(sc, "crashBounce", 0f);
            SetField(sc, "crashBounceVel", 0f);
            SetField(sc, "crashYawRate", 0f);
            SetField(sc, "crashImpact", 0f);
            SetField(sc, "trick1Held", false);
            SetField(sc, "trick2Held", false);
            SetField(sc, "feetSwapHeld", false);
            SetField(sc, "trick4Held", false);
            SetField(sc, "<SpeedMps>k__BackingField", 0f);
            if (rig != null) { rig.Crashed = false; rig.ResetStunts(); }
            sc.transform.position = spawnGround + Vector3.up * sc.rideHeight;
            sc.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();
            Step(10, new KeyboardState());
            // Dismount at speed: the scooter must park dead and stay put, not coast off.
            SetField(sc, "<SpeedMps>k__BackingField", 9f);
            Step(1, new KeyboardState(Key.W));
            float rollBeforePark = sc.SpeedMps;
            Invoke(toggleMount, pc);
            Step(1, new KeyboardState());
            Vector3 parkedAt = sc.transform.position;
            Step(60, new KeyboardState());
            float parkedDrift = Vector3.Distance(new Vector3(parkedAt.x, 0f, parkedAt.z), new Vector3(sc.transform.position.x, 0f, sc.transform.position.z));
            Check(rollBeforePark > 7f && sc.SpeedMps < 0.01f, "dismount stops the scooter dead speed " + rollBeforePark.ToString("0.00") + " -> " + sc.SpeedMps.ToString("0.000"));
            Check(parkedDrift < 0.05f, "parked scooter stays put after dismount drift=" + parkedDrift.ToString("0.000") + "m over 1s");
            Step(2, new KeyboardState());
            Check(!pc.IsMounted && pc.transform.parent == null, "E dismounts and unparents player");
            Check(pc.GetComponent<CharacterController>().enabled, "CharacterController re-enabled");
            Step(40, new KeyboardState());
            Check(pc.transform.position.y > 0.01f && pc.transform.position.y < 0.7f, "dismounted player stands on ground pos=" + pc.transform.position.ToString("0.000"));
            Check(!rig.HandAOnBars && !rig.HandBOnBars, "dismounted arms hang down");
            Check(!rig.FrontFootOnDeck && !rig.RearFootOnRest && !rig.FrontLegHanging, "dismounted legs return to rest");

            // ---- on foot movement after dismount ----
            Check(pc.walkSpeed >= 5.5f && pc.runSpeed > pc.walkSpeed,
                "on-foot speeds raised walk=" + pc.walkSpeed.ToString("0.0") + " run=" + pc.runSpeed.ToString("0.0"));
            Step(5, new KeyboardState());
            Vector3 p0 = pc.transform.position;
            Step(45, new KeyboardState(Key.W));
            float moved = Vector3.Distance(new Vector3(p0.x, 0, p0.z), new Vector3(pc.transform.position.x, 0, pc.transform.position.z));
            Check(moved > 3.0f, "W walks on foot at the faster pace moved=" + moved.ToString("0.00") + "m in 0.75s");
            Vector3 r0 = pc.transform.position;
            Step(30, new KeyboardState(Key.W, Key.LeftShift));
            float ran = Vector3.Distance(new Vector3(r0.x, 0, r0.z), new Vector3(pc.transform.position.x, 0, pc.transform.position.z));
            Check(ran > moved * 30f / 45f + 0.2f, "Shift runs faster than walking ran=" + ran.ToString("0.00") + "m vs walk=" + (moved * 30f / 45f).ToString("0.00") + "m over 0.5s");
            // Put the tester back beside the spawn bay (clear of the spawn raycast and the map dots).
            Vector3 homeBay = CassSpawnLayout.GarageSlotGround(0);
            pc.transform.position = new Vector3(homeBay.x, p0.y, homeBay.z - 3.15f);
            Physics.SyncTransforms();
            Step(2, new KeyboardState());
            // ---- player height setting ----
            GameSettings.PlayerHeight = 1.45f;
            Step(2, new KeyboardState());
            float eye0 = pc.cameraTransform.localPosition.y;
            GameSettings.PlayerHeight = 2.20f;
            Step(1, new KeyboardState());
            float tallScale = 2.20f / 1.45f;
            Check(Mathf.Abs(rig.modelRoot.localScale.y - tallScale) < 0.02f, "height 2.20 model scale=" + rig.modelRoot.localScale.y.ToString("0.000"));
            Check(Mathf.Abs(pc.cameraTransform.localPosition.y - 1.37f * tallScale) < 0.02f, "height 2.20 camera eye y=" + pc.cameraTransform.localPosition.y.ToString("0.000"));
            Check(Mathf.Abs(pc.GetComponent<CharacterController>().height - 2.20f) < 0.02f, "height 2.20 hitbox=" + pc.GetComponent<CharacterController>().height.ToString("0.000"));
            GameSettings.PlayerHeight = 1.00f;
            Step(1, new KeyboardState());
            float shortScale = 1.00f / 1.45f;
            Check(Mathf.Abs(rig.modelRoot.localScale.y - shortScale) < 0.02f, "height 1.00 model scale=" + rig.modelRoot.localScale.y.ToString("0.000"));
            Check(Mathf.Abs(pc.cameraTransform.localPosition.y - 1.37f * shortScale) < 0.02f, "height 1.00 camera eye y=" + pc.cameraTransform.localPosition.y.ToString("0.000"));
            Check(Mathf.Abs(pc.GetComponent<CharacterController>().height - 1.00f) < 0.02f, "height 1.00 hitbox=" + pc.GetComponent<CharacterController>().height.ToString("0.000"));
            GameSettings.PlayerHeight = 1.45f;
            Step(1, new KeyboardState());
            Check(Mathf.Abs(pc.cameraTransform.localPosition.y - eye0) < 0.02f && Mathf.Abs(rig.modelRoot.localScale.y - 1f) < 0.02f, "height 1.45 restores default model + eye");

            // ---- lighting themes ----
            Check(lc.dayGroup != null && lc.winterGroup != null && lc.nightGroup != null, "lighting groups wired");
            Camera themeCam = Object.FindFirstObjectByType<Camera>();
            GameSettings.Theme = TimeTheme.WINTER;
            Check(lc.winterGroup.activeSelf && !lc.dayGroup.activeSelf && !lc.nightGroup.activeSelf, "WINTER toggles WinterLight group");
            Light winterSun = lc.winterGroup.GetComponentInChildren<Light>(true);
            Check(RenderSettings.sun == winterSun, "WINTER uses its own directional sun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));
            Check(RenderSettings.skybox == null, "global default skybox disabled - group dome is the sky");
            Check(themeCam != null && themeCam.clearFlags == CameraClearFlags.SolidColor, "camera clears to theme colour");
            GameSettings.Theme = TimeTheme.NIGHT;
            Check(lc.nightGroup.activeSelf && !lc.dayGroup.activeSelf && !lc.winterGroup.activeSelf, "NIGHT toggles NightLight group");
            Light nightSun = lc.nightGroup.GetComponentInChildren<Light>(true);
            Check(RenderSettings.sun == nightSun, "NIGHT uses its own directional sun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));
            Check(RenderSettings.fog && RenderSettings.fogColor.b > RenderSettings.fogColor.r, "NIGHT fog tinted dark blue");
            GameSettings.Theme = TimeTheme.DAY;
            Check(lc.dayGroup.activeSelf && !lc.nightGroup.activeSelf && !lc.winterGroup.activeSelf, "DAY toggles SkyLight group");
            Light daySun = lc.dayGroup.GetComponentInChildren<Light>(true);
            Check(RenderSettings.sun == daySun, "DAY uses its own directional sun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));
            Check(Vector3.Distance(lc.transform.position, LightingController.AuthoredSkyboxPosition) < 0.001f &&
                  Vector3.Distance(lc.transform.localScale, LightingController.AuthoredSkyboxScale) < 0.001f &&
                  Quaternion.Angle(lc.transform.rotation, Quaternion.identity) < 0.01f,
                "skybox pinned to rescaled authored transform pos=" + lc.transform.position.ToString("0.####") + " scale=" + lc.transform.localScale.ToString("0.####"));
            Transform snowT = null;
            foreach (Transform t in lc.winterGroup.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == "Snow") { snowT = t; break; }
            Check(snowT != null && snowT.lossyScale.x >= (CassWorldLayout.GroundXMax - CassWorldLayout.GroundXMin) - 0.5f &&
                  snowT.lossyScale.z >= (CassWorldLayout.GroundZMax - CassWorldLayout.GroundZMin) - 0.5f && snowT.lossyScale.y > 0.05f,
                "winter snow slab stretched to cover the expanded ground lossy=" + (snowT != null ? snowT.lossyScale.ToString("0") : "missing"));
            Check(themeCam != null && themeCam.farClipPlane >= LightingController.AuthoredCameraFarClip,
                "camera far clip raised for the bigger map far=" + (themeCam != null ? themeCam.farClipPlane.ToString("0") : "missing"));

            // ---- pause menu + slider labels ----
            Transform pausePanelT = pause.menuRoot.transform.Find("PANEL");
            RectTransform pausePanelRt = pausePanelT as RectTransform;
            Check(pausePanelRt != null && pausePanelRt.sizeDelta.x >= 1280f && pausePanelRt.sizeDelta.y >= 840f,
                "pause menu panel enlarged size=" + (pausePanelRt != null ? pausePanelRt.sizeDelta.x.ToString("0") + "x" + pausePanelRt.sizeDelta.y.ToString("0") : "missing"));
            Button tabSettings = pausePanelT != null ? pausePanelT.Find("TAB_SETTINGS") != null ? pausePanelT.Find("TAB_SETTINGS").GetComponent<Button>() : null : null;
            Button tabControls = pausePanelT != null ? pausePanelT.Find("TAB_CONTROLS") != null ? pausePanelT.Find("TAB_CONTROLS").GetComponent<Button>() : null : null;
            Button tabQuit = pausePanelT != null ? pausePanelT.Find("TAB_QUIT") != null ? pausePanelT.Find("TAB_QUIT").GetComponent<Button>() : null : null;
            Check(tabSettings != null && tabControls != null && tabQuit != null &&
                  ((RectTransform)tabSettings.transform).sizeDelta.x >= 300f && ((RectTransform)tabSettings.transform).sizeDelta.y >= 60f,
                "pause tabs enlarged and spaced apart");
            Text controlsBody = pausePanelT != null && pausePanelT.Find("CONTROLS_PANEL/CONTROLS_TEXT") != null
                ? pausePanelT.Find("CONTROLS_PANEL/CONTROLS_TEXT").GetComponent<Text>() : null;
            Check(controlsBody != null && controlsBody.fontSize >= 26 && controlsBody.text.Contains("2.2x") && controlsBody.text.Contains("2.5x") &&
                  controlsBody.text.Contains("ALT") && controlsBody.text.Contains("HANDLEBAR STAND") && controlsBody.text.Contains("HOLD W ALONE") &&
                  controlsBody.text.Contains("SPACE") && controlsBody.text.Contains("JUMP") &&
                  controlsBody.text.Contains("G (HOLD)") && controlsBody.text.Contains("LOOK") && controlsBody.text.Contains("ALT / . / /"),
                "controls text enlarged + documents trick caps, ALT/./ / free mouse, SPACE jump, G look back and handlebar stand font=" + (controlsBody != null ? controlsBody.fontSize.ToString() : "missing"));
            Transform settingsBodyT = pausePanelT != null ? pausePanelT.Find("SETTINGS_PANEL") : null;
            if (settingsBodyT != null)
            {
                RectTransform pLabel = settingsBodyT.Find("POLICE_LABEL") as RectTransform;
                RectTransform pValue = settingsBodyT.Find("POLICE_VALUE") as RectTransform;
                RectTransform pOff = settingsBodyT.Find("BTN_POLICE_OFF") as RectTransform;
                RectTransform pEasy = settingsBodyT.Find("BTN_POLICE_EASY") as RectTransform;
                RectTransform pMed = settingsBodyT.Find("BTN_POLICE_MEDIUM") as RectTransform;
                RectTransform pHard = settingsBodyT.Find("BTN_POLICE_HARD") as RectTransform;
                RectTransform pHint = settingsBodyT.Find("POLICE_HINT") as RectTransform;
                Text driveHintT = settingsBodyT.Find("DRIVE_HINT") != null ? settingsBodyT.Find("DRIVE_HINT").GetComponent<Text>() : null;
                Check(pLabel != null && pValue != null && pOff != null && pEasy != null && pMed != null && pHard != null && pHint != null &&
                      Mathf.Abs(pLabel.anchoredPosition.y + 206f) < 0.5f && Mathf.Abs(pValue.anchoredPosition.y + 206f) < 0.5f &&
                      Mathf.Abs(pOff.anchoredPosition.y + 244f) < 0.5f && Mathf.Abs(pEasy.anchoredPosition.y + 244f) < 0.5f &&
                      Mathf.Abs(pMed.anchoredPosition.y + 304f) < 0.5f && Mathf.Abs(pHard.anchoredPosition.y + 304f) < 0.5f &&
                      Mathf.Abs(pHint.anchoredPosition.y + 368f) < 0.5f,
                    "police settings section moved down 12px label=" + (pLabel != null ? pLabel.anchoredPosition.y.ToString("0") : "missing") +
                    " buttons=" + (pOff != null ? pOff.anchoredPosition.y.ToString("0") : "missing") + "/" + (pMed != null ? pMed.anchoredPosition.y.ToString("0") : "missing") +
                    " hint=" + (pHint != null ? pHint.anchoredPosition.y.ToString("0") : "missing"));
                Check(pHint != null && pHint.anchoredPosition.y >= -420f, "police hint stays inside the settings panel");
                Check(driveHintT != null && driveHintT.text.Contains("40") && driveHintT.text.Contains("STOCK"), "drive hint documents 40 default / 70 stock='" + (driveHintT != null ? driveHintT.text : "missing") + "'");

                // ---- SETTINGS footer: player's PlayFab ID at the bottom of the panel ----
                Text accountLabelT = settingsBodyT.Find("ACCOUNT_LABEL") != null ? settingsBodyT.Find("ACCOUNT_LABEL").GetComponent<Text>() : null;
                Text accountIdT = settingsBodyT.Find("ACCOUNT_ID") != null ? settingsBodyT.Find("ACCOUNT_ID").GetComponent<Text>() : null;
                RectTransform accountRt = accountIdT != null ? accountIdT.rectTransform : null;
                Check(pause.playFabIdText != null && pause.playFabIdText == accountIdT && accountLabelT != null &&
                      accountLabelT.text == "PLAYFAB ID" && accountIdT.text.StartsWith("PLAYFAB ID:") &&
                      accountRt != null && accountRt.anchoredPosition.y <= -460f &&
                      accountRt.anchoredPosition.y - accountRt.sizeDelta.y >= -714f,
                    "SETTINGS footer shows the PlayFab ID at the bottom of the panel text='" + (accountIdT != null ? accountIdT.text : "missing") + "'");

                // ---- SETTINGS: NPC CARS block below POLICE, left of the volumes ----
                RectTransform npcLabelRt = settingsBodyT.Find("NPC_CARS_LABEL") as RectTransform;
                RectTransform npcValueRt = settingsBodyT.Find("NPC_CARS_VALUE") as RectTransform;
                RectTransform npcOffRt = settingsBodyT.Find("BTN_NPC_OFF") as RectTransform;
                RectTransform npcPerfRt = settingsBodyT.Find("BTN_NPC_PERFORMANCE") as RectTransform;
                RectTransform npcNormalRt = settingsBodyT.Find("BTN_NPC_NORMAL") as RectTransform;
                RectTransform npcBusyRt = settingsBodyT.Find("BTN_NPC_BUSY") as RectTransform;
                RectTransform npcCollRt = settingsBodyT.Find("BTN_NPC_COLLISIONS") as RectTransform;
                Check(npcLabelRt != null && npcValueRt != null && npcOffRt != null && npcPerfRt != null &&
                      npcNormalRt != null && npcBusyRt != null && npcCollRt != null &&
                      Mathf.Abs(npcLabelRt.anchoredPosition.y + 458f) < 0.5f &&
                      Mathf.Abs(npcOffRt.anchoredPosition.y + 492f) < 0.5f && Mathf.Abs(npcPerfRt.anchoredPosition.y + 492f) < 0.5f &&
                      Mathf.Abs(npcNormalRt.anchoredPosition.y + 540f) < 0.5f && Mathf.Abs(npcBusyRt.anchoredPosition.y + 540f) < 0.5f &&
                      Mathf.Abs(npcCollRt.anchoredPosition.y + 588f) < 0.5f &&
                      npcLabelRt.anchoredPosition.x >= 420f && npcCollRt.anchoredPosition.x >= 420f &&
                      pause.npcOffButton != null && pause.npcPerformanceButton != null && pause.npcNormalButton != null &&
                      pause.npcBusyButton != null && pause.npcCollisionsButton != null &&
                      pause.npcCarsValueText != null && pause.npcCollisionsLabel != null,
                    "SETTINGS NPC CARS section wired with OFF / PERFORMANCE / NORMAL / BUSY + collisions toggle");
                if (pause.npcOffButton != null && pause.npcPerformanceButton != null && pause.npcNormalButton != null &&
                    pause.npcBusyButton != null && pause.npcCollisionsButton != null)
                {
                    pause.npcPerformanceButton.onClick.Invoke();
                    Check(GameSettings.NpcCars == NpcCarMode.PERFORMANCE && pause.npcCarsValueText.text == "PERFORMANCE" &&
                          PlayerPrefs.GetInt(GameSettings.KEY_NPC_CARS, -1) == (int)NpcCarMode.PERFORMANCE,
                        "NPC CARS PERFORMANCE button sets mode + label=" + pause.npcCarsValueText.text);
                    pause.npcBusyButton.onClick.Invoke();
                    Check(GameSettings.NpcCars == NpcCarMode.BUSY && pause.npcCarsValueText.text == "BUSY" &&
                          GameSettings.NpcCarCount(GameSettings.NpcCars) == GameSettings.NPC_CARS_BUSY,
                        "NPC CARS BUSY button sets mode + label=" + pause.npcCarsValueText.text);
                    pause.npcOffButton.onClick.Invoke();
                    Check(GameSettings.NpcCars == NpcCarMode.OFF && pause.npcCarsValueText.text == "OFF" &&
                          GameSettings.NpcCarCount(GameSettings.NpcCars) == 0,
                        "NPC CARS OFF button sets mode + label=" + pause.npcCarsValueText.text);
                    pause.npcNormalButton.onClick.Invoke();
                    Check(GameSettings.NpcCars == NpcCarMode.NORMAL && pause.npcCarsValueText.text == "NORMAL" &&
                          GameSettings.NpcCarCount(GameSettings.NpcCars) == GameSettings.NPC_CARS_NORMAL,
                        "NPC CARS NORMAL button sets mode + label=" + pause.npcCarsValueText.text);
                    pause.npcCollisionsButton.onClick.Invoke();
                    Check(!GameSettings.NpcCarCollisions && pause.npcCollisionsLabel.text == "NPC COLLISIONS: OFF" &&
                          PlayerPrefs.GetInt(GameSettings.KEY_NPC_COLLISIONS, -1) == 0,
                        "NPC COLLISIONS button toggles off + label=" + pause.npcCollisionsLabel.text);
                    pause.npcCollisionsButton.onClick.Invoke();
                    Check(GameSettings.NpcCarCollisions && pause.npcCollisionsLabel.text == "NPC COLLISIONS: ON",
                        "NPC COLLISIONS button toggles back on + label=" + pause.npcCollisionsLabel.text);
                }
                string footerOldPf = PlayerPrefs.GetString(CassNetwork.PlayFabIdPrefKey, "");
                string footerOldCustom = PlayerPrefs.GetString(CassNetwork.CustomIdPrefKey, "");
                net.ApplyLoginResult(new LoginResult { PlayFabId = "PF_FOOTER_TEST", NewlyCreated = false });
                MethodInfo raiseStateMi = typeof(CassNetwork).GetMethod("RaiseState", BindingFlags.NonPublic | BindingFlags.Instance);
                if (raiseStateMi != null) raiseStateMi.Invoke(net, null);
                Check(accountIdT != null && accountIdT.text == "PLAYFAB ID: PF_FOOTER_TEST",
                    "PlayFab ID footer follows login state text='" + (accountIdT != null ? accountIdT.text : "missing") + "'");
                if (footerOldPf.Length > 0) PlayerPrefs.SetString(CassNetwork.PlayFabIdPrefKey, footerOldPf); else PlayerPrefs.DeleteKey(CassNetwork.PlayFabIdPrefKey);
                if (footerOldCustom.Length > 0) PlayerPrefs.SetString(CassNetwork.CustomIdPrefKey, footerOldCustom); else PlayerPrefs.DeleteKey(CassNetwork.CustomIdPrefKey);
                PlayerPrefs.Save();
                net.ClearLoginState();
                if (raiseStateMi != null) raiseStateMi.Invoke(net, null);
                Check(accountIdT != null && (footerOldPf.Length == 0
                        ? accountIdT.text == "PLAYFAB ID: NOT CONNECTED"
                        : accountIdT.text == "PLAYFAB ID: " + footerOldPf),
                    "PlayFab ID footer restores after logout text='" + (accountIdT != null ? accountIdT.text : "missing") + "'");
            }
            Transform hudHintT = pause.menuRoot != null && pause.menuRoot.transform.parent != null
                ? pause.menuRoot.transform.parent.Find("CONTROLS_HINT") : null;
            Text hudHint = hudHintT != null ? hudHintT.GetComponent<Text>() : null;
            Check(hudHint != null && hudHint.text.Contains("ALT / .") && hudHint.text.Contains("1-4") && hudHint.text.Contains("TRICKS") &&
                  hudHint.text.Contains("SPACE - JUMP") && hudHint.text.Contains("G - LOOK BACK"),
                "HUD controls hint lists ALT/. mouse, SPACE jump, G look back and 1-4 tricks='" + (hudHint != null ? hudHint.text : "missing") + "'");
            Check(pause.heightSlider != null && pause.heightValueText != null, "pause height slider wired");
            Check(pause.masterSlider != null && pause.ambienceSlider != null && pause.scooterSlider != null && pause.sfxSlider != null, "pause volume sliders wired");
            pause.heightSlider.value = 1.80f;
            Check(Mathf.Abs(GameSettings.PlayerHeight - 1.80f) < 0.01f && pause.heightValueText.text.Contains("1.80"), "height slider updates setting + label=" + pause.heightValueText.text);
            pause.masterSlider.value = 55f;
            Check(Mathf.Abs(GameSettings.MasterVolume - 0.55f) < 0.01f && pause.masterValueText.text == "55%", "master slider updates setting + label=" + pause.masterValueText.text);
            pause.ambienceSlider.value = 25f;
            Check(Mathf.Abs(GameSettings.AmbienceVolume - 0.25f) < 0.01f && pause.ambienceValueText.text == "25%", "ambience slider updates setting + label=" + pause.ambienceValueText.text);
            pause.scooterSlider.value = 90f;
            Check(Mathf.Abs(GameSettings.ScooterVolume - 0.90f) < 0.01f && pause.scooterValueText.text == "90%", "scooter slider updates setting + label=" + pause.scooterValueText.text);
            pause.sfxSlider.value = 40f;
            Check(Mathf.Abs(GameSettings.SfxVolume - 0.40f) < 0.01f && pause.sfxValueText.text == "40%", "sfx slider updates setting + label=" + pause.sfxValueText.text);
            GameSettings.PlayerHeight = 1.45f; GameSettings.MasterVolume = 0.80f; GameSettings.AmbienceVolume = 0.60f; GameSettings.ScooterVolume = 0.70f; GameSettings.SfxVolume = 0.80f;
            pause.RefreshAll();
            Check(pause.heightValueText.text == "1.45 M" && pause.masterValueText.text == "80%", "RefreshAll syncs labels=" + pause.heightValueText.text + " " + pause.masterValueText.text);

            // ---- first-person FOV slider 60 - 120 deg ----
            Check(pause.fieldOfViewSlider != null && pause.fieldOfViewValueText != null &&
                  Mathf.Approximately(pause.fieldOfViewSlider.minValue, 60f) && Mathf.Approximately(pause.fieldOfViewSlider.maxValue, 120f) &&
                  pause.fieldOfViewSlider.wholeNumbers,
                "pause FOV slider wired range=" + (pause.fieldOfViewSlider != null ? pause.fieldOfViewSlider.minValue + "-" + pause.fieldOfViewSlider.maxValue : "missing"));
            pause.fieldOfViewSlider.value = 110f;
            Step(1, new KeyboardState());
            Check(Mathf.Approximately(GameSettings.FieldOfView, 110f) && pause.fieldOfViewValueText.text == "110" &&
                  Mathf.Abs(PlayerPrefs.GetFloat(GameSettings.KEY_FOV, -1f) - 110f) < 0.01f &&
                  Mathf.Abs(viewCam.fieldOfView - 110f) < 0.05f,
                "FOV slider 110 updates setting + label + first-person camera fov=" + viewCam.fieldOfView.ToString("0.0"));
            pause.fieldOfViewSlider.value = 150f;
            Check(Mathf.Approximately(GameSettings.FieldOfView, 120f) && pause.fieldOfViewValueText.text == "120", "FOV slider clamps at 120");
            pause.fieldOfViewSlider.value = 10f;
            Check(Mathf.Approximately(GameSettings.FieldOfView, 60f) && pause.fieldOfViewValueText.text == "60", "FOV slider clamps at 60");
            pause.fieldOfViewSlider.value = 110f;
            Step(1, new KeyboardState());
            Step(1, new KeyboardState(Key.V));
            Step(30, new KeyboardState());
            Check(pc.ThirdPerson && pc.ThirdPersonBlend > 0.9f && Mathf.Abs(viewCam.fieldOfView - 110f) < 0.05f,
                "third person follows the FOV slider fov=" + viewCam.fieldOfView.ToString("0.0"));
            Step(1, new KeyboardState(Key.V));
            Step(30, new KeyboardState());
            Check(!pc.ThirdPerson && pc.ThirdPersonBlend <= 0f && Mathf.Abs(viewCam.fieldOfView - 110f) < 0.05f,
                "back in first person keeps slider fov=" + viewCam.fieldOfView.ToString("0.0"));
            pause.fieldOfViewSlider.value = 72f;
            Step(1, new KeyboardState());
            Check(Mathf.Abs(viewCam.fieldOfView - 72f) < 0.05f, "FOV slider 72 restores stock camera fov=" + viewCam.fieldOfView.ToString("0.0"));

            // ---- stretched-res slider 0 - 100 ----
            Check(pause.stretchSlider != null && pause.stretchValueText != null &&
                  Mathf.Approximately(pause.stretchSlider.minValue, 0f) && Mathf.Approximately(pause.stretchSlider.maxValue, 100f) &&
                  pause.stretchSlider.wholeNumbers,
                "pause stretch res slider wired range=" + (pause.stretchSlider != null ? pause.stretchSlider.minValue + "-" + pause.stretchSlider.maxValue : "missing"));
            Check(Mathf.Approximately(GameSettings.AspectForStretch(16f / 9f, 0f), 16f / 9f) &&
                  Mathf.Abs(GameSettings.AspectForStretch(16f / 9f, 100f) - 4f / 3f) < 0.001f &&
                  Mathf.Abs(GameSettings.AspectForStretch(16f / 9f, 50f) - (16f / 9f + 4f / 3f) * 0.5f) < 0.001f &&
                  Mathf.Abs(GameSettings.AspectForStretch(5f / 4f, 100f) - 5f / 4f) < 0.001f,
                "stretch math: native at 0, 4:3 at 100 on 16:9, never widens 5:4");
            float nativeAspectNow = Screen.width / (float)Mathf.Max(1, Screen.height);
            float expectedAspectFull = GameSettings.AspectForStretch(nativeAspectNow, 100f);
            pause.stretchSlider.value = 100f;
            Step(1, new KeyboardState());
            Check(Mathf.Approximately(GameSettings.StretchRes, 100f) && pause.stretchValueText.text == "100%" &&
                  Mathf.Abs(PlayerPrefs.GetFloat(GameSettings.KEY_STRETCH, -1f) - 100f) < 0.01f &&
                  Mathf.Abs(viewCam.aspect - expectedAspectFull) < 0.02f,
                "stretch slider 100 sets camera aspect=" + viewCam.aspect.ToString("0.000") + " native=" + nativeAspectNow.ToString("0.000") + " expected=" + expectedAspectFull.ToString("0.000"));
            pause.stretchSlider.value = 50f;
            Step(1, new KeyboardState());
            float expectedAspectHalf = GameSettings.AspectForStretch(nativeAspectNow, 50f);
            Check(Mathf.Approximately(GameSettings.StretchRes, 50f) && pause.stretchValueText.text == "50%" &&
                  Mathf.Abs(viewCam.aspect - expectedAspectHalf) < 0.02f,
                "stretch slider 50 sets camera aspect=" + viewCam.aspect.ToString("0.000") + " expected=" + expectedAspectHalf.ToString("0.000"));
            pause.stretchSlider.value = 0f;
            Step(1, new KeyboardState());
            Check(Mathf.Approximately(GameSettings.StretchRes, 0f) && pause.stretchValueText.text == "OFF" &&
                  Mathf.Abs(viewCam.aspect - nativeAspectNow) < 0.02f,
                "stretch slider 0 restores native camera aspect=" + viewCam.aspect.ToString("0.000") + " native=" + nativeAspectNow.ToString("0.000"));

            // ---- pause sidebar: CREDITS + hidable UPDATE LOG beside the main panel ----
            Transform sidebarT = pause.menuRoot != null ? pause.menuRoot.transform.Find("PAUSE_SIDEBAR") : null;
            RectTransform sidebarRt = sidebarT as RectTransform;
            RectTransform pausePanelCheck = pause.menuRoot != null ? pause.menuRoot.transform.Find("PANEL") as RectTransform : null;
            Text creditsT = sidebarT != null && sidebarT.Find("CREDITS_TEXT") != null ? sidebarT.Find("CREDITS_TEXT").GetComponent<Text>() : null;
            Text updatesT = sidebarT != null && sidebarT.Find("UPDATE_LOG_BODY/UPDATES_TEXT") != null ? sidebarT.Find("UPDATE_LOG_BODY/UPDATES_TEXT").GetComponent<Text>() : null;
            Text comingT = sidebarT != null && sidebarT.Find("UPDATE_LOG_BODY/COMING_SOON_TEXT") != null ? sidebarT.Find("UPDATE_LOG_BODY/COMING_SOON_TEXT").GetComponent<Text>() : null;
            Button updateToggleBtn = sidebarT != null && sidebarT.Find("BTN_UPDATE_TOGGLE") != null ? sidebarT.Find("BTN_UPDATE_TOGGLE").GetComponent<Button>() : null;
            Check(sidebarT != null && pause.sidebarRoot == sidebarT.gameObject && pause.creditsText == creditsT &&
                  pause.updateLogBody != null && pause.updateLogToggleButton == updateToggleBtn &&
                  pause.updateLogToggleLabel != null && pause.updateLogText == updatesT && pause.comingSoonText == comingT,
                "pause sidebar has CREDITS + UPDATE LOG widgets wired to PauseMenu");
            Check(creditsT != null && creditsT.text == "CASS - DEVELOPER AND OWNER",
                "credits text exact='" + (creditsT != null ? creditsT.text : "missing") + "'");
            Check(updatesT != null && comingT != null &&
                  updatesT.text.Contains("SURRON'S") && updatesT.text.Contains("PITBIKES") && updatesT.text.Contains("MORE E-SCOOTERS") &&
                  comingT.text.Contains("SURRON'S") && comingT.text.Contains("PITBIKES") && comingT.text.Contains("MORE E-SCOOTERS"),
                "update log lists updates + Coming Soon with SURRON'S / PITBIKES / MORE E-SCOOTERS");
            Check(sidebarRt != null && pausePanelCheck != null &&
                  Mathf.Approximately(sidebarRt.sizeDelta.x, 252f) && Mathf.Approximately(sidebarRt.sizeDelta.y, 880f) &&
                  Mathf.Approximately(pausePanelCheck.sizeDelta.x, 1360f) && Mathf.Approximately(pausePanelCheck.sizeDelta.y, 980f) &&
                  1920f + sidebarRt.anchoredPosition.x - sidebarRt.sizeDelta.x >= 1920f * 0.5f + pausePanelCheck.sizeDelta.x * 0.5f,
                "pause sidebar sits beside the main panel (no overlap) sidebarLeft=" +
                (sidebarRt != null ? (1920f + sidebarRt.anchoredPosition.x - sidebarRt.sizeDelta.x).ToString("0") : "?") +
                " panelRight=" + (1920f * 0.5f + (pausePanelCheck != null ? pausePanelCheck.sizeDelta.x * 0.5f : 0f)).ToString("0"));
            Check(GameSettings.UpdateLogVisible && pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "HIDE" &&
                  pause.creditsText.gameObject.activeSelf,
                "update log visible by default with HIDE toggle and credits shown");
            updateToggleBtn.onClick.Invoke();
            Check(!GameSettings.UpdateLogVisible && !pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "SHOW" &&
                  PlayerPrefs.GetInt(GameSettings.KEY_UPDATE_LOG, -1) == 0 && pause.creditsText.gameObject.activeSelf,
                "update log HIDE toggle hides only the log body + persists hidden state + keeps credits");
            updateToggleBtn.onClick.Invoke();
            Check(GameSettings.UpdateLogVisible && pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "HIDE" &&
                  PlayerPrefs.GetInt(GameSettings.KEY_UPDATE_LOG, -1) == 1,
                "update log SHOW toggle restores the log body + label + pref");
            updateToggleBtn.onClick.Invoke();
            GameSettings.ReloadFromStorage();
            Check(!GameSettings.UpdateLogVisible && !pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "SHOW" &&
                  PlayerPrefs.GetInt(GameSettings.KEY_UPDATE_LOG, -1) == 0,
                "hidden update log state survives reload from PlayerPrefs");
            GameSettings.UpdateLogVisible = true;
            Check(pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "HIDE", "update log restored visible for the run");

            // ---- HIDE GUI button + CUSTOMISE GUI panel (visibility / size / position, persisted) ----
            Transform guiHudRoot = pause.menuRoot.transform.parent;
            Transform socialBarT = guiHudRoot != null ? guiHudRoot.Find("SOCIAL_BAR") : null;
            Transform chatBtnT = socialBarT != null ? socialBarT.Find("BTN_CHAT") : null;
            Transform statsT = guiHudRoot != null ? guiHudRoot.Find("STATS_PANEL") : null;
            Transform speedoT = guiHudRoot != null ? guiHudRoot.Find("SPEEDOMETER") : null;
            Transform miniT = guiHudRoot != null ? guiHudRoot.Find("MINIMAP") : null;
            Button hudHideBtn = socialBarT != null && socialBarT.Find("BTN_HIDE_GUI") != null ? socialBarT.Find("BTN_HIDE_GUI").GetComponent<Button>() : null;
            Text hudHideLabel = hudHideBtn != null ? hudHideBtn.GetComponentInChildren<Text>(true) : null;
            Button guiCustomBtn = settingsBodyT != null && settingsBodyT.Find("BTN_GUI_CUSTOMISE") != null ? settingsBodyT.Find("BTN_GUI_CUSTOMISE").GetComponent<Button>() : null;
            Button guiHideBtn = settingsBodyT != null && settingsBodyT.Find("BTN_GUI_HIDE") != null ? settingsBodyT.Find("BTN_GUI_HIDE").GetComponent<Button>() : null;
            Check(hudCustom != null && hudCustom.panel != null && !hudCustom.panel.activeSelf &&
                  hudCustom.items.Count == 12 && hudCustom.rows.Count == 12,
                "HudCustomiser on HUD_CANVAS with hidden 12-row CUSTOMISE GUI panel");
            bool hasCosRow = false, hasQuestRow = false;
            if (hudCustom != null)
            {
                for (int i = 0; i < hudCustom.rows.Count; i++)
                {
                    if (hudCustom.rows[i].id == HudCustomiser.IdCosmetics) hasCosRow = true;
                    if (hudCustom.rows[i].id == HudCustomiser.IdQuests) hasQuestRow = true;
                }
            }
            Check(hasCosRow && hasQuestRow && HudCustomiser.AllIds.Length == 12 &&
                  System.Array.IndexOf(HudCustomiser.AllIds, HudCustomiser.IdCosmetics) >= 0 &&
                  System.Array.IndexOf(HudCustomiser.AllIds, HudCustomiser.IdQuests) >= 0 &&
                  System.Array.IndexOf(HudCustomiser.AllIds, HudCustomiser.IdMinimap) >= 0,
                "HUD customise list carries the 12 ids including cosmetics + quests");
            Check(hudHideBtn != null && hudHideBtn == hudCustom.hudHideButton && hudHideLabel != null && hudHideLabel.text == "HIDE GUI" &&
                  socialBarT != null && ((RectTransform)socialBarT).sizeDelta.x >= 906f,
                "HUD top-right has HIDE GUI button beside ROOM/CHAT/VOICE/CUSTOMISE barW=" +
                (socialBarT != null ? ((RectTransform)socialBarT).sizeDelta.x.ToString("0") : "?"));
            Check(guiCustomBtn != null && guiHideBtn != null && pause.guiCustomiseButton == guiCustomBtn &&
                  pause.guiHideButton == guiHideBtn && pause.guiHideButtonLabel != null && pause.guiHideButtonLabel.text == "HIDE GUI",
                "pause SETTINGS has CUSTOMISE GUI + HIDE GUI buttons wired to PauseMenu");
            if (hudCustom != null && hudCustom.panel != null && hudCustom.items.Count == 12 && hudCustom.rows.Count == 12 &&
                guiCustomBtn != null && guiHideBtn != null && hudHideBtn != null && chatBtnT != null && statsT != null && speedoT != null && miniT != null)
            {
                HudCustomiser.HudRow chatRow = null, statsRow = null, speedRow = null;
                foreach (HudCustomiser.HudRow r in hudCustom.rows)
                {
                    if (r.id == HudCustomiser.IdChat) chatRow = r;
                    else if (r.id == HudCustomiser.IdStats) statsRow = r;
                    else if (r.id == HudCustomiser.IdSpeedo) speedRow = r;
                }
                RectTransform chatRt = (RectTransform)chatBtnT;
                RectTransform statsRt = (RectTransform)statsT;
                RectTransform speedoRt = (RectTransform)speedoT;
                Vector2 statsBase = statsRt.anchoredPosition;
                Check(chatRow != null && statsRow != null && speedRow != null &&
                      chatRow.visibleLabel.text == "HIDE" && speedRow.sizeValueText.text == "100%" &&
                      statsRow.xValueText.text == "+0" && statsRow.yValueText.text == "+0",
                    "GUI customise rows start visible at 100% with +0/+0 offsets");

                pause.SetPaused(true);
                guiCustomBtn.onClick.Invoke();
                Check(hudCustom.PanelOpen && hudCustom.panel.activeSelf && HudCustomiser.AnyModalOpen && CassNetworkUI.AnyModalOpen,
                    "CUSTOMISE GUI button opens its panel over the pause menu");

                chatRow.visibleButton.onClick.Invoke();
                Check(!chatBtnT.gameObject.activeSelf && chatRow.visibleLabel.text == "SHOW" &&
                      PlayerPrefs.GetInt(HudCustomiser.VisibleKey(HudCustomiser.IdChat), -1) == 0,
                    "GUI customise HIDE hides that button and persists its pref");
                chatRow.visibleButton.onClick.Invoke();
                Check(chatBtnT.gameObject.activeSelf && chatRow.visibleLabel.text == "HIDE" &&
                      PlayerPrefs.GetInt(HudCustomiser.VisibleKey(HudCustomiser.IdChat), -1) == 1,
                    "GUI customise SHOW restores the button and pref");

                speedRow.sizeMinusButton.onClick.Invoke();
                Check(Mathf.Abs(speedoRt.localScale.x - 0.9f) < 0.01f && speedRow.sizeValueText.text == "90%" &&
                      Mathf.Abs(PlayerPrefs.GetFloat(HudCustomiser.ScaleKey(HudCustomiser.IdSpeedo), -1f) - 0.9f) < 0.01f,
                    "GUI customise size - shrinks SPEEDOMETER to 90% and persists");
                for (int i = 0; i < 12; i++) speedRow.sizeMinusButton.onClick.Invoke();
                Check(Mathf.Abs(speedoRt.localScale.x - HudCustomiser.MIN_SCALE) < 0.01f && speedRow.sizeValueText.text == "50%",
                    "GUI customise size clamps at 50%");
                for (int i = 0; i < 20; i++) speedRow.sizePlusButton.onClick.Invoke();
                Check(Mathf.Abs(speedoRt.localScale.x - HudCustomiser.MAX_SCALE) < 0.01f && speedRow.sizeValueText.text == "150%",
                    "GUI customise size clamps at 150%");

                statsRow.xPlusButton.onClick.Invoke();
                statsRow.xPlusButton.onClick.Invoke();
                statsRow.yMinusButton.onClick.Invoke();
                Check(Mathf.Abs(statsRt.anchoredPosition.x - (statsBase.x + 40f)) < 0.01f &&
                      Mathf.Abs(statsRt.anchoredPosition.y - (statsBase.y - 20f)) < 0.01f &&
                      statsRow.xValueText.text == "+40" && statsRow.yValueText.text == "-20" &&
                      Mathf.Abs(PlayerPrefs.GetFloat(HudCustomiser.XKey(HudCustomiser.IdStats), -1f) - 40f) < 0.01f &&
                      Mathf.Abs(PlayerPrefs.GetFloat(HudCustomiser.YKey(HudCustomiser.IdStats), 99f) + 20f) < 0.01f,
                    "GUI customise MOVE nudge sets STATS_PANEL +40/-20 and persists");

                hudHideBtn.onClick.Invoke();
                Check(HudCustomiser.HudHidden && PlayerPrefs.GetInt(HudCustomiser.PrefHudHidden, -1) == 1 &&
                      !statsT.gameObject.activeSelf && !speedoT.gameObject.activeSelf && !chatBtnT.gameObject.activeSelf &&
                      !miniT.gameObject.activeSelf && pause.guiHideButtonLabel.text == "SHOW GUI" &&
                      hudCustom.panelHideAllLabel.text == "SHOW ALL GUI",
                    "HIDE GUI button hides every HUD widget and flips pause + panel labels to SHOW GUI");

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F1));
                InputSystem.Update();
                Invoke(hudCustomUpdate, hudCustom);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.Update();
                Invoke(hudCustomUpdate, hudCustom);
                Check(!HudCustomiser.HudHidden && statsT.gameObject.activeSelf && speedoT.gameObject.activeSelf &&
                      chatBtnT.gameObject.activeSelf && PlayerPrefs.GetInt(HudCustomiser.PrefHudHidden, -1) == 0 &&
                      pause.guiHideButtonLabel.text == "HIDE GUI",
                    "F1 toggles the HUD back on and restores labels");

                PlayerPrefs.SetInt(HudCustomiser.VisibleKey(HudCustomiser.IdChat), 0);
                PlayerPrefs.SetFloat(HudCustomiser.ScaleKey(HudCustomiser.IdSpeedo), 0.7f);
                PlayerPrefs.SetFloat(HudCustomiser.XKey(HudCustomiser.IdStats), 60f);
                PlayerPrefs.SetFloat(HudCustomiser.YKey(HudCustomiser.IdStats), -40f);
                PlayerPrefs.SetInt(HudCustomiser.PrefHudHidden, 1);
                PlayerPrefs.Save();
                HudCustomiser.ReloadFromStorage();
                Check(HudCustomiser.HudHidden && !chatBtnT.gameObject.activeSelf && !speedoT.gameObject.activeSelf &&
                      !statsT.gameObject.activeSelf && chatRow.visibleLabel.text == "SHOW" &&
                      speedRow.sizeValueText.text == "70%" && statsRow.xValueText.text == "+60" && statsRow.yValueText.text == "-40",
                    "HudCustomiser.ReloadFromStorage restores hidden state + visibility/size/position from PlayerPrefs");

                guiHideBtn.onClick.Invoke();
                Check(!HudCustomiser.HudHidden && !chatBtnT.gameObject.activeSelf && speedoT.gameObject.activeSelf && statsT.gameObject.activeSelf &&
                      Mathf.Abs(speedoRt.localScale.x - 0.7f) < 0.01f &&
                      Mathf.Abs(statsRt.anchoredPosition.x - (statsBase.x + 60f)) < 0.01f &&
                      Mathf.Abs(statsRt.anchoredPosition.y - (statsBase.y - 40f)) < 0.01f &&
                      chatRow.visibleLabel.text == "SHOW" && pause.guiHideButtonLabel.text == "HIDE GUI",
                    "pause SHOW GUI restores visible widgets at saved size/position while hidden item stays hidden");

                hudCustom.panelResetAllButton.onClick.Invoke();
                Check(!HudCustomiser.HudHidden && chatBtnT.gameObject.activeSelf && statsT.gameObject.activeSelf && speedoT.gameObject.activeSelf &&
                      Mathf.Abs(speedoRt.localScale.x - 1f) < 0.01f &&
                      Mathf.Abs(statsRt.anchoredPosition.x - statsBase.x) < 0.01f &&
                      Mathf.Abs(statsRt.anchoredPosition.y - statsBase.y) < 0.01f &&
                      chatRow.visibleLabel.text == "HIDE" && speedRow.sizeValueText.text == "100%" &&
                      statsRow.xValueText.text == "+0" && statsRow.yValueText.text == "+0" &&
                      PlayerPrefs.GetInt(HudCustomiser.PrefHudHidden, -1) == 0 &&
                      PlayerPrefs.GetInt(HudCustomiser.VisibleKey(HudCustomiser.IdChat), -1) == 1 &&
                      Mathf.Abs(PlayerPrefs.GetFloat(HudCustomiser.ScaleKey(HudCustomiser.IdSpeedo), -1f) - 1f) < 0.01f,
                    "RESET ALL restores every HUD widget to default visible 100% at original position");

                hudCustom.panelResetAllButton.onClick.Invoke(); // reset twice is harmless and persisted
                hudCustom.panelCloseButton.onClick.Invoke();
                Check(!hudCustom.PanelOpen && !HudCustomiser.AnyModalOpen && !CassNetworkUI.AnyModalOpen,
                    "GUI customise close button closes the panel");
                pause.SetPaused(false);
                Check(Time.timeScale == 1f && !pause.menuRoot.activeSelf, "resume after GUI customise tests closes pause menu");
            }

            // ---- settings save / restore: non-default values survive a storage reload ----
            GameSettings.Theme = TimeTheme.NIGHT;
            GameSettings.MaxSpeedKmh = 120f;
            GameSettings.AccelerationSetting = 55f;
            GameSettings.BrakingSetting = 30f;
            GameSettings.PoliceMode = PoliceMode.HARD;
            GameSettings.PlayerHeight = 1.70f;
            GameSettings.FieldOfView = 105f;
            GameSettings.StretchRes = 60f;
            GameSettings.MasterVolume = 0.65f;
            GameSettings.AmbienceVolume = 0.45f;
            GameSettings.ScooterVolume = 0.55f;
            GameSettings.SfxVolume = 0.75f;
            GameSettings.UpdateLogVisible = false;
            GameSettings.NpcCars = NpcCarMode.BUSY;
            GameSettings.NpcCarCollisions = false;
            PlayerPrefs.Save();
            Check(PlayerPrefs.GetInt(GameSettings.KEY_THEME, -1) == (int)TimeTheme.NIGHT &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_SPEED, -1f), 120f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_ACCEL, -1f), 55f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_BRAKE, -1f), 30f) &&
                  PlayerPrefs.GetInt(GameSettings.KEY_POLICE, -1) == (int)PoliceMode.HARD &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_HEIGHT, -1f), 1.70f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_FOV, -1f), 105f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_STRETCH, -1f), 60f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_MASTER, -1f), 0.65f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_AMBIENCE, -1f), 0.45f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_SCOOTER, -1f), 0.55f) &&
                  Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_SFX, -1f), 0.75f) &&
                  PlayerPrefs.GetInt(GameSettings.KEY_UPDATE_LOG, -1) == 0 &&
                  PlayerPrefs.GetInt(GameSettings.KEY_NPC_CARS, -1) == (int)NpcCarMode.BUSY &&
                  PlayerPrefs.GetInt(GameSettings.KEY_NPC_COLLISIONS, -1) == 0,
                "every player setting persists to PlayerPrefs");
            System.Action<string, object> clobberStatic = (fieldName, val) =>
                typeof(GameSettings).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, val);
            clobberStatic("s_Theme", TimeTheme.DAY);
            clobberStatic("s_MaxSpeed", 70f);
            clobberStatic("s_Acceleration", 40f);
            clobberStatic("s_Braking", 40f);
            clobberStatic("s_PoliceMode", PoliceMode.OFF);
            clobberStatic("s_PlayerHeight", 1.45f);
            clobberStatic("s_FieldOfView", 72f);
            clobberStatic("s_StretchRes", 0f);
            clobberStatic("s_MasterVolume", 0.80f);
            clobberStatic("s_AmbienceVolume", 0.60f);
            clobberStatic("s_ScooterVolume", 0.70f);
            clobberStatic("s_SfxVolume", 0.80f);
            clobberStatic("s_UpdateLogVisible", true);
            clobberStatic("s_NpcCarMode", NpcCarMode.OFF);
            clobberStatic("s_NpcCarCollisions", true);
            GameSettings.ReloadFromStorage();
            pause.RefreshAll();
            Check(GameSettings.Theme == TimeTheme.NIGHT && Mathf.Approximately(GameSettings.MaxSpeedKmh, 120f) &&
                  Mathf.Approximately(GameSettings.AccelerationSetting, 55f) && Mathf.Approximately(GameSettings.BrakingSetting, 30f) &&
                  GameSettings.PoliceMode == PoliceMode.HARD && Mathf.Approximately(GameSettings.PlayerHeight, 1.70f) &&
                  Mathf.Approximately(GameSettings.FieldOfView, 105f) && Mathf.Approximately(GameSettings.StretchRes, 60f) &&
                  Mathf.Approximately(GameSettings.MasterVolume, 0.65f) && Mathf.Approximately(GameSettings.AmbienceVolume, 0.45f) &&
                  Mathf.Approximately(GameSettings.ScooterVolume, 0.55f) && Mathf.Approximately(GameSettings.SfxVolume, 0.75f) &&
                  !GameSettings.UpdateLogVisible && GameSettings.NpcCars == NpcCarMode.BUSY && !GameSettings.NpcCarCollisions,
                "ReloadFromStorage restores every saved player setting");
            Check(pause.policeModeText.text == "HARD" && pause.heightValueText.text == "1.70 M" &&
                  pause.fieldOfViewValueText.text == "105" && pause.stretchValueText.text == "60%" &&
                  pause.masterValueText.text == "65%" && pause.ambienceValueText.text == "45%" &&
                  pause.scooterValueText.text == "55%" && pause.sfxValueText.text == "75%" &&
                  pause.npcCarsValueText != null && pause.npcCarsValueText.text == "BUSY" &&
                  pause.npcCollisionsLabel != null && pause.npcCollisionsLabel.text == "NPC COLLISIONS: OFF" &&
                  !pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "SHOW" &&
                  Mathf.Approximately(pause.speedSlider.value, 120f) && Mathf.Approximately(pause.accelSlider.value, 55f) &&
                  Mathf.Approximately(pause.brakeSlider.value, 30f) && Mathf.Approximately(pause.heightSlider.value, 1.70f) &&
                  Mathf.Approximately(pause.fieldOfViewSlider.value, 105f) && Mathf.Approximately(pause.stretchSlider.value, 60f) &&
                  Mathf.Approximately(pause.masterSlider.value, 65f),
                "pause UI labels + sliders reflect settings restored from storage");
            // Restore the deterministic baseline for the rest of the run.
            GameSettings.Theme = TimeTheme.DAY;
            GameSettings.MaxSpeedKmh = GameSettings.DEFAULT_SPEED_KMH;
            GameSettings.AccelerationSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.BrakingSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.PoliceMode = PoliceMode.OFF;
            GameSettings.PlayerHeight = GameSettings.DEFAULT_HEIGHT_M;
            GameSettings.FieldOfView = GameSettings.DEFAULT_FOV;
            GameSettings.StretchRes = GameSettings.DEFAULT_STRETCH;
            GameSettings.MasterVolume = GameSettings.DEFAULT_MASTER_VOLUME;
            GameSettings.AmbienceVolume = GameSettings.DEFAULT_AMBIENCE_VOLUME;
            GameSettings.ScooterVolume = GameSettings.DEFAULT_SCOOTER_VOLUME;
            GameSettings.SfxVolume = GameSettings.DEFAULT_SFX_VOLUME;
            GameSettings.UpdateLogVisible = true;
            GameSettings.NpcCars = GameSettings.DEFAULT_NPC_CARS;
            GameSettings.NpcCarCollisions = true;
            pause.RefreshAll();
            Check(pause.policeModeText.text == "OFF" && pause.updateLogBody.activeSelf && pause.updateLogToggleLabel.text == "HIDE" &&
                  pause.npcCarsValueText.text == "NORMAL" && pause.npcCollisionsLabel.text == "NPC COLLISIONS: ON",
                "settings baseline restored after save/restore test");

            // ---- networking: configured PlayFab + Photon ids kept, offline placeholder path for UI ----
            Check(net != null && netUi != null && netUi.network == net, "NETWORK object + CassNetworkUI wired");
            Check(CassNetwork.PhotonAppIdPlaceholder == "f4123351-594f-4b52-92e4-722a1b789ff0" &&
                  CassNetwork.PlayFabTitleIdPlaceholder == "7900B",
                "network constants carry the configured Photon + PlayFab ids");
            Check(net != null && net.photonAppId == "f4123351-594f-4b52-92e4-722a1b789ff0" && net.playFabTitleId == "7900B",
                "serialized NETWORK component keeps the real ids photon=" + (net != null ? net.photonAppId : "missing") +
                " playfab=" + (net != null ? net.playFabTitleId : "missing"));
            Check(net != null && net.IsPhotonConfigured && net.IsPlayFabConfigured && net.OnlineEnabled,
                "real ids mark Photon + PlayFab configured / online enabled");
            Check(!CassNetwork.AutoConnectEnabled && net != null && net.Status.Contains("OFFLINE"),
                "smoke run auto-connect off keeps status offline=" + (net != null ? net.Status : "missing"));
            // Legacy FILL_... scene values migrate to the configured ids.
            if (net != null)
            {
                net.photonAppId = CassNetwork.LegacyPhotonAppId;
                net.playFabTitleId = CassNetwork.LegacyPlayFabTitleId;
                net.NormalizeIds();
                Check(net.photonAppId == CassNetwork.PhotonAppIdPlaceholder && net.playFabTitleId == CassNetwork.PlayFabTitleIdPlaceholder &&
                      net.IsPhotonConfigured && net.IsPlayFabConfigured,
                    "legacy placeholder ids migrate to configured Photon + PlayFab ids");
                // Deliberately force the offline path for the deterministic social UI checks below.
                net.photonAppId = CassNetwork.LegacyPhotonAppId;
                net.playFabTitleId = CassNetwork.LegacyPlayFabTitleId;
                Check(!net.IsPhotonConfigured && !net.IsPlayFabConfigured && !net.OnlineEnabled,
                    "legacy placeholder ids keep networking offline for UI checks");
                Check(net.Status.Contains("OFFLINE"), "offline status shown=" + net.Status);
            }

            // ---- PlayFab progress sync: stable account id, cloud load/merge/save hooks ----
            eco.ResetProgress();
            int appliedCount0 = eco.CloudAppliedCount;
            Check(eco.network == net, "CashLevelSystem wired to CassNetwork for cloud sync");
            Check(!net.IsPlayFabLoggedIn && !net.SaveProgress(eco.Cash, eco.Level, eco.Xp), "cloud save is a no-op while offline / not logged in");
            Check(eco.ApplyCloudProgress(3, 25f, 450), "cloud progress ahead of local is applied");
            Check(eco.Level == 3 && Mathf.Abs(eco.Xp - 25f) < 0.01f && eco.Cash == 450 && eco.CloudSynced && eco.CloudAppliedCount == appliedCount0 + 1,
                "cloud merge applies lvl=3 xp=25 cash=450 -> level=" + eco.Level + " xp=" + eco.Xp.ToString("0.0") + " cash=" + eco.Cash);
            Check(eco.MultiplierCap >= 2f && eco.Heat <= 0.001f, "cloud load resets heat + keeps multiplier cap");
            RunOnce(hudUpdate, hud);
            Check(hud.popupText.text.Contains("CLOUD PROGRESS LOADED"), "HUD popup announces cloud progress='" + hud.popupText.text + "'");
            int appliedBeforeLocalAhead = eco.CloudAppliedCount;
            bool cloudAhead2 = eco.ApplyCloudProgress(1, 0f, 5);
            Check(!cloudAhead2 && eco.Level == 3 && eco.Cash == 450 && eco.CloudAppliedCount == appliedBeforeLocalAhead,
                "local progress ahead of cloud is kept level=" + eco.Level + " cash=" + eco.Cash);
            int appliedBeforeCashAhead = eco.CloudAppliedCount;
            eco.ApplyCloudProgress(3, 25f, 550);
            Check(eco.Cash == 550 && eco.CloudAppliedCount == appliedBeforeCashAhead + 1,
                "cloud cash ahead at the same level/xp replaces local cash=" + eco.Cash);
            // PlayFab GetUserData payload parsing (records the live account returns).
            Dictionary<string, UserDataRecord> cloudData = new Dictionary<string, UserDataRecord>
            {
                { CassNetwork.CloudLevelKey, new UserDataRecord { Value = "7" } },
                { CassNetwork.CloudXpKey, new UserDataRecord { Value = "42.5" } },
                { CassNetwork.CloudCashKey, new UserDataRecord { Value = "1234" } }
            };
            int pLevel, pCash; float pXp;
            Check(CassNetwork.TryParseCloudProgress(cloudData, out pLevel, out pXp, out pCash) && pLevel == 7 && Mathf.Abs(pXp - 42.5f) < 0.001f && pCash == 1234,
                "PlayFab GetUserData payload parses level=" + pLevel + " xp=" + pXp.ToString("0.0") + " cash=" + pCash);
            Check(!CassNetwork.TryParseCloudProgress(new Dictionary<string, UserDataRecord>(), out pLevel, out pXp, out pCash),
                "empty PlayFab data reports no saved progress");
            // End-to-end: PlayFab load callback -> CassNetwork event -> CashLevelSystem merge.
            MethodInfo onCloudDataLoaded = typeof(CassNetwork).GetMethod("OnCloudDataLoaded", BindingFlags.NonPublic | BindingFlags.Instance);
            int loadsBefore = net.CloudLoadSuccesses;
            int appliedBeforeCallback = eco.CloudAppliedCount;
            InvokeArgs(onCloudDataLoaded, net, new GetUserDataResult { Data = cloudData });
            Check(net.CloudLoadSuccesses == loadsBefore + 1 && eco.CloudAppliedCount == appliedBeforeCallback + 1 &&
                  eco.Level == 7 && eco.Cash == 1234 && Mathf.Abs(eco.Xp - 42.5f) < 0.01f,
                "PlayFab progress callback syncs into level=" + eco.Level + " xp=" + eco.Xp.ToString("0.0") + " cash=" + eco.Cash);
            int appliedBeforeEmpty = eco.CloudAppliedCount;
            InvokeArgs(onCloudDataLoaded, net, new GetUserDataResult { Data = new Dictionary<string, UserDataRecord>() });
            Check(eco.CloudAppliedCount == appliedBeforeEmpty && eco.Level == 7 && eco.Cash == 1234 && eco.CloudSynced,
                "new PlayFab account keeps + uploads local save instead of wiping it");
            Check(eco.CloudPushRequested == 0, "offline cloud pushes are never counted as queued");

            // Stable account: first launch creates once, every later login reuses the same custom id + account.
            string oldCustom = PlayerPrefs.GetString(CassNetwork.CustomIdPrefKey, "");
            string oldPf = PlayerPrefs.GetString(CassNetwork.PlayFabIdPrefKey, "");
            net.ClearLoginState();
            PlayerPrefs.DeleteKey(CassNetwork.CustomIdPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.PlayFabIdPrefKey);
            string freshCustom = net.CustomId;
            Check(net.IsDeviceLockedId && !string.IsNullOrEmpty(freshCustom) && freshCustom.StartsWith("CASS-") &&
                  freshCustom.Length == 21 && freshCustom == PlayerPrefs.GetString(CassNetwork.CustomIdPrefKey, ""),
                "custom id is device-locked (CASS- + 16 hex) and persisted id=" + freshCustom + " deviceLocked=" + net.IsDeviceLockedId);
            PlayerPrefs.DeleteKey(CassNetwork.CustomIdPrefKey);
            Check(net.CustomId == freshCustom && PlayerPrefs.GetString(CassNetwork.CustomIdPrefKey, "") == freshCustom,
                "wiping the stored custom id still derives the SAME PlayFab identity for this PC");
            PlayerPrefs.SetString(CassNetwork.CustomIdPrefKey, "CASS-0123456789abcdef");
            Check(net.CustomId == freshCustom &&
                  PlayerPrefs.GetString(CassNetwork.LegacyCustomIdPrefKey, "") == "CASS-0123456789abcdef",
                "old random custom id is migrated to the device-locked id + archived in the legacy key");
            Check(net.BuildLoginRequest().CustomId == freshCustom && net.CustomId == freshCustom,
                "login request always uses the device-locked id");
            LoginWithCustomIDRequest firstReq = net.BuildLoginRequest();
            Check(firstReq.CustomId == freshCustom && firstReq.CreateAccount == true, "first-ever login creates the account with that custom id");
            net.ApplyLoginResult(new LoginResult { PlayFabId = "PF_TEST_ACCOUNT", NewlyCreated = true });
            Check(net.IsPlayFabLoggedIn && net.LastAccountNewlyCreated && net.PlayFabId == "PF_TEST_ACCOUNT" &&
                  PlayerPrefs.GetString(CassNetwork.PlayFabIdPrefKey, "") == "PF_TEST_ACCOUNT",
                "login stores PlayFabId on the account newlyCreated=" + net.LastAccountNewlyCreated);
            net.ClearLoginState(); // next launch: session cleared, prefs persist
            Check(!net.IsPlayFabLoggedIn && net.CustomId == freshCustom && net.HasLinkedAccount,
                "relaunch clears session but keeps the same custom id + linked account");
            LoginWithCustomIDRequest secondReq = net.BuildLoginRequest();
            Check(secondReq.CustomId == freshCustom && secondReq.CreateAccount == false,
                "returning login reuses the same custom id with CreateAccount=false");
            net.ApplyLoginResult(new LoginResult { PlayFabId = "PF_TEST_ACCOUNT", NewlyCreated = false });
            Check(net.IsPlayFabLoggedIn && !net.LastAccountNewlyCreated && net.CustomId == freshCustom,
                "returning login resolves the same PlayFab account, no new account created");
            net.ClearLoginState();
            PlayFab.PlayFabError creationErr = new PlayFab.PlayFabError
            {
                Error = PlayFab.PlayFabErrorCode.PlayerCreationDisabled,
                ErrorMessage = "Player creations have been disabled for this API."
            };
            string[] creationLines = CassNetwork.BuildLoginFailureLines(creationErr, "7900B");
            Check(creationLines.Length == 2 && creationLines[0].Contains("PLAYFAB LOGIN BLOCKED") &&
                  creationLines[0].Contains("7900B") && creationLines[0].Contains("CLIENT PLAYER CREATION DISABLED") &&
                  creationLines[1].Contains("API FEATURES") && creationLines[1].Contains("ANONYMOUS LOGIN"),
                "PlayerCreationDisabled error explains the Game Manager fix line='" + (creationLines.Length > 0 ? creationLines[0] : "") + "'");
            string[] badTitleLines = CassNetwork.BuildLoginFailureLines(
                new PlayFab.PlayFabError { Error = PlayFab.PlayFabErrorCode.InvalidTitleId, ErrorMessage = "bad title" }, "7900B");
            Check(badTitleLines.Length == 1 && badTitleLines[0].Contains("INVALID TITLE ID") && badTitleLines[0].Contains("7900B"),
                "InvalidTitleId login error names the title id");
            string[] genericLines = CassNetwork.BuildLoginFailureLines(
                new PlayFab.PlayFabError { Error = (PlayFab.PlayFabErrorCode)9999, ErrorMessage = "service down" }, "7900B");
            Check(genericLines.Length == 1 && genericLines[0].Contains("PLAYFAB LOGIN FAILED") && genericLines[0].Contains("service down"),
                "generic login error carries the PlayFab message");
            MethodInfo loginErrorMethod = typeof(CassNetwork).GetMethod("OnPlayFabLoginError", BindingFlags.NonPublic | BindingFlags.Instance);
            if (loginErrorMethod != null) loginErrorMethod.Invoke(net, new object[] { creationErr });
            netUi.Refresh();
            Check(net.LoginBlockedByPlayerCreation && net.CloudStatus == "LOGIN BLOCKED" &&
                  net.LastLoginError.Contains("disabled") &&
                  net.ChatLog.Exists(l => l.Contains("PLAYFAB LOGIN BLOCKED")) &&
                  net.ChatLog.Exists(l => l.Contains("API FEATURES")) &&
                  netUi.roomStatusText.text.Contains("LOGIN BLOCKED") && netUi.roomStatusText.text.Contains("API FEATURES"),
                "login failure surfaces LOGIN BLOCKED + API FEATURES hint in chat and ROOM status");
            net.ClearLoginState();
            Check(!net.LoginBlockedByPlayerCreation && net.CloudStatus == "OFFLINE" && net.LastLoginError == "",
                "ClearLoginState resets login error flags");
            if (oldCustom.Length > 0) PlayerPrefs.SetString(CassNetwork.CustomIdPrefKey, oldCustom); else PlayerPrefs.DeleteKey(CassNetwork.CustomIdPrefKey);
            if (oldPf.Length > 0) PlayerPrefs.SetString(CassNetwork.PlayFabIdPrefKey, oldPf); else PlayerPrefs.DeleteKey(CassNetwork.PlayFabIdPrefKey);
            PlayerPrefs.Save();
            net.ClearLoginState();
            eco.ResetProgress();

            Check(net.voiceClient != null && net.voiceRecorder != null && net.voiceClient.PrimaryRecorder == net.voiceRecorder,
                "PunVoiceClient + primary Recorder wired");
            Check(net.voiceClient.SpeakerPrefab != null && net.voiceClient.SpeakerPrefab.GetComponent<Photon.Voice.Unity.Speaker>() != null,
                "voice SpeakerPrefab template wired");
            Check(CassNetwork.NormalizeRoomName("  cass room! ") == "CASS ROOM", "room name normalizer=" + CassNetwork.NormalizeRoomName("  cass room! "));
            Check(CassNetwork.NormalizeRoomName("   ") == "", "blank room name rejected");
            Check(CassNetwork.NormalizeRoomName("abcdefghijklmnopqrstuvwxyz").Length == CassNetwork.MaxRoomNameLength, "room name capped at " + CassNetwork.MaxRoomNameLength);
            string randomCode = CassNetwork.GenerateRoomCode();
            bool codeOk = randomCode.Length == CassNetwork.RoomCodeLength;
            for (int i = 0; codeOk && i < randomCode.Length; i++) codeOk = CassNetwork.CodeChars.IndexOf(randomCode[i]) >= 0;
            Check(codeOk, "random room code is 4 letters from CodeChars code=" + randomCode);

            Transform hudRoot = GameObject.Find("HUD_CANVAS") != null ? GameObject.Find("HUD_CANVAS").transform : null;
            Check(hudRoot != null && hudRoot.Find("SOCIAL_BAR/BTN_ROOM") != null && hudRoot.Find("SOCIAL_BAR/BTN_CHAT") != null &&
                  hudRoot.Find("SOCIAL_BAR/BTN_VOICE") != null, "ROOM / CHAT / VOICE buttons built on HUD");
            Check(hudRoot != null && hudRoot.Find("ROOM_PANEL") != null && hudRoot.Find("CHAT_PANEL") != null && hudRoot.Find("PAUSE_MENU") != null,
                "ROOM_PANEL + CHAT_PANEL + PAUSE_MENU present");
            Check(netUi.roomButton != null && netUi.chatButton != null && netUi.voiceButton != null && netUi.voiceButtonLabel != null,
                "social button references wired");
            Check(!netUi.roomPanel.activeSelf && !netUi.chatPanel.activeSelf && !CassNetworkUI.AnyModalOpen, "room + chat panels start hidden");
            Check(netUi.voiceButtonLabel.text == "VOICE: ON" && !net.VoiceMuted && net.voiceRecorder.TransmitEnabled, "voice starts unmuted label=" + netUi.voiceButtonLabel.text);
            Check(!CassNetworkUI.BlocksGameplay, "gameplay input free while panels closed");

            // ROOM panel open, focus + type a custom room name
            netUi.OpenRoomPanel();
            Check(netUi.roomPanel.activeSelf && CassNetworkUI.AnyModalOpen && CassNetworkUI.BlocksGameplay, "ROOM panel opens and blocks gameplay input");
            Check(!netUi.leaveRoomButton.interactable, "LEAVE disabled while offline / not in room");
            // Simulate a real mouse click on the field: the scene serializes no
            // persistent onClick calls, so only CassTextField.Awake's runtime
            // listener makes this focus the field (typing fix for built players).
            Button roomFieldBtn = netUi.roomField.GetComponent<Button>();
            Check(roomFieldBtn != null && roomFieldBtn.transition == Selectable.Transition.None, "room field ships a plain click button");
            roomFieldBtn.onClick.Invoke();
            Check(CassTextField.AnyFocused && netUi.roomField.Focused, "clicking the room text field focuses it at runtime");
            TypeInto(netUi.roomField, "neo");
            Check(netUi.roomField.Text == "NEO", "room field uppercases typed name=" + netUi.roomField.Text);
            PressKeyOn(netUi.roomField, Key.Backspace);
            Check(netUi.roomField.Text == "NE", "room field backspace=" + netUi.roomField.Text);
            TypeInto(netUi.roomField, "w");
            Check(netUi.roomField.Text == "NEW", "room field continues typing=" + netUi.roomField.Text);
            PressKeyOn(netUi.roomField, Key.Enter);
            Check(!netUi.roomField.Focused, "enter submits room field and releases focus");
            Check(net.Status.Contains("OFFLINE") && net.ChatLog.Exists(l => l.Contains("ROOM UNAVAILABLE - OFFLINE")),
                "CUSTOM ROOM offline fallback reports status=" + net.Status);
            Check(!net.InRoom, "offline join does not pretend to be in a room");
            Check(netUi.roomCodeText.text.Contains("—") && netUi.roomPlayersText.text == "NOT IN A ROOM", "room code + player list show empty state");

            // RANDOM ROOM button offline
            netUi.JoinRandom();
            Check(net.ChatLog.Exists(l => l.Contains("RANDOM ROOM UNAVAILABLE - OFFLINE")), "RANDOM ROOM offline fallback logged");
            netUi.LeaveRoom();
            Check(!net.InRoom && net.Status.Contains("OFFLINE"), "LEAVE ROOM offline status=" + net.Status);

            // CHAT panel open, type a message, Enter sends
            netUi.OpenChatPanel();
            Check(netUi.chatPanel.activeSelf && !netUi.roomPanel.activeSelf && CassNetworkUI.BlocksGameplay, "CHAT panel opens and closes ROOM panel");
            Button chatFieldBtn = netUi.chatField.GetComponent<Button>();
            Check(chatFieldBtn != null, "chat field ships a click button");
            chatFieldBtn.onClick.Invoke();
            Check(CassTextField.AnyFocused && netUi.chatField.Focused, "clicking the chat text field focuses it at runtime");
            TypeInto(netUi.chatField, "gg wp");
            Check(netUi.chatField.Text == "gg wp", "chat field keeps typed case + space=" + netUi.chatField.Text);
            PressKeyOn(netUi.chatField, Key.Enter);
            Check(net.ChatLog.Exists(l => l == net.LocalPlayerName + ": gg wp"), "chat send appends local line for " + net.LocalPlayerName);
            Check(net.ChatLog.Exists(l => l.Contains("OFFLINE - MESSAGE NOT SENT")), "chat offline notes message was not transmitted");
            Check(netUi.chatField.Text == "", "chat field clears after send");
            Check(netUi.chatLogText.text.Contains("gg wp"), "chat log widget shows sent message");
            Check(netUi.chatField.Focused, "chat field keeps focus after send");

            // VOICE mute toggle flips Recorder.TransmitEnabled + label
            netUi.ToggleVoice();
            Check(net.VoiceMuted && !net.voiceRecorder.TransmitEnabled && netUi.voiceButtonLabel.text == "VOICE: MUTED",
                "VOICE button mutes mic + relabels=" + netUi.voiceButtonLabel.text);
            netUi.ToggleVoice();
            Check(!net.VoiceMuted && net.voiceRecorder.TransmitEnabled && netUi.voiceButtonLabel.text == "VOICE: ON",
                "VOICE button unmutes mic + relabels=" + netUi.voiceButtonLabel.text);

            // ESC closes the modal and gameplay unlocks
            Check(CassNetworkUI.CloseModalOnEscape(), "ESC consumed while CHAT panel open");
            Check(!netUi.chatPanel.activeSelf && !netUi.roomPanel.activeSelf && !CassTextField.AnyFocused && !CassNetworkUI.BlocksGameplay,
                "closing panel clears focus and unlocks gameplay");
            Check(!CassNetworkUI.CloseModalOnEscape(), "ESC passes through to pause menu when no modal open");
            net.NormalizeIds();
            Check(net.photonAppId == "f4123351-594f-4b52-92e4-722a1b789ff0" && net.playFabTitleId == "7900B" &&
                  net.IsPhotonConfigured && net.IsPlayFabConfigured && net.OnlineEnabled,
                "configured Photon + PlayFab ids active again after offline UI checks photon=" + net.photonAppId + " playfab=" + net.playFabTitleId);

            // ---- scooter customise panel: recolour all parts + albedo/metallic finish ----
            Check(custom != null && custom.scooterRoot != null && custom.scooterRoot.GetComponent<ScooterController>() != null,
                "SCOOTER_CUSTOMISE component wired to the Scooter root");
            Check(hudRoot.Find("SOCIAL_BAR/BTN_CUSTOMISE") != null && hudRoot.Find("CUSTOMISE_PANEL") != null,
                "CUSTOMISE button + CUSTOMISE_PANEL built on HUD");
            if (custom != null && custom.scooterRoot != null)
            {
                Check(custom.customiseButton != null && custom.panel != null && custom.closeButton != null &&
                      custom.finishButton != null && custom.finishButtonLabel != null && custom.resetButton != null &&
                      custom.resetButtonLabel != null && custom.selectedPartText != null &&
                      custom.partButtons != null && custom.partButtonLabels != null &&
                      custom.redSlider != null && custom.greenSlider != null && custom.blueSlider != null &&
                      custom.redValueText != null && custom.greenValueText != null && custom.blueValueText != null &&
                      custom.colorPreview != null && custom.colorHexText != null && custom.statusText != null,
                    "customise panel controls + readouts wired");
                Check(!custom.PanelOpen && !ScooterCustomise.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                    "customise panel starts hidden and gameplay free");

                custom.ResetCustomisation();
                MeshRenderer[] scooterRenderers = custom.scooterRoot.GetComponentsInChildren<MeshRenderer>(true);
                Check(scooterRenderers.Length >= 20 && custom.RendererCount == scooterRenderers.Length && custom.MaterialCount >= 3,
                    "customise instances every scooter part renderers=" + custom.RendererCount + " mats=" + custom.MaterialCount);
                Color[] originalColors = new Color[scooterRenderers.Length];
                float[] originalMetallic = new float[scooterRenderers.Length];
                float[] originalSmoothness = new float[scooterRenderers.Length];
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    Material m = scooterRenderers[i].sharedMaterial;
                    originalColors[i] = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.black;
                    originalMetallic[i] = m != null && m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                    originalSmoothness[i] = m != null && m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.5f;
                }
                Material blackAsset = AssetDatabase.LoadAssetAtPath<Material>("Assets/textures/Black.mat");
                Color blackAssetBefore = blackAsset != null && blackAsset.HasProperty("_BaseColor") ? blackAsset.GetColor("_BaseColor") : Color.black;
                Renderer[] playerRenderers = pc.GetComponentsInChildren<Renderer>(true);
                Material playerMat = playerRenderers.Length > 0 ? playerRenderers[0].sharedMaterial : null;
                Color playerColBefore = playerMat != null && playerMat.HasProperty("_BaseColor") ? playerMat.GetColor("_BaseColor") : Color.black;

                custom.customiseButton.onClick.Invoke();
                Check(custom.PanelOpen && custom.panel.activeSelf && ScooterCustomise.AnyModalOpen && CassNetworkUI.BlocksGameplay,
                    "CUSTOMISE button opens panel and blocks gameplay input");
                Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "customise panel releases cursor for the mouse");
                custom.closeButton.onClick.Invoke();
                Check(!custom.PanelOpen && !ScooterCustomise.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                    "CUSTOMISE close button closes panel and unlocks gameplay");
                custom.customiseButton.onClick.Invoke();

                custom.redSlider.value = 64f;
                custom.greenSlider.value = 128f;
                custom.blueSlider.value = 255f;
                Color want = new Color(64f / 255f, 128f / 255f, 1f, 1f);
                Check(custom.Customised && Mathf.Abs(custom.SelectedColor.r - want.r) < 0.002f &&
                      Mathf.Abs(custom.SelectedColor.g - want.g) < 0.002f && Mathf.Abs(custom.SelectedColor.b - want.b) < 0.002f,
                    "RGB sliders pick custom colour=" + ColorUtility.ToHtmlStringRGB(custom.SelectedColor));
                Check(custom.redValueText.text == "64" && custom.greenValueText.text == "128" && custom.blueValueText.text == "255" &&
                      custom.colorHexText.text == "#4080FF", "RGB value labels + hex follow sliders=" + custom.colorHexText.text);
                bool allRecoloured = true;
                int checkedMats = 0;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) { allRecoloured = false; continue; }
                        checkedMats++;
                        Color c = m.GetColor("_BaseColor");
                        if (Mathf.Abs(c.r - want.r) > 0.01f || Mathf.Abs(c.g - want.g) > 0.01f || Mathf.Abs(c.b - want.b) > 0.01f)
                            allRecoloured = false;
                    }
                }
                Check(allRecoloured && checkedMats >= scooterRenderers.Length,
                    "every scooter part recoloured to the chosen colour renderers=" + scooterRenderers.Length + " mats=" + checkedMats);
                Check(custom.colorPreview != null && custom.colorPreview.color.r > 0.2f && custom.colorPreview.color.g > 0.4f && custom.colorPreview.color.b > 0.95f,
                    "colour preview swatch follows chosen colour=" + custom.colorPreview.color);
                Check(blackAsset != null && blackAsset.GetColor("_BaseColor") == blackAssetBefore,
                    "source scooter material asset untouched (runtime clones only)");
                Check(playerMat == null || playerMat.GetColor("_BaseColor") == playerColBefore,
                    "player stickman material untouched by scooter recolour");
                Check(custom.statusText.text.Contains(custom.RendererCount + " PARTS") && custom.statusText.text.Contains("#4080FF"),
                    "customise status reports parts + custom colour='" + custom.statusText.text.Replace("\n", " / ") + "'");

                custom.finishButton.onClick.Invoke();
                bool allMetallic = true;
                bool colourKept = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_Metallic") || !m.HasProperty("_Smoothness")) { allMetallic = false; continue; }
                        if (m.GetFloat("_Metallic") < 0.9f || m.GetFloat("_Smoothness") < 0.8f) allMetallic = false;
                        Color c = m.GetColor("_BaseColor");
                        if (Mathf.Abs(c.r - want.r) > 0.01f || Mathf.Abs(c.g - want.g) > 0.01f || Mathf.Abs(c.b - want.b) > 0.01f)
                            colourKept = false;
                    }
                }
                Check(custom.MetallicMode && custom.finishButtonLabel.text == "FINISH: METALLIC" && allMetallic && colourKept,
                    "METALLIC finish raises every part to metallic=" + ScooterCustomise.MetallicLevel + " and keeps chosen colour");
                Check(custom.statusText.text.Contains("METALLIC"), "panel status reports METALLIC finish");
                custom.finishButton.onClick.Invoke();
                bool albedoBack = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_Metallic") || !m.HasProperty("_Smoothness")) { albedoBack = false; continue; }
                        if (Mathf.Abs(m.GetFloat("_Metallic") - originalMetallic[i]) > 0.001f ||
                            Mathf.Abs(m.GetFloat("_Smoothness") - originalSmoothness[i]) > 0.001f) albedoBack = false;
                        Color c = m.GetColor("_BaseColor");
                        if (Mathf.Abs(c.r - want.r) > 0.01f || Mathf.Abs(c.g - want.g) > 0.01f || Mathf.Abs(c.b - want.b) > 0.01f) albedoBack = false;
                    }
                }
                Check(!custom.MetallicMode && custom.finishButtonLabel.text == "FINISH: ALBEDO" && albedoBack,
                    "switching back to ALBEDO restores each part's original non-metal finish + keeps colour");
                bool albedoRestoresOriginalFinish = true;
                for (int i = 0; i < scooterRenderers.Length && albedoBack; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_Metallic") || !m.HasProperty("_Smoothness")) continue;
                        if (!custom.MetallicMode &&
                            (Mathf.Abs(m.GetFloat("_Metallic") - originalMetallic[i]) > 0.001f ||
                             Mathf.Abs(m.GetFloat("_Smoothness") - originalSmoothness[i]) > 0.001f)) albedoRestoresOriginalFinish = false;
                    }
                }
                Check(albedoRestoresOriginalFinish, "ALBEDO restores each part's own original metallic/smoothness");

                // Persistence: save -> reset clears -> reload restores colour + finish.
                Check(PlayerPrefs.GetInt(ScooterCustomise.PrefCustomised, 0) == 1 &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PrefRed, -1f) - want.r) < 0.001f &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PrefGreen, -1f) - want.g) < 0.001f &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PrefBlue, -1f) - want.b) < 0.001f &&
                      PlayerPrefs.GetInt(ScooterCustomise.PrefMetallic, 0) == 0,
                    "custom colour saved to PlayerPrefs");
                custom.finishButton.onClick.Invoke();
                Check(PlayerPrefs.GetInt(ScooterCustomise.PrefMetallic, 0) == 1, "metallic finish saved to PlayerPrefs");
                custom.resetButton.onClick.Invoke();
                bool originalsRestored = !custom.Customised && !custom.MetallicMode &&
                    PlayerPrefs.GetInt(ScooterCustomise.PrefCustomised, 0) == 0 && PlayerPrefs.GetInt(ScooterCustomise.PrefMetallic, 0) == 0;
                for (int i = 0; i < scooterRenderers.Length && originalsRestored; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        Color o = originalColors[i];
                        if (Mathf.Abs(c.r - o.r) > 0.01f || Mathf.Abs(c.g - o.g) > 0.01f || Mathf.Abs(c.b - o.b) > 0.01f) originalsRestored = false;
                        if (m.HasProperty("_Metallic") && Mathf.Abs(m.GetFloat("_Metallic") - originalMetallic[i]) > 0.001f) originalsRestored = false;
                    }
                }
                Check(originalsRestored, "RESET button restores original part colours, albedo finish and clears save");
                PlayerPrefs.SetInt(ScooterCustomise.PrefCustomised, 1);
                PlayerPrefs.SetFloat(ScooterCustomise.PrefRed, want.r);
                PlayerPrefs.SetFloat(ScooterCustomise.PrefGreen, want.g);
                PlayerPrefs.SetFloat(ScooterCustomise.PrefBlue, want.b);
                PlayerPrefs.SetInt(ScooterCustomise.PrefMetallic, 1);
                PlayerPrefs.Save();
                custom.LoadSavedState();
                Material firstMat = scooterRenderers[0].sharedMaterial;
                Color reloadCol = firstMat.HasProperty("_BaseColor") ? firstMat.GetColor("_BaseColor") : Color.black;
                Check(custom.Customised && custom.MetallicMode && custom.finishButtonLabel.text == "FINISH: METALLIC" &&
                      Mathf.Abs(reloadCol.r - want.r) < 0.01f && Mathf.Abs(reloadCol.g - want.g) < 0.01f && Mathf.Abs(reloadCol.b - want.b) < 0.01f &&
                      firstMat.GetFloat("_Metallic") >= 0.9f && Mathf.Approximately(custom.redSlider.value, 64f) &&
                      Mathf.Approximately(custom.greenSlider.value, 128f) && Mathf.Approximately(custom.blueSlider.value, 255f) &&
                      custom.colorHexText.text == "#4080FF",
                    "reload restores saved colour + metallic finish + sliders");

                // ---- per-part customisation: select STEM, recolour + finish only the stem, persist ----
                custom.ResetCustomisation();
                Check(ScooterCustomise.PartIds.Length == 14 && custom.PartCount == 14 && custom.UnassignedRenderers == 0 &&
                      custom.partButtons.Length == 15 && custom.partButtonLabels.Length == 15 &&
                      custom.partButtonLabels[0].text == "ALL PARTS" && custom.partButtonLabels[1].text == "FRAME" &&
                      custom.partButtonLabels[2].text == "STEM" && custom.partButtonLabels[13].text == "LOCK PIN" &&
                      custom.partButtonLabels[14].text == "SCOOTER DECAL",
                    "customise lists ALL + 14 scooter parts incl SCOOTER DECAL parts=" + custom.PartCount + " lastLabel=" +
                    (custom.partButtonLabels.Length > 14 ? custom.partButtonLabels[14].text : "missing"));
                bool renderersMapped = true;
                int[] rendererPartIndex = new int[scooterRenderers.Length];
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    rendererPartIndex[i] = custom.PartIndexForRenderer(scooterRenderers[i]);
                    if (rendererPartIndex[i] < 0 || rendererPartIndex[i] >= custom.PartCount) renderersMapped = false;
                }
                Check(renderersMapped, "every scooter renderer belongs to a customise part");
                int stemIdx = -1;
                for (int i = 0; i < ScooterCustomise.PartIds.Length; i++) if (ScooterCustomise.PartIds[i] == "stem") stemIdx = i;
                int stemRenderers = 0;
                for (int i = 0; i < scooterRenderers.Length; i++) if (rendererPartIndex[i] == stemIdx) stemRenderers++;
                Check(stemIdx >= 0 && stemRenderers == 3, "STEM part maps the 3 remaining stem / steering / hinge renderers=" + stemRenderers);
                custom.partButtons[stemIdx + 1].onClick.Invoke();
                Check(custom.SelectedPart == stemIdx && custom.selectedPartText.text == "EDITING: STEM" &&
                      custom.resetButtonLabel.text == "RESET PART",
                    "STEM button selects only the stem part label=" + custom.selectedPartText.text);
                custom.redSlider.value = 255f;
                custom.greenSlider.value = 0f;
                custom.blueSlider.value = 0f;
                bool stemRed = true, othersUntouched = true;
                int stemMatCount = 0;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    bool isStem = rendererPartIndex[i] == stemIdx;
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (isStem)
                        {
                            stemMatCount++;
                            if (Mathf.Abs(c.r - 1f) > 0.01f || c.g > 0.01f || c.b > 0.01f) stemRed = false;
                        }
                        else
                        {
                            Color o = originalColors[i];
                            if (Mathf.Abs(c.r - o.r) > 0.01f || Mathf.Abs(c.g - o.g) > 0.01f || Mathf.Abs(c.b - o.b) > 0.01f) othersUntouched = false;
                        }
                    }
                }
                Check(stemRed && othersUntouched && stemMatCount >= 3,
                    "STEM recolour only changes stem materials matCount=" + stemMatCount);
                Check(PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "on"), 0) == 1 &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "custom"), 0) == 1 &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("stem", "r"), 0f) - 1f) < 0.001f &&
                      PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("stem", "g"), -1f) < 0.001f &&
                      PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("stem", "b"), -1f) < 0.001f &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("frame", "on"), 0) == 0,
                    "per-part STEM override saved without touching other parts");
                Check(custom.statusText.text.Contains("STEM - 3 PARTS") && custom.statusText.text.Contains("#FF0000") &&
                      custom.colorHexText.text == "#FF0000",
                    "panel reports selected part + colour='" + custom.statusText.text.Replace("\n", " / ") + "'");
                custom.finishButton.onClick.Invoke();
                bool stemMetal = true, othersPlain = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    bool isStem = rendererPartIndex[i] == stemIdx;
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_Metallic")) continue;
                        float met = m.GetFloat("_Metallic");
                        if (isStem) { if (met < 0.9f) stemMetal = false; }
                        else if (Mathf.Abs(met - originalMetallic[i]) > 0.001f) othersPlain = false;
                    }
                }
                Check(custom.MetallicMode && stemMetal && othersPlain && custom.finishButtonLabel.text == "FINISH: METALLIC",
                    "METALLIC on STEM raises only the stem finish, other parts keep original finish");
                Check(PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "metallic"), 0) == 1,
                    "per-part metallic finish saved to PlayerPrefs");
                custom.LoadSavedState();
                Material stemMat = null;
                for (int i = 0; i < scooterRenderers.Length && stemMat == null; i++)
                    if (rendererPartIndex[i] == stemIdx) stemMat = scooterRenderers[i].sharedMaterial;
                Check(custom.SelectedPart == stemIdx && stemMat != null && stemMat.GetFloat("_Metallic") >= 0.9f &&
                      Mathf.Abs(stemMat.GetColor("_BaseColor").r - 1f) < 0.01f && stemMat.GetColor("_BaseColor").g < 0.01f &&
                      custom.finishButtonLabel.text == "FINISH: METALLIC" && custom.colorHexText.text == "#FF0000",
                    "reload restores per-part STEM colour + finish + sliders");
                custom.resetButton.onClick.Invoke();
                bool stemRestored = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    if (rendererPartIndex[i] != stemIdx) continue;
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        Color o = originalColors[i];
                        if (Mathf.Abs(c.r - o.r) > 0.01f || Mathf.Abs(c.g - o.g) > 0.01f || Mathf.Abs(c.b - o.b) > 0.01f) stemRestored = false;
                        if (m.HasProperty("_Metallic") && Mathf.Abs(m.GetFloat("_Metallic") - originalMetallic[i]) > 0.001f) stemRestored = false;
                    }
                }
                Check(stemRestored && PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "on"), 0) == 0,
                    "RESET PART restores only the stem and clears its override save");

                // ---- SCOOTER DECAL: owns Steringcolumnstl0011 separately from STEM ----
                int decalIdx = -1, decalRenderer = -1;
                for (int i = 0; i < ScooterCustomise.PartIds.Length; i++)
                    if (ScooterCustomise.PartIds[i] == "decal") decalIdx = i;
                for (int i = 0; i < scooterRenderers.Length; i++)
                    if (scooterRenderers[i] != null && scooterRenderers[i].name.ToLowerInvariant().StartsWith("steringcolumnstl0011"))
                        decalRenderer = i;
                Check(decalIdx >= 0 && ScooterCustomise.PartNames[decalIdx] == "SCOOTER DECAL" &&
                      decalRenderer >= 0 && rendererPartIndex[decalRenderer] == decalIdx &&
                      rendererPartIndex[decalRenderer] != stemIdx,
                    "SCOOTER DECAL part owns the Steringcolumnstl0011 renderer decalIdx=" + decalIdx +
                    " renderer=" + (decalRenderer >= 0 ? scooterRenderers[decalRenderer].name : "missing") +
                    " mapped=" + (decalRenderer >= 0 ? rendererPartIndex[decalRenderer] : -99) + " stemIdx=" + stemIdx);
                custom.partButtons[decalIdx + 1].onClick.Invoke();
                Check(custom.SelectedPart == decalIdx && custom.selectedPartText.text == "EDITING: SCOOTER DECAL" &&
                      custom.resetButtonLabel.text == "RESET PART",
                    "SCOOTER DECAL button selects only the decal label=" + custom.selectedPartText.text);
                custom.redSlider.value = 128f;
                custom.greenSlider.value = 0f;
                custom.blueSlider.value = 255f;
                Color wantDecal = new Color(128f / 255f, 0f, 1f, 1f);
                bool decalRecoloured = true, decalOthersUntouched = true;
                int decalMatCount = 0;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (i == decalRenderer)
                        {
                            decalMatCount++;
                            if (Mathf.Abs(c.r - wantDecal.r) > 0.01f || c.g > 0.01f || Mathf.Abs(c.b - wantDecal.b) > 0.01f)
                                decalRecoloured = false;
                        }
                        else
                        {
                            Color o = originalColors[i];
                            if (Mathf.Abs(c.r - o.r) > 0.01f || Mathf.Abs(c.g - o.g) > 0.01f || Mathf.Abs(c.b - o.b) > 0.01f)
                                decalOthersUntouched = false;
                        }
                    }
                }
                Check(decalRecoloured && decalOthersUntouched && decalMatCount >= 1,
                    "SCOOTER DECAL recolour only changes Steringcolumnstl0011 mats=" + decalMatCount);
                Check(PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("decal", "on"), 0) == 1 &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("decal", "custom"), 0) == 1 &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("decal", "r"), -1f) - 128f / 255f) < 0.001f &&
                      PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("decal", "g"), -1f) < 0.001f &&
                      Mathf.Abs(PlayerPrefs.GetFloat(ScooterCustomise.PartPrefKey("decal", "b"), -1f) - 1f) < 0.001f &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "on"), 0) == 0,
                    "SCOOTER DECAL override saved independently of STEM");
                custom.resetButton.onClick.Invoke();
                bool decalResetOk = PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("decal", "on"), 0) == 0;
                for (int i = 0; i < scooterRenderers.Length && decalResetOk; i++)
                {
                    if (i != decalRenderer) continue;
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (Mathf.Abs(c.r - originalColors[i].r) > 0.01f || Mathf.Abs(c.g - originalColors[i].g) > 0.01f ||
                            Mathf.Abs(c.b - originalColors[i].b) > 0.01f) decalResetOk = false;
                    }
                }
                Check(decalResetOk, "RESET PART restores SCOOTER DECAL colour and clears its save");

                // ALL PARTS base + per-part override stacking, and ALL edit clears part overrides.
                custom.partButtons[0].onClick.Invoke();
                custom.redSlider.value = 0f;
                custom.greenSlider.value = 255f;
                custom.blueSlider.value = 0f;
                bool allGreen = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (c.r > 0.01f || Mathf.Abs(c.g - 1f) > 0.01f || c.b > 0.01f) allGreen = false;
                    }
                Check(custom.SelectedPart == -1 && allGreen && custom.selectedPartText.text == "EDITING: ALL PARTS" &&
                      custom.resetButtonLabel.text == "RESET ALL",
                    "ALL PARTS selection recolours every part green");
                custom.partButtons[stemIdx + 1].onClick.Invoke();
                custom.redSlider.value = 255f;
                custom.greenSlider.value = 0f;
                custom.blueSlider.value = 0f;
                bool stemRedAgain = true, restGreen = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                {
                    bool isStem = rendererPartIndex[i] == stemIdx;
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (isStem)
                        {
                            if (Mathf.Abs(c.r - 1f) > 0.01f || c.g > 0.01f || c.b > 0.01f) stemRedAgain = false;
                        }
                        else if (c.r > 0.01f || Mathf.Abs(c.g - 1f) > 0.01f || c.b > 0.01f) restGreen = false;
                    }
                }
                Check(stemRedAgain && restGreen, "per-part STEM override stacks on the ALL PARTS base");
                custom.partButtons[0].onClick.Invoke();
                custom.redSlider.value = 0f;
                custom.greenSlider.value = 0f;
                custom.blueSlider.value = 255f;
                bool allBlue = true;
                for (int i = 0; i < scooterRenderers.Length; i++)
                    foreach (Material m in scooterRenderers[i].sharedMaterials)
                    {
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        Color c = m.GetColor("_BaseColor");
                        if (c.r > 0.01f || c.g > 0.01f || Mathf.Abs(c.b - 1f) > 0.01f) allBlue = false;
                    }
                Check(allBlue && PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "on"), 0) == 0 &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "custom"), 0) == 0,
                    "editing ALL PARTS clears per-part overrides and applies blue to every part");
                custom.ResetCustomisation();
                Check(!custom.Customised && !custom.MetallicMode && custom.SelectedPart == -1 &&
                      PlayerPrefs.GetInt(ScooterCustomise.PartPrefKey("stem", "on"), 0) == 0 &&
                      PlayerPrefs.GetInt(ScooterCustomise.PrefCustomised, 0) == 0,
                    "RESET ALL clears global colour, finish and every part override");
                custom.resetButton.onClick.Invoke();
                Check(CassNetworkUI.CloseModalOnEscape(), "ESC closes CUSTOMISE panel");
                Check(!custom.PanelOpen && !ScooterCustomise.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                    "customise panel closed by ESC and gameplay unblocked");
                custom.OpenPanel();
                netUi.OpenRoomPanel();
                Check(!custom.PanelOpen && netUi.roomPanel.activeSelf, "opening ROOM panel closes CUSTOMISE panel");
                netUi.ClosePanels();
                custom.OpenPanel();
                netUi.OpenChatPanel();
                Check(!custom.PanelOpen && netUi.chatPanel.activeSelf, "opening CHAT panel closes CUSTOMISE panel");
                netUi.ClosePanels();
                Check(!custom.PanelOpen && !netUi.roomPanel.activeSelf && !netUi.chatPanel.activeSelf && !CassNetworkUI.BlocksGameplay,
                    "all panels closed after customise + social checks");
            }

            // ---- pause menu ----
            if (custom != null && custom.scooterRoot != null) custom.OpenPanel();
            pause.SetPaused(true);
            Check(Time.timeScale == 0f && pause.menuRoot.activeSelf && (custom == null || !custom.PanelOpen),
                "pause freezes time, opens menu and closes customise panel");
            pause.SetPaused(false);
            Check(Time.timeScale == 1f && !pause.menuRoot.activeSelf, "resume restores time and closes menu");

            // ---- max speed setting ----
            float oldMax = GameSettings.MaxSpeedKmh;
            GameSettings.MaxSpeedKmh = 200f;
            Check(Mathf.Abs(GameSettings.MaxSpeedMs - 200f / 3.6f) < 0.01f, "max speed slider applies 200 km/h -> " + GameSettings.MaxSpeedMs.ToString("0.00") + " m/s");
            GameSettings.MaxSpeedKmh = 5f;
            Check(Mathf.Approximately(GameSettings.MaxSpeedKmh, 10f), "max speed clamps to the 10 km/h minimum got=" + GameSettings.MaxSpeedKmh);
            GameSettings.MaxSpeedKmh = oldMax;
            Check(Mathf.Approximately(GameSettings.DEFAULT_SPEED_KMH, 70f) && Mathf.Approximately(pause.speedSlider.minValue, 10f),
                "max speed slider min=" + pause.speedSlider.minValue + " default=70");

            // ---- acceleration + braking sliders (10 - 70, 40 = default, 70 = stock) ----
            Check(pause.accelSlider != null && pause.brakeSlider != null && pause.accelValueText != null && pause.brakeValueText != null,
                "pause accel + brake sliders wired");
            Check(Mathf.Approximately(GameSettings.DEFAULT_DRIVE, 40f) &&
                  Mathf.Approximately(GameSettings.AccelerationSetting, 40f) &&
                  Mathf.Approximately(GameSettings.BrakingSetting, 40f) &&
                  Mathf.Abs(GameSettings.AccelerationMs2 - GameSettings.STOCK_ACCELERATION * (40f / 70f)) < 0.001f &&
                  Mathf.Abs(GameSettings.BrakeDecelerationMs2 - GameSettings.STOCK_BRAKE_DECEL * (40f / 70f)) < 0.001f &&
                  pause.accelValueText.text == "40" && pause.brakeValueText.text == "40",
                "accel/brake default 40 -> accel=" + GameSettings.AccelerationMs2.ToString("0.00") + " brake=" + GameSettings.BrakeDecelerationMs2.ToString("0.00") + " label=" + pause.accelValueText.text);
            Check(PlayerPrefs.GetInt(GameSettings.KEY_DRIVE_VERSION, 0) == GameSettings.DRIVE_VERSION,
                "drive version migrated to " + GameSettings.DRIVE_VERSION + " got " + PlayerPrefs.GetInt(GameSettings.KEY_DRIVE_VERSION, 0));
            pause.accelSlider.value = 35f;
            Check(Mathf.Abs(GameSettings.AccelerationSetting - 35f) < 0.01f &&
                  Mathf.Abs(GameSettings.AccelerationMs2 - GameSettings.STOCK_ACCELERATION * 0.5f) < 0.001f &&
                  pause.accelValueText.text == "35",
                "accel slider 35 halves accel -> " + GameSettings.AccelerationMs2.ToString("0.00") + " label=" + pause.accelValueText.text);
            pause.brakeSlider.value = 20f;
            Check(Mathf.Abs(GameSettings.BrakingSetting - 20f) < 0.01f &&
                  pause.brakeValueText.text == "20" &&
                  Mathf.Abs(GameSettings.BrakeDecelerationMs2 - GameSettings.STOCK_BRAKE_DECEL * (20f / 70f)) < 0.001f,
                "brake slider 20 scales braking -> " + GameSettings.BrakeDecelerationMs2.ToString("0.00") + " label=" + pause.brakeValueText.text);
            Check(Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_ACCEL, -1f), 35f) && Mathf.Approximately(PlayerPrefs.GetFloat(GameSettings.KEY_BRAKE, -1f), 20f),
                "accel/brake settings persisted accel=" + PlayerPrefs.GetFloat(GameSettings.KEY_ACCEL, -1f) + " brake=" + PlayerPrefs.GetFloat(GameSettings.KEY_BRAKE, -1f));
            pause.accelSlider.value = 70f; pause.brakeSlider.value = 70f;
            Check(Mathf.Abs(GameSettings.AccelerationSetting - 70f) < 0.01f && Mathf.Abs(GameSettings.BrakingSetting - 70f) < 0.01f &&
                  Mathf.Abs(GameSettings.AccelerationMs2 - GameSettings.STOCK_ACCELERATION) < 0.001f &&
                  Mathf.Abs(GameSettings.BrakeDecelerationMs2 - GameSettings.STOCK_BRAKE_DECEL) < 0.001f,
                "accel/brake sliders return to 70 stock");
            pause.accelSlider.value = 40f; pause.brakeSlider.value = 40f;
            Check(Mathf.Approximately(GameSettings.AccelerationSetting, 40f) && Mathf.Approximately(GameSettings.BrakingSetting, 40f),
                "accel/brake sliders back at default 40");

            // ---- police difficulty buttons + persistence ----
            Check(pause.policeOffButton != null && pause.policeEasyButton != null && pause.policeMediumButton != null && pause.policeHardButton != null &&
                  pause.policeModeText != null, "pause police buttons wired");
            pause.policeEasyButton.onClick.Invoke();
            Check(GameSettings.PoliceMode == PoliceMode.EASY && PlayerPrefs.GetInt(GameSettings.KEY_POLICE, -1) == 1 &&
                  Mathf.Approximately(GameSettings.CurrentPoliceChaseKmh, 50f),
                "EASY button sets mode + 50 km/h chase cap=" + GameSettings.CurrentPoliceChaseKmh);
            pause.policeMediumButton.onClick.Invoke();
            Check(GameSettings.PoliceMode == PoliceMode.MEDIUM && Mathf.Approximately(GameSettings.CurrentPoliceChaseKmh, 80f),
                "MEDIUM button sets 80 km/h chase cap=" + GameSettings.CurrentPoliceChaseKmh);
            pause.policeHardButton.onClick.Invoke();
            Check(GameSettings.PoliceMode == PoliceMode.HARD && Mathf.Approximately(GameSettings.CurrentPoliceChaseKmh, 120f),
                "HARD button sets 120 km/h chase cap=" + GameSettings.CurrentPoliceChaseKmh);
            pause.policeOffButton.onClick.Invoke();
            Check(GameSettings.PoliceMode == PoliceMode.OFF && PlayerPrefs.GetInt(GameSettings.KEY_POLICE, -1) == 0,
                "OFF button sets police off + persisted");
            Check(pause.policeModeText.text == "OFF", "police mode label follows selection=" + pause.policeModeText.text);
            pause.policeOffButton.onClick.Invoke();

            // ---- STORE: catalogue, side button, modal, purchases, stacked buffs, PlayFab currency ----
            StoreUI storeUi = Object.FindFirstObjectByType<StoreUI>();
            SpeedometerUI speedoUi = Object.FindFirstObjectByType<SpeedometerUI>();
            Transform storePanelT = hudRoot != null ? hudRoot.Find("STORE_PANEL") : null;
            Check(storeUi != null && StoreUI.Instance == storeUi && storePanelT != null && storeUi.panel == storePanelT.gameObject &&
                  storeUi.openButton != null && storeUi.closeButton != null && storeUi.cashText != null &&
                  storeUi.statusText != null && storeUi.buildSummaryText != null,
                "STORE component + panel + side button + readouts wired on HUD_CANVAS");
            Check(storeUi != null && storeUi.openButton != null &&
                  storeUi.openButton.GetComponentInChildren<Text>(true).text == "STORE" &&
                  ((RectTransform)storeUi.openButton.transform).anchorMin.x >= 0.99f &&
                  ((RectTransform)storeUi.openButton.transform).anchorMax.x >= 0.99f &&
                  ((RectTransform)storeUi.openButton.transform).anchoredPosition.x < 0f,
                "STORE side button sits on the right edge of the HUD");
            Check(storeUi != null && storeUi.rows != null && storeUi.rows.Length == ScooterUpgrades.Catalogue.Length &&
                  ScooterUpgrades.Catalogue.Length == 8 && storePanelT != null && !storePanelT.gameObject.activeSelf &&
                  !StoreUI.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                "STORE panel starts hidden with 8 catalogue rows");
            Check(ScooterUpgrades.CountInSection(UpgradeSection.CONTROLLER) == 2 &&
                  ScooterUpgrades.CountInSection(UpgradeSection.BATTERY) == 2 &&
                  ScooterUpgrades.CountInSection(UpgradeSection.MOTOR) == 3 &&
                  ScooterUpgrades.CountInSection(UpgradeSection.BRAKES) == 1,
                "catalogue sections: CONTROLLER 2, BATTERY 2, MOTOR 3, BRAKES 1");

            UpgradeItem uG4Ultra = ScooterUpgrades.Find("ctrl_g4ultra");
            UpgradeItem uVesc = ScooterUpgrades.Find("ctrl_vesc");
            UpgradeItem u72 = ScooterUpgrades.Find("batt_72v");
            UpgradeItem u84 = ScooterUpgrades.Find("batt_84v");
            UpgradeItem uG4Max = ScooterUpgrades.Find("motor_g4max");
            UpgradeItem uThunder = ScooterUpgrades.Find("motor_thunder3");
            UpgradeItem uSpin = ScooterUpgrades.Find("motor_spindtend");
            UpgradeItem uMagura = ScooterUpgrades.Find("brake_magura");
            int minPrice = int.MaxValue, maxPrice = 0;
            for (int i = 0; i < ScooterUpgrades.Catalogue.Length; i++)
            {
                minPrice = Mathf.Min(minPrice, ScooterUpgrades.Catalogue[i].Price);
                maxPrice = Mathf.Max(maxPrice, ScooterUpgrades.Catalogue[i].Price);
            }
            Check(uG4Ultra != null && uVesc != null && u72 != null && u84 != null && uG4Max != null && uThunder != null && uSpin != null && uMagura != null &&
                  uG4Ultra.Price == 3000 && uVesc.Price == 8400 && uVesc.unitPrice == 4200 && uVesc.units == 2 &&
                  u72.Price == 5500 && u84.Price == 9800 && uG4Max.Price == 6200 && uThunder.Price == 11500 &&
                  uSpin.Price == 15000 && uMagura.Price == 3400 && minPrice == 3000 && maxPrice == 15000,
                "catalogue prices: cheapest $3,000, VESC $4,200 x2 = $8,400, best $15,000 range=" + minPrice + ".." + maxPrice);
            Check(uG4Ultra.EffectLabel.Contains("4% ACCEL") && uG4Ultra.EffectLabel.Contains("5% SPEED") &&
                  uVesc.EffectLabel.Contains("15% ACCEL") && uVesc.EffectLabel.Contains("10% SPEED") &&
                  u72.EffectLabel.Contains("20% ACCEL") && u72.EffectLabel.Contains("20% SPEED") &&
                  u84.EffectLabel.Contains("30% ACCEL") && u84.EffectLabel.Contains("30% SPEED") &&
                  uG4Max.EffectLabel.Contains("15% ACCEL") && uG4Max.EffectLabel.Contains("15% SPEED") &&
                  uThunder.EffectLabel.Contains("20% ACCEL") && uThunder.EffectLabel.Contains("20% SPEED") &&
                  uSpin.EffectLabel.Contains("40% ACCEL") && uSpin.EffectLabel.Contains("45% SPEED") &&
                  uMagura.EffectLabel.Contains("20% BRAKING"),
                "catalogue buffs match the store sheet");
            Check(CassNetwork.CashCurrencyCode == "CS" && CassNetwork.CloudUpgradesKey == "upgrades" &&
                  CassNetwork.CloudUpgradeEquipKey == "upgradeequip" &&
                  CassNetwork.CloudCashMirrorKey == "cashmirror" &&
                  CassNetwork.CloudCosmeticsKey == "cosmetics" && CassNetwork.CloudCosmeticEquipKey == "cosmeticequip" &&
                  CassNetwork.CloudQuestsKey == "quests" && CassNetwork.CloudOwnerKey == "owner",
                "PlayFab currency code is CS; user data carries upgrades + cashmirror + cosmetics + quests + owner");

            if (storeUi != null && storeUi.rows != null && storeUi.rows.Length == 8 &&
                uG4Ultra != null && uVesc != null && u72 != null && u84 != null && uG4Max != null &&
                uThunder != null && uSpin != null && uMagura != null && storePanelT != null)
            {
                GameSettings.MaxSpeedKmh = 120f;
                GameSettings.AccelerationSetting = 40f;
                GameSettings.BrakingSetting = 40f;
                ScooterUpgrades.ClearAll();
                eco.ResetProgress();
                float baseAccel = GameSettings.STOCK_ACCELERATION * (40f / 70f);
                float baseBrake = GameSettings.STOCK_BRAKE_DECEL * (40f / 70f);
                Check(Mathf.Abs(GameSettings.AccelerationMs2 - baseAccel) < 0.001f &&
                      Mathf.Abs(GameSettings.BrakeDecelerationMs2 - baseBrake) < 0.001f &&
                      Mathf.Abs(GameSettings.MaxSpeedMs - 120f / 3.6f) < 0.001f &&
                      ScooterUpgrades.OwnedCount == 0 && ScooterUpgrades.AccelerationBonus == 0f &&
                      ScooterUpgrades.SpeedBonus == 0f && ScooterUpgrades.BrakeBonus == 0f,
                    "no upgrades -> settings untouched accel=" + GameSettings.AccelerationMs2.ToString("0.000") +
                    " max=" + GameSettings.MaxSpeedMs.ToString("0.000"));

                // Broken: no cash -> refused and no part owned.
                string msg;
                PurchaseResult poor = ScooterUpgrades.Buy("ctrl_g4ultra", eco, out msg);
                Check(poor == PurchaseResult.TOO_EXPENSIVE && !ScooterUpgrades.IsOwned("ctrl_g4ultra") &&
                      eco.Cash == 0 && msg.Contains("3,000"),
                    "buying with $0 is refused and leaves no part owned msg=" + msg);
                Check(ScooterUpgrades.Buy("nope", eco, out msg) == PurchaseResult.UNKNOWN_ITEM, "unknown store id refused");

                // Fund the wallet and buy through the actual UI row button.
                eco.AddCash(30000);
                Check(eco.Cash == 30000, "AddCash credits the wallet cash=" + eco.Cash);
                storeUi.openButton.onClick.Invoke();
                Check(storeUi.PanelOpen && storePanelT.gameObject.activeSelf && StoreUI.AnyModalOpen &&
                      CassNetworkUI.BlocksGameplay && CassNetworkUI.AnyModalOpen &&
                      Cursor.lockState == CursorLockMode.None && Cursor.visible &&
                      storeUi.cashText.text == "CASH  $30,000",
                    "side button opens STORE modal, frees cursor + shows wallet=" + storeUi.cashText.text);

                StoreUI.Row g4Row = storeUi.rows[0];
                for (int i = 0; i < storeUi.rows.Length; i++)
                    if (storeUi.rows[i].id == "ctrl_g4ultra") g4Row = storeUi.rows[i];
                Check(g4Row.buyButton != null && g4Row.buyButton.interactable && g4Row.buyLabel.text == "BUY" &&
                      g4Row.priceText.text == "$3,000",
                    "affordable G4 ULTRA row is clickable price=" + g4Row.priceText.text);
                g4Row.buyButton.onClick.Invoke();
                Check(ScooterUpgrades.IsOwned("ctrl_g4ultra") && ScooterUpgrades.IsEquipped("ctrl_g4ultra") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 1 &&
                      eco.Cash == 27000 &&
                      PlayerPrefs.GetInt("cass.store.ctrl_g4ultra", 0) == 1 &&
                      PlayerPrefs.GetString(ScooterUpgrades.OwnedCsvKey, "").Contains("ctrl_g4ultra") &&
                      g4Row.buyLabel.text == "ADD 2ND" && g4Row.priceText.text == "FITTED" && g4Row.buyButton.interactable &&
                      storeUi.cashText.text == "CASH  $27,000",
                    "clicking BUY fits G4 ULTRA, charges $3,000, persists pref + row offers ADD 2ND cash=" + eco.Cash);
                Check(Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.04f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 0.05f) < 0.0001f &&
                      Mathf.Abs(GameSettings.AccelerationMs2 - baseAccel * 1.04f) < 0.001f &&
                      Mathf.Abs(GameSettings.MaxSpeedMs - (120f * 1.05f / 3.6f)) < 0.001f &&
                      Mathf.Abs(GameSettings.EffectiveMaxSpeedKmh - 126f) < 0.001f,
                    "G4 ULTRA buffs stack on settings: +4% accel, +5% speed -> " + GameSettings.EffectiveMaxSpeedKmh.ToString("0.0") + " km/h");

                // Max speed roofline on the speedometer follows the buffed top end.
                MethodInfo speedoUpdate = typeof(SpeedometerUI).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                if (speedoUpdate != null && speedoUi != null) { try { speedoUpdate.Invoke(speedoUi, null); } catch { } }
                Check(speedoUi != null && speedoUi.maxSpeedText != null && speedoUi.maxSpeedText.text == "MAX 126 KM/H",
                    "speedometer max label follows effective speed=" + (speedoUi != null && speedoUi.maxSpeedText != null ? speedoUi.maxSpeedText.text : "missing"));

                // Buying VESC fits its pair in the controller slot and replaces G4 ULTRA.
                int cashBeforeVesc = eco.Cash;
                PurchaseResult vescRes = ScooterUpgrades.Buy("ctrl_vesc", eco, out msg);
                Check(vescRes == PurchaseResult.BOUGHT && eco.Cash == cashBeforeVesc - 8400 && eco.Cash == 18600 &&
                      msg.Contains("VESC CONTROLLER") &&
                      ScooterUpgrades.IsOwned("ctrl_g4ultra") && ScooterUpgrades.IsOwned("ctrl_vesc") &&
                      !ScooterUpgrades.IsEquipped("ctrl_g4ultra") && ScooterUpgrades.IsEquipped("ctrl_vesc") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 2,
                    "VESC pair costs $4,200 x 2 = $8,400 and replaces G4 ULTRA in the controller slot cash=" + eco.Cash);
                Check(Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.30f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 0.20f) < 0.0001f &&
                      Mathf.Abs(GameSettings.AccelerationMs2 - baseAccel * 1.30f) < 0.001f,
                    "VESC pair alone gives +30% accel +20% speed, owned G4 ULTRA does not stack");

                // Clicking the owned, unfitted G4 ULTRA row equips it for free; clicking
                // again toggles the second controller on and off.
                int cashBeforeSwap = eco.Cash;
                storeUi.rows[0].buyButton.onClick.Invoke();
                Check(eco.Cash == cashBeforeSwap && ScooterUpgrades.IsEquipped("ctrl_g4ultra") &&
                      !ScooterUpgrades.IsEquipped("ctrl_vesc") && ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 1 &&
                      g4Row.priceText.text == "FITTED" && g4Row.buyLabel.text == "ADD 2ND" &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.04f) < 0.0001f,
                    "owned row click fits G4 ULTRA, replaces VESC, charges nothing status=" + storeUi.statusText.text);
                g4Row.buyButton.onClick.Invoke();
                Check(ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 2 &&
                      g4Row.priceText.text == "FITTED x2" && g4Row.buyLabel.text == "2ND OFF" &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.08f) < 0.0001f,
                    "ADD 2ND fits the second G4 ULTRA controller price=" + g4Row.priceText.text + " label=" + g4Row.buyLabel.text);
                g4Row.buyButton.onClick.Invoke();
                Check(ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 1 &&
                      g4Row.buyLabel.text == "ADD 2ND" && g4Row.buyButton.interactable,
                    "2ND OFF drops the controller back to one unit");

                // Battery slot: owning 72V + 84V fits only the newer 84V model.
                eco.AddCash(15300); // 18600 + 15300 = 33900
                ScooterUpgrades.Buy("batt_72v", eco, out msg);
                ScooterUpgrades.Buy("batt_84v", eco, out msg);
                Check(ScooterUpgrades.IsOwned("batt_72v") && ScooterUpgrades.IsOwned("batt_84v") &&
                      ScooterUpgrades.IsEquipped("batt_84v") && !ScooterUpgrades.IsEquipped("batt_72v") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.BATTERY) == 1 &&
                      eco.Cash == 18600 &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.34f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 0.35f) < 0.0001f &&
                      Mathf.Abs(GameSettings.EffectiveMaxSpeedKmh - 162f) < 0.001f &&
                      Mathf.Abs(GameSettings.MaxSpeedMs - 162f / 3.6f) < 0.001f,
                    "battery slot holds one model: 84V fitted, 72V owned but off, top=" + GameSettings.EffectiveMaxSpeedKmh.ToString("0.0"));
                Check(ScooterUpgrades.Equip("batt_72v") && ScooterUpgrades.IsEquipped("batt_72v") &&
                      !ScooterUpgrades.IsEquipped("batt_84v") &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.24f) < 0.0001f &&
                      ScooterUpgrades.EquippedSlotCount == 2,
                    "swapping to 72V unequips 84V in the same battery slot");
                Check(ScooterUpgrades.Equip("batt_84v") && ScooterUpgrades.IsEquipped("batt_84v") &&
                      !ScooterUpgrades.IsEquipped("batt_72v") &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.34f) < 0.0001f,
                    "swapping back to 84V restores the single battery slot");
                Check(!eco.TrySpend(eco.Cash + 1) && eco.Cash == 18600, "TrySpend refuses when wallet is short");

                // Brakes: Magura $3,400, needs +20% braking.
                eco.AddCash(100); // 18700
                storeUi.Refresh();
                for (int i = 0; i < storeUi.rows.Length; i++)
                    if (storeUi.rows[i].id == "brake_magura")
                    {
                        storeUi.rows[i].buyButton.onClick.Invoke();
                    }
                Check(ScooterUpgrades.IsOwned("brake_magura") && Mathf.Abs(ScooterUpgrades.BrakeBonus - 0.20f) < 0.0001f &&
                      Mathf.Abs(GameSettings.BrakeDecelerationMs2 - baseBrake * 1.20f) < 0.001f,
                    "MAGURA BRAKES gives +20% braking decel=" + GameSettings.BrakeDecelerationMs2.ToString("0.000"));

                // Motors: buying each replaces the last in the single motor slot.
                eco.AddCash(32700);
                ScooterUpgrades.Buy("motor_g4max", eco, out msg);
                ScooterUpgrades.Buy("motor_thunder3", eco, out msg);
                ScooterUpgrades.Buy("motor_spindtend", eco, out msg);
                Check(ScooterUpgrades.OwnedCount == 8 && eco.Cash == 15300 &&
                      ScooterUpgrades.IsEquipped("motor_spindtend") &&
                      !ScooterUpgrades.IsEquipped("motor_g4max") && !ScooterUpgrades.IsEquipped("motor_thunder3") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 1 &&
                      ScooterUpgrades.EquippedSlotCount == 4 &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 0.74f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 0.80f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.BrakeBonus - 0.20f) < 0.0001f &&
                      ScooterUpgrades.TotalSpent == 62800 &&
                      Mathf.Abs(GameSettings.AccelerationMs2 - baseAccel * 1.74f) < 0.001f &&
                      Mathf.Abs(GameSettings.EffectiveMaxSpeedKmh - 216f) < 0.001f &&
                      Mathf.Abs(GameSettings.MaxSpeedMs - 216f / 3.6f) < 0.001f,
                    "one model per section: single SPINDTEND fitted + G4 ULTRA + 84V + MAGURA -> accel +74%, speed +80%, top=" +
                    GameSettings.EffectiveMaxSpeedKmh.ToString("0.0") + " spent=" + ScooterUpgrades.TotalSpent);

                // Motor pair via the store row: ADD 2ND climbs to 2x, 2ND OFF flips back.
                storeUi.Refresh();
                StoreUI.Row spindRow = storeUi.rows[0];
                for (int i = 0; i < storeUi.rows.Length; i++)
                    if (storeUi.rows[i].id == "motor_spindtend") spindRow = storeUi.rows[i];
                Check(spindRow.buyLabel.text == "ADD 2ND" && spindRow.priceText.text == "FITTED",
                    "fitted single motor row offers ADD 2ND label=" + spindRow.buyLabel.text + " price=" + spindRow.priceText.text);
                spindRow.buyButton.onClick.Invoke();
                Check(ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 2 &&
                      spindRow.buyLabel.text == "2ND OFF" && spindRow.priceText.text == "FITTED x2" &&
                      spindRow.effectText.text.Contains("x2") &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 1.14f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 1.25f) < 0.0001f &&
                      Mathf.Abs(GameSettings.EffectiveMaxSpeedKmh - 270f) < 0.001f &&
                      Mathf.Abs(GameSettings.MaxSpeedMs - 270f / 3.6f) < 0.001f,
                    "motor pair doubles SPINDTEND: accel +114%, speed +125%, top=" + GameSettings.EffectiveMaxSpeedKmh.ToString("0.0") +
                    " status=" + storeUi.statusText.text);
                Transform hubClone = sc != null && sc.frontWheelPivot != null
                    ? sc.frontWheelPivot.Find(ScooterMotorVisual.CloneName) : null;
                bool stockFrontHidden = true;
                if (sc != null && sc.frontWheelPivot != null)
                {
                    for (int i = 0; i < sc.frontWheelPivot.childCount; i++)
                    {
                        Transform ch = sc.frontWheelPivot.GetChild(i);
                        if (ch != hubClone && ch.gameObject.activeSelf) stockFrontHidden = false;
                    }
                }
                Check(sc != null && hubClone != null && hubClone.gameObject.activeSelf && stockFrontHidden &&
                      hubClone.GetComponentInChildren<MeshRenderer>(true) != null,
                    "two fitted motors swap the front wheel for the rear-wheel motor hub visual");
                spindRow.buyButton.onClick.Invoke();
                bool stockFrontVisible = false;
                if (sc != null && sc.frontWheelPivot != null)
                {
                    for (int i = 0; i < sc.frontWheelPivot.childCount; i++)
                    {
                        Transform ch = sc.frontWheelPivot.GetChild(i);
                        if (ch != hubClone && ch.gameObject.activeSelf)
                        {
                            stockFrontVisible = true;
                            break;
                        }
                    }
                }
                Check(ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 1 &&
                      spindRow.buyLabel.text == "ADD 2ND" && spindRow.priceText.text == "FITTED" &&
                      hubClone != null && !hubClone.gameObject.activeSelf && stockFrontVisible,
                    "removing the second motor restores the stock front wheel");
                spindRow.buyButton.onClick.Invoke();

                storeUi.Refresh();
                Check(storeUi.buildSummaryText.text.Contains("ACCEL +114%") && storeUi.buildSummaryText.text.Contains("SPEED +125%") &&
                      storeUi.buildSummaryText.text.Contains("BRAKING +20%") && storeUi.buildSummaryText.text.Contains("SLOTS 4/4") &&
                      storeUi.buildSummaryText.text.Contains("8/8") &&
                      g4Row.effectText.text.Contains("%") && spindRow.effectText.text.Contains("x2"),
                    "store build summary reflects fitted slots + pair summary=" + storeUi.buildSummaryText.text);

                string savedCsv = ScooterUpgrades.ExportOwnedCsv();
                string savedEquipped = ScooterUpgrades.ExportEquippedCsv();
                Check(savedCsv.Split(',').Length == 8 && savedEquipped == "ctrl_g4ultra:1,batt_84v:1,motor_spindtend:2,brake_magura:1" &&
                      PlayerPrefs.GetString(ScooterUpgrades.EquippedCsvKey, "") == savedEquipped,
                    "owned parts CSV + fitted build CSV persist: " + savedEquipped);
                ScooterUpgrades.ClearAll();
                hubClone = sc != null && sc.frontWheelPivot != null ? sc.frontWheelPivot.Find(ScooterMotorVisual.CloneName) : null;
                Check(ScooterUpgrades.OwnedCount == 0 && ScooterUpgrades.EquippedSlotCount == 0 &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 0 &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus) < 0.0001f &&
                      Mathf.Abs(GameSettings.EffectiveMaxSpeedKmh - 120f) < 0.001f &&
                      !PlayerPrefs.HasKey("cass.store.motor_g4max") && !PlayerPrefs.HasKey(ScooterUpgrades.OwnedCsvKey) &&
                      !PlayerPrefs.HasKey(ScooterUpgrades.EquippedCsvKey) &&
                      (hubClone == null || !hubClone.gameObject.activeSelf),
                    "ClearAll removes owned parts, fitted build + prefs and drops buffs + hub visual");
                bool imported = ScooterUpgrades.ImportOwnedCsv(savedCsv);
                Check(imported && ScooterUpgrades.OwnedCount == 8 && ScooterUpgrades.EquippedSlotCount == 4 &&
                      ScooterUpgrades.IsEquipped("ctrl_vesc") && ScooterUpgrades.IsEquipped("batt_84v") &&
                      ScooterUpgrades.IsEquipped("motor_spindtend") && ScooterUpgrades.IsEquipped("brake_magura") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 1 &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 0.95f) < 0.0001f &&
                      PlayerPrefs.GetInt("cass.store.motor_spindtend", 0) == 1,
                    "cloud owned import restores parts and fits best owned model per section speed=" +
                    ScooterUpgrades.SpeedBonus.ToString("0.00"));
                bool equippedImported = ScooterUpgrades.ImportEquippedCsv(savedEquipped);
                Check(equippedImported && ScooterUpgrades.IsEquipped("ctrl_g4ultra") &&
                      ScooterUpgrades.IsEquipped("motor_spindtend") &&
                      ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 2 &&
                      Mathf.Abs(ScooterUpgrades.AccelerationBonus - 1.14f) < 0.0001f &&
                      Mathf.Abs(ScooterUpgrades.SpeedBonus - 1.25f) < 0.0001f,
                    "cloud fitted-build import restores the exact pair build");
                Check(!ScooterUpgrades.ImportOwnedCsv("bogus,not_a_part") && ScooterUpgrades.OwnedCount == 8,
                    "unknown ids in cloud import are ignored");
                Check(ScooterUpgrades.Buy("ctrl_vesc", eco, out msg) == PurchaseResult.ALREADY_OWNED && msg.Contains("ALREADY OWNED"),
                    "Buy returns ALREADY_OWNED for a restored part");

                // ESC closes the store and relocks the mouse. Batch mode never holds
                // CursorLockMode.Locked, so assert the lock request via Cursor.visible + CursorFree.
                bool escClosed = CassNetworkUI.CloseModalOnEscape();
                Check(escClosed && !storeUi.PanelOpen && !StoreUI.AnyModalOpen &&
                      !CassNetworkUI.BlocksGameplay && !pc.CursorFree && !Cursor.visible,
                    "ESC closes STORE, clears modal block and relocks the cursor");
                storeUi.openButton.onClick.Invoke();
                netUi.OpenRoomPanel();
                Check(!storeUi.PanelOpen && netUi.roomPanel.activeSelf, "opening ROOM panel closes the STORE");
                netUi.ClosePanels();
                storeUi.openButton.onClick.Invoke();
                Check(storeUi.PanelOpen, "STORE reopens from the side button");
                storeUi.closeButton.onClick.Invoke();
                Check(!storeUi.PanelOpen && !StoreUI.AnyModalOpen, "STORE close button closes the panel");

                // Cash sync: offline SyncCash is a no-op; currency name + delta path exist.
                int pushesBefore = net.CashSyncPushes;
                bool cashSyncedOffline = net.SyncCash(eco.Cash);
                Check(!cashSyncedOffline && net.CashSyncPushes == pushesBefore &&
                      net.CashSyncStatus == "OFFLINE" && CassNetwork.CashCurrencyCode == "CS",
                    "SyncCash is a no-op while PlayFab is offline (syncs when logged in)");

                ScooterUpgrades.ClearAll();
                eco.ResetProgress();
                GameSettings.MaxSpeedKmh = 120f;
                GameSettings.AccelerationSetting = 40f;
                GameSettings.BrakingSetting = 40f;
            }
            // put settings back to defaults after store checks
            GameSettings.MaxSpeedKmh = GameSettings.DEFAULT_SPEED_KMH;
            GameSettings.AccelerationSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.BrakingSetting = GameSettings.DEFAULT_DRIVE;
            StoreUI.ForceCloseAll();
            if (storeUi != null) storeUi.Refresh();

            // ---- COSMETICS: catalogue, ownership, buying, equipping, colour wheel ----
            Cosmetics.ClearAll();
            Quests.ClearAll();
            PlayerPrefs.DeleteKey(CassNetwork.OwnerFlagPrefKey);
            PlayerPrefs.DeleteKey(Cosmetics.WheelHueKey);
            eco.ResetProgress();

            CosmeticItem[] cosTags = Cosmetics.ItemsInSection(CosmeticSection.TAGS);
            CosmeticItem[] cosHats = Cosmetics.ItemsInSection(CosmeticSection.HATS);
            CosmeticItem[] cosSkins = Cosmetics.ItemsInSection(CosmeticSection.SKIN);
            Check(Cosmetics.Count == 16 && cosTags.Length == 4 && cosHats.Length == 1 && cosSkins.Length == 11,
                "cosmetics catalogue is 16 items: TAGS 4, HATS 1, SKIN 11");
            Check(cosTags[0].id == Cosmetics.IdOwnerTag && cosTags[1].id == Cosmetics.IdWheelieLegend &&
                  cosTags[2].id == Cosmetics.IdIronLegs && cosTags[3].id == Cosmetics.IdRoadKing &&
                  cosTags[0].tagText == "OWNER" && cosTags[1].tagText == "WHEELIE LEGEND" &&
                  cosTags[2].tagText == "IRON LEGS" && cosTags[3].tagText == "ROAD KING" &&
                  !cosTags[0].forSale && !cosTags[1].forSale && !cosTags[2].forSale && !cosTags[3].forSale,
                "four tag ids/texts in catalogue order, tags are grant-only");
            Check(cosHats[0].id == Cosmetics.IdMtbHelmet && cosHats[0].price == 150 && cosHats[0].forSale,
                "MTB helmet is the $150 hat");
            bool skinsPriced = cosSkins.Length == 11;
            for (int i = 0; i < cosSkins.Length; i++)
            {
                CosmeticItem item = cosSkins[i];
                if (item.isColourWheel)
                    skinsPriced &= item.id == Cosmetics.IdColourWheel && item.price == 1500 && item.forSale;
                else
                    skinsPriced &= item.price == 100 && item.forSale && item.id.StartsWith("skin_");
            }
            Check(skinsPriced && Cosmetics.SkinPrice == 100 && Cosmetics.ColourWheelPrice == 1500,
                "10 colour skins at $100 + colour wheel at $1,500");
            Check(Cosmetics.SectionLabel(CosmeticSection.TAGS) == "TAGS" &&
                  Cosmetics.SectionLabel(CosmeticSection.HATS) == "HATS" &&
                  Cosmetics.SectionLabel(CosmeticSection.SKIN) == "SKIN",
                "section labels are TAGS / HATS / SKIN");
            Color oa, ob, oc;
            bool ownerGrad = Cosmetics.TryGetTagGradient(Cosmetics.IdOwnerTag, out oa, out ob, out oc);
            Check(ownerGrad && oa.b > 0.9f && oa.r < 0.3f && ob.b > 0.9f && ob.r > 0.4f &&
                  oc.r > 0.99f && oc.g > 0.99f && oc.b > 0.99f,
                "OWNER tag gradient is blue -> light blue -> white");
            Color wa, wb, wc;
            bool wheelieGrad = Cosmetics.TryGetTagGradient(Cosmetics.IdWheelieLegend, out wa, out wb, out wc);
            Check(wheelieGrad && wa.r > 0.9f && wa.g < 0.3f && wb.r > 0.9f && wb.g > 0.5f &&
                  wc.r > 0.99f && wc.g > 0.99f,
                "WHEELIE LEGEND tag gradient is red -> white");
            Check(Cosmetics.WheelieLegendSeconds == 150f, "WHEELIE LEGEND requires one 150 s wheelie");

            Check(!Cosmetics.Grant("bogus") && Cosmetics.OwnedCount == 0,
                "unknown cosmetic id cannot be granted");
            Check(Cosmetics.Grant(Cosmetics.IdOwnerTag) && !Cosmetics.Grant(Cosmetics.IdOwnerTag) &&
                  Cosmetics.IsOwned(Cosmetics.IdOwnerTag) && Cosmetics.OwnedCount == 1 &&
                  PlayerPrefs.GetInt(Cosmetics.ItemPrefPrefix + Cosmetics.IdOwnerTag, 0) == 1 &&
                  Cosmetics.ExportOwnedCsv() == Cosmetics.IdOwnerTag,
                "grant unlocks OWNER once and persists its CSV + item pref");
            Check(Cosmetics.ImportOwnedCsv("hat_mtb,skin_red,bogus,skin_red") &&
                  Cosmetics.IsOwned(Cosmetics.IdMtbHelmet) && Cosmetics.IsOwned("skin_red") &&
                  !Cosmetics.IsOwned("bogus") && Cosmetics.OwnedCount == 3 &&
                  !Cosmetics.ImportOwnedCsv("hat_mtb,skin_red,bogus,skin_red"),
                "owned CSV import unlocks known ids, ignores unknown ids, and is idempotent");

            Cosmetics.ClearAll();
            eco.ResetProgress();
            string cosMsg;
            Check(Cosmetics.Buy(Cosmetics.IdMtbHelmet, eco, out cosMsg) == CosmeticBuyResult.TOO_EXPENSIVE &&
                  cosMsg == "NEED $150 MORE" && !Cosmetics.IsOwned(Cosmetics.IdMtbHelmet),
                "buying the $150 helmet with $0 is refused cosMsg=" + cosMsg);
            Check(Cosmetics.Buy("bogus", eco, out cosMsg) == CosmeticBuyResult.UNKNOWN_ITEM,
                "buying an unknown cosmetic is refused");
            Check(Cosmetics.Buy(Cosmetics.IdWheelieLegend, eco, out cosMsg) == CosmeticBuyResult.NOT_FOR_SALE &&
                  cosMsg.Contains("NOT FOR SALE"),
                "grant-only tag cannot be bought cosMsg=" + cosMsg);
            eco.AddCash(100);
            Check(Cosmetics.Buy("skin_blue", eco, out cosMsg) == CosmeticBuyResult.BOUGHT &&
                  eco.Cash == 0 && Cosmetics.IsOwned("skin_blue") && cosMsg.Contains("UNLOCKED"),
                "skin purchase spends $100 and unlocks the skin");
            Check(Cosmetics.Buy("skin_blue", eco, out cosMsg) == CosmeticBuyResult.ALREADY_OWNED &&
                  cosMsg.Contains("ALREADY OWNED"),
                "buying an owned skin returns ALREADY_OWNED");
            eco.AddCash(150);
            Check(Cosmetics.Buy(Cosmetics.IdMtbHelmet, eco, out cosMsg) == CosmeticBuyResult.BOUGHT &&
                  eco.Cash == 0 && Cosmetics.IsOwned(Cosmetics.IdMtbHelmet),
                "helmet purchase spends $150");
            eco.AddCash(1500);
            Check(Cosmetics.Buy(Cosmetics.IdColourWheel, eco, out cosMsg) == CosmeticBuyResult.BOUGHT &&
                  eco.Cash == 0 && Cosmetics.IsOwned(Cosmetics.IdColourWheel),
                "colour wheel purchase spends $1,500");

            Check(!Cosmetics.Equip("skin_pink") && Cosmetics.ActiveTagId == "" && Cosmetics.ActiveHatId == "" && !Cosmetics.HasActiveSkin,
                "unowned cosmetic cannot be equipped");
            Cosmetics.Grant(Cosmetics.IdOwnerTag);
            Check(Cosmetics.Equip(Cosmetics.IdOwnerTag) && Cosmetics.ActiveTagId == Cosmetics.IdOwnerTag &&
                  Cosmetics.ActiveTagText == "OWNER",
                "OWNER tag equips and reads back above the head");
            Check(Cosmetics.Equip(Cosmetics.IdMtbHelmet) && Cosmetics.ActiveHatId == Cosmetics.IdMtbHelmet,
                "MTB helmet equips into the hat slot");
            Check(Cosmetics.Equip("skin_blue") && Cosmetics.HasActiveSkin &&
                  ColorClose(Cosmetics.ActiveSkinColor, Cosmetics.Find("skin_blue").skinColor),
                "blue skin equips and returns its exact colour");
            Check(Cosmetics.Equip(Cosmetics.IdColourWheel) && Cosmetics.GetEquipped(CosmeticSection.SKIN) == Cosmetics.IdColourWheel,
                "colour wheel equips into the skin slot");
            Cosmetics.WheelHue = 0.33f;
            Check(ColorClose(Cosmetics.ActiveSkinColor, Color.HSVToRGB(0.33f, 0.78f, 0.95f)),
                "colour wheel live hue drives the active skin colour");
            string equipBlob = Cosmetics.ExportEquipped();
            Check(equipBlob == Cosmetics.IdOwnerTag + "|" + Cosmetics.IdMtbHelmet + "|" + Cosmetics.IdColourWheel + "|0.33",
                "equipped blob exports tag|hat|skin|hue=" + equipBlob);
            Cosmetics.ClearAll();
            Check(!Cosmetics.ImportEquipped(equipBlob) && Cosmetics.GetEquipped(CosmeticSection.TAGS) == "",
                "cloud equipped blob cannot apply an item the player does not own");
            Check(Cosmetics.ImportOwnedCsv("tag_owner,hat_mtb,skin_colourwheel") &&
                  Cosmetics.ImportEquipped(equipBlob) && Cosmetics.ActiveTagId == Cosmetics.IdOwnerTag &&
                  Cosmetics.ActiveHatId == Cosmetics.IdMtbHelmet &&
                  Cosmetics.GetEquipped(CosmeticSection.SKIN) == Cosmetics.IdColourWheel &&
                  Mathf.Abs(Cosmetics.WheelHue - 0.33f) < 0.001f,
                "cloud equipped blob restores tag, hat, skin and hue once owned");
            Check(!Cosmetics.ImportEquipped(equipBlob), "second equipped import is a no-op");

            // ---- COSMETICS UI: side button, tabs, locked rows, buying, colour wheel ----
            Cosmetics.ClearAll();
            eco.ResetProgress();
            CosmeticsUI cosUi = Object.FindFirstObjectByType<CosmeticsUI>();
            Transform cosPanelT = hudRoot != null ? hudRoot.Find("COSMETICS_PANEL") : null;
            Check(cosUi != null && CosmeticsUI.Instance == cosUi && cosPanelT != null && cosUi.panel == cosPanelT.gameObject &&
                  cosUi.openButton != null && cosUi.closeButton != null && cosUi.cashText != null &&
                  cosUi.rows != null && cosUi.rows.Length == Cosmetics.Count &&
                  cosUi.tagsTab != null && cosUi.hatsTab != null && cosUi.skinTab != null &&
                  cosUi.hueRow != null && cosUi.hueSlider != null,
                "COSMETICS component + panel + side button + tabs + rows wired");
            Check(cosUi.openButton.GetComponentInChildren<Text>(true).text == "COSMETICS" &&
                  ((RectTransform)cosUi.openButton.transform).anchorMin.x >= 0.99f &&
                  ((RectTransform)cosUi.openButton.transform).anchoredPosition.x < 0f,
                "COSMETICS side button sits on the right edge of the HUD");
            Check(!cosPanelT.gameObject.activeSelf && !CosmeticsUI.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                "COSMETICS panel starts hidden");

            cosUi.openButton.onClick.Invoke();
            Check(cosUi.PanelOpen && CosmeticsUI.AnyModalOpen && CassNetworkUI.AnyModalOpen &&
                  CassNetworkUI.BlocksGameplay && Cursor.lockState == CursorLockMode.None && Cursor.visible &&
                  cosUi.cashText.text == "CASH  $0",
                "side button opens COSMETICS modal, frees cursor and blocks gameplay");
            Check(cosUi.ActiveSection == CosmeticSection.TAGS && cosUi.tagsContent.activeSelf &&
                  !cosUi.hatsContent.activeSelf && !cosUi.skinContent.activeSelf &&
                  ColorClose(cosUi.tagsTabImage.color, new Color(1f, 0.48f, 0.08f, 1f)) &&
                  ColorClose(cosUi.hatsTabImage.color, new Color(0.20f, 0.20f, 0.26f, 1f)),
                "COSMETICS opens on TAGS with orange active tab and grey inactive tabs");

            CosmeticsUI.Row ownerRow = FindCosRow(cosUi, Cosmetics.IdOwnerTag);
            CosmeticsUI.Row hatRow = FindCosRow(cosUi, Cosmetics.IdMtbHelmet);
            CosmeticsUI.Row redRow = FindCosRow(cosUi, "skin_red");
            CosmeticsUI.Row wheelRow = FindCosRow(cosUi, Cosmetics.IdColourWheel);
            Check(ownerRow.button != null && ownerRow.stateText.text == "LOCKED" &&
                  ownerRow.buttonLabel.text == "LOCKED" && !ownerRow.button.interactable &&
                  ownerRow.idText.text == "ID: " + Cosmetics.IdOwnerTag &&
                  ownerRow.nameText.text == "OWNER TAG",
                "unowned tag row reads LOCKED and shows its PlayFab id");
            Check(hatRow.button != null && hatRow.stateText.text == "$150" &&
                  hatRow.buttonLabel.text == "BUY" && !hatRow.button.interactable &&
                  redRow.stateText.text == "$100" && wheelRow.stateText.text == "$1,500" &&
                  !cosUi.hueRow.activeSelf,
                "unowned hat/skin rows show prices, BUY, and the hue row stays hidden");
            cosUi.hatsTab.onClick.Invoke();
            Check(cosUi.ActiveSection == CosmeticSection.HATS && cosUi.hatsContent.activeSelf &&
                  !cosUi.tagsContent.activeSelf && !cosUi.skinContent.activeSelf,
                "HATS tab shows only the hats content");
            cosUi.skinTab.onClick.Invoke();
            Check(cosUi.ActiveSection == CosmeticSection.SKIN && cosUi.skinContent.activeSelf &&
                  !cosUi.hatsContent.activeSelf && !cosUi.tagsContent.activeSelf,
                "SKIN tab shows only the skins content");
            cosUi.tagsTab.onClick.Invoke();
            Check(cosUi.ActiveSection == CosmeticSection.TAGS && cosUi.tagsContent.activeSelf,
                "TAGS tab returns to the tag rows");

            Check(Cosmetics.Grant(Cosmetics.IdOwnerTag) &&
                  ownerRow.stateText.text == "OWNED" && ownerRow.buttonLabel.text == "EQUIP" &&
                  ownerRow.button.interactable,
                "granted OWNER tag row switches to OWNED / EQUIP");
            ownerRow.button.onClick.Invoke();
            Check(Cosmetics.ActiveTagId == Cosmetics.IdOwnerTag &&
                  ownerRow.stateText.text == "WEARING" && ownerRow.buttonLabel.text == "UNEQUIP" &&
                  cosUi.statusText.text.Contains("WEARING OWNER TAG"),
                "tag row button equips OWNER and reports WEARING");
            ownerRow.button.onClick.Invoke();
            Check(Cosmetics.ActiveTagId == "" && ownerRow.stateText.text == "OWNED" &&
                  ownerRow.buttonLabel.text == "EQUIP" && cosUi.statusText.text.Contains("TOOK OFF"),
                "tag row button unequips OWNER again");

            eco.AddCash(2000);
            cosUi.Refresh();
            Check(hatRow.button.interactable && hatRow.buttonLabel.text == "BUY" && cosUi.cashText.text == "CASH  $2,000",
                "funded wallet enables the $150 helmet BUY row");
            hatRow.button.onClick.Invoke();
            Check(eco.Cash == 1850 && Cosmetics.IsOwned(Cosmetics.IdMtbHelmet) &&
                  hatRow.stateText.text == "OWNED" && hatRow.buttonLabel.text == "EQUIP" &&
                  cosUi.statusText.text.Contains("MTB HELMET UNLOCKED"),
                "helmet row buys through the UI, spends $150 and unlocks");
            hatRow.button.onClick.Invoke();
            Check(Cosmetics.ActiveHatId == Cosmetics.IdMtbHelmet &&
                  hatRow.stateText.text == "WEARING" && hatRow.buttonLabel.text == "UNEQUIP" &&
                  cosUi.statusText.text.Contains("WEARING MTB HELMET"),
                "helmet row equips after purchase");

            cosUi.skinTab.onClick.Invoke();
            Check(redRow.button.interactable && redRow.stateText.text == "$100" && redRow.buttonLabel.text == "BUY",
                "funded wallet enables the $100 red skin BUY row");
            redRow.button.onClick.Invoke();
            Check(eco.Cash == 1750 && Cosmetics.IsOwned("skin_red") && redRow.stateText.text == "OWNED" &&
                  redRow.buttonLabel.text == "EQUIP",
                "red skin row buys through the UI and spends $100");
            redRow.button.onClick.Invoke();
            Check(Cosmetics.GetEquipped(CosmeticSection.SKIN) == "skin_red" && Cosmetics.HasActiveSkin &&
                  ColorClose(Cosmetics.ActiveSkinColor, Cosmetics.Find("skin_red").skinColor) &&
                  redRow.stateText.text == "WEARING",
                "red skin row equips and applies its colour");
            Check(wheelRow.button.interactable && wheelRow.stateText.text == "$1,500" &&
                  wheelRow.buttonLabel.text == "BUY" && !cosUi.hueRow.activeSelf,
                "colour wheel row is buyable at $1,500 with the hue row hidden");
            wheelRow.button.onClick.Invoke();
            Check(eco.Cash == 250 && Cosmetics.IsOwned(Cosmetics.IdColourWheel) &&
                  cosUi.hueRow.activeSelf && wheelRow.stateText.text == "OWNED",
                "colour wheel purchase unlocks and reveals the hue slider");
            wheelRow.button.onClick.Invoke();
            Check(Cosmetics.GetEquipped(CosmeticSection.SKIN) == Cosmetics.IdColourWheel &&
                  cosUi.hueText.text.Contains("COLOUR WHEEL WORN"),
                "colour wheel row equips the wheel skin");
            cosUi.hueSlider.value = 120f;
            Check(Mathf.Abs(Cosmetics.WheelHue - 120f / 360f) < 0.001f &&
                  cosUi.hueText.text.Contains("HUE 120 DEG") &&
                  ColorClose(cosUi.huePreview.color, Color.HSVToRGB(120f / 360f, 0.78f, 0.95f)),
                "hue slider sets the live wheel hue and preview");

            // ---- PLAYER COSMETICS: tag canvas, MTB helmet and skin on the rider ----
            Check(Cosmetics.Equip(Cosmetics.IdOwnerTag) && Cosmetics.Equip(Cosmetics.IdMtbHelmet) &&
                  Cosmetics.Equip("skin_red"),
                "owner tag + helmet + red skin equipped for the 3D check");
            PlayerCosmetics pcos = Object.FindFirstObjectByType<PlayerCosmetics>();
            Check(pcos != null && pcos.modelRoot != null, "PLAYER carries a PlayerCosmetics renderer");
            if (pcos != null && pcos.modelRoot != null)
            {
                pcos.EnsureBuilt();
                pcos.Refresh(true);
                bool fpView = !pc.ThirdPerson || pc.ThirdPersonBlend < 0.25f;
                Check(pcos.TagVisible && pcos.TagShownText == "OWNER" &&
                      pcos.HelmetEquipped && pcos.HelmetVisible != fpView &&
                      pcos.HelmetHiddenFirstPerson == fpView &&
                      pcos.SkinApplied && ColorClose(pcos.ActiveSkinColorApplied, Cosmetics.Find("skin_red").skinColor),
                    "PlayerCosmetics shows OWNER tag, red skin, helmet " + (fpView ? "hidden in first person" : "visible in third person"));
                Transform cosRoot = pcos.modelRoot.Find("COSMETIC_ROOT");
                Check(cosRoot != null && cosRoot.Find("COSMETIC_MTB_HELMET") != null &&
                      cosRoot.Find("COSMETIC_MTB_HELMET").gameObject.activeSelf == !fpView &&
                      cosRoot.Find("COSMETIC_MTB_HELMET").GetComponentsInChildren<Renderer>(true).Length >= 4 &&
                      cosRoot.Find("COSMETIC_TAG_CANVAS") != null &&
                      cosRoot.Find("COSMETIC_TAG_CANVAS").gameObject.activeSelf,
                    "cosmetic root carries the helmet (third-person only) and tag canvas");
                Text tagT = cosRoot != null ? cosRoot.Find("COSMETIC_TAG_CANVAS/TAG_TEXT").GetComponent<Text>() : null;
                GradientTextEffect tagGrad = tagT != null ? tagT.GetComponent<GradientTextEffect>() : null;
                Check(tagT != null && tagT.font == pcos.tagFont && tagGrad != null &&
                      ColorClose(tagGrad.colorA, Cosmetics.Find(Cosmetics.IdOwnerTag).colorA) &&
                      ColorClose(tagGrad.colorB, Cosmetics.Find(Cosmetics.IdOwnerTag).colorB) &&
                      ColorClose(tagGrad.colorC, Cosmetics.Find(Cosmetics.IdOwnerTag).colorC),
                    "tag text uses the Gorilla Tag font + OWNER gradient");
                pcos.EnsureBuilt();
                int cosRoots = 0;
                foreach (Transform child in pcos.modelRoot) if (child.name == "COSMETIC_ROOT") cosRoots++;
                Check(cosRoots == 1, "PlayerCosmetics builds exactly one COSMETIC_ROOT");
                Check(Cosmetics.Equip(Cosmetics.IdColourWheel), "colour wheel equips for the skin check");
                Cosmetics.WheelHue = 0.5f;
                pcos.Refresh(true);
                Check(ColorClose(pcos.ActiveSkinColorApplied, Color.HSVToRGB(0.5f, 0.78f, 0.95f)),
                    "PlayerCosmetics applies the live colour-wheel hue");
                Cosmetics.Unequip(CosmeticSection.TAGS);
                Cosmetics.Unequip(CosmeticSection.HATS);
                Cosmetics.Unequip(CosmeticSection.SKIN);
                pcos.Refresh(true);
                Check(!pcos.TagVisible && !pcos.HelmetVisible && !pcos.SkinApplied,
                    "unequipping all cosmetics hides tag, helmet and skin");
            }
            Check(CosmeticsUI.CloseModalOnEscape() && !cosUi.PanelOpen && !CosmeticsUI.AnyModalOpen &&
                  !CassNetworkUI.BlocksGameplay && !Cursor.visible,
                "ESC closes COSMETICS, clears modal block and relocks the cursor");
            cosUi.openButton.onClick.Invoke();
            cosUi.closeButton.onClick.Invoke();
            Check(!cosUi.PanelOpen && !CosmeticsUI.AnyModalOpen, "COSMETICS close button closes the panel");

            // ---- QUESTS: daily / weekly / all-time, rewards, rollover, cloud blob ----
            Quests.ClearAll();
            eco.ResetProgress();
            Check(Quests.DailyPool.Length == 12 && Quests.WeeklyPool.Length == 6 &&
                  Quests.AllTimeDefs.Length == 5 && Quests.DailySlots == 3 && Quests.AllTimeLevels == 5,
                "quest pools: 12 daily, 6 weekly, 5 all-time x 5 levels");
            bool dailyDefsOk = Quests.DailyPool.Length == 12;
            for (int i = 0; i < Quests.DailyPool.Length; i++)
            {
                QuestDef d = Quests.DailyPool[i];
                dailyDefsOk &= !d.allTime && d.target > 0f && (d.rewardCash > 0 || d.rewardLevels > 0);
            }
            bool weeklyDefsOk = Quests.WeeklyPool.Length == 6;
            for (int i = 0; i < Quests.WeeklyPool.Length; i++)
            {
                QuestDef d = Quests.WeeklyPool[i];
                weeklyDefsOk &= !d.allTime && d.target > 0f && (d.rewardCash > 0 || d.rewardLevels > 0);
            }
            bool allTimeDefsOk = Quests.AllTimeDefs.Length == 5;
            for (int i = 0; i < Quests.AllTimeDefs.Length; i++)
            {
                QuestDef d = Quests.AllTimeDefs[i];
                allTimeDefsOk &= d.allTime && d.levels != null && d.levels.Length == 5 &&
                                 d.levelCash != null && d.levelCash.Length == 5;
                for (int l = 1; d.levels != null && l < d.levels.Length; l++)
                    allTimeDefsOk &= d.levels[l] > d.levels[l - 1];
            }
            Check(dailyDefsOk && weeklyDefsOk && allTimeDefsOk,
                "every quest def has a target, a reward, and five ascending all-time levels");
            Check(Quests.DailyPool[0].RewardLabel == "+$150" && Quests.WeeklyPool[1].RewardLabel == "+2 LEVELS",
                "quest reward labels read +$150 and +2 LEVELS");
            Check(Quests.ProgressText(QuestMetric.DistanceMeters, 1500f, 3000f) == "1.5 / 3 KM" &&
                  Quests.ProgressText(QuestMetric.CashEarned, 500f, 1000f) == "$500 / $1,000" &&
                  Quests.ProgressText(QuestMetric.TopSpeedMps, 20f, 25f) == "72 / 90 KM/H",
                "quest progress text formats distance, cash and speed");

            QuestCard[] qd = Quests.GetDailyCards();
            QuestCard qw = Quests.GetWeeklyCard();
            AllTimeCard[] qa = Quests.GetAllTimeCards();
            bool distinctDaily = qd.Length == 3;
            for (int i = 0; i < qd.Length; i++)
            {
                distinctDaily &= qd[i].def != null && !qd[i].done && qd[i].progress <= 0.001f;
                for (int j = i + 1; j < qd.Length; j++)
                    distinctDaily &= qd[i].def != null && qd[j].def != null && qd[i].def.id != qd[j].def.id;
            }
            Check(distinctDaily, "fresh quest state rolls 3 distinct active daily quests at 0 progress");
            Check(qw.def != null && qw.def.target > 0f && !qw.done && qw.progress <= 0.001f,
                "fresh quest state rolls one active weekly quest");
            bool allTimeFresh = qa.Length == 5;
            for (int i = 0; i < qa.Length; i++)
            {
                allTimeFresh &= qa[i].def != null && qa[i].level == 0 && !qa[i].maxed &&
                                Mathf.Approximately(qa[i].target, qa[i].def.levels[0]) &&
                                Mathf.Abs(qa[i].current) <= 0.001f;
            }
            Check(allTimeFresh, "fresh quest state starts every all-time quest at level 1/5");

            // Daily reward maths: drive a day that rolled an XP daily. XP has no
            // all-time counterpart, so the wallet delta is exactly the daily reward.
            QuestState qState = JsonUtility.FromJson<QuestState>(Quests.ExportStateJson());
            int baseDay = qState.dayIndex, baseWeek = qState.weekIndex;
            int xpDaily = -1;
            QuestCard[] xpCards = null;
            for (int d = 0; d < 45 && xpDaily < 0; d++)
            {
                Quests.DebugForceDay(baseDay + d, baseWeek);
                QuestCard[] probe = Quests.GetDailyCards();
                for (int i = 0; i < probe.Length; i++)
                {
                    if (probe[i].def != null && probe[i].def.metric == QuestMetric.XpEarned)
                    {
                        xpDaily = i;
                        xpCards = probe;
                        break;
                    }
                }
            }
            Check(xpDaily >= 0 && xpCards != null, "found a daily XP quest for exact reward check");
            if (xpDaily >= 0 && xpCards != null)
            {
                eco.ResetProgress();
                int qLvl0 = eco.Level;
                int qCash0 = eco.Cash;
                float qXp0 = eco.Xp;
                QuestDef def = xpCards[xpDaily].def;
                DriveQuestMetric(def.metric, def.target);
                QuestCard done = Quests.GetDailyCards()[xpDaily];
                int expectedCash = def.rewardCash + LevelUpCash(qLvl0, def.rewardLevels);
                Check(done.done && done.progress >= def.target && eco.Level == qLvl0 + def.rewardLevels &&
                      eco.Cash == qCash0 + expectedCash && Mathf.Abs(eco.Xp - (qXp0 + def.rewardXp)) < 0.01f,
                    "daily completion pays exactly " + def.RewardLabel + " cash=" + eco.Cash +
                    " level=" + eco.Level);
            }

            QuestState rollFrom = JsonUtility.FromJson<QuestState>(Quests.ExportStateJson());
            DriveQuestMetric(QuestMetric.WheelieSeconds, 1f);
            DriveQuestMetric(QuestMetric.Tricks, 1f);
            DriveQuestMetric(QuestMetric.DistanceMeters, 10f);
            DriveQuestMetric(QuestMetric.CashEarned, 10f);
            DriveQuestMetric(QuestMetric.TopSpeedMps, 5f);
            DriveQuestMetric(QuestMetric.XpEarned, 10f);
            DriveQuestMetric(QuestMetric.WheelieCount, 1f);
            bool dailyProgressed = false;
            QuestCard[] progressed = Quests.GetDailyCards();
            for (int i = 0; i < progressed.Length; i++) dailyProgressed |= progressed[i].progress > 0f;
            Check(dailyProgressed, "riding activity advances the active daily quests");
            Quests.DebugForceDay(rollFrom.dayIndex + 1, rollFrom.weekIndex);
            QuestCard[] rolled = Quests.GetDailyCards();
            bool rolledOk = rolled.Length == 3;
            for (int i = 0; i < rolled.Length; i++)
                rolledOk &= rolled[i].def != null && !rolled[i].done && rolled[i].progress <= 0.001f;
            Check(rolledOk && Quests.GetWeeklyCard().def != null,
                "next day re-rolls 3 fresh daily quests at 0 progress and keeps the weekly quest");

            // Weekly reward maths: find a week whose weekly is XP and whose dailies
            // are not XP, so nothing else pays during the drive.
            QuestState wBase = JsonUtility.FromJson<QuestState>(Quests.ExportStateJson());
            int wDay = wBase.dayIndex, wWeek = wBase.weekIndex;
            bool weeklyFound = false;
            for (int w = 0; w < 30; w++)
            {
                Quests.DebugForceDay(wDay, wWeek + w);
                QuestCard[] dprobe = Quests.GetDailyCards();
                bool dailyXp = false;
                for (int i = 0; i < dprobe.Length; i++)
                    dailyXp |= dprobe[i].def != null && dprobe[i].def.metric == QuestMetric.XpEarned;
                QuestCard wp = Quests.GetWeeklyCard();
                if (!dailyXp && wp.def != null && wp.def.metric == QuestMetric.XpEarned)
                {
                    weeklyFound = true;
                    break;
                }
            }
            Check(weeklyFound, "found a weekly XP quest for exact reward check");
            if (weeklyFound)
            {
                eco.ResetProgress();
                int qLvl0 = eco.Level;
                int qCash0 = eco.Cash;
                QuestDef wd = Quests.GetWeeklyCard().def;
                DriveQuestMetric(wd.metric, wd.target);
                QuestCard done = Quests.GetWeeklyCard();
                int expectedCash = wd.rewardCash + LevelUpCash(qLvl0, wd.rewardLevels);
                Check(done.done && eco.Level == qLvl0 + wd.rewardLevels && eco.Cash == qCash0 + expectedCash,
                    "weekly completion pays exactly " + wd.RewardLabel + " cash=" + eco.Cash +
                    " level=" + eco.Level);
                QuestState wRoll = JsonUtility.FromJson<QuestState>(Quests.ExportStateJson());
                Quests.DebugForceDay(wRoll.dayIndex, wRoll.weekIndex + 1);
                QuestCard next = Quests.GetWeeklyCard();
                Check(next.def != null && !next.done && next.progress <= 0.001f && next.target > 0f,
                    "next week re-rolls one fresh weekly quest at 0 progress");
            }

            // All-time quests: 5 levels each, with the two tag unlocks at level 5.
            Quests.ClearAll();
            Cosmetics.ClearAll();
            eco.ResetProgress();
            Quests.TickRide(1800f, 0f, true);
            AllTimeCard[] atWheel = Quests.GetAllTimeCards();
            int wheelIdx = -1;
            for (int i = 0; i < atWheel.Length; i++) if (atWheel[i].def.id == "at_wheelies") wheelIdx = i;
            Check(wheelIdx >= 0 && atWheel[wheelIdx].level == 5 && atWheel[wheelIdx].maxed &&
                  Cosmetics.IsOwned(Cosmetics.IdIronLegs) && Cosmetics.IsOwned(Cosmetics.IdWheelieLegend),
                "WHEELIES all-time level 5 unlocks IRON LEGS (and 150 s WHEELIE LEGEND)");
            Quests.ClearAll();
            Cosmetics.ClearAll();
            eco.ResetProgress();
            Quests.TickRide(20000f, 5f, false);
            AllTimeCard[] atDist = Quests.GetAllTimeCards();
            int distIdx = -1;
            for (int i = 0; i < atDist.Length; i++) if (atDist[i].def.id == "at_distance") distIdx = i;
            Check(distIdx >= 0 && atDist[distIdx].level == 5 && atDist[distIdx].maxed &&
                  Cosmetics.IsOwned(Cosmetics.IdRoadKing),
                "DISTANCE all-time level 5 unlocks ROAD KING");
            Quests.ClearAll();
            Cosmetics.ClearAll();
            Quests.TickRide(100f, 0f, true);
            Check(!Cosmetics.IsOwned(Cosmetics.IdWheelieLegend), "100 s wheelie does not unlock WHEELIE LEGEND");
            Quests.EndWheelieStreak();
            Quests.TickRide(100f, 0f, true);
            Check(!Cosmetics.IsOwned(Cosmetics.IdWheelieLegend), "EndWheelieStreak resets the 150 s continuous timer");
            Quests.TickRide(50f, 0f, true);
            Check(Cosmetics.IsOwned(Cosmetics.IdWheelieLegend) && Quests.CurrentWheelieStreak >= 149.9f,
                "one continuous 150 s wheelie unlocks WHEELIE LEGEND");

            // Quest state survives a cloud export/import and rejects malformed data.
            Quests.ClearAll();
            eco.ResetProgress();
            for (int i = 0; i < 5; i++) Quests.AddTrick();
            Quests.AddEarned(500f, 600f);
            string questBlob = Quests.ExportStateJson();
            AllTimeCard[] atBefore = Quests.GetAllTimeCards();
            int trickIdx = -1;
            for (int i = 0; i < atBefore.Length; i++) if (atBefore[i].def.id == "at_tricks") trickIdx = i;
            Check(trickIdx >= 0 && atBefore[trickIdx].level >= 1, "TRICKSTER all-time level 1 advances on 5 tricks");
            Quests.ClearAll();
            Check(Quests.ImportStateJson(questBlob) && Quests.Lifetime(QuestMetric.Tricks) >= 5f &&
                  Quests.Lifetime(QuestMetric.CashEarned) >= 500f && Quests.Lifetime(QuestMetric.XpEarned) >= 600f,
                "cloud quest blob restores lifetime tricks, cash and XP");
            AllTimeCard[] atAfter = Quests.GetAllTimeCards();
            Check(trickIdx >= 0 && atAfter[trickIdx].level >= 1, "cloud quest blob restores all-time levels");
            Check(!Quests.ImportStateJson(questBlob) && !Quests.ImportStateJson("not-json"),
                "second import is a no-op and malformed quest JSON is rejected");

            // ---- QUESTS UI: side button, tabs, cards, modal handoff and ESC ----
            Quests.ClearAll();
            eco.ResetProgress();
            QuestsUI questsUi = Object.FindFirstObjectByType<QuestsUI>();
            Transform questsPanelT = hudRoot != null ? hudRoot.Find("QUESTS_PANEL") : null;
            Check(questsUi != null && QuestsUI.Instance == questsUi && questsPanelT != null &&
                  questsUi.panel == questsPanelT.gameObject && questsUi.openButton != null &&
                  questsUi.closeButton != null && questsUi.dailyCards != null && questsUi.dailyCards.Length == 3 &&
                  questsUi.weeklyCard.root != null && questsUi.allTimeCards != null &&
                  questsUi.allTimeCards.Length == 5,
                "QUESTS component + panel + side button + 3 daily / 1 weekly / 5 all-time cards wired");
            Check(questsUi.openButton.GetComponentInChildren<Text>(true).text == "QUESTS" &&
                  ((RectTransform)questsUi.openButton.transform).anchorMin.x >= 0.99f &&
                  ((RectTransform)questsUi.openButton.transform).anchoredPosition.x < 0f,
                "QUESTS side button sits on the right edge of the HUD");
            Check(!questsPanelT.gameObject.activeSelf && !QuestsUI.AnyModalOpen,
                "QUESTS panel starts hidden");
            questsUi.openButton.onClick.Invoke();
            Check(questsUi.PanelOpen && QuestsUI.AnyModalOpen && CassNetworkUI.AnyModalOpen &&
                  CassNetworkUI.BlocksGameplay && Cursor.lockState == CursorLockMode.None && Cursor.visible &&
                  questsUi.ActiveTab == QuestsUI.Tab.DAILY && questsUi.dailyContent.activeSelf &&
                  !questsUi.weeklyContent.activeSelf && !questsUi.allTimeContent.activeSelf,
                "QUESTS opens on DAILY and blocks gameplay");
            QuestCard[] qdUi = Quests.GetDailyCards();
            Check(questsUi.dailyCards[0].root.activeSelf && questsUi.dailyCards[0].title.text == qdUi[0].def.title &&
                  questsUi.dailyCards[0].progress.text == Quests.ProgressText(qdUi[0].def.metric, qdUi[0].progress, qdUi[0].target) &&
                  questsUi.dailyCards[0].reward.text == "REWARD  " + qdUi[0].def.RewardLabel &&
                  questsUi.dailyCards[0].state.text == "ACTIVE" &&
                  ColorClose(questsUi.dailyTabImage.color, new Color(1f, 0.48f, 0.08f, 1f)),
                "DAILY tab paints the live quest title, progress, reward and ACTIVE state");
            questsUi.weeklyTab.onClick.Invoke();
            QuestCard qwUi = Quests.GetWeeklyCard();
            Check(questsUi.ActiveTab == QuestsUI.Tab.WEEKLY && questsUi.weeklyContent.activeSelf &&
                  !questsUi.dailyContent.activeSelf && !questsUi.allTimeContent.activeSelf &&
                  questsUi.weeklyCard.root.activeSelf && questsUi.weeklyCard.title.text == qwUi.def.title &&
                  questsUi.weeklyCard.reward.text == "REWARD  " + qwUi.def.RewardLabel &&
                  questsUi.weeklyCard.state.text == "THIS WEEK",
                "WEEKLY tab shows the single live weekly quest and its reward");
            questsUi.allTimeTab.onClick.Invoke();
            AllTimeCard[] atUi = Quests.GetAllTimeCards();
            bool allTimeUiOk = questsUi.ActiveTab == QuestsUI.Tab.ALLTIME && questsUi.allTimeContent.activeSelf &&
                               !questsUi.dailyContent.activeSelf && !questsUi.weeklyContent.activeSelf;
            for (int i = 0; i < questsUi.allTimeCards.Length && i < atUi.Length; i++)
            {
                allTimeUiOk &= questsUi.allTimeCards[i].root.activeSelf &&
                               questsUi.allTimeCards[i].title.text == atUi[i].def.title &&
                               questsUi.allTimeCards[i].state.text == "LEVEL 1/5";
            }
            Check(allTimeUiOk && questsUi.allTimeCards[0].reward.text.Contains("NEXT: +$100") &&
                  questsUi.allTimeCards[0].progress.text.Contains("S"),
                "ALL-TIME tab shows five LEVEL 1/5 cards with next-level cash");
            cosUi.openButton.onClick.Invoke();
            Check(!questsUi.PanelOpen && cosUi.PanelOpen && !QuestsUI.AnyModalOpen && CosmeticsUI.AnyModalOpen,
                "opening COSMETICS closes the QUESTS modal");
            questsUi.openButton.onClick.Invoke();
            Check(questsUi.PanelOpen && !cosUi.PanelOpen && !CosmeticsUI.AnyModalOpen,
                "opening QUESTS closes the COSMETICS modal");
            Check(QuestsUI.CloseModalOnEscape() && !questsUi.PanelOpen && !QuestsUI.AnyModalOpen &&
                  !CassNetworkUI.BlocksGameplay && !Cursor.visible,
                "ESC closes QUESTS, clears modal block and relocks the cursor");
            questsUi.openButton.onClick.Invoke();
            questsUi.closeButton.onClick.Invoke();
            Check(!questsUi.PanelOpen && !QuestsUI.AnyModalOpen, "QUESTS close button closes the panel");

            // ---- PLAYFAB: cloud keys, cosmetics restore, inventory + CS balance ----
            Cosmetics.ClearAll();
            Quests.ClearAll();
            PlayerPrefs.DeleteKey(CassNetwork.OwnerFlagPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.CashMirrorPrefKey);
            Check(Cosmetics.Grant(Cosmetics.IdMtbHelmet) && Cosmetics.Equip(Cosmetics.IdMtbHelmet),
                "cloud payload test owns + equips the MTB helmet");
            Cosmetics.WheelHue = 0.25f;
            PlayerPrefs.SetInt(CassNetwork.CashMirrorPrefKey, 123);
            ScooterUpgrades.ClearAll();
            ScooterUpgrades.Grant("motor_spindtend");
            ScooterUpgrades.SetEquippedCount("motor_spindtend", 2);
            Dictionary<string, string> cloudPayload = CassNetwork.BuildCloudSaveData(456, 3, 7.5f);
            Check(cloudPayload.Count == 9 &&
                  cloudPayload[CassNetwork.CloudCashKey] == "456" &&
                  cloudPayload[CassNetwork.CloudLevelKey] == "3" &&
                  cloudPayload[CassNetwork.CloudXpKey] == "7.5" &&
                  cloudPayload[CassNetwork.CloudCashMirrorKey] == "123" &&
                  cloudPayload[CassNetwork.CloudCosmeticsKey] == Cosmetics.IdMtbHelmet &&
                  cloudPayload[CassNetwork.CloudCosmeticEquipKey] == "|" + Cosmetics.IdMtbHelmet + "||0.25" &&
                  cloudPayload[CassNetwork.CloudUpgradeEquipKey] == "motor_spindtend:2" &&
                  cloudPayload[CassNetwork.CloudQuestsKey].Contains("dayIndex"),
                "cloud save payload carries cash/level/xp/upgrades/upgradeequip/cashmirror/cosmetics/equip/quests");

            // PlayFab restore of parts + fitted build from user data (owned first, then build).
            ScooterUpgrades.ClearAll();
            Dictionary<string, UserDataRecord> buildCloud = new Dictionary<string, UserDataRecord>
            {
                { CassNetwork.CloudUpgradesKey, new UserDataRecord { Value = "ctrl_vesc,motor_spindtend,batt_84v" } },
                { CassNetwork.CloudUpgradeEquipKey, new UserDataRecord { Value = "ctrl_vesc:2,batt_84v:1,motor_spindtend:2" } }
            };
            int buildLoadsBefore = net.CloudLoadSuccesses;
            InvokeArgs(onCloudDataLoaded, net, new GetUserDataResult { Data = buildCloud });
            Check(net.CloudLoadSuccesses == buildLoadsBefore + 1 && ScooterUpgrades.OwnedCount == 3 &&
                  ScooterUpgrades.IsEquipped("ctrl_vesc") && ScooterUpgrades.IsEquipped("batt_84v") &&
                  ScooterUpgrades.IsEquipped("motor_spindtend") &&
                  ScooterUpgrades.EquippedCount(UpgradeSection.CONTROLLER) == 2 &&
                  ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) == 2 &&
                  ScooterUpgrades.EquippedSlotCount == 3 &&
                  Mathf.Abs(ScooterUpgrades.AccelerationBonus - 1.40f) < 0.0001f &&
                  Mathf.Abs(ScooterUpgrades.SpeedBonus - 1.40f) < 0.0001f,
                "PlayFab user data restores owned parts + fitted build (VESC pair + SPINDTEND pair + 84V)");
            ScooterUpgrades.ClearAll();

            Cosmetics.ClearAll();
            Quests.ClearAll();
            string questCloud = Quests.ExportStateJson();
            Dictionary<string, UserDataRecord> cosCloud = new Dictionary<string, UserDataRecord>
            {
                { "cosmetics", new UserDataRecord { Value = "tag_owner,hat_mtb,skin_red" } },
                { "cosmeticequip", new UserDataRecord { Value = "tag_owner|hat_mtb|skin_red|0.42" } },
                { "owner", new UserDataRecord { Value = "1" } },
                { "quests", new UserDataRecord { Value = questCloud } }
            };
            int loadsBeforeCos = net.CloudLoadSuccesses;
            InvokeArgs(onCloudDataLoaded, net, new GetUserDataResult { Data = cosCloud });
            Check(net.CloudLoadSuccesses == loadsBeforeCos + 1 &&
                  Cosmetics.IsOwned(Cosmetics.IdOwnerTag) && Cosmetics.IsOwned(Cosmetics.IdMtbHelmet) &&
                  Cosmetics.IsOwned("skin_red") && Cosmetics.ActiveTagId == Cosmetics.IdOwnerTag &&
                  Cosmetics.ActiveHatId == Cosmetics.IdMtbHelmet &&
                  Cosmetics.GetEquipped(CosmeticSection.SKIN) == "skin_red" &&
                  Mathf.Abs(Cosmetics.WheelHue - 0.42f) < 0.001f,
                "PlayFab user data restores owner grant, cosmetics CSV and equipped blob");

            eco.ResetProgress();
            eco.AddCash(500);
            PlayerPrefs.SetInt(CassNetwork.CashMirrorPrefKey, 500);
            Cosmetics.ClearAll();
            int grantsBeforeInv = net.InventoryGrants;
            int readsBeforeInv = net.CurrencyBalanceReads;
            MethodInfo onInventoryLoaded = typeof(CassNetwork).GetMethod("OnInventoryLoaded", BindingFlags.NonPublic | BindingFlags.Instance);
            GetUserInventoryResult inv1 = new GetUserInventoryResult
            {
                Inventory = new List<ItemInstance>
                {
                    new ItemInstance { ItemId = Cosmetics.IdOwnerTag },
                    new ItemInstance { ItemId = Cosmetics.IdMtbHelmet },
                    new ItemInstance { ItemId = "not_a_cosmetic" }
                },
                VirtualCurrency = new Dictionary<string, int> { { CassNetwork.CashCurrencyCode, 800 } }
            };
            InvokeArgs(onInventoryLoaded, net, inv1);
            Check(net.InventoryGrants == grantsBeforeInv + 2 &&
                  Cosmetics.IsOwned(Cosmetics.IdOwnerTag) && Cosmetics.IsOwned(Cosmetics.IdMtbHelmet) &&
                  !Cosmetics.IsOwned("not_a_cosmetic") && eco.Cash == 800 &&
                  PlayerPrefs.GetInt(CassNetwork.CashMirrorPrefKey, -1) == 800 &&
                  net.LastCashBalance == 800 && net.CurrencyBalanceReads == readsBeforeInv + 1 &&
                  net.CashSyncStatus == "CS BALANCE 800",
                "PlayFab inventory grants unlock cosmetics and folds the CS grant into the wallet");
            GetUserInventoryResult inv2 = new GetUserInventoryResult
            {
                Inventory = new List<ItemInstance>(),
                VirtualCurrency = new Dictionary<string, int> { { CassNetwork.CashCurrencyCode, 650 } }
            };
            InvokeArgs(onInventoryLoaded, net, inv2);
            Check(eco.Cash == 650 && PlayerPrefs.GetInt(CassNetwork.CashMirrorPrefKey, -1) == 650 &&
                  net.LastCashBalance == 650,
                "a lower PlayFab CS balance subtracts the mirror delta from the wallet");
            InvokeArgs(onInventoryLoaded, net, new GetUserInventoryResult
            {
                Inventory = new List<ItemInstance>(),
                VirtualCurrency = new Dictionary<string, int>()
            });
            Check(net.CashSyncStatus == "CS NO BALANCE YET",
                "missing CS balance reports CS NO BALANCE YET");

            PlayerPrefs.DeleteKey(CassNetwork.CashMirrorPrefKey);
            PlayerPrefs.DeleteKey(CassNetwork.OwnerFlagPrefKey);
            eco.ResetProgress();
            Cosmetics.ClearAll();
            Quests.ClearAll();

            // ---- VICINITY radar minimap + M full CITY MAP overlay + remote player markers ----
            Check(mini != null && mini.mapImage != null && mini.headerText != null && mini.footerText != null &&
                  mini.fullMapRoot != null && mini.fullMapImage != null && mini.fullMapFooter != null && mini.fullMapHint != null,
                "MINIMAP radar widget + M full-map overlay wired under HUD_CANVAS");
            if (mini != null && mini.mapImage != null && mini.headerText != null && mini.footerText != null &&
                mini.fullMapRoot != null && mini.fullMapImage != null && mini.fullMapFooter != null && mini.fullMapHint != null && net != null)
            {
                RectTransform miniRt = (RectTransform)mini.transform;
                Check(mini.transform.parent != null && mini.transform.parent.name == "HUD_CANVAS" &&
                      miniRt.anchorMin == Vector2.zero && miniRt.anchorMax == Vector2.zero && miniRt.pivot == Vector2.zero,
                    "MINIMAP anchored to the bottom-left corner of the HUD pos=" + miniRt.anchoredPosition.ToString("0"));
                int miniIdx = mini.transform.GetSiblingIndex();
                Transform roomPanelT = mini.transform.parent.Find("ROOM_PANEL");
                Transform pauseT = mini.transform.parent.Find("PAUSE_MENU");
                int panelIdx = roomPanelT != null ? roomPanelT.GetSiblingIndex() : int.MaxValue;
                int pauseIdx = pauseT != null ? pauseT.GetSiblingIndex() : int.MaxValue;
                Check(miniIdx < panelIdx && miniIdx < pauseIdx, "MINIMAP draws behind room/chat panels and pause menu sibling=" + miniIdx + " room=" + panelIdx + " pause=" + pauseIdx);
                Transform fullMapT = mini.fullMapRoot.transform;
                int fullIdx = fullMapT.GetSiblingIndex();
                Check(fullMapT.parent == mini.transform.parent && fullIdx > miniIdx && fullIdx < panelIdx && fullIdx < pauseIdx,
                    "FULLMAP overlay sits above radar HUD and behind room/chat + pause menu sibling=" + fullIdx);
                Check(!mini.FullMapOpen && !mini.fullMapRoot.activeSelf, "FULLMAP overlay starts hidden until M");
                Check(mini.player != null && mini.network != null && net.positionSource != null,
                    "MINIMAP wired to local player + CassNetwork wired to positionSource");
                Check(mini.texWidth == 1024 && mini.texHeight == 578 && mini.radarSize == 320 &&
                      Mathf.Approximately(mini.radarRadiusMeters, 70f),
                    "MINIMAP raster 1024x578 + circular radar 320px at 70 m radius");
                Check(mini.MapTexture != null && mini.mapImage.texture == mini.MapTexture &&
                      mini.MapTexture.width == mini.radarSize && mini.MapTexture.height == mini.radarSize &&
                      mini.MapTexture.width != mini.texWidth,
                    "MINIMAP widget shows the 320x320 radar texture, not the full raster");
                Check(mini.FullMapTexture != null && mini.fullMapImage.texture == mini.FullMapTexture &&
                      mini.FullMapTexture.width == mini.texWidth && mini.FullMapTexture.height == mini.texHeight,
                    "FULLMAP overlay is bound to the 1024x578 full raster");
                Check(mini.headerText.text == "VICINITY" && mini.fullMapHint.text.Contains("M") && mini.fullMapHint.text.Contains("ESC"),
                    "radar header VICINITY + full map M/ESC hint");

                // Park the rider on a known road point so radar samples are deterministic, then put them back.
                Vector3 prevPos = pc.transform.position;
                pc.transform.position = new Vector3(20f, prevPos.y, -10f);
                Invoke(miniUpdate, mini);
                mini.Redraw();
                Check(mini.RemoteMarkerCount == 0 && mini.TotalPlayers == 1 && mini.footerText.text == "SOLO",
                    "MINIMAP solo shows local rider only footer=" + mini.footerText.text + " total=" + mini.TotalPlayers);

                // Radar: transparent corners, orange rim, local rider arrow at centre, road + block terrain around the rider.
                int radarC = mini.radarSize / 2;
                Color32 radarCorner = Texel(mini.MapTexture, new Vector2(1f, 1f));
                Color32 radarRim = Texel(mini.MapTexture, new Vector2(radarC, 4f));
                Color32 radarCentre = Texel(mini.MapTexture, new Vector2(radarC, radarC));
                Vector2 centerCheck = mini.WorldToRadar(pc.transform.position.x, pc.transform.position.z);
                Check(radarCorner.a == 0 && Vector2.Distance(centerCheck, new Vector2(radarC, radarC)) < 0.6f,
                    "MINIMAP radar has transparent corners and centres on the rider cornerA=" + radarCorner.a + " centre=" + centerCheck.ToString("0.0"));
                int radarRimOrange = 0;
                for (int y = 0; y < mini.radarSize; y++)
                for (int x = 0; x < mini.radarSize; x++)
                {
                    Color32 p = Texel(mini.MapTexture, new Vector2(x, y));
                    if (p.a == 255 && p.r > 240 && p.g > 110 && p.g < 150 && p.b < 60) radarRimOrange++;
                }
                Check(radarRimOrange > 500,
                    "MINIMAP radar rim is lit orange rimPx=" + radarRimOrange);
                bool orangeArrow = false;
                for (int dy = -16; dy <= 16 && !orangeArrow; dy++)
                for (int dx = -16; dx <= 16 && !orangeArrow; dx++)
                {
                    int px = Mathf.Clamp(radarC + dx, 0, mini.radarSize - 1), py = Mathf.Clamp(radarC + dy, 0, mini.radarSize - 1);
                    Color32 c = Texel(mini.MapTexture, new Vector2(px, py));
                    if (c.r > 240 && c.g > 105 && c.g < 140 && c.b < 40) orangeArrow = true;
                }
                Check(radarCentre.a > 200 && radarCentre.r > 230 && radarCentre.g > 200 && radarCentre.b > 200 && orangeArrow,
                    "MINIMAP radar local rider arrow sits at centre px=" + radarCentre + " orange=" + orangeArrow);
                Color32 radarRoad = Texel(mini.MapTexture, mini.WorldToRadar(10f, -13f));
                Color32 radarBlock = Texel(mini.MapTexture, mini.WorldToRadar(20f, 0f));
                Check(radarRoad.a == 255 && radarRoad.r >= 45 && radarRoad.r <= 85 && radarRoad.b >= 60 && radarRoad.b > radarRoad.g &&
                      radarBlock.a == 255 && radarBlock.r > 100 && radarBlock.r > radarBlock.b + 40,
                    "MINIMAP radar terrain samples nearby asphalt + spawn block roof roadPx=" + radarRoad + " blockPx=" + radarBlock);

                // M toggles the full city map; ESC closes the full map before pause can fire.
                Step(1, new KeyboardState(Key.M));
                Invoke(miniUpdate, mini);
                Step(1, new KeyboardState());
                Invoke(miniUpdate, mini);
                Check(mini.FullMapOpen && mini.fullMapRoot.activeSelf && mini.fullMapImage.texture == mini.FullMapTexture,
                    "M key opens the full CITY MAP overlay");
                Step(1, new KeyboardState(Key.M));
                Invoke(miniUpdate, mini);
                Step(1, new KeyboardState());
                Invoke(miniUpdate, mini);
                Check(!mini.FullMapOpen && !mini.fullMapRoot.activeSelf, "M key closes the full CITY MAP overlay");
                mini.SetFullMapOpen(true);
                mini.Redraw();
                Check(mini.FullMapOpen && CassMinimap.AnyFullMapOpen && mini.fullMapImage.texture == mini.FullMapTexture,
                    "SetFullMapOpen(true) shows the overlay and exposes AnyFullMapOpen");
                MethodInfo pauseUpdate = typeof(PauseMenu).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                Step(1, new KeyboardState(Key.Escape));
                if (pauseUpdate != null) pauseUpdate.Invoke(pause, null);
                Step(1, new KeyboardState());
                if (pauseUpdate != null) pauseUpdate.Invoke(pause, null);
                Check(pauseUpdate != null && !mini.FullMapOpen && !CassMinimap.AnyFullMapOpen && !PauseMenu.IsPaused,
                    "ESC closes the full map before pause and leaves gameplay unpaused");
                mini.SetFullMapOpen(true);
                mini.Redraw();

                // Full city raster (1024x578): roads, blocks, river, curved highways, bridges, offroad hills.
                Check(Mathf.Approximately(mini.worldMinX, CassWorldLayout.GroundXMin) && Mathf.Approximately(mini.worldMaxX, CassWorldLayout.GroundXMax) &&
                      Mathf.Approximately(mini.worldMinZ, CassWorldLayout.GroundZMin) && Mathf.Approximately(mini.worldMaxZ, CassWorldLayout.GroundZMax) &&
                      mini.texWidth == 1024 && mini.texHeight == 578,
                    "MINIMAP extents match expanded world tex=" + mini.texWidth + "x" + mini.texHeight);
                Texture2D fullTex = mini.FullMapTexture;
                Color32 roadCol = Texel(fullTex, mini.WorldToTexture(2f, 14f));
                Color32 blockCol = Texel(fullTex, mini.WorldToTexture(20f, 80f));
                Check(roadCol.r >= 50 && roadCol.b >= 60 && blockCol.g > blockCol.r + 10 && blockCol.r < 45,
                    "FULLMAP draws roads and suburban blocks roadPx=" + roadCol + " blockPx=" + blockCol);
                Color32 riverCol = Texel(fullTex, mini.WorldToTexture(213f, 0f));
                Check(riverCol.b > riverCol.r + 40 && riverCol.b > 90, "FULLMAP draws the river east of the grid riverPx=" + riverCol);
                List<CassWorldLayout.HighwayPoint> hwPts = CassWorldLayout.SampleHighway();
                CassWorldLayout.HighwayPoint hwMid = CassWorldLayout.EvaluateHighway(hwPts, 200f);
                CassWorldLayout.HighwayPoint hwMidOff = new CassWorldLayout.HighwayPoint { Pos = hwMid.Pos + hwMid.Right * 2.6f };
                Color32 hwCol = Texel(fullTex, mini.WorldToTexture(hwMidOff.Pos.x, hwMidOff.Pos.y));
                Check(hwCol.r >= 50 && hwCol.b >= 60 && hwCol.b > hwCol.g, "FULLMAP draws the highway curve at s=200 (" + hwMidOff.Pos.x.ToString("0") + "," + hwMidOff.Pos.y.ToString("0") + ") px=" + hwCol);
                CassWorldLayout.HighwayPoint brMid = CassWorldLayout.EvaluateHighway(hwPts, 98f);
                Color32 brCol = Texel(fullTex, mini.WorldToTexture(brMid.Pos.x, brMid.Pos.y));
                Check(brCol.r >= 50 && brCol.b >= 60, "FULLMAP draws the bridge crossing the river at s=98 (" + brMid.Pos.x.ToString("0") + "," + brMid.Pos.y.ToString("0") + ") px=" + brCol);

                // Long straight highway: outbound leg, hairpin, return leg and river viaduct all rastered.
                List<CassWorldLayout.HighwayPoint> miniLpts = CassWorldLayout.SampleLongHighway();
                float miniLtotal = miniLpts[miniLpts.Count - 1].S;
                CassWorldLayout.HighwayPoint lOut = CassWorldLayout.EvaluateLongHighway(miniLpts, 300f);
                CassWorldLayout.HighwayPoint lPixOut = new CassWorldLayout.HighwayPoint { Pos = lOut.Pos + lOut.Right * 2.6f };
                Color32 lOutCol = Texel(fullTex, mini.WorldToTexture(lPixOut.Pos.x, lPixOut.Pos.y));
                Check(lOutCol.r >= 45 && lOutCol.b >= 60 && lOutCol.b > lOutCol.g,
                    "FULLMAP draws long highway outbound leg at (" + lPixOut.Pos.x.ToString("0") + "," + lPixOut.Pos.y.ToString("0") + ") px=" + lOutCol);
                CassWorldLayout.HighwayPoint lRet = CassWorldLayout.EvaluateLongHighway(miniLpts, 800f);
                CassWorldLayout.HighwayPoint lPixRet = new CassWorldLayout.HighwayPoint { Pos = lRet.Pos + lRet.Right * 2.6f };
                Color32 lRetCol = Texel(fullTex, mini.WorldToTexture(lPixRet.Pos.x, lPixRet.Pos.y));
                Check(lRetCol.r >= 45 && lRetCol.b >= 60 && lRetCol.b > lRetCol.g,
                    "FULLMAP draws long highway return leg at (" + lPixRet.Pos.x.ToString("0") + "," + lPixRet.Pos.y.ToString("0") + ") px=" + lRetCol);
                CassWorldLayout.HighwayPoint lApex = CassWorldLayout.EvaluateLongHighway(miniLpts, miniLtotal * 0.5f);
                CassWorldLayout.HighwayPoint lPixApex = new CassWorldLayout.HighwayPoint { Pos = lApex.Pos + lApex.Right * 2.2f };
                Color32 lApexCol = Texel(fullTex, mini.WorldToTexture(lPixApex.Pos.x, lPixApex.Pos.y));
                Check(lApex.Pos.x > 675f && lApexCol.r >= 45 && lApexCol.b >= 60,
                    "FULLMAP draws the 180 hairpin at (" + lApex.Pos.x.ToString("0") + "," + lApex.Pos.y.ToString("0") + ") px=" + lApexCol);
                CassWorldLayout.HighwayPoint lViaduct = CassWorldLayout.EvaluateLongHighway(miniLpts, 85f);
                CassWorldLayout.HighwayPoint lPixViaduct = new CassWorldLayout.HighwayPoint { Pos = lViaduct.Pos + lViaduct.Right * 7.2f };
                Color32 lViaductCol = Texel(fullTex, mini.WorldToTexture(lPixViaduct.Pos.x, lPixViaduct.Pos.y));
                Check(lViaductCol.r >= 130 && lViaductCol.g >= 130 && lViaductCol.b >= 140,
                    "FULLMAP draws long highway river viaduct in bridge colour at (" + lViaduct.Pos.x.ToString("0") + "," + lViaduct.Pos.y.ToString("0") + ") px=" + lViaductCol);

                // Bumpy offroad bowl: low green edges and high tan hilltops.
                Color32 offLowCol = Texel(fullTex, mini.WorldToTexture(430f, -78f));
                Color32 offHighCol = Texel(fullTex, mini.WorldToTexture(476f, -48f));
                Check(offLowCol.g > offLowCol.r && offLowCol.b < offLowCol.g - 15 &&
                      offHighCol.r > 100 && offHighCol.r > offHighCol.g && offHighCol.g > offHighCol.b + 20 && offHighCol.r > offLowCol.r + 30,
                    "FULLMAP draws offroad hillshade low=" + offLowCol + " high=" + offHighCol);

                // New districts: park, skate park, curved ribbons, alleys, unique POIs and forest.
                Color32 parkGrass = Texel(fullTex, mini.WorldToTexture(-22f, 5f));
                Color32 parkPath = Texel(fullTex, mini.WorldToTexture(-18f, 6f));
                Color32 parkPond = Texel(fullTex, mini.WorldToTexture(-10.5f, 17f));
                Color32 parkFountain = Texel(fullTex, mini.WorldToTexture(-18f, 10f));
                Check(parkGrass.g > parkGrass.r + 15 && parkGrass.g > parkGrass.b + 15 &&
                      parkPath.r > parkPath.g && parkPath.g > parkPath.b && parkPath.r > 110 &&
                      parkPond.b > parkPond.g && parkPond.g > parkPond.r && parkFountain.b > parkFountain.g,
                    "FULLMAP draws park grass, cross paths, pond and fountain grass=" + parkGrass + " path=" + parkPath + " pond=" + parkPond + " fountain=" + parkFountain);
                Color32 skateBowlPx = Texel(fullTex, mini.WorldToTexture(-58f, 6.5f));
                Color32 skateInnerPx = Texel(fullTex, mini.WorldToTexture(-58f, 10f));
                Color32 skatePlazaPx = Texel(fullTex, mini.WorldToTexture(-68f, 15f));
                Check(skateBowlPx.r > 95 && skateBowlPx.r < 140 && Mathf.Abs(skateBowlPx.r - skateBowlPx.g) < 15 && skateBowlPx.r > skateBowlPx.b + 8 &&
                      skateInnerPx.r > 145 && Mathf.Abs(skateInnerPx.r - skateInnerPx.g) < 12 && skateInnerPx.r > skateInnerPx.b &&
                      skatePlazaPx.r > 145 && skatePlazaPx.g > 140,
                    "FULLMAP draws skate bowl, inner transition and plaza bowl=" + skateBowlPx + " inner=" + skateInnerPx + " plaza=" + skatePlazaPx);
                Color32 aveGrass = Texel(fullTex, mini.WorldToTexture(112f, 149f));
                Check(aveGrass.g > aveGrass.r + 15 && aveGrass.g > aveGrass.b + 15,
                    "FULLMAP draws the curved-avenue block interior as park green px=" + aveGrass);
                int extraCurveHits = 0;
                for (int c = 0; c < CassWorldLayout.ExtraCurveCount; c++)
                {
                    List<CassWorldLayout.HighwayPoint> cp = CassWorldLayout.SampleExtraCurve(c);
                    CassWorldLayout.HighwayPoint cm = CassWorldLayout.EvaluateAlong(cp, cp[cp.Count - 1].S * 0.5f);
                    Color32 cc = Texel(fullTex, mini.WorldToTexture(cm.Pos.x + cm.Right.x * 2f, cm.Pos.y + cm.Right.y * 2f));
                    if (cc.r >= 45 && cc.r <= 85 && cc.b >= 60 && cc.b > cc.g) extraCurveHits++;
                }
                Check(extraCurveHits == CassWorldLayout.ExtraCurveCount,
                    "FULLMAP draws all " + CassWorldLayout.ExtraCurveCount + " extra curved ribbons (parkway, forest road, avenue) hits=" + extraCurveHits);
                Check(CassWorldLayout.HasAlley(-32f, -4f, -44f, -16f), "alley layout predicate flags the downtown service block");
                Color32 alleyPx = Texel(fullTex, mini.WorldToTexture(-18f, -30f));
                Check(Mathf.Abs(alleyPx.r - 44) <= 6 && Mathf.Abs(alleyPx.g - 44) <= 6 && Mathf.Abs(alleyPx.b - 48) <= 6,
                    "FULLMAP draws downtown service alleys in alley grey px=" + alleyPx);

                Color32 dinerRoof = Texel(fullTex, mini.WorldToTexture(22f, 55.8f));
                Color32 gasCanopy = Texel(fullTex, mini.WorldToTexture(62f, 50f));
                Color32 gasStore = Texel(fullTex, mini.WorldToTexture(70f, 50f));
                Color32 motelRoof = Texel(fullTex, mini.WorldToTexture(100f, -37f));
                Color32 towerPx = Texel(fullTex, mini.WorldToTexture(-98f, -270f));
                Check(dinerRoof.r > 100 && dinerRoof.r < 145 && dinerRoof.g > 55 && dinerRoof.g < 95 && dinerRoof.b < 65 && dinerRoof.r > dinerRoof.g &&
                      gasCanopy.r > 100 && gasCanopy.r < 145 && gasCanopy.g > 55 && gasCanopy.g < 95 && gasCanopy.b < 65 &&
                      gasStore.r > 160 && gasStore.g > 100 && gasStore.r > gasStore.g && gasStore.g > gasStore.b &&
                      motelRoof.r > 160 && motelRoof.g > 100 && motelRoof.r > motelRoof.g && motelRoof.g > motelRoof.b &&
                      towerPx.r > 160 && towerPx.g > 100 && towerPx.r > towerPx.g && towerPx.g > towerPx.b,
                    "FULLMAP draws diner/gas/motel/water-tower POI footprints diner=" + dinerRoof + " canopy=" + gasCanopy + " store=" + gasStore + " motel=" + motelRoof + " tower=" + towerPx);
                Color32 forestFloor = Texel(fullTex, mini.WorldToTexture(400f, 60f));
                Color32 forestClearing = Texel(fullTex, mini.WorldToTexture(663f, 203f));
                Check(forestFloor.g > forestFloor.r + 12 && forestFloor.g > forestFloor.b + 8 &&
                      forestClearing.r > 85 && forestClearing.g > 75 && forestClearing.b > 45 && forestClearing.r > forestClearing.b + 20,
                    "FULLMAP draws forest canopy/floor and the clearing forest=" + forestFloor + " clearing=" + forestClearing);

                Check(mini.fullMapFooter.text.Contains("SOLO") && mini.fullMapFooter.text.Contains("LOCAL RIDER"),
                    "FULLMAP footer reports solo local rider footer=" + mini.fullMapFooter.text);
                Color32 fullLocal = Texel(fullTex, mini.WorldToTexture(pc.transform.position.x, pc.transform.position.z));
                Check(fullLocal.r > 220 && fullLocal.g > 220 && fullLocal.b > 195,
                    "FULLMAP stamps the local rider arrow on the raster px=" + fullLocal);

                // Remote player event -> stored -> markers on both the full raster and the radar window.
                // Placed near the rider so it lands inside radar range and never hides under the centre arrow.
                float nearX = pc.transform.position.x + 12f, nearZ = pc.transform.position.z + 10f;
                Hashtable posData = new Hashtable();
                posData["x"] = nearX; posData["y"] = 0.21f; posData["z"] = nearZ; posData["yaw"] = 45f;
                InvokeArgs(netHandlePosition, net, 77, posData);
                Check(net.RemotePlayers.Count == 1 && Vector3.Distance(net.RemotePlayers[0].Position, new Vector3(nearX, 0.21f, nearZ)) < 0.001f &&
                      net.RemotePlayers[0].ActorNumber == 77,
                    "CassNetwork stores remote rider from position event actor=" + (net.RemotePlayers.Count > 0 ? net.RemotePlayers[0].ActorNumber.ToString() : "none") +
                    " nick=" + (net.RemotePlayers.Count > 0 ? net.RemotePlayers[0].NickName : "-"));
                mini.Redraw();
                Vector2 nearFull = mini.WorldToTexture(nearX, nearZ);
                Color32 remoteFull = Texel(fullTex, nearFull);
                Color32 remoteRadar = Texel(mini.MapTexture, mini.WorldToRadar(nearX, nearZ));
                Check(mini.RemoteMarkerCount == 1 && mini.TotalPlayers == 2 && mini.footerText.text == "PLAYERS: 2" &&
                      mini.fullMapFooter.text.Contains("PLAYERS: 2") && mini.fullMapFooter.text.Contains("NEARBY + REMOTE RIDERS"),
                    "MINIMAP + FULLMAP show 1 other player footer=" + mini.footerText.text + " total=" + mini.TotalPlayers + " full=" + mini.fullMapFooter.text);
                Check(remoteFull.b > 210 && remoteFull.g > 170 && remoteFull.r < 150 &&
                      remoteRadar.b > 210 && remoteRadar.g > 170 && remoteRadar.r < 150,
                    "MINIMAP marks remote rider on full raster + radar fullPx=" + remoteFull + " radarPx=" + remoteRadar);
                Color32 farCol = Texel(fullTex, mini.WorldToTexture(nearX + 15f, nearZ + 12f));
                Check(!(farCol.b > 210 && farCol.g > 170 && farCol.r < 150),
                    "MINIMAP marker only stamped at the remote position farPx=" + farCol);

                // Second event from same actor moves the dot, no duplicate and restores the old pixel.
                float moveX = pc.transform.position.x - 10f, moveZ = pc.transform.position.z - 8f;
                posData = new Hashtable();
                posData["x"] = moveX; posData["y"] = 0.2f; posData["z"] = moveZ; posData["yaw"] = 10f;
                InvokeArgs(netHandlePosition, net, 77, posData);
                mini.Redraw();
                Color32 movedFull = Texel(fullTex, mini.WorldToTexture(moveX, moveZ));
                Color32 oldFull = Texel(fullTex, nearFull);
                Color32 newRadar = Texel(mini.MapTexture, mini.WorldToRadar(moveX, moveZ));
                Color32 oldRadar = Texel(mini.MapTexture, mini.WorldToRadar(nearX, nearZ));
                Check(net.RemotePlayers.Count == 1 && mini.RemoteMarkerCount == 1 &&
                      movedFull.b > 210 && movedFull.g > 170 && movedFull.r < 150 && newRadar.b > 210 && newRadar.g > 170 && newRadar.r < 150 &&
                      !(oldFull.b > 210 && oldFull.g > 170 && oldFull.r < 150) && !(oldRadar.b > 210 && oldRadar.g > 170 && oldRadar.r < 150),
                    "MINIMAP moves remote marker on both views and restores old spot moved=" + movedFull + " old=" + oldFull + " radar=" + newRadar);

                // Garbage packets ignored.
                Hashtable bad = new Hashtable();
                bad["x"] = float.NaN; bad["y"] = 0f; bad["z"] = 0f;
                InvokeArgs(netHandlePosition, net, 78, bad);
                Check(net.RemotePlayers.Count == 1, "CassNetwork rejects NaN position packets count=" + net.RemotePlayers.Count);

                // Offline Update must not throw and clears room markers; both maps return to solo.
                Invoke(netUpdate, net);
                mini.Redraw();
                Check(net.RemotePlayers.Count == 0 && mini.RemoteMarkerCount == 0 && mini.TotalPlayers == 1 && mini.footerText.text == "SOLO" &&
                      mini.fullMapFooter.text.Contains("SOLO") && mini.fullMapFooter.text.Contains("LOCAL RIDER"),
                    "CassNetwork.Update offline clears remote markers and MINIMAP returns to solo");
                Color32 restoredFull = Texel(fullTex, nearFull);
                Check(!(restoredFull.b > 210 && restoredFull.g > 170 && restoredFull.r < 150),
                    "FULLMAP clears remote marker when the rider leaves px=" + restoredFull);

                mini.SetFullMapOpen(false);
                Check(!mini.FullMapOpen && !mini.fullMapRoot.activeSelf && !CassMinimap.AnyFullMapOpen,
                    "FULLMAP overlay closes cleanly back to the circular radar");
                pc.transform.position = prevPos;
                mini.Redraw();
            }

            // ---- map environment: roads, pavements, houses, buildings under Map ----
            SetEnvActive(true);
            Transform mapT = GameObject.Find("Map") != null ? GameObject.Find("Map").transform : null;
            Transform tRoads = mapT != null ? mapT.Find("ROADS") : null;
            Transform tMarks = mapT != null ? mapT.Find("ROAD_MARKINGS") : null;
            Transform tSide = mapT != null ? mapT.Find("SIDEWALKS") : null;
            Transform tHouses = mapT != null ? mapT.Find("HOUSES") : null;
            Transform tBld = mapT != null ? mapT.Find("BUILDINGS") : null;
            Check(mapT != null && tRoads != null && tMarks != null && tSide != null && tHouses != null && tBld != null,
                "Map has ROADS / ROAD_MARKINGS / SIDEWALKS / HOUSES / BUILDINGS children");
            if (tRoads != null && tMarks != null && tSide != null && tHouses != null && tBld != null)
            {
                MeshFilter roadsMf = tRoads.GetComponent<MeshFilter>();
                MeshFilter marksMf = tMarks.GetComponent<MeshFilter>();
                MeshFilter sideMf = tSide.GetComponent<MeshFilter>();
                MeshFilter housesMf = tHouses.GetComponent<MeshFilter>();
                MeshFilter bldMf = tBld.GetComponent<MeshFilter>();
                Check(roadsMf != null && roadsMf.sharedMesh != null && roadsMf.sharedMesh.vertexCount > 40 &&
                      tRoads.GetComponent<MeshRenderer>() != null && tRoads.GetComponent<MeshRenderer>().sharedMaterial != null,
                    "ROADS mesh + asphalt material verts=" + (roadsMf != null && roadsMf.sharedMesh != null ? roadsMf.sharedMesh.vertexCount : 0));
                Check(tRoads.GetComponent<MeshCollider>() != null && tRoads.GetComponent<MeshCollider>().sharedMesh == roadsMf.sharedMesh,
                    "ROADS has MeshCollider bound to the road mesh");
                int roadCols = CassWorldLayout.RoadX.Length, roadRows = CassWorldLayout.RoadZ.Length;
                float expectRoadW = CassWorldLayout.RoadX[roadCols - 1] - CassWorldLayout.RoadX[0] + CassWorldLayout.RoadHalf * 2f;
                float expectRoadD = CassWorldLayout.RoadZ[roadRows - 1] - CassWorldLayout.RoadZ[0] + CassWorldLayout.RoadHalf * 2f;
                Bounds roadBounds = roadsMf.sharedMesh.bounds;
                Check(Mathf.Approximately(CassWorldLayout.RoadHalf, 6f) &&
                      roadBounds.size.x >= expectRoadW - 0.5f && roadBounds.size.x <= expectRoadW + 700f &&
                      Mathf.Abs(roadBounds.size.z - expectRoadD) < 0.5f,
                    "ROADS widened to half-width " + CassWorldLayout.RoadHalf + " m (plus parkway + forest road) bounds=" + roadBounds.size.ToString("0.0") +
                    " expect=" + expectRoadW.ToString("0.0") + "x" + expectRoadD.ToString("0.0"));
                RaycastHit wideRoadHit;
                bool hitWideRoad = Physics.Raycast(new Vector3(7.5f, 2f, -30f), Vector3.down, out wideRoadHit, 6f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitWideRoad && wideRoadHit.collider.gameObject.name == "ROADS" &&
                      Mathf.Abs(wideRoadHit.point.y - (ClassGroundY(mapT) + CassWorldLayout.RoadLift)) < 0.05f,
                    "widened road collider covers the extra 1.5 m lane edge at x=7.5 y=" + (hitWideRoad ? wideRoadHit.point.y.ToString("0.000") : "none") +
                    " col=" + (hitWideRoad ? wideRoadHit.collider.name : "-"));
                Check(marksMf != null && marksMf.sharedMesh != null && marksMf.sharedMesh.vertexCount > 400 && tMarks.GetComponent<MeshCollider>() == null,
                    "ROAD_MARKINGS mesh built, no collider verts=" + (marksMf != null && marksMf.sharedMesh != null ? marksMf.sharedMesh.vertexCount : 0));
                Check(sideMf != null && sideMf.sharedMesh != null && sideMf.sharedMesh.vertexCount > 400 && tSide.GetComponent<MeshCollider>() != null,
                    "SIDEWALKS mesh + MeshCollider verts=" + (sideMf != null && sideMf.sharedMesh != null ? sideMf.sharedMesh.vertexCount : 0));
                MeshRenderer housesMr = tHouses.GetComponent<MeshRenderer>();
                Check(housesMf != null && housesMf.sharedMesh != null && housesMf.sharedMesh.vertexCount > 4000 && tHouses.GetComponent<MeshCollider>() != null &&
                      housesMr != null && housesMr.sharedMaterials.Length == 9,
                    "HOUSES mesh + 9 materials + MeshCollider verts=" + (housesMf != null && housesMf.sharedMesh != null ? housesMf.sharedMesh.vertexCount : 0));
                MeshRenderer bldMr = tBld.GetComponent<MeshRenderer>();
                Check(bldMf != null && bldMf.sharedMesh != null && bldMf.sharedMesh.vertexCount > 4000 && tBld.GetComponent<MeshCollider>() != null &&
                      bldMr != null && bldMr.sharedMaterials.Length == 8,
                    "BUILDINGS mesh + 8 materials + MeshCollider verts=" + (bldMf != null && bldMf.sharedMesh != null ? bldMf.sharedMesh.vertexCount : 0));
                Bounds hb = housesMf.sharedMesh.bounds;
                Bounds bb = bldMf.sharedMesh.bounds;
                Check(hb.size.x > 120f && hb.size.z > 150f && hb.size.y > 2.5f, "HOUSES spread across the map bounds=" + hb.size.ToString("0"));
                Check(bb.size.x > 40f && bb.size.z > 40f && bb.size.y > 9f, "BUILDINGS tower over the city blocks bounds=" + bb.size.ToString("0") + " roofY=" + bb.max.y.ToString("0.0"));
                Debug.Log("[SMOKE] env log: houses verts=" + housesMf.sharedMesh.vertexCount + " tris=" + housesMf.sharedMesh.triangles.Length / 3 +
                          " buildings verts=" + bldMf.sharedMesh.vertexCount + " tris=" + bldMf.sharedMesh.triangles.Length / 3 +
                          " roadBounds=" + roadsMf.sharedMesh.bounds.size.ToString("0"));

                // ---- map expansion: west -198 / south -210 roads, grown ground + outer rows ----
                float groundY = ClassGroundY(mapT);
                Check(CassWorldLayout.RoadX.Length == 14 && CassWorldLayout.RoadZ.Length == 16 &&
                      Mathf.Approximately(CassWorldLayout.RoadX[0], -398f) && Mathf.Approximately(CassWorldLayout.RoadX[1], -358f) &&
                      Mathf.Approximately(CassWorldLayout.RoadX[10], 2f) && Mathf.Approximately(CassWorldLayout.RoadX[13], 122f) &&
                      Mathf.Approximately(CassWorldLayout.RoadZ[0], -370f) && Mathf.Approximately(CassWorldLayout.RoadZ[1], -330f) &&
                      Mathf.Approximately(CassWorldLayout.RoadZ[9], -10f) && Mathf.Approximately(CassWorldLayout.RoadZ[15], 220f) &&
                      Mathf.Approximately(CassWorldLayout.SpawnJunctionX, 2f) && Mathf.Approximately(CassWorldLayout.SpawnJunctionZ, -10f),
                    "road grid at GTA scale 14x16 with the spawn junction still at (2, -10)");
                Check(Mathf.Approximately(CassWorldLayout.GridXMin, -404f) && Mathf.Approximately(CassWorldLayout.GridXMax, 128f) &&
                      Mathf.Approximately(CassWorldLayout.GridZMin, -376f) && Mathf.Approximately(CassWorldLayout.GridZMax, 226f) &&
                      Mathf.Approximately(CassWorldLayout.GroundXMin, -460f) && Mathf.Approximately(CassWorldLayout.GroundXMax, 720f) &&
                      Mathf.Approximately(CassWorldLayout.GroundZMin, -400f) && Mathf.Approximately(CassWorldLayout.GroundZMax, 266f),
                    "grid + ground extents follow the expanded roads grid=" + CassWorldLayout.GridXMin + ".." + CassWorldLayout.GridXMax +
                    " x " + CassWorldLayout.GridZMin + ".." + CassWorldLayout.GridZMax);
                Check(roadBounds.size.x >= expectRoadW + 300f && roadBounds.size.x <= expectRoadW + 700f &&
                      Mathf.Abs(roadBounds.size.z - expectRoadD) < 0.6f,
                    "ROADS mesh bounds cover grid + curved parkway + forest road bounds=" + roadBounds.size.ToString("0.0"));
                Check(hb.size.x > 600f && hb.size.z > 500f,
                    "HOUSES outer rows grew with the grid bounds=" + hb.size.ToString("0"));
                // The curved parkway runs past the west edge: no house may sit in its corridor.
                List<CassWorldLayout.HighwayPoint> pkHousePts = CassWorldLayout.SampleParkway();
                float pkHouseMinSq = float.MaxValue;
                int pkHouseVerts = 0;
                Vector3[] hv = housesMf.sharedMesh.vertices;
                Matrix4x4 hseM = mapT.localToWorldMatrix;
                for (int i = 0; i < hv.Length; i++)
                {
                    Vector3 w = hseM.MultiplyPoint3x4(hv[i]);
                    if (w.x < -445f || w.x > -300f || w.z < -385f || w.z > -195f) continue;
                    pkHouseVerts++;
                    for (int p = 0; p < pkHousePts.Count; p++)
                    {
                        float dx = w.x - pkHousePts[p].Pos.x, dz = w.z - pkHousePts[p].Pos.y;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < pkHouseMinSq) pkHouseMinSq = d2;
                    }
                }
                Check(pkHouseVerts > 500 && pkHouseMinSq > 7.5f * 7.5f,
                    "curved parkway corridor is clear of houses minDist=" + Mathf.Sqrt(pkHouseMinSq).ToString("0.00") +
                    " m verts=" + pkHouseVerts);
                Transform groundCube = mapT.Find("Cube");
                Check(groundCube != null && Mathf.Abs(groundCube.localScale.x - 1180f) < 0.5f &&
                      Mathf.Abs(groundCube.localScale.z - 666f) < 0.5f,
                    "ground slab resized for the expanded map scale=" + (groundCube != null ? groundCube.localScale.ToString("0") : "missing"));
                RaycastHit newRoadHit;
                bool hitNewRoad = Physics.Raycast(new Vector3(-118f, 5f, -130f), Vector3.down, out newRoadHit, 20f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitNewRoad && newRoadHit.collider.gameObject.name == "ROADS" &&
                      Mathf.Abs(newRoadHit.point.y - (groundY + CassWorldLayout.RoadLift)) < 0.06f,
                    "new west-south intersection is solid asphalt y=" + (hitNewRoad ? newRoadHit.point.y.ToString("0.000") : "none"));
                RaycastHit newGroundHit;
                bool hitNewGround = Physics.Raycast(new Vector3(-240f, 5f, -220f), Vector3.down, out newGroundHit, 30f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitNewGround && Mathf.Abs(newGroundHit.point.y - groundY) < 0.08f,
                    "ground slab extends under the new west-south outskirts y=" + (hitNewGround ? newGroundHit.point.y.ToString("0.000") : "none") +
                    " groundY=" + groundY.ToString("0.000"));
                RaycastHit junctionProbe;
                bool hitJunction = Physics.Raycast(new Vector3(CassWorldLayout.SpawnJunctionX, 100f, CassWorldLayout.SpawnJunctionZ), Vector3.down,
                    out junctionProbe, 300f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitJunction && Mathf.Abs(junctionProbe.point.y - groundY) < 0.08f,
                    "police ground probe still lands on the spawn junction y=" + (hitJunction ? junctionProbe.point.y.ToString("0.000") : "none"));

                // ---- street dressing: PROPS mesh (lamps, trees, benches, bins, hydrants, lights, parked cars) ----
                Transform tProps = mapT.Find("PROPS");
                MeshFilter propsMf = tProps != null ? tProps.GetComponent<MeshFilter>() : null;
                MeshRenderer propsMr = tProps != null ? tProps.GetComponent<MeshRenderer>() : null;
                MeshCollider propsMc = tProps != null ? tProps.GetComponent<MeshCollider>() : null;
                bool propsBuilt = propsMf != null && propsMf.sharedMesh != null && propsMr != null && propsMc != null;
                Check(propsBuilt && propsMf.sharedMesh.vertexCount > 10000 && propsMr.sharedMaterials.Length == 18 &&
                      propsMc.sharedMesh == propsMf.sharedMesh,
                    "PROPS mesh + 18 materials + MeshCollider built verts=" + (propsBuilt ? propsMf.sharedMesh.vertexCount : 0) +
                    " mats=" + (propsMr != null ? propsMr.sharedMaterials.Length : 0));
                if (propsBuilt)
                {
                    int propMatsOk = 0;
                    for (int i = 0; i < propsMr.sharedMaterials.Length; i++)
                        if (propsMr.sharedMaterials[i] != null && propsMr.sharedMaterials[i].name.StartsWith("ENV_PROP_")) propMatsOk++;
                    Bounds pb = propsMf.sharedMesh.bounds;
                    Check(propMatsOk == 18 && pb.size.x > 520f && pb.size.z > 590f && pb.min.x < -390f && pb.max.x > 120f &&
                          pb.min.z < -365f && pb.max.z > 215f && pb.size.y > 4f,
                        "PROPS span the expanded map with ENV_PROP_ materials bounds=" + pb.size.ToString("0") +
                        " min=" + pb.min.ToString("0") + " max=" + pb.max.ToString("0") + " mats=" + propMatsOk + "/18");

                    // No street furniture or parked cars inside the spawn house/garage lot.
                    Vector3[] pv = propsMf.sharedMesh.vertices;
                    Matrix4x4 mapM = mapT.localToWorldMatrix;
                    int vertsInLot = 0;
                    for (int i = 0; i < pv.Length; i++)
                    {
                        Vector3 w = mapM.MultiplyPoint3x4(pv[i]);
                        if (w.x > CassSpawnLayout.BlockMinX + 0.05f && w.x < CassSpawnLayout.BlockMaxX - 0.05f &&
                            w.z > CassSpawnLayout.BlockMinZ + 0.05f && w.z < CassSpawnLayout.BlockMaxZ - 0.05f)
                            vertsInLot++;
                    }
                    Check(vertsInLot == 0, "no PROPS vertices inside the spawn lot verts=" + vertsInLot);

                    // A street light stands on the new west road's kerb and has a solid pole collider.
                    float lampX = CassWorldLayout.RoadX[0] - CassWorldLayout.RoadHalf - 1.05f;
                    RaycastHit lampHit;
                    float lampZ = CassWorldLayout.RoadZ[0] + 16f;
                    bool hitLamp = Physics.Raycast(new Vector3(lampX - 2.5f, groundY + 2.2f, lampZ), Vector3.right,
                        out lampHit, 5f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitLamp && lampHit.collider.gameObject.name == "PROPS",
                        "new west road has a street-light pole collider near z=" + lampZ.ToString("0") + " hit=" + (hitLamp ? lampHit.collider.name : "none"));

                    // ---- curved parkway: asphalt ribbon bends west of the grid and is drivable ----
                    List<CassWorldLayout.HighwayPoint> pkPts = CassWorldLayout.SampleParkway();
                    CassWorldLayout.HighwayPoint pkMid = pkPts[pkPts.Count / 2];
                    RaycastHit pkHit;
                    bool hitPk = Physics.Raycast(new Vector3(pkMid.Pos.x, groundY + 4f, pkMid.Pos.y), Vector3.down, out pkHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitPk && pkHit.collider.gameObject.name == "ROADS" &&
                          Mathf.Abs(pkHit.point.y - (groundY + CassWorldLayout.RoadLift)) < 0.06f && pkMid.Pos.x < -410f,
                        "curved parkway ribbon is ROADS asphalt at (" + pkMid.Pos.x.ToString("0") + "," + pkMid.Pos.y.ToString("0") + ") hit=" +
                        (hitPk ? pkHit.collider.name + " y=" + pkHit.point.y.ToString("0.000") : "none"));
                    Check(CassWorldLayout.IsOldTownBlock(CassWorldLayout.RoadX[2] + 8f, CassWorldLayout.RoadX[3] - 8f, CassWorldLayout.RoadZ[4] + 8f, CassWorldLayout.RoadZ[5] - 8f) &&
                          CassWorldLayout.IsIndustrialBlock(CassWorldLayout.RoadX[4] + 8f, CassWorldLayout.RoadX[5] - 8f, CassWorldLayout.RoadZ[1] + 8f, CassWorldLayout.RoadZ[2] - 8f) &&
                          CassWorldLayout.IsDealershipBlock(CassWorldLayout.DealershipXMin, CassWorldLayout.DealershipXMax, CassWorldLayout.DealershipZMin, CassWorldLayout.DealershipZMax),
                        "old town / industrial / dealership districts sit on their grid blocks");

                    // ---- boarded-up dealership east of spawn: boards block the glazing, COMING SOON sign lit ----
                    RaycastHit boardHit;
                    bool hitBoard = Physics.Raycast(new Vector3(66f, groundY + 1.05f, 0f), Vector3.forward, out boardHit, 20f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitBoard && boardHit.collider.gameObject.name == "PROPS" && boardHit.point.z > 7.4f && boardHit.point.z < 8.2f,
                        "dealership showroom boards block the front glazing hit=" + (hitBoard ? boardHit.collider.name + " z=" + boardHit.point.z.ToString("0.00") : "none"));
                    int signLitVerts = 0;
                    int[] lampTris = propsMf.sharedMesh.GetTriangles(1);
                    Vector3[] propsVerts = propsMf.sharedMesh.vertices;
                    Matrix4x4 propsM = tProps.localToWorldMatrix;
                    for (int i = 0; i < lampTris.Length; i++)
                    {
                        Vector3 w = propsM.MultiplyPoint3x4(propsVerts[lampTris[i]]);
                        if (w.x > 58f && w.x < 74f && w.z > 7.4f && w.z < 8.2f && w.y > groundY + 6.5f && w.y < groundY + 9.6f) signLitVerts++;
                    }
                    Check(signLitVerts > 100, "roof sign carries lit COMING SOON block letters verts=" + signLitVerts);

                    // ---- vehicle materials + procedural env textures applied ----
                    string[] propNames = new string[propsMr.sharedMaterials.Length];
                    int carPaintMats = 0, texturedMats = 0;
                    for (int i = 0; i < propsMr.sharedMaterials.Length; i++)
                    {
                        Material pm = propsMr.sharedMaterials[i];
                        propNames[i] = pm != null ? pm.name : "";
                        if (pm != null && pm.name.StartsWith("ENV_PROP_CAR") && pm.mainTexture != null) carPaintMats++;
                        if (pm != null && pm.mainTexture != null) texturedMats++;
                    }
                    Check(carPaintMats >= 8 && texturedMats >= 16,
                        "PROPS materials carry generated ENV textures carPaint=" + carPaintMats + " textured=" + texturedMats + "/" + propsMr.sharedMaterials.Length);
                    Texture2D rubberA = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Materials/Cass/Map/Textures/env_rubber_a.png");
                    Texture2D rubberN = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Materials/Cass/Map/Textures/env_rubber_n.png");
                    Material tyreMatAsset = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cass/Map/ENV_PROP_TYRE.mat");
                    Check(rubberA != null && rubberN != null && tyreMatAsset != null && tyreMatAsset.mainTexture == rubberA && tyreMatAsset.GetTexture("_BumpMap") == rubberN,
                        "rubber texture family generated and bound to ENV_PROP_TYRE");
                    Check(propNames[0] == "ENV_PROP_METAL" && propNames[5] == "ENV_PROP_SIGN" && propNames[10] == "ENV_PROP_CHROME" &&
                          propNames[11] == "ENV_PROP_CAR_WHITE" && propNames[17] == "ENV_PROP_CAR_ORANGE",
                        "PROPS submesh material order keeps the 18-slot car atlas (metal, lamp, ..., orange at 17)");
                }

                // ---- new map variety: PARKS + SKATE meshes, materials, colliders, curve ribbons, POI signs ----
                Transform tParks = mapT.Find("PARKS");
                Transform tSkate = mapT.Find("SKATE");
                MeshFilter parksMf = tParks != null ? tParks.GetComponent<MeshFilter>() : null;
                MeshFilter skateMf = tSkate != null ? tSkate.GetComponent<MeshFilter>() : null;
                MeshRenderer parksMr = tParks != null ? tParks.GetComponent<MeshRenderer>() : null;
                MeshRenderer skateMr = tSkate != null ? tSkate.GetComponent<MeshRenderer>() : null;
                Check(parksMf != null && parksMf.sharedMesh != null && parksMr != null && parksMr.sharedMaterials.Length == 4 &&
                      tParks.GetComponent<MeshCollider>() != null && tParks.GetComponent<MeshCollider>().sharedMesh == parksMf.sharedMesh &&
                      skateMf != null && skateMf.sharedMesh != null && skateMr != null && skateMr.sharedMaterials.Length == 3 &&
                      tSkate.GetComponent<MeshCollider>() != null && tSkate.GetComponent<MeshCollider>().sharedMesh == skateMf.sharedMesh,
                    "Map has PARKS (4 mats) + SKATE (3 mats) meshes + MeshColliders");
                if (parksMf != null && parksMf.sharedMesh != null && skateMf != null && skateMf.sharedMesh != null &&
                    parksMr != null && skateMr != null)
                {
                    Bounds parkB = parksMf.sharedMesh.bounds, skateB = skateMf.sharedMesh.bounds;
                    Vector3 mapPos = mapT.position;
                    float parkWMinX = mapPos.x + parkB.min.x, parkWMaxX = mapPos.x + parkB.max.x, parkWMaxY = mapPos.y + parkB.max.y;
                    float skateWMinX = mapPos.x + skateB.min.x, skateWMaxX = mapPos.x + skateB.max.x;
                    float skateWMinZ = mapPos.z + skateB.min.z, skateWMaxZ = mapPos.z + skateB.max.z, skateWMaxY = mapPos.y + skateB.max.y;
                    Check(parksMf.sharedMesh.vertexCount > 400 && parksMf.sharedMesh.triangles.Length / 3 > 150 &&
                          parkB.size.x > 22f && parkB.size.x < 26f && parkB.size.z > 22f && parkB.size.z < 26f &&
                          parkWMaxY > groundY + 1.8f && parkWMinX >= CassWorldLayout.ParkXMin - 0.1f && parkWMaxX <= CassWorldLayout.ParkXMax + 0.1f,
                        "PARKS mesh spans the central park block with fountain/fountain pedestal verts=" + parksMf.sharedMesh.vertexCount + " bounds=" + parkB.size.ToString("0.0") + " maxY=" + parkWMaxY.ToString("0.00"));
                    Check(skateMf.sharedMesh.vertexCount > 250 && skateMf.sharedMesh.triangles.Length / 3 > 200 &&
                          skateB.size.x > 18f && skateB.size.z > 18f && skateWMaxY > groundY + 2.0f &&
                          skateWMinX >= CassWorldLayout.SkateXMin - 0.1f && skateWMaxX <= CassWorldLayout.SkateXMax + 0.1f &&
                          skateWMinZ >= CassWorldLayout.SkateZMin - 0.1f && skateWMaxZ <= CassWorldLayout.SkateZMax + 0.1f,
                        "SKATE mesh spans the skate block with bowl/ramps/rail verts=" + skateMf.sharedMesh.vertexCount + " bounds=" + skateB.size.ToString("0.0") + " maxY=" + skateWMaxY.ToString("0.00"));
                    string[] parkMatNames = new string[4];
                    for (int i = 0; i < 4; i++) parkMatNames[i] = parksMr.sharedMaterials[i] != null ? parksMr.sharedMaterials[i].name : "";
                    string[] skateMatNames = new string[3];
                    for (int i = 0; i < 3; i++) skateMatNames[i] = skateMr.sharedMaterials[i] != null ? skateMr.sharedMaterials[i].name : "";
                    Check(parkMatNames[0] == "ENV_GRASS" && parkMatNames[1] == "ENV_PATH" && parkMatNames[2] == "ENV_WATER" && parkMatNames[3] == "ENV_PROP_CONCRETE" &&
                          skateMatNames[0] == "ENV_SKATE_CONCRETE" && skateMatNames[1] == "ENV_PROP_METAL" && skateMatNames[2] == "ENV_PROP_WOOD",
                        "PARKS/SKATE material slots (" + string.Join(",", parkMatNames) + " | " + string.Join(",", skateMatNames) + ")");
                    Check(parksMr.sharedMaterials[0].mainTexture != null && parksMr.sharedMaterials[1].mainTexture != null &&
                          skateMr.sharedMaterials[0].mainTexture != null &&
                          AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cass/Map/ENV_GRASS.mat") != null &&
                          AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cass/Map/ENV_PATH.mat") != null &&
                          AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cass/Map/ENV_SKATE_CONCRETE.mat") != null,
                        "ENV_GRASS / ENV_PATH / ENV_SKATE_CONCRETE materials exist and carry generated textures");
                    RaycastHit parkHit, skateHit;
                    bool hitPark = Physics.Raycast(new Vector3(-22f, groundY + 3f, 5f), Vector3.down, out parkHit, 8f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitSkate = Physics.Raycast(new Vector3(-68f, groundY + 3f, 1f), Vector3.down, out skateHit, 8f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitPark && parkHit.collider.gameObject.name == "PARKS" && Mathf.Abs(parkHit.point.y - (groundY + 0.012f)) < 0.05f &&
                          hitSkate && skateHit.collider.gameObject.name == "SKATE" && Mathf.Abs(skateHit.point.y - (groundY + 0.06f)) < 0.12f,
                        "park grass + skate plaza raycasts land on PARKS/SKATE colliders parkY=" + (hitPark ? parkHit.point.y.ToString("0.000") : "none") +
                        " skateY=" + (hitSkate ? skateHit.point.y.ToString("0.000") : "none"));

                    // ---- park fountain: tapered tiered bowls + spire, no bare cylinder ----
                    RaycastHit fBasinHit, fLowHit, fUpHit, fFinHit;
                    bool hitFBasin = Physics.Raycast(new Vector3(-16.3f, groundY + 6f, 10f), Vector3.down, out fBasinHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitFLow = Physics.Raycast(new Vector3(-17.1f, groundY + 6f, 10f), Vector3.down, out fLowHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitFUp = Physics.Raycast(new Vector3(-17.5f, groundY + 6f, 10f), Vector3.down, out fUpHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitFFin = Physics.Raycast(new Vector3(-18f, groundY + 6f, 10f), Vector3.down, out fFinHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitFBasin && fBasinHit.collider.gameObject.name == "PARKS" && Mathf.Abs(fBasinHit.point.y - (groundY + 0.382f)) < 0.05f &&
                          hitFLow && fLowHit.collider.gameObject.name == "PARKS" && Mathf.Abs(fLowHit.point.y - (groundY + 0.942f)) < 0.05f &&
                          hitFUp && fUpHit.collider.gameObject.name == "PARKS" && Mathf.Abs(fUpHit.point.y - (groundY + 1.722f)) < 0.05f &&
                          hitFFin && fFinHit.collider.gameObject.name == "PARKS" && Mathf.Abs(fFinHit.point.y - (groundY + 2.282f)) < 0.05f,
                        "park fountain reads as tapered tiered basin/bowls/spire basin=" + (hitFBasin ? (fBasinHit.point.y - groundY).ToString("0.00") : "none") +
                        " low=" + (hitFLow ? (fLowHit.point.y - groundY).ToString("0.00") : "none") +
                        " upper=" + (hitFUp ? (fUpHit.point.y - groundY).ToString("0.00") : "none") +
                        " spire=" + (hitFFin ? (fFinHit.point.y - groundY).ToString("0.00") : "none"));

                    // ---- skate bowl: west entry ramp up to the coping + funbox clear of the dish ----
                    RaycastHit rampBotHit, rampMidHit, rampTopHit, copingHit, besideHit, bowlFloorHit, oldBoxHit, newBoxHit;
                    bool hitRampBot = Physics.Raycast(new Vector3(-69.5f, groundY + 6f, 6.5f), Vector3.down, out rampBotHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitRampMid = Physics.Raycast(new Vector3(-68.0f, groundY + 6f, 6.5f), Vector3.down, out rampMidHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitRampTop = Physics.Raycast(new Vector3(-66.5f, groundY + 6f, 6.5f), Vector3.down, out rampTopHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitCoping = Physics.Raycast(new Vector3(-66.0f, groundY + 6f, 6.5f), Vector3.down, out copingHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitBeside = Physics.Raycast(new Vector3(-68.0f, groundY + 6f, 2.5f), Vector3.down, out besideHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitBowlFloor = Physics.Raycast(new Vector3(-58f, groundY + 6f, 6.5f), Vector3.down, out bowlFloorHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitOldBox = Physics.Raycast(new Vector3(-59.7f, groundY + 6f, 13.9f), Vector3.down, out oldBoxHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitNewBox = Physics.Raycast(new Vector3(-47.8f, groundY + 6f, 12.2f), Vector3.down, out newBoxHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitRampBot && rampBotHit.collider.gameObject.name == "SKATE" && Mathf.Abs(rampBotHit.point.y - (groundY + 0.090f)) < 0.06f &&
                          hitRampMid && rampMidHit.collider.gameObject.name == "SKATE" && Mathf.Abs(rampMidHit.point.y - (groundY + 0.664f)) < 0.06f &&
                          hitRampTop && rampTopHit.collider.gameObject.name == "SKATE" && Mathf.Abs(rampTopHit.point.y - (groundY + 1.237f)) < 0.07f &&
                          hitCoping && copingHit.collider.gameObject.name == "SKATE" && Mathf.Abs(copingHit.point.y - (groundY + 1.314f)) < 0.06f &&
                          hitBeside && besideHit.collider.gameObject.name == "SKATE" && Mathf.Abs(besideHit.point.y - (groundY + 0.014f)) < 0.05f,
                        "skate bowl west entry ramp climbs from plaza to coping bot=" + (hitRampBot ? (rampBotHit.point.y - groundY).ToString("0.00") : "none") +
                        " mid=" + (hitRampMid ? (rampMidHit.point.y - groundY).ToString("0.00") : "none") +
                        " top=" + (hitRampTop ? (rampTopHit.point.y - groundY).ToString("0.00") : "none") +
                        " coping=" + (hitCoping ? (copingHit.point.y - groundY).ToString("0.00") : "none") +
                        " beside=" + (hitBeside ? (besideHit.point.y - groundY).ToString("0.00") : "none"));
                    Check(hitBowlFloor && bowlFloorHit.collider.gameObject.name == "SKATE" && Mathf.Abs(bowlFloorHit.point.y - (groundY + 0.114f)) < 0.06f &&
                          hitOldBox && oldBoxHit.collider.gameObject.name == "SKATE" && oldBoxHit.point.y > groundY + 1.1f &&
                          hitNewBox && newBoxHit.collider.gameObject.name == "SKATE" && Mathf.Abs(newBoxHit.point.y - (groundY + 0.564f)) < 0.06f,
                        "skate bowl dish clear: floor=" + (hitBowlFloor ? (bowlFloorHit.point.y - groundY).ToString("0.00") : "none") +
                        " old funbox spot=" + (hitOldBox ? (oldBoxHit.point.y - groundY).ToString("0.00") : "none") +
                        " funbox deck=" + (hitNewBox ? (newBoxHit.point.y - groundY).ToString("0.00") : "none"));
                    // ---- skate south-west: stairs + hubba ledge relocated outside the rim,
                    //      no wood/all wood clear of the dish ----
                    RaycastHit stTopHit, stLowHit, ledgerHit, oldLedgeHit, oldStairsHit;
                    bool hitStTop = Physics.Raycast(new Vector3(-68.6f, groundY + 6f, -0.25f), Vector3.down, out stTopHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitStLow = Physics.Raycast(new Vector3(-69.4f, groundY + 6f, -1.65f), Vector3.down, out stLowHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    // Crown of the street tree overhangs this spot, so probe under it.
                    bool hitLedge = Physics.Raycast(new Vector3(-65.4f, groundY + 1.3f, -1.82f), Vector3.down, out ledgerHit, 4f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitOldLedge = Physics.Raycast(new Vector3(-58f, groundY + 6f, 1.3f), Vector3.down, out oldLedgeHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitOldStairs = Physics.Raycast(new Vector3(-61f, groundY + 6f, -1.65f), Vector3.down, out oldStairsHit, 12f, ~0, QueryTriggerInteraction.Ignore);
                    Check(hitStTop && stTopHit.collider.gameObject.name == "SKATE" && Mathf.Abs(stTopHit.point.y - (groundY + 0.524f)) < 0.05f &&
                          hitStLow && stLowHit.collider.gameObject.name == "SKATE" && Mathf.Abs(stLowHit.point.y - (groundY + 0.184f)) < 0.05f &&
                          hitLedge && ledgerHit.collider.gameObject.name == "SKATE" && Mathf.Abs(ledgerHit.point.y - (groundY + 0.464f)) < 0.05f &&
                          hitOldLedge && oldLedgeHit.collider.gameObject.name == "SKATE" && oldLedgeHit.point.y < groundY + 0.40f &&
                          hitOldStairs && oldStairsHit.collider.gameObject.name == "SKATE" && Mathf.Abs(oldStairsHit.point.y - (groundY + 0.014f)) < 0.05f,
                        "skate stairs/ledge moved off the bowl: top=" + (hitStTop ? (stTopHit.point.y - groundY).ToString("0.00") : "none") +
                        " low=" + (hitStLow ? (stLowHit.point.y - groundY).ToString("0.00") : "none") +
                        " ledge=" + (hitLedge ? (ledgerHit.point.y - groundY).ToString("0.00") : "none") +
                        " oldLedgeSpot=" + (hitOldLedge ? (oldLedgeHit.point.y - groundY).ToString("0.00") : "none") +
                        " oldStairsSpot=" + (hitOldStairs ? (oldStairsHit.point.y - groundY).ToString("0.00") : "none"));
                    // Curved forest road + curved avenue shelf are ROADS asphalt at road lift.
                    int curveHits = 0;
                    float[] probeS = { 0.4f, 0.55f };
                    for (int c = CassWorldLayout.CurveForest; c <= CassWorldLayout.CurveAvenue; c++)
                    {
                        List<CassWorldLayout.HighwayPoint> cpts = CassWorldLayout.SampleExtraCurve(c);
                        CassWorldLayout.HighwayPoint cpm = CassWorldLayout.EvaluateAlong(cpts, cpts[cpts.Count - 1].S * probeS[c - CassWorldLayout.CurveForest]);
                        RaycastHit cHit;
                        bool ok = Physics.Raycast(new Vector3(cpm.Pos.x, groundY + 4f, cpm.Pos.y), Vector3.down, out cHit, 9f, ~0, QueryTriggerInteraction.Ignore) &&
                                  cHit.collider.gameObject.name == "ROADS" && Mathf.Abs(cHit.point.y - (groundY + CassWorldLayout.RoadLift)) < 0.06f;
                        if (ok) curveHits++;
                        else Debug.Log("[SMOKE] extra curve " + c + " miss at " + cpm.Pos.ToString("0.0") + " hit=" + (cHit.collider != null ? cHit.collider.name : "none"));
                    }
                    Check(curveHits == 2, "curved forest road + curved avenue shelf are drivable ROADS ribbons hits=" + curveHits + "/2");
                }
                if (propsBuilt)
                {
                    Vector3[] allPropsVerts = propsMf.sharedMesh.vertices;
                    Matrix4x4 allPropsM = tProps.localToWorldMatrix;
                    int dinerSignVerts = 0, skaterSignVerts = 0, forestSignVerts = 0, forestCabinVerts = 0, waterTowerVerts = 0;
                    for (int i = 0; i < allPropsVerts.Length; i++)
                    {
                        Vector3 w = allPropsM.MultiplyPoint3x4(allPropsVerts[i]);
                        if (w.x > 15.5f && w.x < 28.5f && w.z > 50.4f && w.z < 50.8f && w.y > groundY + 4.8f && w.y < groundY + 7.4f) dinerSignVerts++;
                        if (w.x > -56f && w.x < -48f && w.z > 21.0f && w.z < 22.2f && w.y > groundY + 4.5f && w.y < groundY + 7.4f) skaterSignVerts++;
                        if (w.x > 124f && w.x < 136f && w.z > 78f && w.z < 81f && w.y > groundY + 4.5f && w.y < groundY + 7.2f) forestSignVerts++;
                        if (w.x > 652f && w.x < 670f && w.z > 191f && w.z < 207f && w.y > groundY + 0.8f && w.y < groundY + 5.5f) forestCabinVerts++;
                        if (w.x > -102.5f && w.x < -93.5f && w.y > groundY + 14.4f && w.y < groundY + 24.6f) waterTowerVerts++;
                    }
                    Check(dinerSignVerts > 60 && skaterSignVerts > 60 && forestSignVerts > 60,
                        "PROPS carry DINER / SKATE / FOREST block-letter signs verts=" + dinerSignVerts + "/" + skaterSignVerts + "/" + forestSignVerts);
                    Check(forestCabinVerts > 100 && waterTowerVerts > 200,
                        "PROPS carry forest clearing cabin + 22 m water tower verts=" + forestCabinVerts + "/" + waterTowerVerts);
                }

                // Street furniture is verified; parked cars sit in the road shoulders, so
                // clear PROPS before the driving checks that run down the grid streets.
                if (tProps != null)
                {
                    tProps.gameObject.SetActive(false);
                    Physics.SyncTransforms();
                }
            }

            // ---- spawn house + garage + per-player scooter spawner ----
            Transform tSpawn = mapT != null ? mapT.Find("SPAWN_HOUSE") : null;
            Check(tSpawn != null && tSpawn.GetComponentsInChildren<Renderer>(true).Length > 100 &&
                  tSpawn.GetComponentsInChildren<Collider>(true).Length > 60,
                "SPAWN_HOUSE under Map with shell, garage, interior renderers=" +
                (tSpawn != null ? tSpawn.GetComponentsInChildren<Renderer>(true).Length : 0) +
                " colliders=" + (tSpawn != null ? tSpawn.GetComponentsInChildren<Collider>(true).Length : 0));
            if (tSpawn != null)
            {
                string[] required =
                {
                    "SHELL_FLOOR", "INT_BED_FRAME", "INT_BED_MATTRESS", "INT_TV_SCREEN", "INT_TABLE_TOP",
                    "INT_SOFA_BASE", "INT_KITCHEN_TOP", "SHELL_DOOR_PANEL_L", "SHELL_DOOR_PANEL_R", "GARAGE_FLOOR", "GARAGE_ROOF"
                };
                int missing = 0;
                foreach (string n in required) if (tSpawn.Find(n) == null) { missing++; Debug.Log("[SMOKE] spawn house missing " + n); }
                Check(missing == 0, "spawn house has bed, TV, table, sofa, kitchen, front door, garage floor + roof missing=" + missing);

                // The spawn block's generated towers were removed, so no BUILDINGS
                // vertex sits inside the lot.
                int bldVertsInLot = 0;
                MeshFilter bldCheckMf = tBld != null ? tBld.GetComponent<MeshFilter>() : null;
                if (bldCheckMf != null && bldCheckMf.sharedMesh != null)
                {
                    Vector3[] verts = bldCheckMf.sharedMesh.vertices;
                    Matrix4x4 m = tBld.localToWorldMatrix;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector3 w = m.MultiplyPoint3x4(verts[i]);
                        if (w.x > CassSpawnLayout.BlockMinX + 0.5f && w.x < CassSpawnLayout.BlockMaxX - 0.5f &&
                            w.z > CassSpawnLayout.BlockMinZ + 0.5f && w.z < CassSpawnLayout.BlockMaxZ - 0.5f && w.y > 1.0f)
                            bldVertsInLot++;
                    }
                }
                Check(bldVertsInLot == 0, "no generated towers inside the spawn house block verts=" + bldVertsInLot);

                // Every bay sits on the garage slab with room for a scooter + rider.
                int bayBad = 0;
                for (int i = 0; i < CassSpawnLayout.GarageSlotCount; i++)
                {
                    Vector3 bay = CassSpawnLayout.GarageSlotGround(i);
                    RaycastHit floorHit;
                    bool hitFloor = Physics.Raycast(bay + Vector3.up * 1.5f, Vector3.down, out floorHit, 4f, ~0, QueryTriggerInteraction.Ignore);
                    if (!hitFloor || floorHit.collider.gameObject.name != "GARAGE_FLOOR") { bayBad++; Debug.Log("[SMOKE] bay " + i + " floor hit=" + (hitFloor ? floorHit.collider.name : "none")); continue; }
                    if (Physics.CheckCapsule(bay + Vector3.up * 0.45f, bay + Vector3.up * 1.80f, 0.34f, ~0, QueryTriggerInteraction.Ignore)) { bayBad++; Debug.Log("[SMOKE] bay " + i + " blocked"); }
                }
                Check(bayBad == 0, "all " + CassSpawnLayout.GarageSlotCount + " garage bays sit on GARAGE_FLOOR and are clear bad=" + bayBad);

                // Rider spawns inside the house; front doorway passable.
                float gySpawn = ClassGroundY(mapT);
                int spawnBad = 0;
                for (int i = 0; i < CassSpawnLayout.GarageSlotCount; i++)
                {
                    Vector3 p = CassSpawnLayout.PlayerSpawnFor(i);
                    if (p.x < CassSpawnLayout.HouseMinX + 0.4f || p.x > CassSpawnLayout.HouseMaxX - 0.4f ||
                        p.z < CassSpawnLayout.HouseMinZ + 0.4f || p.z > CassSpawnLayout.PartitionZ - 0.4f) spawnBad++;
                    if (i > 0 && Physics.CheckCapsule(p + Vector3.up * 0.25f, p + Vector3.up * 1.55f, 0.28f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        spawnBad++;
                        Collider[] hits = Physics.OverlapCapsule(p + Vector3.up * 0.25f, p + Vector3.up * 1.55f, 0.28f, ~0, QueryTriggerInteraction.Ignore);
                        foreach (Collider h in hits) Debug.Log("[SMOKE] spawn " + i + " blocked by " + h.name);
                    }
                }
                Check(spawnBad == 0, "rider spawns inside the house, spaced and clear bad=" + spawnBad);
                // Front doorway is a 3.2 x 3.2 m opening: room for a mounted G4 and a
                // 2.2 m rider, with the folded door leaves visual only.
                float doorCx = (CassSpawnLayout.FrontDoorXMin + CassSpawnLayout.FrontDoorXMax) * 0.5f;
                Vector3 doorLow = new Vector3(doorCx, gySpawn + 0.62f, CassSpawnLayout.HouseMinZ);
                Vector3 doorHigh = new Vector3(doorCx, gySpawn + 2.70f, CassSpawnLayout.HouseMinZ);
                Collider[] doorHits = Physics.OverlapCapsule(doorLow, doorHigh, 0.45f, ~0, QueryTriggerInteraction.Ignore);
                bool doorClear = doorHits.Length == 0;
                if (!doorClear) foreach (Collider h in doorHits) Debug.Log("[SMOKE] door blocked by " + h.name + " at " + h.transform.position.ToString("0.00"));
                Check(doorClear && CassSpawnLayout.FrontDoorXMax - CassSpawnLayout.FrontDoorXMin >= 3.0f && CassSpawnLayout.FrontDoorH >= 3.0f,
                    "front doorway " + (CassSpawnLayout.FrontDoorXMax - CassSpawnLayout.FrontDoorXMin).ToString("0.0") + "x" + CassSpawnLayout.FrontDoorH.ToString("0.0") +
                    " m fits a mounted scooter and a 2.2 m rider");
                Check(Mathf.Abs(gySpawn - CassSpawnLayout.GroundY) < 0.01f, "house ground matches CassSpawnLayout.GroundY=" + CassSpawnLayout.GroundY.ToString("0.0000") + " scene=" + gySpawn.ToString("0.0000"));

                // Garage roller doorway fits the scooter + rider; interior has 2.2 m headroom.
                float gDoorCx = (CassSpawnLayout.GarageDoorXMin + CassSpawnLayout.GarageDoorXMax) * 0.5f;
                Collider[] gDoorHits = Physics.OverlapCapsule(
                    new Vector3(gDoorCx, gySpawn + 0.62f, CassSpawnLayout.GarageMinZ),
                    new Vector3(gDoorCx, gySpawn + 2.80f, CassSpawnLayout.GarageMinZ), 0.50f, ~0, QueryTriggerInteraction.Ignore);
                if (gDoorHits.Length > 0) foreach (Collider h in gDoorHits) Debug.Log("[SMOKE] garage door blocked by " + h.name);
                Check(gDoorHits.Length == 0 && CassSpawnLayout.GarageDoorH >= 3.0f,
                    "garage roller doorway " + (CassSpawnLayout.GarageDoorXMax - CassSpawnLayout.GarageDoorXMin).ToString("0.0") + "x" + CassSpawnLayout.GarageDoorH.ToString("0.0") + " m clear for the scooter");
                Collider[] roomHits = Physics.OverlapCapsule(new Vector3(26.4f, gySpawn + 0.50f, 6.2f), new Vector3(26.4f, gySpawn + 3.0f, 6.2f), 0.35f, ~0, QueryTriggerInteraction.Ignore);
                if (roomHits.Length > 0) foreach (Collider h in roomHits) Debug.Log("[SMOKE] room headroom blocked by " + h.name);
                Check(roomHits.Length == 0 && CassSpawnLayout.HouseWallH >= 4.0f,
                    "living room has headroom for a 2.2 m rider wallH=" + CassSpawnLayout.HouseWallH.ToString("0.0"));

                // Spawner: unique bay per server actor, local spawn honours the layout.
                Check(spawner != null && spawnerSync != null, "CassScooterSpawner wired in scene");
                if (spawner != null)
                {
                    bool[] used = new bool[CassSpawnLayout.GarageSlotCount];
                    bool unique = true;
                    for (int actor = 1; actor <= CassSpawnLayout.GarageSlotCount; actor++)
                    {
                        int slot = CassSpawnLayout.SlotForActor(actor);
                        if (slot < 0 || slot >= used.Length || used[slot]) unique = false;
                        else used[slot] = true;
                    }
                    Check(unique, "SlotForActor maps actors 1..8 to distinct bays");

                    spawner.ApplySpawn();
                    Vector3 bay0 = CassSpawnLayout.GarageSlotGround(0);
                    Vector3 wantScooter = bay0 + Vector3.up * sc.rideHeight;
                    Check(Vector3.Distance(sc.transform.position, wantScooter) < 0.05f &&
                          Mathf.Abs(Mathf.DeltaAngle(sc.transform.eulerAngles.y, CassSpawnLayout.GarageSlotYaw)) < 0.5f,
                        "local G4 warped into garage bay 0 pos=" + sc.transform.position.ToString("0.00"));
                    Check(Vector3.Distance(pc.transform.position, CassSpawnLayout.PlayerSpawnFor(0)) < 0.05f && !pc.IsMounted,
                        "local rider warped to house spawn pos=" + pc.transform.position.ToString("0.00"));
                }

                // Remote scooter+player event builds a stripped proxy in the sender's bay.
                if (spawner != null && spawnerSync != null)
                {
                    Vector3 remoteBay = CassSpawnLayout.GarageSlotGround(CassSpawnLayout.SlotForActor(5));
                    net.RemoteScooters.Add(new CassNetwork.RemoteScooterInfo
                    {
                        ActorNumber = 5,
                        Slot = CassSpawnLayout.SlotForActor(5),
                        ScooterPosition = remoteBay + Vector3.up * 0.4f,
                        ScooterYaw = 180f,
                        PlayerPosition = CassSpawnLayout.PlayerSpawnFor(CassSpawnLayout.SlotForActor(5)),
                        PlayerYaw = 0f,
                        LastSeen = Time.unscaledTime
                    });
                    Invoke(spawnerSync, spawner);
                    Transform remoteRoot = spawner.RemoteRoot;
                    Transform rScooter = remoteRoot != null ? remoteRoot.Find("REMOTE_SCOOTER_5") : null;
                    Transform rRider = remoteRoot != null ? remoteRoot.Find("REMOTE_RIDER_5") : null;
                    Check(spawner.RemoteCount == 1 && rScooter != null && rRider != null,
                        "remote actor 5 gets a scooter + rider proxy count=" + spawner.RemoteCount);
                    Check(rScooter != null && Vector3.Distance(rScooter.position, remoteBay + Vector3.up * 0.4f) < 0.05f &&
                          rScooter.GetComponentsInChildren<Collider>(true).Length == 0 &&
                          rScooter.GetComponentsInChildren<MonoBehaviour>(true).Length == 0 && rScooter.childCount > 0,
                        "remote scooter proxy sits in bay, clones scooter parts, and has no physics");
                    Check(rRider != null && rRider.GetComponentsInChildren<Collider>(true).Length == 0,
                        "remote rider proxy has no collider");

                    net.RemoteScooters.Clear();
                    Invoke(spawnerSync, spawner);
                    Check(spawner.RemoteCount == 0, "stale remote proxy pruned when no state arrives count=" + spawner.RemoteCount);
                }
            }

            // ---- expanded map: ground slab, curved highway, bridge, river ----
            Transform tHwy = mapT != null ? mapT.Find("HIGHWAY") : null;
            Transform tHwyMarks = mapT != null ? mapT.Find("HIGHWAY_MARKINGS") : null;
            Transform tBridge = mapT != null ? mapT.Find("BRIDGE") : null;
            Transform tRiver = mapT != null ? mapT.Find("RIVER") : null;
            Transform tCube = mapT != null ? mapT.Find("Cube") : null;
            Check(tHwy != null && tHwyMarks != null && tBridge != null && tRiver != null,
                "Map has HIGHWAY / HIGHWAY_MARKINGS / BRIDGE / RIVER children");
            if (tHwy != null && tHwyMarks != null && tBridge != null && tRiver != null)
            {
                MeshFilter hwyMf = tHwy.GetComponent<MeshFilter>();
                MeshFilter bridgeMf = tBridge.GetComponent<MeshFilter>();
                MeshFilter riverMf = tRiver.GetComponent<MeshFilter>();
                Check(hwyMf != null && hwyMf.sharedMesh != null && hwyMf.sharedMesh.vertexCount > 300 &&
                      tHwy.GetComponent<MeshCollider>() != null && tHwy.GetComponent<MeshCollider>().sharedMesh == hwyMf.sharedMesh &&
                      tHwy.GetComponent<MeshRenderer>() != null && tHwy.GetComponent<MeshRenderer>().sharedMaterials.Length == 2,
                    "HIGHWAY mesh + asphalt/concrete materials + MeshCollider verts=" + (hwyMf != null && hwyMf.sharedMesh != null ? hwyMf.sharedMesh.vertexCount : 0));
                Check(tHwyMarks.GetComponent<MeshFilter>() != null && tHwyMarks.GetComponent<MeshFilter>().sharedMesh != null &&
                      tHwyMarks.GetComponent<MeshFilter>().sharedMesh.vertexCount > 200 && tHwyMarks.GetComponent<MeshCollider>() == null,
                    "HIGHWAY_MARKINGS mesh built, render only verts=" + (tHwyMarks.GetComponent<MeshFilter>() != null && tHwyMarks.GetComponent<MeshFilter>().sharedMesh != null ? tHwyMarks.GetComponent<MeshFilter>().sharedMesh.vertexCount : 0));
                Check(bridgeMf != null && bridgeMf.sharedMesh != null && bridgeMf.sharedMesh.vertexCount > 400 &&
                      tBridge.GetComponent<MeshCollider>() != null && tBridge.GetComponent<MeshCollider>().sharedMesh == bridgeMf.sharedMesh &&
                      tBridge.GetComponent<MeshRenderer>() != null && tBridge.GetComponent<MeshRenderer>().sharedMaterials.Length == 2,
                    "BRIDGE mesh (slab/parapets/piers/towers/cables) + MeshCollider verts=" + (bridgeMf != null && bridgeMf.sharedMesh != null ? bridgeMf.sharedMesh.vertexCount : 0));
                Check(riverMf != null && riverMf.sharedMesh != null && tRiver.GetComponent<MeshRenderer>() != null && tRiver.GetComponent<MeshCollider>() == null,
                    "RIVER mesh render only verts=" + (riverMf != null && riverMf.sharedMesh != null ? riverMf.sharedMesh.vertexCount : 0));

                Bounds hwyB = hwyMf.sharedMesh.bounds;
                Bounds brB = bridgeMf.sharedMesh.bounds;
                Check(hwyB.size.x > 140f && hwyB.size.z > 140f && hwyB.max.y > 5f,
                    "HIGHWAY sweeps deep into the eastern expansion bounds center=" + hwyB.center.ToString("0") + " size=" + hwyB.size.ToString("0"));
                Check(brB.center.x > CassWorldLayout.RiverXMin - 15f && brB.center.x < CassWorldLayout.RiverXMax + 15f && brB.max.y > 18f,
                    "BRIDGE spans the river with tall pylons center=" + brB.center.ToString("0") + " maxY=" + brB.max.y.ToString("0.0"));

                if (tCube != null && tCube.GetComponent<Renderer>() != null)
                {
                    Bounds cubeB = tCube.GetComponent<Renderer>().bounds;
                    Check(cubeB.min.x <= CassWorldLayout.GroundXMin + 1f && cubeB.max.x >= CassWorldLayout.GroundXMax - 1f &&
                          cubeB.min.z <= CassWorldLayout.GroundZMin + 1f && cubeB.max.z >= CassWorldLayout.GroundZMax - 1f,
                        "ground slab resized to expanded extents x=" + cubeB.min.x.ToString("0") + ".." + cubeB.max.x.ToString("0") +
                        " z=" + cubeB.min.z.ToString("0") + ".." + cubeB.max.z.ToString("0"));
                }

                // Highway crosses the river inside the bridge span.
                List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleHighway();
                float total = pts[pts.Count - 1].S;
                float brMinX = float.MaxValue, brMaxX = float.MinValue;
                for (float s = CassWorldLayout.BridgeStartS; s <= CassWorldLayout.BridgeEndS; s += 1f)
                {
                    CassWorldLayout.HighwayPoint p = CassWorldLayout.EvaluateHighway(pts, s);
                    brMinX = Mathf.Min(brMinX, p.Pos.x);
                    brMaxX = Mathf.Max(brMaxX, p.Pos.x);
                }
                Check(brMinX <= CassWorldLayout.RiverXMin && brMaxX >= CassWorldLayout.RiverXMax && total > 360f,
                    "bridge span covers the full river width x=" + brMinX.ToString("0.0") + ".." + brMaxX.ToString("0.0") + " totalLen=" + total.ToString("0.0"));

                Physics.SyncTransforms();
                // Deck raycast mid-bridge: lands on the HIGHWAY surface 5.5 m up.
                CassWorldLayout.HighwayPoint mid = CassWorldLayout.EvaluateHighway(pts, 98f);
                RaycastHit deckHit;
                bool hitDeck = Physics.Raycast(new Vector3(mid.Pos.x, 40f, mid.Pos.y), Vector3.down, out deckHit, 80f, ~0, QueryTriggerInteraction.Ignore);
                float expectDeckY = ClassGroundY(mapT) + CassWorldLayout.RoadLift + CassWorldLayout.HighwayDeckHeight;
                Check(hitDeck && deckHit.collider.gameObject.name == "HIGHWAY" && Mathf.Abs(deckHit.point.y - expectDeckY) < 0.12f,
                    "bridge deck raycast lands on HIGHWAY y=" + (hitDeck ? deckHit.point.y.ToString("0.000") : "none") + " expect=" + expectDeckY.ToString("0.000") +
                    " col=" + (hitDeck ? deckHit.collider.name : "-"));
                // Flat start of the highway at the east grid edge.
                CassWorldLayout.HighwayPoint startPt = CassWorldLayout.EvaluateHighway(pts, 8f);
                RaycastHit startHit;
                bool hitStart = Physics.Raycast(new Vector3(startPt.Pos.x, 20f, startPt.Pos.y), Vector3.down, out startHit, 40f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitStart && startHit.collider.gameObject.name == "HIGHWAY" && Mathf.Abs(startHit.point.y - (ClassGroundY(mapT) + CassWorldLayout.RoadLift)) < 0.12f,
                    "highway entry sits on the road surface y=" + (hitStart ? startHit.point.y.ToString("0.000") : "none") + " col=" + (hitStart ? startHit.collider.name : "-"));
                // Mid-ramp deck is elevated.
                CassWorldLayout.HighwayPoint ramp = CassWorldLayout.EvaluateHighway(pts, 50f);
                RaycastHit rampHit;
                bool hitRamp = Physics.Raycast(new Vector3(ramp.Pos.x, 30f, ramp.Pos.y), Vector3.down, out rampHit, 60f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitRamp && rampHit.collider.gameObject.name == "HIGHWAY" && rampHit.point.y > ClassGroundY(mapT) + 1.5f,
                    "highway ramp is elevated at s=50 y=" + (hitRamp ? rampHit.point.y.ToString("0.000") : "none") + " col=" + (hitRamp ? rampHit.collider.name : "-"));
            }

            // ---- long straight highway: rejoins z=-90/-130, hairpin, viaduct, offroad hills ----
            Transform tOff = mapT != null ? mapT.Find("OFFROAD") : null;
            List<CassWorldLayout.HighwayPoint> lpts = CassWorldLayout.SampleLongHighway();
            float ltotal = lpts[lpts.Count - 1].S;
            CassWorldLayout.HighwayPoint lStart = CassWorldLayout.EvaluateLongHighway(lpts, 1f);
            CassWorldLayout.HighwayPoint lEnd = CassWorldLayout.EvaluateLongHighway(lpts, ltotal - 1f);
            CassWorldLayout.HighwayPoint lMidOut = CassWorldLayout.EvaluateLongHighway(lpts, 300f);
            CassWorldLayout.HighwayPoint lMidRet = CassWorldLayout.EvaluateLongHighway(lpts, 800f);
            CassWorldLayout.HighwayPoint lHairpin = CassWorldLayout.EvaluateLongHighway(lpts, ltotal * 0.5f);
            Check(ltotal > 1000f && ltotal < 1300f,
                "long straight highway total length=" + ltotal.ToString("0.0") + " m");
            Check(Mathf.Abs(lStart.Pos.x - CassWorldLayout.GridXMax) < 2f && Mathf.Abs(lStart.Pos.y + 90f) < 0.5f &&
                  Mathf.Abs(lEnd.Pos.x - CassWorldLayout.GridXMax) < 2f && Mathf.Abs(lEnd.Pos.y + 130f) < 0.5f,
                "long highway rejoins the grid at (128,-90) and (128,-130) start=" + lStart.Pos.ToString("0.0") + " end=" + lEnd.Pos.ToString("0.0"));
            Check(Mathf.Abs(lMidOut.Pos.y + 90f) < 0.5f && lMidOut.Pos.x > 400f && lMidOut.Pos.x < 460f &&
                  Mathf.Abs(lMidRet.Pos.y + 130f) < 0.5f && lMidRet.Pos.x > 430f && lMidRet.Pos.x < 490f &&
                  lHairpin.Pos.x > 675f && Mathf.Abs(lHairpin.Pos.y + 110f) < 6f,
                "long highway runs straight out, hairpins at x=" + lHairpin.Pos.x.ToString("0.0") + ", returns straight");
            if (tHwy != null && tHwy.GetComponent<Renderer>() != null)
            {
                Bounds hwB = tHwy.GetComponent<Renderer>().bounds;
                Check(hwB.max.x > 676f && hwB.min.z < -134f,
                    "HIGHWAY mesh includes long east spur + return leg maxX=" + hwB.max.x.ToString("0.0") + " minZ=" + hwB.min.z.ToString("0.0"));
            }
            Physics.SyncTransforms();
            float groundTop = ClassGroundY(mapT);
            float expectLDeckY = groundTop + CassWorldLayout.RoadLift + CassWorldLayout.LongHighwayDeckHeight;
            CassWorldLayout.HighwayPoint lDeckA = CassWorldLayout.EvaluateLongHighway(lpts, 85f);
            CassWorldLayout.HighwayPoint lDeckB = CassWorldLayout.EvaluateLongHighway(lpts, ltotal - 85f);
            RaycastHit lDeckHitA, lDeckHitB;
            bool hitLDeckA = Physics.Raycast(new Vector3(lDeckA.Pos.x, 40f, lDeckA.Pos.y), Vector3.down, out lDeckHitA, 80f, ~0, QueryTriggerInteraction.Ignore);
            bool hitLDeckB = Physics.Raycast(new Vector3(lDeckB.Pos.x, 40f, lDeckB.Pos.y), Vector3.down, out lDeckHitB, 80f, ~0, QueryTriggerInteraction.Ignore);
            Check(hitLDeckA && lDeckHitA.collider.gameObject.name == "HIGHWAY" && Mathf.Abs(lDeckHitA.point.y - expectLDeckY) < 0.12f &&
                  hitLDeckB && lDeckHitB.collider.gameObject.name == "HIGHWAY" && Mathf.Abs(lDeckHitB.point.y - expectLDeckY) < 0.12f,
                "long highway viaduct deck raycasts at x=" + lDeckA.Pos.x.ToString("0.0") + "/" + lDeckB.Pos.x.ToString("0.0") +
                " y=" + (hitLDeckA ? lDeckHitA.point.y.ToString("0.000") : "none") + "/" + (hitLDeckB ? lDeckHitB.point.y.ToString("0.000") : "none") +
                " expect=" + expectLDeckY.ToString("0.000"));
            CassWorldLayout.HighwayPoint lFlat = CassWorldLayout.EvaluateLongHighway(lpts, 950f);
            RaycastHit lFlatHit;
            bool hitLFlat = Physics.Raycast(new Vector3(lFlat.Pos.x, 20f, lFlat.Pos.y), Vector3.down, out lFlatHit, 40f, ~0, QueryTriggerInteraction.Ignore);
            Check(hitLFlat && lFlatHit.collider.gameObject.name == "HIGHWAY" && Mathf.Abs(lFlatHit.point.y - (groundTop + CassWorldLayout.RoadLift)) < 0.12f,
                "long highway return leg touches down flat at s=950 x=" + lFlat.Pos.x.ToString("0.0") +
                " y=" + (hitLFlat ? lFlatHit.point.y.ToString("0.000") : "none"));
            // Offroad mesh + collider.
            if (tOff != null)
            {
                MeshFilter offMf = tOff.GetComponent<MeshFilter>();
                MeshRenderer offMr = tOff.GetComponent<MeshRenderer>();
                Bounds offB = offMf != null && offMf.sharedMesh != null ? offMf.sharedMesh.bounds : new Bounds();
                Check(offMf != null && offMf.sharedMesh != null && offMf.sharedMesh.vertexCount > 5000 && offMf.sharedMesh.triangles.Length / 3 > 10000 &&
                      tOff.GetComponent<MeshCollider>() != null && tOff.GetComponent<MeshCollider>().sharedMesh == offMf.sharedMesh &&
                      offMr != null && offMr.sharedMaterial != null && offMr.sharedMaterial.name == "ENV_OFFROAD",
                    "OFFROAD mesh + ENV_OFFROAD material + MeshCollider verts=" + (offMf != null && offMf.sharedMesh != null ? offMf.sharedMesh.vertexCount : 0));
                Check(Mathf.Abs(offB.size.x - (CassWorldLayout.OffroadXMax - CassWorldLayout.OffroadXMin)) < 1.5f &&
                      Mathf.Abs(offB.size.z - (CassWorldLayout.OffroadZMax - CassWorldLayout.OffroadZMin)) < 1.5f &&
                      offB.max.y > groundTop + 4.5f && offB.min.y >= groundTop - 0.05f,
                    "OFFROAD spans x=" + offB.min.x.ToString("0") + ".." + offB.max.x.ToString("0") +
                    " z=" + offB.min.z.ToString("0") + ".." + offB.max.z.ToString("0") + " height=" + offB.min.y.ToString("0.0") + ".." + offB.max.y.ToString("0.0"));
                float hPeak = CassWorldLayout.OffroadHeightAt(476f, -48f);
                float hShoulder = CassWorldLayout.OffroadHeightAt(398f, -56f);
                float hEdge = CassWorldLayout.OffroadHeightAt(CassWorldLayout.OffroadXMin, -12f);
                Check(hPeak > 4.5f && hShoulder > 4f && Mathf.Abs(hEdge) < 0.01f,
                    "offroad height field has big peaks and fades to zero at the edge peak=" + hPeak.ToString("0.00") +
                    " shoulder=" + hShoulder.ToString("0.00") + " edge=" + hEdge.ToString("0.000"));
                RaycastHit offPeakHit, offShoulderHit, offEdgeHit;
                bool hitOffPeak = Physics.Raycast(new Vector3(476f, 30f, -48f), Vector3.down, out offPeakHit, 50f, ~0, QueryTriggerInteraction.Ignore);
                bool hitOffShoulder = Physics.Raycast(new Vector3(398f, 30f, -56f), Vector3.down, out offShoulderHit, 50f, ~0, QueryTriggerInteraction.Ignore);
                bool hitOffEdge = Physics.Raycast(new Vector3(312f, 30f, -14f), Vector3.down, out offEdgeHit, 50f, ~0, QueryTriggerInteraction.Ignore);
                Check(hitOffPeak && offPeakHit.collider.gameObject.name == "OFFROAD" && offPeakHit.point.y > groundTop + 4.4f &&
                      hitOffShoulder && offShoulderHit.collider.gameObject.name == "OFFROAD" && offShoulderHit.point.y > groundTop + 3.8f &&
                      hitOffEdge && offEdgeHit.collider.gameObject.name == "OFFROAD" && offEdgeHit.point.y < groundTop + 0.8f &&
                      offPeakHit.point.y - offEdgeHit.point.y > 3.5f,
                    "offroad raycasts hit OFFROAD peakY=" + (hitOffPeak ? offPeakHit.point.y.ToString("0.00") : "none") +
                    " shoulderY=" + (hitOffShoulder ? offShoulderHit.point.y.ToString("0.00") : "none") +
                    " edgeY=" + (hitOffEdge ? offEdgeHit.point.y.ToString("0.00") : "none") + " ground=" + groundTop.ToString("0.00"));
            }
            else Check(false, "Map has OFFROAD terrain child");
            Physics.SyncTransforms();

            // spawn sits on the garage slab and has headroom
            Vector3 spawnBay = CassSpawnLayout.GarageSlotGround(0);
            RaycastHit spawnRoad;
            bool hitSpawnRoad = Physics.Raycast(new Vector3(spawnBay.x, 2f, spawnBay.z), Vector3.down, out spawnRoad, 6f, ~0, QueryTriggerInteraction.Ignore);
            Check(hitSpawnRoad && spawnRoad.collider.gameObject.name == "GARAGE_FLOOR", "scooter spawn sits on the garage slab hit=" + (hitSpawnRoad ? spawnRoad.collider.name : "none") + " y=" + (hitSpawnRoad ? spawnRoad.point.y.ToString("0.000") : "?"));
            Check(!Physics.CheckCapsule(new Vector3(spawnBay.x, 0.55f, spawnBay.z), new Vector3(spawnBay.x, 1.60f, spawnBay.z), 0.30f, ~0, QueryTriggerInteraction.Ignore),
                "spawn capsule clear of furniture and walls");

            // a building wall blocks a horizontal ray east of the main street
            RaycastHit wallHit;
            bool hitWall = Physics.Raycast(new Vector3(2.0f, 1.05f, -20.0f), Vector3.right, out wallHit, 60f, ~0, QueryTriggerInteraction.Ignore);
            Check(hitWall && wallHit.collider.gameObject.name == "BUILDINGS", "ray east from main street hits BUILDINGS wall=" + (hitWall ? wallHit.collider.name + " at x=" + wallHit.point.x.ToString("0.00") : "none"));

            if (hitWall && wallHit.collider.gameObject.name == "BUILDINGS")
            {
                // drive the scooter straight at that wall: it must stop short, not pass through
                float wallX = wallHit.point.x;
                Vector3 dirE = Vector3.right;
                Vector3 startPt = wallHit.point - dirE * 6.5f;
                RaycastHit startGround;
                if (Physics.Raycast(new Vector3(startPt.x, 2f, startPt.z), Vector3.down, out startGround, 6f, ~0, QueryTriggerInteraction.Ignore))
                    startPt.y = startGround.point.y;
                SetField(sc, "groundPos", startPt - Vector3.up * sc.rideHeight);
                SetField(sc, "yaw", 90f);
                SetField(sc, "steerInput", 0f);
                SetField(sc, "steerVisual", 0f);
                SetField(sc, "wheelieDeg", 0f);
                SetField(sc, "wheelieRate", 0f);
                SetField(sc, "leanRoll", 0f);
                SetField(sc, "verticalVelocity", 0f);
                SetField(sc, "grounded", true);
                SetField(sc, "loopout", false);
                SetField(sc, "lockout", false);
                SetField(sc, "wheelieAnnounced", false);
                SetField(sc, "wheelieLatched", false);
                SetField(sc, "<SpeedMps>k__BackingField", 0f);
                sc.transform.position = startPt + Vector3.up * sc.rideHeight;
                sc.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                Physics.SyncTransforms();
                Step(8, new KeyboardState());
                // ToggleMount checks interact distance to the scooter; walk the tester over beside it.
                pc.transform.position = startPt + new Vector3(0f, 0.15f, 0.9f);
                Physics.SyncTransforms();
                if (!pc.IsMounted)
                {
                    Invoke(toggleMount, pc);
                    Step(2, new KeyboardState());
                }
                Check(pc.IsMounted, "scooter mounted for wall stop test");
                Check(Mathf.Abs(sc.GroundHeight - startPt.y) < 0.03f, "scooter rides on the road surface groundY=" + sc.GroundHeight.ToString("0.000") + " roadTop=" + startPt.y.ToString("0.000"));
                int wallCrashesBefore = sc.CrashCount;
                float maxX = -999f;
                float maxBounce = 0f;
                float maxWallRoll = 0f;
                for (int i = 0; i < 200; i++)
                {
                    Step(1, new KeyboardState(Key.W));
                    maxX = Mathf.Max(maxX, sc.transform.position.x);
                    maxBounce = Mathf.Max(maxBounce, sc.CrashBounce);
                    maxWallRoll = Mathf.Max(maxWallRoll, Mathf.Abs(sc.CrashRoll));
                }
                Check(maxX < wallX - 0.35f && maxX > wallX - 2.2f, "scooter stops at the building wall maxX=" + maxX.ToString("0.00") + " wallX=" + wallX.ToString("0.00"));
                Check(sc.CurrentKmh < 3.5f, "wall contact kills scooter speed kmh=" + sc.CurrentKmh.ToString("0.00"));
                Check(sc.CrashCount == wallCrashesBefore + 1, "hard wall impact above wallCrashSpeed crashes the rider crashes=" + (sc.CrashCount - wallCrashesBefore));
                Check(maxBounce > 0.05f, "hard wall crash hops the scooter off the ground peak=" + maxBounce.ToString("0.000") + "m");
                Check(maxWallRoll > sc.crashRollDeg + 2f, "wall crash rolls past the rest angle peak=" + maxWallRoll.ToString("0.0"));
            }

            // ---- hills / offroad: sloped terrain is ground, not a wall ----
            {
                Vector3 hillProbe = new Vector3(450f, 30f, -64f);
                RaycastHit hillHit;
                bool hillGround = Physics.Raycast(hillProbe, Vector3.down, out hillHit, 80f, ~0, QueryTriggerInteraction.Ignore);
                Check(hillGround && hillHit.collider.gameObject.name == "OFFROAD",
                    "hill test start sits on OFFROAD hit=" + (hillGround ? hillHit.collider.name : "none"));
                if (hillGround)
                {
                    float hillBaseY = hillHit.point.y;
                    ResetScooterForPolice(hillHit.point, 90f, 15f);
                    int hillCrashesBefore = sc.CrashCount;
                    float hillPeakY = hillBaseY;
                    float maxSurfaceGap = 0f;
                    for (int i = 0; i < 180; i++)
                    {
                        Step(1, new KeyboardState(Key.W));
                        hillPeakY = Mathf.Max(hillPeakY, sc.GroundHeight);
                        RaycastHit surfHit;
                        if (Physics.Raycast(sc.transform.position + Vector3.up * 8f, Vector3.down, out surfHit, 24f, ~0, QueryTriggerInteraction.Ignore))
                            maxSurfaceGap = Mathf.Max(maxSurfaceGap, Mathf.Abs(sc.GroundHeight - surfHit.point.y));
                    }
                    Check(sc.CrashCount == hillCrashesBefore && !sc.IsCrashed,
                        "scooter rides uphill/downhill offroad without false wall crash crashes=" + (sc.CrashCount - hillCrashesBefore) + " pos=" + sc.transform.position.ToString("0.0"));
                    Check(hillPeakY > hillBaseY + 1.5f, "scooter climbs the offroad hill peakY=" + hillPeakY.ToString("0.00") + " base=" + hillBaseY.ToString("0.00"));
                    Check(maxSurfaceGap < 0.35f, "scooter stays planted on offroad slope maxGap=" + maxSurfaceGap.ToString("0.00"));
                }
            }

            // ---- police: solid cars, 45 km/h trigger, detection range, speed matching ----
            Check(police != null && police.player != null && police.scooter != null, "PoliceManager wired to player + scooter");
            Check(Mathf.Approximately(GameSettings.POLICE_CHASE_TRIGGER_KMH, 45f) &&
                  Mathf.Approximately(GameSettings.POLICE_CAUGHT_WINDOW, 3f) &&
                  GameSettings.POLICE_CAUGHT_PENALTY == 1000 && GameSettings.POLICE_DETECT_RANGE > 0f,
                "police rules: chase >45 km/h, detect range " + GameSettings.POLICE_DETECT_RANGE + "m, 3s remount window, $1000 caught penalty");
            if (police != null)
            {
                GameSettings.PoliceMode = PoliceMode.OFF;
                police.ApplyMode();
                police.Tick(1f / 60f);
                Check(police.ActiveUnits == 0 && GameObject.Find("POLICE/POLICE_CAR_0") == null &&
                      Object.FindObjectsByType<PoliceController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length == 0,
                    "police OFF spawns zero cars (none wander the map) units=" + police.ActiveUnits);

                float roadY = police.GroundY;
                Vector3 ridePos = new Vector3(2f, roadY, -10f);
                ResetScooterForPolice(ridePos, 90f, 0f);

                // Fleet + solid collision bodies.
                GameSettings.PoliceMode = PoliceMode.EASY;
                police.ApplyMode();
                Check(police.ActiveUnits == 4, "police EASY fleet spawned units=" + police.ActiveUnits);
                Check(Mathf.Approximately(police.detectRange, GameSettings.POLICE_DETECT_RANGE) && Mathf.Approximately(police.caughtPenalty, 1000f),
                    "PoliceManager carries detectRange=" + police.detectRange + " caughtPenalty=" + police.caughtPenalty);
                PoliceController car0 = police.Units.Count > 0 ? police.Units[0] : null;
                BoxCollider carBox = car0 != null ? car0.GetComponent<BoxCollider>() : null;
                Check(carBox != null && carBox.enabled && carBox.size.x > 2.0f && carBox.size.z > 4.4f && car0.gameObject.layer == 0,
                    "police cars have solid BoxCollider hitboxes size=" + (carBox != null ? carBox.size.ToString("0.00") : "none"));
                RaycastHit carHit;
                bool carSolid = false;
                if (car0 != null)
                {
                    Vector3 rayFrom = car0.transform.TransformPoint(new Vector3(3f, 0.86f, 0f));
                    carSolid = Physics.Raycast(rayFrom, -car0.transform.right, out carHit, 5f, 1, QueryTriggerInteraction.Ignore) &&
                               carHit.collider.transform == car0.transform;
                }
                Check(carSolid, "police car collider blocks a physics ray (solid in the world)");

                // 45 km/h gate: parked / slow rider inside range is ignored, >45 km/h starts the chase.
                ResetScooterForPolice(ridePos, 90f, 0f);
                for (int i = 0; i < 20; i++) police.Tick(1f / 60f);
                Check(!police.AnyChasing && !police.Detected && police.NearestUnitDistance < police.detectRange,
                    "police ignore a parked rider inside range nearest=" + police.NearestUnitDistance.ToString("0.0"));
                ResetScooterForPolice(ridePos, 90f, 44.9f / 3.6f);
                for (int i = 0; i < 20; i++) police.Tick(1f / 60f);
                Check(!police.AnyChasing && !police.Detected, "police ignore a rider at 44.9 km/h (under the 45 km/h trigger)");
                ResetScooterForPolice(ridePos, 90f, 46f / 3.6f);
                police.Tick(1f / 60f);
                Check(police.Detected && police.AnyChasing, "police start chasing just over 45 km/h nearest=" + police.NearestUnitDistance.ToString("0.0"));

                // Detection range: the same 60 km/h rider is ignored at 60 m and chased at 40 m.
                GameSettings.PoliceMode = PoliceMode.EASY;
                police.ApplyMode();
                Vector3 farPos = new Vector3(42f - 60f, roadY, -10f);   // 60 m west of unit 0's spawn
                ResetScooterForPolice(farPos, 90f, 60f / 3.6f);
                for (int i = 0; i < 12; i++) police.Tick(1f / 60f);
                Check(police.NearestUnitDistance > police.detectRange && !police.Detected && !police.AnyChasing,
                    "police ignore a 60 km/h rider outside detection range nearest=" + police.NearestUnitDistance.ToString("0.0") + " range=" + police.detectRange);
                ResetScooterForPolice(ridePos, 90f, 60f / 3.6f);
                police.Tick(1f / 60f);
                Check(police.Detected && police.AnyChasing && police.NearestUnitDistance <= police.detectRange,
                    "same 60 km/h rider detected inside range nearest=" + police.NearestUnitDistance.ToString("0.0"));

                // Speed matching: chase pace follows the rider's live speed (capped by mode).
                GameSettings.PoliceMode = PoliceMode.MEDIUM;
                police.ApplyMode();
                ResetScooterForPolice(ridePos, 90f, 60f / 3.6f);
                police.Tick(1f / 60f);
                Check(police.Detected && police.AnyChasing && Mathf.Abs(police.PaceKmh - 64f) < 0.05f,
                    "speed match: rider 60 km/h -> chase pace 64 km/h got " + police.PaceKmh.ToString("0.0"));
                float target60 = police.Units.Count > 0 && police.Units[0] != null ? police.Units[0].TargetKmh : -1f;
                Check(Mathf.Abs(target60 - 64f) < 0.1f, "chasing car target speed matches the rider got " + target60.ToString("0.0"));
                for (int i = 0; i < 100; i++) police.Tick(1f / 60f);
                Check(police.MaxActiveSpeedKmh > 55f && police.MaxActiveSpeedKmh <= 64.5f,
                    "police speed up to the rider's pace max=" + police.MaxActiveSpeedKmh.ToString("0.0"));
                SetField(sc, "<SpeedMps>k__BackingField", 30f / 3.6f);
                police.Tick(1f / 60f);
                Check(Mathf.Abs(police.PaceKmh - 34f) < 0.05f, "speed match: rider slows to 30 km/h -> chase pace 34 km/h got " + police.PaceKmh.ToString("0.0"));
                for (int i = 0; i < 75; i++) police.Tick(1f / 60f);
                Check(police.MaxActiveSpeedKmh <= 34.6f && police.MaxActiveSpeedKmh >= 32f,
                    "police slow down when the rider slows max=" + police.MaxActiveSpeedKmh.ToString("0.0"));
                GameSettings.PoliceMode = PoliceMode.MEDIUM;
                police.ApplyMode();
                ResetScooterForPolice(ridePos, 90f, 80f / 3.6f);
                police.Tick(1f / 60f);
                Check(Mathf.Abs(police.PaceKmh - 80f) < 0.05f, "speed match: rider 80 km/h -> pace capped at 80 km/h got " + police.PaceKmh.ToString("0.0"));
                for (int i = 0; i < 125; i++) police.Tick(1f / 60f);
                Check(police.MaxActiveSpeedKmh > 76f && police.MaxActiveSpeedKmh <= 80.6f,
                    "police speed up with the rider to the mode cap max=" + police.MaxActiveSpeedKmh.ToString("0.0"));

                RunPoliceChase(PoliceMode.EASY, GameSettings.POLICE_EASY_KMH);
                RunPoliceChase(PoliceMode.MEDIUM, GameSettings.POLICE_MEDIUM_KMH);

                // HARD: unit 0 runs the intercept - aims at a road point ahead of the rider's velocity
                // and parks broadside across the lane when it gets there.
                GameSettings.PoliceMode = PoliceMode.HARD;
                police.ApplyMode();
                ResetScooterForPolice(ridePos, 90f, 126f / 3.6f);   // above the 120 cap: pace clamps to 120
                bool hardChase = false, cutoff = false, held = false;
                float maxHard = 0f, maxPace = 0f;
                for (int i = 0; i < 360; i++)
                {
                    police.Tick(1f / 60f);
                    maxHard = Mathf.Max(maxHard, police.MaxActiveSpeedKmh);
                    maxPace = Mathf.Max(maxPace, police.PaceKmh);
                    hardChase |= police.AnyChasing;
                    cutoff |= police.HardCutoffActive;
                    if (police.Units.Count > 0 && police.Units[0] != null && police.Units[0].Holding) held = true;
                }
                Check(hardChase && maxHard > 110f && maxHard <= GameSettings.POLICE_HARD_KMH + 0.6f && Mathf.Abs(maxPace - 120f) < 0.1f,
                    "police HARD chases at the 120 km/h cap max=" + maxHard.ToString("0.0") + " pace=" + maxPace.ToString("0.0"));
                Check(cutoff && held, "police HARD interceptor aims ahead of the rider + parks broadside cutoff=" + cutoff + " held=" + held);
                Check(police.Units.Count > 0 && police.Units[0] != null && police.Units[0].role == PoliceRole.Intercept,
                    "police HARD unit 0 is the interceptor role=" + (police.Units.Count > 0 && police.Units[0] != null ? police.Units[0].role.ToString() : "none"));

                // ---- car touch -> crash -> 3s get-back-on window -> caught -$1,000 ----
                GameSettings.PoliceMode = PoliceMode.EASY;
                police.ApplyMode();
                ResetScooterForPolice(ridePos, 90f, 0f);
                eco.ResetProgress();
                SetField(eco, "<Cash>k__BackingField", 1500);
                Check(eco.Cash == 1500, "caught penalty test starts with $1500");
                PoliceController bus = police.Units.Count > 0 ? police.Units[0] : null;
                int touchBefore = police.TouchCrashCount;
                int scCrashesBefore = sc.CrashCount;
                int caughtBefore = police.CaughtCount;
                Vector3 riderW = pc.transform.position;
                if (bus != null)
                {
                    bus.yaw = 90f; bus.role = PoliceRole.Patrol; bus.holdTimer = 0f;
                    bus.currentNode = CassWorldLayout.NodeId(9, 9);
                    bus.prevNode = bus.currentNode;
                    bus.nextNode = CassWorldLayout.NodeId(10, 9);
                    bus.transform.position = new Vector3(riderW.x - 12f, roadY, riderW.z);
                    bus.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    bus.targetPoint = new Vector3(42f, roadY, riderW.z);
                    bus.speed = police.patrolKmh / 3.6f;
                    bus.targetSpeed = police.patrolKmh / 3.6f;
                }
                Physics.SyncTransforms();
                int touchFrame = -1;
                for (int i = 0; i < 150; i++)
                {
                    police.Tick(1f / 60f);
                    if (sc.IsCrashed) { touchFrame = i; break; }
                }
                Check(touchFrame >= 0 && sc.IsCrashed && police.TouchCrashCount == touchBefore + 1 && sc.CrashCount == scCrashesBefore + 1,
                    "police car driving into the rider crashes them frame=" + touchFrame + " touchCrashes=" + (police.TouchCrashCount - touchBefore));
                Check(police.CaughtWindowActive && Mathf.Abs(police.CaughtTimer - police.caughtWindow) < 0.05f,
                    "touch crash opens the 3s get-back-on window timer=" + police.CaughtTimer.ToString("0.00"));
                int caughtFrame = -1;
                for (int i = 1; i <= 240; i++)
                {
                    police.Tick(1f / 60f);
                    if (police.CaughtCount > caughtBefore) { caughtFrame = i; break; }
                }
                Check(police.CaughtCount == caughtBefore + 1 && caughtFrame >= 178 && caughtFrame <= 183,
                    "no remount in time -> caught 3.0s after the crash frames=" + caughtFrame + " (" + (caughtFrame / 60f).ToString("0.00") + "s)");
                Check(eco.Cash == 500, "caught penalty loses $1,000 (1500 -> 500) cash=" + eco.Cash);
                Check(!sc.IsCrashed && !police.CaughtWindowActive && police.CaughtTimer <= 0f && !police.AnyChasing,
                    "caught ends the crash + chase, window closes timer=" + police.CaughtTimer.ToString("0.00"));
                RunOnce(hudUpdate, hud);
                Check(hud.popupText.text.Contains("CAUGHT") && hud.popupText.text.Contains("1000"),
                    "HUD popup shows the caught penalty '" + hud.popupText.text + "'");

                // ---- remount with W inside the window: no penalty ----
                GameSettings.PoliceMode = PoliceMode.EASY;
                police.ApplyMode();
                ResetScooterForPolice(ridePos, 90f, 0f);
                eco.ResetProgress();
                SetField(eco, "<Cash>k__BackingField", 1500);
                PoliceController bus2 = police.Units.Count > 0 ? police.Units[0] : null;
                int touchBefore2 = police.TouchCrashCount;
                int caughtBefore2 = police.CaughtCount;
                Vector3 riderW2 = pc.transform.position;
                if (bus2 != null)
                {
                    bus2.yaw = 90f; bus2.role = PoliceRole.Patrol; bus2.holdTimer = 0f;
                    bus2.currentNode = CassWorldLayout.NodeId(9, 9);
                    bus2.prevNode = bus2.currentNode;
                    bus2.nextNode = CassWorldLayout.NodeId(10, 9);
                    bus2.transform.position = new Vector3(riderW2.x - 12f, roadY, riderW2.z);
                    bus2.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    bus2.targetPoint = new Vector3(42f, roadY, riderW2.z);
                    bus2.speed = police.patrolKmh / 3.6f;
                    bus2.targetSpeed = police.patrolKmh / 3.6f;
                }
                Physics.SyncTransforms();
                bool crashed2 = false;
                for (int i = 0; i < 150; i++)
                {
                    police.Tick(1f / 60f);
                    if (sc.IsCrashed) { crashed2 = true; break; }
                }
                Check(crashed2 && police.CaughtWindowActive, "second car hit crashes the rider and opens the remount window");
                int cashAtCrash2 = eco.Cash;
                // One W tap latches the remount; the rider gets back on once the slide ends.
                Step(1, new KeyboardState(Key.W));
                int backOnFrame = -1;
                for (int i = 0; i < 170; i++)
                {
                    Step(1, new KeyboardState());
                    police.Tick(1f / 60f);
                    if (!sc.IsCrashed && !sc.IsRecovering) { backOnFrame = i; break; }
                }
                Check(backOnFrame >= 0 && backOnFrame < 180, "W gets the rider back on within the 3s window frames=" + backOnFrame);
                Check(police.CaughtCount == caughtBefore2 && eco.Cash == cashAtCrash2 && eco.Cash == 1500,
                    "getting back on within 3s avoids getting caught ($1500 kept) cash=" + eco.Cash + " caught=" + police.CaughtCount);
                Check(!police.CaughtWindowActive && police.TouchCrashCount == touchBefore2 + 1,
                    "remount clears the caught window with no penalty");

                // Back to OFF: the whole fleet disappears again.
                GameSettings.PoliceMode = PoliceMode.OFF;
                police.ApplyMode();
                Check(police.ActiveUnits == 0 && GameObject.Find("POLICE/POLICE_CAR_0") == null, "police OFF clears the fleet again");
            }

            // ---- owner menu lock, actions, grants, moderation, modal lifecycle ----
            net.LoadModerationLists();
            net.ApplyLoginResult(new LoginResult { PlayFabId = "PF_TEST_ACCOUNT", NewlyCreated = false });
            Check(!net.IsOwner, "non-owner PlayFab account is not owner");
            Check(net.IsOwnerPlayFabId(CassNetwork.OwnerPlayFabId) &&
                  !net.IsOwnerPlayFabId("63edf734eff13b7f") &&
                  !net.IsOwnerPlayFabId("63EDF734EFF13B7F ") &&
                  !net.IsOwnerPlayFabId("63EDF734EFF13B70") &&
                  !net.IsOwnerPlayFabId("") && !net.IsOwnerPlayFabId(null),
                "owner PlayFab id lock is exact, non-empty and case-sensitive");

            int rejectCashBefore = eco.Cash;
            int rejectedEventsBefore = net.RejectedOwnerEvents;
            MethodInfo ownerHandle = typeof(CassNetwork).GetMethod("HandleOwnerActionFrom", BindingFlags.Public | BindingFlags.Instance);
            Hashtable forgedGrant = new Hashtable();
            forgedGrant["action"] = "grantcash";
            forgedGrant["target"] = "PF_TEST_ACCOUNT";
            forgedGrant["amount"] = 5000;
            InvokeArgs(ownerHandle, net, new object[] { "5E241F0A99246A61", forgedGrant });
            InvokeArgs(ownerHandle, net, new object[] { "PF_TEST_ACCOUNT", forgedGrant });
            InvokeArgs(ownerHandle, net, new object[] { "", forgedGrant });
            Check(net.RejectedOwnerEvents == rejectedEventsBefore + 3 && eco.Cash == rejectCashBefore,
                "owner events from non-owner senders are rejected rejected=" + (net.RejectedOwnerEvents - rejectedEventsBefore) + " cash=" + eco.Cash);
            Check(!net.SendOwnerAction("grantcash", "PF_TEST_ACCOUNT", null, 5000) && eco.Cash == rejectCashBefore,
                "SendOwnerAction refuses a non-owner caller");

            OwnerMenuUI ownerUi = Object.FindFirstObjectByType<OwnerMenuUI>();
            GameObject hudCanvas = GameObject.Find("HUD_CANVAS");
            Check(ownerUi != null && ownerUi.ownerButton != null && ownerUi.panel != null && ownerUi.network == net &&
                  hudCanvas != null && hudCanvas.transform.Find("BTN_OWNER") != null && hudCanvas.transform.Find("OWNER_PANEL") != null,
                "OwnerMenuUI built at runtime on HUD_CANVAS with OWNER button + panel");
            Check(!ownerUi.ownerButton.gameObject.activeSelf && !ownerUi.PanelOpen,
                "owner button hidden while logged in as a non-owner");
            ownerUi.OpenPanel();
            Check(!ownerUi.PanelOpen && !OwnerMenuUI.AnyModalOpen, "non-owner cannot open the owner panel");

            net.ApplyLoginResult(new LoginResult { PlayFabId = CassNetwork.OwnerPlayFabId, NewlyCreated = false });
            Check(net.IsOwner && ownerUi.ownerButton.gameObject.activeSelf, "owner button appears for the exact owner PlayFab id");

            // Owner-sent relayed events apply only from the exact owner id and with a valid payload.
            eco.ResetProgress();
            Hashtable relayedGrant = new Hashtable();
            relayedGrant["action"] = "grantcash";
            relayedGrant["target"] = CassNetwork.OwnerPlayFabId;
            relayedGrant["amount"] = 250;
            int appliedBeforeRelay = net.OwnerActionsApplied;
            int cashGrantsBeforeRelay = net.OwnerCashGrants;
            InvokeArgs(ownerHandle, net, new object[] { CassNetwork.OwnerPlayFabId, relayedGrant });
            Check(eco.Cash == 250 && net.OwnerActionsApplied == appliedBeforeRelay + 1 &&
                  net.OwnerCashGrants == cashGrantsBeforeRelay + 1 &&
                  net.LastOwnerAction == "grantcash:" + CassNetwork.OwnerPlayFabId + ":250",
                "owner-sent grantcash event applies locally cash=" + eco.Cash + " last=" + net.LastOwnerAction);
            int ownerRejectsBefore = net.RejectedOwnerEvents;
            Hashtable badAction = new Hashtable();
            badAction["action"] = "selfdestruct";
            badAction["target"] = CassNetwork.OwnerPlayFabId;
            Hashtable badAmount = new Hashtable();
            badAmount["action"] = "grantcash";
            badAmount["target"] = CassNetwork.OwnerPlayFabId;
            badAmount["amount"] = 0;
            InvokeArgs(ownerHandle, net, new object[] { CassNetwork.OwnerPlayFabId, badAction });
            InvokeArgs(ownerHandle, net, new object[] { CassNetwork.OwnerPlayFabId, badAmount });
            InvokeArgs(ownerHandle, net, new object[] { "63edf734eff13b7f", relayedGrant });
            InvokeArgs(ownerHandle, net, new object[] { CassNetwork.OwnerPlayFabId, null });
            Check(net.RejectedOwnerEvents == ownerRejectsBefore + 4 && eco.Cash == 250,
                "invalid payloads and wrong-case sender ids are rejected rejected=" + (net.RejectedOwnerEvents - ownerRejectsBefore));

            // Owner action validation + clamping.
            Check(!net.SendOwnerAction("bogus", CassNetwork.OwnerPlayFabId) &&
                  !net.SendOwnerAction("grantcash", CassNetwork.OwnerPlayFabId, null, 0) &&
                  !net.SendOwnerAction("grantcash", CassNetwork.OwnerPlayFabId, null, -100) &&
                  !net.SendOwnerAction("grantcash", "", null, 100) &&
                  !net.SendOwnerAction("grantcosmetic", CassNetwork.OwnerPlayFabId, "not_a_cosmetic") &&
                  !net.SendOwnerAction("grantpart", CassNetwork.OwnerPlayFabId, "not_a_part") &&
                  eco.Cash == 250,
                "owner actions reject unknown actions, bad catalogue ids, empty targets and non-positive cash");
            int cashBeforeRemote = eco.Cash;
            Check(net.SendOwnerAction("grantcash", "5E241F0A99246A61", null, 500) && eco.Cash == cashBeforeRemote,
                "remote-targeted offline cash grant does not credit the local wallet");
            eco.ResetProgress();
            Check(net.SendOwnerAction("grantcash", CassNetwork.OwnerPlayFabId, null, int.MaxValue) &&
                  eco.Cash == CassNetwork.MaxOwnerCashGrant,
                "owner cash grant clamps at MaxOwnerCashGrant cash=" + eco.Cash);

            // Owner panel UI: selection, buttons, status readout.
            eco.ResetProgress();
            Cosmetics.ClearAll();
            ScooterUpgrades.ClearAll();
            int uiCashStart = eco.Cash;
            int uiCashGrantsStart = net.OwnerCashGrants;
            int uiCosGrantsStart = net.OwnerCosmeticGrants;
            int uiPartGrantsStart = net.OwnerPartGrants;
            ownerUi.OpenPanel();
            Check(ownerUi.PanelOpen && OwnerMenuUI.AnyModalOpen && CassNetworkUI.AnyModalOpen && CassNetworkUI.BlocksGameplay &&
                  Cursor.lockState == CursorLockMode.None && Cursor.visible,
                "owner panel opens as a blocking modal with free cursor");
            Check(ownerUi.TargetCount == 1 && ownerUi.TargetIndex == 0 && ownerUi.targetText.text.Contains(CassNetwork.OwnerPlayFabId) &&
                  ownerUi.targetText.text.Contains("(LOCAL)"),
                "owner panel lists the local player with PlayFab id target=" + ownerUi.targetText.text);
            ownerUi.cashSmallButton.onClick.Invoke();
            Check(eco.Cash == uiCashStart + OwnerMenuUI.CashSmall && net.OwnerCashGrants == uiCashGrantsStart + 1 &&
                  net.LastOwnerAction == "grantcash:" + CassNetwork.OwnerPlayFabId + ":" + OwnerMenuUI.CashSmall &&
                  ownerUi.statusText.text.Contains("LAST: grantcash"),
                  "owner panel CASH button grants $" + OwnerMenuUI.CashSmall + " cash=" + eco.Cash);
            ownerUi.cashMediumButton.onClick.Invoke();
            ownerUi.cashLargeButton.onClick.Invoke();
            Check(eco.Cash == uiCashStart + OwnerMenuUI.CashSmall + OwnerMenuUI.CashMedium + OwnerMenuUI.CashLarge &&
                  net.OwnerCashGrants == uiCashGrantsStart + 3,
                "owner panel $10,000 + $100,000 buttons grant their amounts cash=" + eco.Cash);
            CosmeticItem uiCosmetic = Cosmetics.At(ownerUi.CosmeticIndex);
            ownerUi.grantCosmeticButton.onClick.Invoke();
            Check(Cosmetics.IsOwned(uiCosmetic.id) && net.OwnerCosmeticGrants == uiCosGrantsStart + 1 &&
                  net.LastOwnerAction == "grantcosmetic:" + CassNetwork.OwnerPlayFabId + ":" + uiCosmetic.id &&
                  ownerUi.cosmeticText.text.Contains("[OWNED]"),
                  "owner panel COSMETIC button grants " + uiCosmetic.id + " text=" + ownerUi.cosmeticText.text);
            UpgradeItem uiPart = ScooterUpgrades.Catalogue[ownerUi.PartIndex];
            ownerUi.grantPartButton.onClick.Invoke();
            Check(ScooterUpgrades.IsOwned(uiPart.id) && net.OwnerPartGrants == uiPartGrantsStart + 1 &&
                  net.LastOwnerAction == "grantpart:" + CassNetwork.OwnerPlayFabId + ":" + uiPart.id &&
                  ownerUi.partText.text.Contains("[OWNED]"),
                  "owner panel PART button grants " + uiPart.id + " text=" + ownerUi.partText.text);
            ownerUi.SelectNextCosmetic();
            ownerUi.SelectPrevCosmetic();
            ownerUi.SelectNextPart();
            ownerUi.SelectPrevPart();
            Check(ownerUi.CosmeticIndex == 0 && ownerUi.PartIndex == 0, "owner panel cosmetic/part selectors wrap cleanly");

            // Moderation buttons on the selected local target + remote-id persistence.
            ownerUi.muteButton.onClick.Invoke();
            Check(net.IsMutedPlayFabId(CassNetwork.OwnerPlayFabId) && ownerUi.muteButtonLabel.text == "UNMUTE" &&
                  PlayerPrefs.GetString(CassNetwork.MuteListPrefKey, "").Contains(CassNetwork.OwnerPlayFabId),
                  "owner panel MUTE persists the PlayFab id and flips to UNMUTE");
            ownerUi.muteButton.onClick.Invoke();
            Check(!net.IsMutedPlayFabId(CassNetwork.OwnerPlayFabId) && ownerUi.muteButtonLabel.text == "MUTE" &&
                  PlayerPrefs.GetString(CassNetwork.MuteListPrefKey, "") == "",
                  "owner panel UNMUTE clears the mute and restores the MUTE label");
            ownerUi.kickButton.onClick.Invoke();
            Check(net.SelfKickedByOwner && ownerUi.statusText.text.Contains("KICKED"),
                "owner panel KICK targets the selected player status=" + ownerUi.statusText.text);
            SetField(net, "<SelfKickedByOwner>k__BackingField", false);
            ownerUi.banButton.onClick.Invoke();
            Check(net.IsBannedPlayFabId(CassNetwork.OwnerPlayFabId) && net.SelfKickedByOwner &&
                  PlayerPrefs.GetString(CassNetwork.BanListPrefKey, "").Contains(CassNetwork.OwnerPlayFabId),
                  "owner panel BAN persists the PlayFab id ban and removes the target");
            Check(net.SendOwnerAction("unban", CassNetwork.OwnerPlayFabId) && !net.IsBannedPlayFabId(CassNetwork.OwnerPlayFabId) &&
                  PlayerPrefs.GetString(CassNetwork.BanListPrefKey, "") == "",
                "owner unban clears the panel ban");
            SetField(net, "<SelfKickedByOwner>k__BackingField", false);
            Check(net.SendOwnerAction("ban", "5E241F0A99246A61") && net.IsBannedPlayFabId("5E241F0A99246A61") &&
                  PlayerPrefs.GetString(CassNetwork.BanListPrefKey, "").Contains("5E241F0A99246A61"),
                "owner ban of a remote PlayFab id persists to PlayerPrefs");
            net.LoadModerationLists();
            Check(net.IsBannedPlayFabId("5E241F0A99246A61"), "ban list reloads from PlayerPrefs");
            Check(net.SendOwnerAction("unban", "5E241F0A99246A61") && !net.IsBannedPlayFabId("5E241F0A99246A61") &&
                  PlayerPrefs.GetString(CassNetwork.BanListPrefKey, "") == "",
                "unban removes the remote PlayFab id");
            Check(net.SendOwnerAction("mute", "5E241F0A99246A61") && net.IsMutedPlayFabId("5E241F0A99246A61") &&
                  PlayerPrefs.GetString(CassNetwork.MuteListPrefKey, "").Contains("5E241F0A99246A61"),
                "owner mute of a remote PlayFab id persists to PlayerPrefs");
            net.LoadModerationLists();
            Check(net.IsMutedPlayFabId("5E241F0A99246A61"), "mute list reloads from PlayerPrefs");
            Check(net.SendOwnerAction("unmute", "5E241F0A99246A61") && !net.IsMutedPlayFabId("5E241F0A99246A61") &&
                  PlayerPrefs.GetString(CassNetwork.MuteListPrefKey, "") == "",
                "unmute removes the remote PlayFab id");

            // Modal lifecycle + exclusivity.
            ownerUi.closeButton.onClick.Invoke();
            // Batch mode never holds CursorLockMode.Locked; assert the lock via visible.
            Check(!ownerUi.PanelOpen && !OwnerMenuUI.AnyModalOpen && !CassNetworkUI.AnyModalOpen && !CassNetworkUI.BlocksGameplay &&
                  !Cursor.visible,
                "owner panel close button closes it and re-locks the cursor");
            ownerUi.ownerButton.onClick.Invoke();
            Check(ownerUi.PanelOpen && OwnerMenuUI.AnyModalOpen && CassNetworkUI.BlocksGameplay, "HUD OWNER button opens the owner panel");
            Check(ownerUi.panel.transform.GetSiblingIndex() == ownerUi.panel.transform.parent.childCount - 1,
                "open owner panel renders above every other HUD sibling");
            Check(CassNetworkUI.CloseModalOnEscape() && !ownerUi.PanelOpen && !CassNetworkUI.BlocksGameplay,
                "ESC closes the owner panel");
            ownerUi.OpenPanel();
            netUi.OpenRoomPanel();
            Check(!ownerUi.PanelOpen && netUi.roomPanel.activeSelf && !OwnerMenuUI.AnyModalOpen,
                "opening ROOM panel closes the owner panel");
            netUi.ClosePanels();
            ownerUi.OpenPanel();
            netUi.OpenChatPanel();
            Check(!ownerUi.PanelOpen && netUi.chatPanel.activeSelf, "opening CHAT panel closes the owner panel");
            netUi.ClosePanels();
            ownerUi.OpenPanel();
            OwnerMenuUI.ForceCloseAll();
            Check(!ownerUi.PanelOpen && !OwnerMenuUI.AnyModalOpen && !CassNetworkUI.BlocksGameplay,
                "OwnerMenuUI.ForceCloseAll closes the panel");

            // Clean owner state and confirm the lock closes again for a non-owner.
            Cosmetics.ClearAll();
            ScooterUpgrades.ClearAll();
            eco.ResetProgress();
            net.ApplyLoginResult(new LoginResult { PlayFabId = "PF_TEST_ACCOUNT", NewlyCreated = false });
            Check(!net.IsOwner && !ownerUi.ownerButton.gameObject.activeSelf, "owner button hides again for a non-owner login");
            ownerUi.OpenPanel();
            Check(!ownerUi.PanelOpen && !OwnerMenuUI.AnyModalOpen, "non-owner login cannot open the owner panel");

            // ---- NPC traffic: unique car pool, density presets, speeds, collisions toggle, pause ----
            NpcTraffic traffic = Object.FindFirstObjectByType<NpcTraffic>();
            Check(traffic != null && traffic.paintSourceMats != null && traffic.paintSourceMats.Length == NpcTraffic.PaintVariantCount &&
                  traffic.StreetSpeedKmh == 40f && traffic.HighwaySpeedKmh == 80f,
                "NPC_TRAFFIC wired with 9 project paint materials + 40/80 km/h speeds");
            if (traffic != null)
            {
                MethodInfo trafficUpdate = typeof(NpcTraffic).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                GameSettings.NpcCars = NpcCarMode.OFF;
                Check(traffic.ActiveCars == 0 && traffic.ActiveColliders == 0 && traffic.ActiveHighwayCars == 0,
                    "NPC CARS OFF parks every car cars=" + traffic.ActiveCars);
                GameSettings.NpcCars = NpcCarMode.PERFORMANCE;
                Check(traffic.ActiveCars == 6 && traffic.ActiveColliders == 6 && traffic.ActiveHighwayCars == 2 &&
                      traffic.UniqueModelsActive == 6 && traffic.UniquePaintsActive == 6,
                    "NPC CARS PERFORMANCE runs 6 cars: 2 highway, all 6 bodies, 6 paints cars=" + traffic.ActiveCars);
                GameSettings.NpcCars = NpcCarMode.NORMAL;
                Check(traffic.ActiveCars == 14 && traffic.ActiveColliders == 14 && traffic.ActiveHighwayCars == 4 &&
                      traffic.UniqueModelsActive == 6 && traffic.UniquePaintsActive == 9,
                    "NPC CARS NORMAL runs 14 cars: 4 highway, all 6 bodies, all 9 paints cars=" + traffic.ActiveCars +
                    " models=" + traffic.UniqueModelsActive + " paints=" + traffic.UniquePaintsActive);
                GameSettings.NpcCars = NpcCarMode.BUSY;
                Check(traffic.ActiveCars == 24 && traffic.ActiveColliders == 24 && traffic.ActiveHighwayCars == 6 &&
                      traffic.UniqueModelsActive == 6 && traffic.UniquePaintsActive == 9,
                    "NPC CARS BUSY runs 24 cars: 6 highway, all 6 bodies, all 9 paints cars=" + traffic.ActiveCars);
                HashSet<string> pairs = new HashSet<string>();
                for (int i = 0; i < traffic.ActiveCars; i++)
                {
                    string lbl = traffic.CarLabel(i);
                    string[] parts = lbl.Split('/');
                    if (parts.Length >= 2) pairs.Add(parts[0] + "/" + parts[1]);
                }
                Check(pairs.Count == 18, "BUSY pool spans 18 unique model/paint combinations unique=" + pairs.Count);

                GameSettings.NpcCarCollisions = false;
                Check(traffic.ActiveCars == 24 && traffic.ActiveColliders == 0 && !traffic.CarColliderEnabled(0),
                    "NPC COLLISIONS OFF disables all 24 car colliders active=" + traffic.ActiveColliders);
                GameSettings.NpcCarCollisions = true;
                Check(traffic.ActiveColliders == 24 && traffic.CarColliderEnabled(0),
                    "NPC COLLISIONS ON re-enables all 24 car colliders active=" + traffic.ActiveColliders);

                int streetIdx = -1, hwyIdx = -1;
                for (int i = 0; i < traffic.ActiveCars; i++)
                {
                    if (traffic.CarIsHighway(i)) { if (hwyIdx < 0) hwyIdx = i; }
                    else if (streetIdx < 0) streetIdx = i;
                }
                Check(streetIdx >= 0 && hwyIdx >= 0, "traffic pool mixes street and highway cars street=" + streetIdx + " highway=" + hwyIdx);
                if (streetIdx >= 0 && hwyIdx >= 0 && trafficUpdate != null)
                {
                    pause.SetPaused(false);
                    Vector3 lastS = traffic.CarPosition(streetIdx), lastH = traffic.CarPosition(hwyIdx);
                    float moveS = 0f, moveH = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        Invoke(trafficUpdate, traffic);
                        Vector3 ns = traffic.CarPosition(streetIdx), nh = traffic.CarPosition(hwyIdx);
                        moveS += Vector3.Distance(lastS, ns);
                        moveH += Vector3.Distance(lastH, nh);
                        lastS = ns; lastH = nh;
                    }
                    Check(moveS > 0.2f && moveH > 0.2f, "NPC street + highway cars advance while unpaused street=" + moveS.ToString("0.00") + "m highway=" + moveH.ToString("0.00") + "m");
                    pause.SetPaused(true);
                    Vector3 pauseS = traffic.CarPosition(streetIdx), pauseH = traffic.CarPosition(hwyIdx);
                    for (int k = 0; k < 3; k++) Invoke(trafficUpdate, traffic);
                    Check(Vector3.Distance(pauseS, traffic.CarPosition(streetIdx)) < 0.0001f &&
                          Vector3.Distance(pauseH, traffic.CarPosition(hwyIdx)) < 0.0001f,
                        "paused NPC traffic holds every car still");
                    pause.SetPaused(false);
                }
                GameSettings.NpcCars = GameSettings.DEFAULT_NPC_CARS;
                GameSettings.NpcCarCollisions = true;
                Check(traffic.ActiveCars == GameSettings.NPC_CARS_NORMAL && traffic.ActiveColliders == GameSettings.NPC_CARS_NORMAL,
                    "NPC traffic returns to default NORMAL preset");
            }

            // Restore default settings after the run.
            GameSettings.MaxSpeedKmh = GameSettings.DEFAULT_SPEED_KMH;
            GameSettings.AccelerationSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.BrakingSetting = GameSettings.DEFAULT_DRIVE;
            GameSettings.PoliceMode = PoliceMode.EASY;

            Finish();
        }

        static void ResetScooterForPolice(Vector3 ground, float yawDeg, float speedMps)
        {
            SetField(sc, "groundPos", ground);
            SetField(sc, "yaw", yawDeg);
            SetField(sc, "steerInput", 0f);
            SetField(sc, "steerVisual", 0f);
            SetField(sc, "wheelieDeg", 0f);
            SetField(sc, "wheelieRate", 0f);
            SetField(sc, "leanRoll", 0f);
            SetField(sc, "verticalVelocity", 0f);
            SetField(sc, "grounded", true);
            SetField(sc, "loopout", false);
            SetField(sc, "lockout", false);
            SetField(sc, "wheelieAnnounced", false);
            SetField(sc, "wheelieLatched", false);
            SetField(sc, "crashed", false);
            SetField(sc, "recovering", false);
            SetField(sc, "crashTimer", 0f);
            SetField(sc, "recoverTimer", 0f);
            SetField(sc, "crashRoll", 0f);
            SetField(sc, "crashSide", 1);
            SetField(sc, "crashRollVel", 0f);
            SetField(sc, "crashPitch", 0f);
            SetField(sc, "crashPitchVel", 0f);
            SetField(sc, "crashLateral", 0f);
            SetField(sc, "crashBounce", 0f);
            SetField(sc, "crashBounceVel", 0f);
            SetField(sc, "crashYawRate", 0f);
            SetField(sc, "crashImpact", 0f);
            SetField(sc, "wasMounted", true);
            SetField(sc, "policeHold", false);
            SetField(sc, "remountRequested", false);
            SetField(sc, "trick1Held", false);
            SetField(sc, "trick2Held", false);
            SetField(sc, "feetSwapHeld", false);
            SetField(sc, "trick4Held", false);
            SetField(sc, "<SpeedMps>k__BackingField", speedMps);
            if (rig != null) { rig.Crashed = false; rig.ResetStunts(); }
            sc.IsMounted = true;
            if (pc != null && pc.transform.parent == sc.rideAnchor)
            {
                pc.transform.localPosition = Vector3.zero;
                pc.transform.localRotation = Quaternion.identity;
            }
            sc.transform.position = ground + Vector3.up * sc.rideHeight;
            sc.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            Physics.SyncTransforms();
        }

        static void RunPoliceChase(PoliceMode mode, float cap)
        {
            GameSettings.PoliceMode = mode;
            police.ApplyMode();
            float roadY = police.GroundY;
            ResetScooterForPolice(new Vector3(2f, roadY, -10f), 90f, 60f / 3.6f);
            float expectPace = Mathf.Min(cap, 64f);   // 60 km/h rider + 4 km/h match bonus, capped by mode
            float maxKmh = 0f;
            bool chasing = false, detected = false;
            for (int i = 0; i < 120; i++)
            {
                police.Tick(1f / 60f);
                detected |= police.Detected;
                chasing |= police.AnyChasing;
                maxKmh = Mathf.Max(maxKmh, police.MaxActiveSpeedKmh);
            }
            Check(police.ActiveUnits == 4, "police " + mode + " fleet spawned units=" + police.ActiveUnits);
            Check(detected && chasing, "police " + mode + " chase a 60 km/h rider inside range");
            Check(Mathf.Abs(police.PaceKmh - expectPace) < 0.05f,
                "police " + mode + " pace matches the rider (+4, cap " + cap + ") pace=" + police.PaceKmh.ToString("0.0"));
            Check(maxKmh <= cap + 0.6f && maxKmh >= expectPace - 8f,
                "police " + mode + " speed tops out near " + expectPace + " km/h got=" + maxKmh.ToString("0.0"));
        }

        static float ClassGroundY(Transform mapT)
        {
            Transform cube = mapT.Find("Cube");
            if (cube != null && cube.GetComponent<Collider>() != null) return cube.GetComponent<Collider>().bounds.max.y;
            return 0.0307f;
        }

        static Color32 Texel(Texture2D t, Vector2 p)
        {
            Color32[] px = t.GetPixels32();
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, t.width - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, t.height - 1);
            return px[y * t.width + x];
        }

        static void SetEnvActive(bool on)
        {
            if (envRoots == null)
            {
                List<GameObject> list = new List<GameObject>();
                GameObject map = GameObject.Find("Map");
                if (map != null)
                {
                    foreach (Transform t in map.transform)
                        if (t.name == "ROADS" || t.name == "ROAD_MARKINGS" || t.name == "SIDEWALKS" || t.name == "HOUSES" || t.name == "BUILDINGS" ||
                            t.name == "HIGHWAY" || t.name == "HIGHWAY_MARKINGS" || t.name == "BRIDGE" || t.name == "RIVER" || t.name == "OFFROAD" ||
                            t.name == "SPAWN_HOUSE" || t.name == "PROPS" || t.name == "PARKS" || t.name == "SKATE")
                            list.Add(t.gameObject);
                }
                envRoots = list.ToArray();
            }
            for (int i = 0; i < envRoots.Length; i++) if (envRoots[i] != null) envRoots[i].SetActive(on);
            Physics.SyncTransforms();
        }

        static CosmeticsUI.Row FindCosRow(CosmeticsUI ui, string id)
        {
            if (ui == null || ui.rows == null) return default(CosmeticsUI.Row);
            for (int i = 0; i < ui.rows.Length; i++)
                if (ui.rows[i].id == id) return ui.rows[i];
            return default(CosmeticsUI.Row);
        }

        static bool ColorClose(Color a, Color b, float eps = 0.004f)
        {
            return Mathf.Abs(a.r - b.r) <= eps && Mathf.Abs(a.g - b.g) <= eps &&
                   Mathf.Abs(a.b - b.b) <= eps && Mathf.Abs(a.a - b.a) <= eps;
        }

        static int LevelUpCash(int startLevel, int levels)
        {
            int total = 0;
            for (int i = 1; i <= levels; i++) total += 50 * (startLevel + i);
            return total;
        }

        static void DriveQuestMetric(QuestMetric metric, float amount)
        {
            switch (metric)
            {
                case QuestMetric.WheelieSeconds:
                    Quests.TickRide(amount, 0f, true);
                    break;
                case QuestMetric.Tricks:
                    for (int i = 0; i < Mathf.RoundToInt(amount); i++) Quests.AddTrick();
                    break;
                case QuestMetric.DistanceMeters:
                    // Slow speed keeps the speed all-time quest out of a distance test.
                    Quests.TickRide(amount / 5f, 5f, false);
                    break;
                case QuestMetric.CashEarned:
                    Quests.AddEarned(amount, 0f);
                    break;
                case QuestMetric.TopSpeedMps:
                    Quests.TickRide(0.001f, amount, false);
                    break;
                case QuestMetric.XpEarned:
                    Quests.AddEarned(0f, amount);
                    break;
                case QuestMetric.WheelieCount:
                    for (int i = 0; i < Mathf.RoundToInt(amount); i++) Quests.AddWheelieStart();
                    break;
            }
        }

        static Key CharToKey(char c)
        {
            if (c == ' ') return Key.Space;
            if (c >= 'A' && c <= 'Z') return (Key)((int)Key.A + (c - 'A'));
            if (c >= 'a' && c <= 'z') return (Key)((int)Key.A + (c - 'a'));
            if (c >= '1' && c <= '9') return (Key)((int)Key.Digit1 + (c - '1'));
            if (c == '0') return Key.Digit0;
            if (c == '-') return Key.Minus;
            return Key.None;
        }

        static void TypeInto(CassTextField field, string text)
        {
            foreach (char c in text)
            {
                Key k = CharToKey(c);
                if (k == Key.None) continue;
                InputSystem.QueueStateEvent(kb, new KeyboardState(k));
                InputSystem.Update();
                Invoke(textUpdate, field);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.Update();
                Invoke(textUpdate, field);
            }
        }

        static void PressKeyOn(CassTextField field, Key key)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            InputSystem.Update();
            Invoke(textUpdate, field);
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            InputSystem.Update();
            Invoke(textUpdate, field);
        }

        static void RunOnce(MethodInfo mi, object target) { Invoke(mi, target); }

        static void Finish()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Tick;
                Debug.Log("[SMOKE] DONE failures=" + failures);
                EditorApplication.Exit(failures == 0 ? 0 : 1);
                return;
            }
            GameSettings.Theme = TimeTheme.DAY;
            EditorApplication.ExitPlaymode();
            stage = 99;
            stageTime = (float)EditorApplication.timeSinceStartup;
        }
    }
}


















