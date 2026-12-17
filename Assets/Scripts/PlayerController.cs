using UnityEngine;
using UnityEngine.InputSystem;

namespace CassPrototype
{
    // First-person player controller.
    // On foot: WASD walk/run, mouse look, gravity, E to mount the scooter.
    // Mounted: the player root rides the scooter's RIDE_ANCHOR; A/D steer the bars,
    // mouse looks around freely (recentres when riding forward), E dismounts.
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("REFS")]
        public Transform cameraTransform;
        public PlayerRig rig;
        public ScooterController scooter;
        public Transform rideAnchor;

        [Header("WALK")]
        public float walkSpeed = 6.0f;
        public float runSpeed = 8.6f;
        public float mouseSensitivity = 0.16f;
        public float interactDistance = 3.2f;
        public float gravity = 22f;

        [Header("MOUNTED CAMERA")]
        public float mountedLookLimit = 140f;
        public float mountedRecenterDelay = 0.65f;
        public float mountedRecenterSpeed = 95f;
        public float dismountSideOffset = 1.15f;

        [Header("PLAYER HEIGHT (metres at baseHeight)")]
        public float baseHeight = 1.45f;
        public float baseEyeHeight = 1.37f;
        public float baseEyeForward = 0.14f;

        [Header("THIRD PERSON (V)")]
        public float thirdPersonDistance = 3.1f;
        public float thirdPersonPivotScale = 0.92f;
        public float thirdPersonUp = 0.32f;
        public float thirdPersonShoulder = 0.35f;
        public float thirdPersonMinDist = 0.6f;
        public float thirdPersonLerp = 12f;
        public LayerMask thirdPersonMask = ~0;

        public bool IsMounted { get; private set; }
        public bool ThirdPerson { get; private set; }
        public float ThirdPersonBlend { get; private set; }
        public float ThirdPersonResolvedDistance { get; private set; }
        // ALT toggles the mouse free for chat / rooms / UI without turning the camera.
        public bool CursorFree { get; private set; }

        CharacterController cc;
        float yaw;
        float pitch;
        float lookYaw;
        float lookIdle;
        float verticalVel;
        float appliedHeight = -1f;
        bool vHeld;
        bool altHeld;
        float baseCameraFov = 72f;
        bool aspectOverridden;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            yaw = transform.eulerAngles.y;
            if (cameraTransform != null)
            {
                Camera cam = cameraTransform.GetComponent<Camera>();
                if (cam != null) baseCameraFov = cam.fieldOfView;
            }
        }

        void Start()
        {
            ApplyHeight();
            ApplyCameraLens();
            LockCursor(true);
        }

        // Keeps the camera eye level and CharacterController in step with the
        // PLAYER HEIGHT slider. The model itself is scaled by PlayerRig.
        void ApplyHeight()
        {
            float h = Mathf.Max(0.5f, GameSettings.PlayerHeight);
            if (Mathf.Abs(h - appliedHeight) < 0.0005f) return;
            appliedHeight = h;

            float k = h / Mathf.Max(0.1f, baseHeight);
            if (cameraTransform != null)
                cameraTransform.localPosition = new Vector3(0f, baseEyeHeight * k, baseEyeForward * k);

            if (cc != null)
            {
                float radius = Mathf.Min(0.30f, h * 0.24f);
                cc.radius = radius;
                cc.height = Mathf.Max(h, radius * 2f + 0.02f);
                cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
                cc.stepOffset = Mathf.Min(0.30f, cc.height * 0.22f);
            }
        }

        static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            ApplyHeight();
            ApplyCameraLens();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            Mouse mouse = Mouse.current;

            // ALT toggles the cursor free (chat / rooms / UI) and back to mouse-look.
            // Edge-detected on the held state so one press is one toggle.
            bool altNow = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            bool altToggled = false;
            if (altNow && !altHeld && !PauseMenu.IsPaused)
            {
                CursorFree = !CursorFree;
                altToggled = true;
                LockCursor(!CursorFree);
            }
            altHeld = altNow;

            // Room / chat panels and text fields own the keyboard + cursor while open.
            if (CassNetworkUI.BlocksGameplay)
            {
                LockCursor(false);
                vHeld = kb.vKey.isPressed;
                return;
            }

            if (!PauseMenu.IsPaused)
            {
                if (CursorFree)
                {
                    // Free mouse: keep the pointer unlocked and skip mouse-look so
                    // the camera stays put while the cursor moves over the UI.
                    LockCursor(false);
                }
                else if (mouse != null && !altToggled)
                {
                    LockCursor(true);
                    Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;

                    if (!IsMounted)
                    {
                        yaw += delta.x;
                        pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
                    }
                    else
                    {
                        if (Mathf.Abs(delta.x) > 0.001f)
                        {
                            lookYaw = Mathf.Clamp(lookYaw + delta.x, -mountedLookLimit, mountedLookLimit);
                            lookIdle = 0f;
                        }
                        else
                        {
                            lookIdle += dt;
                            bool ridingInput = kb.wKey.isPressed || kb.aKey.isPressed || kb.dKey.isPressed;
                            if (lookIdle > mountedRecenterDelay && ridingInput)
                                lookYaw = Mathf.MoveTowards(lookYaw, 0f, mountedRecenterSpeed * dt);
                        }
                        pitch = Mathf.Clamp(pitch - delta.y, -80f, 80f);
                    }
                }
            }

            if (kb.eKey.wasPressedThisFrame && !PauseMenu.IsPaused)
                ToggleMount();

            // Edge-detect V on the held state so one press is one toggle.
            bool vNow = kb.vKey.isPressed;
            if (vNow && !vHeld && !PauseMenu.IsPaused)
                ThirdPerson = !ThirdPerson;
            vHeld = vNow;

            if (IsMounted)
            {
                if (cameraTransform != null)
                    cameraTransform.localRotation = Quaternion.Euler(pitch, lookYaw, 0f);
                if (rig != null) rig.Mounted = true;
                UpdateCamera(dt);
                return;
            }

            // ---- ON FOOT ----
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraTransform != null)
                cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            Vector3 move = transform.right * x + transform.forward * z;
            if (move.sqrMagnitude > 1f) move.Normalize();

            bool run = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

            if (cc != null && cc.enabled)
            {
                if (cc.isGrounded) verticalVel = -2f;
                else verticalVel -= gravity * dt;

                cc.Move((move * (run ? runSpeed : walkSpeed) + Vector3.up * verticalVel) * dt);
            }

            if (rig != null) rig.Mounted = false;

            UpdateCamera(dt);
        }

        // V toggles first person <-> third person. The camera stays a child of the
        // player so mounted riding keeps working unchanged; only its local position
        // is blended between the eye point and an over-the-shoulder point behind the
        // head, pulled in when geometry blocks the line from the pivot.
        void UpdateCamera(float dt)
        {
            if (cameraTransform == null) return;

            float k = 1f - Mathf.Exp(-thirdPersonLerp * Mathf.Max(0f, dt));
            ThirdPersonBlend = Mathf.Lerp(ThirdPersonBlend, ThirdPerson ? 1f : 0f, k);
            if (!ThirdPerson && ThirdPersonBlend < 0.005f) ThirdPersonBlend = 0f;
            if (ThirdPerson && ThirdPersonBlend > 0.995f) ThirdPersonBlend = 1f;

            float h = Mathf.Max(0.5f, GameSettings.PlayerHeight);
            float hs = h / Mathf.Max(0.1f, baseHeight);

            Vector3 fpPos = new Vector3(0f, baseEyeHeight * hs, baseEyeForward * hs);
            if (ThirdPersonBlend <= 0f)
            {
                cameraTransform.localPosition = fpPos;
                ThirdPersonResolvedDistance = 0f;
                ApplyCameraLens();
                return;
            }

            Vector3 pivot = new Vector3(0f, baseEyeHeight * hs * thirdPersonPivotScale, 0f);
            Quaternion camRot = cameraTransform.localRotation;
            Vector3 back = camRot * Vector3.back;
            Vector3 up = camRot * Vector3.up;
            Vector3 right = camRot * Vector3.right;

            Vector3 desiredLocal = pivot + back * thirdPersonDistance + up * thirdPersonUp + right * thirdPersonShoulder;
            float resolved = ResolveThirdPersonDistance(pivot, desiredLocal, out Vector3 clippedLocal);
            Vector3 tpPos = clippedLocal;

            ThirdPersonResolvedDistance = resolved;
            cameraTransform.localPosition = Vector3.Lerp(fpPos, tpPos, ThirdPersonBlend);
            ApplyCameraLens();
        }

        // Applies the saved FOV and stretch-res settings to the camera. Runs even
        // while paused (Update's dt == 0 path) so slider drags show live behind
        // the menu. First person uses the FOV slider; third person keeps the
        // scene's stock lens. Stretch overrides Camera.aspect only below native.
        void ApplyCameraLens()
        {
            if (cameraTransform == null) return;
            Camera cam = cameraTransform.GetComponent<Camera>();
            if (cam == null) return;

            cam.fieldOfView = Mathf.Lerp(GameSettings.FieldOfView, baseCameraFov, ThirdPersonBlend);

            float nativeAspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            float targetAspect = GameSettings.AspectForStretch(nativeAspect, GameSettings.StretchRes);
            if (GameSettings.StretchRes > 0.5f && targetAspect < nativeAspect - 0.0005f)
            {
                cam.aspect = targetAspect;
                aspectOverridden = true;
            }
            else if (aspectOverridden)
            {
                cam.ResetAspect();
                aspectOverridden = false;
            }
        }

        // Walks the segment pivot -> desired camera position in world space and pulls
        // the camera in front of the first blocking collider that is not part of the
        // rider or the scooter. Returns the distance actually used.
        float ResolveThirdPersonDistance(Vector3 pivotLocal, Vector3 desiredLocal, out Vector3 resultLocal)
        {
            resultLocal = desiredLocal;
            Transform parent = cameraTransform.parent;
            if (parent == null) return Vector3.Distance(pivotLocal, desiredLocal);

            Vector3 originW = parent.TransformPoint(pivotLocal);
            Vector3 desiredW = parent.TransformPoint(desiredLocal);
            Vector3 vec = desiredW - originW;
            float len = vec.magnitude;
            if (len < 1e-4f) return len;

            // An unset mask in an older serialized scene reads as 0; treat it as everything.
            int mask = thirdPersonMask.value == 0 ? ~0 : thirdPersonMask.value;

            float allowed = len;
            Vector3 dir = vec / len;
            Transform root = transform.root;
            RaycastHit[] hits = Physics.RaycastAll(originW, dir, len, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (root != null && col.transform.IsChildOf(root)) continue;
                if (hits[i].distance < allowed) allowed = hits[i].distance;
            }

            if (allowed < len)
            {
                float used = Mathf.Max(thirdPersonMinDist, allowed - 0.05f);
                float s = Mathf.Clamp(used / len, 0f, 1f);
                resultLocal = pivotLocal + (desiredLocal - pivotLocal) * s;
                return used;
            }
            return len;
        }

        void ToggleMount()
        {
            if (scooter == null) return;

            if (!IsMounted)
            {
                Vector3 a = new Vector3(transform.position.x, 0f, transform.position.z);
                Vector3 b = new Vector3(scooter.transform.position.x, 0f, scooter.transform.position.z);
                if (Vector3.Distance(a, b) > interactDistance) return;
                if (scooter.IsMounted) return;

                IsMounted = true;
                if (cc != null) cc.enabled = false;

                Transform anchor = rideAnchor != null ? rideAnchor : scooter.transform;
                transform.SetParent(anchor, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
                transform.localScale = Vector3.one;

                yaw = scooter.transform.eulerAngles.y;
                pitch = 0f;
                lookYaw = 0f;
                lookIdle = 0f;
                if (cameraTransform != null) cameraTransform.localRotation = Quaternion.identity;

                scooter.IsMounted = true;
                if (rig != null)
                {
                    rig.ResetStunts();
                    rig.Crashed = false;
                    rig.SetLean(0f, 0f);
                    rig.Mounted = true;
                }
            }
            else
            {
                // No hopping off mid-crash: while police have you down you must get
                // back on with W instead (or take the caught penalty).
                if (scooter.IsCrashed || scooter.IsRecovering) return;
                IsMounted = false;
                transform.SetParent(null, true);

                Vector3 side = -scooter.transform.right * dismountSideOffset;
                Vector3 anchorPos = scooter.transform.position + side;
                float groundY = scooter.GroundHeight;
                if (Physics.Raycast(new Vector3(anchorPos.x, scooter.transform.position.y + 1.5f, anchorPos.z),
                        Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    groundY = hit.point.y;
                }
                transform.position = new Vector3(anchorPos.x, groundY + 0.06f, anchorPos.z);

                yaw = scooter.transform.eulerAngles.y;
                pitch = 0f;
                lookYaw = 0f;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                if (cameraTransform != null) cameraTransform.localRotation = Quaternion.identity;

                if (cc != null) cc.enabled = true;
                verticalVel = -2f;

                scooter.IsMounted = false;
                if (rig != null)
                {
                    rig.ResetStunts();
                    rig.Crashed = false;
                    rig.SetLean(0f, 0f);
                    rig.Mounted = false;
                }
            }
        }
    }
}
