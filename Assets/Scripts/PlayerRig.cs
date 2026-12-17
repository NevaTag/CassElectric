using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype
{
    public enum ArmPose
    {
        NORMAL = 0,
        ONE_HANDER = 1,
        NO_HANDER = 2
    }

    // Presenter for the rider.
    //  - If bone references are wired (rigged character), the original additive bone
    //    rig runs: grip IK, tricks (1 one-hander, 2 no-hander, 3 feet swap).
    //  - The imported "player model.fbx" is a static T-pose mesh with no bones, so it
    //    is animated as a whole body via modelRoot: lean into steering, wheelie wobble,
    //    one-hander tilt, no-hander lean-back, feet-swap stance and crash slump.
    //    Arm tricks and the feet-swap stance are independent and can overlap.
    public class PlayerRig : MonoBehaviour
    {
        [Header("CORE BONES (optional, rigged models only)")]
        public Transform rootBone;
        public Transform spine;
        public Transform neck;
        public Transform head;

        [Header("LEFT ARM")]
        public Transform shoulderL;
        public Transform upperArmL;
        public Transform lowerArmL;
        public Transform handL;

        [Header("RIGHT ARM")]
        public Transform shoulderR;
        public Transform upperArmR;
        public Transform lowerArmR;
        public Transform handR;

        [Header("OPTIONAL LEGS")]
        public Transform thighL;
        public Transform shinL;
        public Transform footL;
        public Transform thighR;
        public Transform shinR;
        public Transform footR;

        [Header("SCOOTER GRIP TARGETS")]
        public Transform leftGrip;
        public Transform rightGrip;

        [Header("STATIC MODEL (player model.fbx, no bones)")]
        public Transform modelRoot;
        public float steerLeanDeg = 9f;
        public float trickLerp = 13f;

        [Header("STATIC MESH HANDS (procedural arm pose)")]
        public float armPoseLerp = 16f;
        public float armHangLengthScale = 0.98f;

        [Header("STATIC MESH LEGS (front foot on deck, rear foot on the foot rest)")]
        public float legPoseLerp = 14f;
        public float legScaleMin = 0.55f;
        public float legScaleMax = 1.4f;
        public float stanceCrouch = 0.06f;
        public float stanceShiftBack = 0.12f;
        // Player-local foot targets while mounted (player root sits on deck top, +Z forward).
        public float frontFootLocalX = -0.09f;
        public float frontFootLocalZ = 0.24f;
        public float rearFootLocalX = 0f;
        public float rearFootLocalY = 0.1655f;
        public float rearFootLocalZ = -0.547f;
        public float frontFootBallRadius = 0.0345f;
        // Wheelie: the deck foot leaves the deck and dangles off the left side.
        public float wheelieHangAngle = 10f;
        public float wheelieHangOut = 0.5f;
        public float wheelieHangBack = 0.18f;
        public float wheelieHangScale = 0.96f;

        [Header("HANDLEBAR STAND (key 4)")]
        public float handlebarClimbLerp = 12f;
        public float handlebarLeanScale = 1.1f;
        public float handlebarSteerLeanDeg = 11f;
        public float handlebarMaxLeanDeg = 16f;

        [Header("FEEL")]
        public float elbowOut = 0.55f;
        public float elbowDown = 0.75f;
        public float stanceYaw = 11f;
        public float stanceRoll = 5f;

        public bool Mounted { get; set; }
        public ArmPose Arms { get; private set; } = ArmPose.NORMAL;
        public bool FeetSwapped { get; private set; }
        // 4th trick: rider climbs onto the handlebars, stands in a T-pose for
        // balance and rides the scooter from up there.
        public bool HandlebarStand { get; private set; }
        public bool HandlebarStanding => HandlebarStand && Mounted && !Crashed;
        public bool ArmsInTPose { get; private set; }
        public float HandlebarClimb01 { get; private set; }
        public float HandlebarLeanDeg { get; private set; }
        public Vector3 HandlebarShiftLocal { get; private set; }
        // Set by ScooterController while the rider is down (crash slide + recovery).
        public bool Crashed { get; set; }

        // Static-mesh hand pose readouts (used by the play-mode smoke test).
        public bool HandsReady { get; private set; }
        public bool HandAOnBars { get; private set; }
        public bool HandBOnBars { get; private set; }
        public Vector3 HandAWorld { get; private set; }
        public Vector3 HandBWorld { get; private set; }

        // Static-mesh leg stance readouts (used by the play-mode smoke test).
        // Front/Rear are the stance ROLES (deck foot / rest foot) and follow the swap;
        // Left/Right are the physical legs so a swap can be proven to have happened.
        public bool LegsReady { get; private set; }
        public bool StanceActive { get; private set; }
        public bool DeckLegIsLeft => !FeetSwapped;
        public bool FrontFootOnDeck { get; private set; }
        public bool RearFootOnRest { get; private set; }
        public bool FrontLegHanging { get; private set; }
        public Vector3 FrontFootWorld { get; private set; }
        public Vector3 RearFootWorld { get; private set; }
        public Vector3 LeftFootWorld { get; private set; }
        public Vector3 RightFootWorld { get; private set; }
        public Vector3 DeckFootTarget { get; private set; }
        public Vector3 RestFootTarget { get; private set; }

        float wheelieDeg;
        float steerAmount;
        float rideSpeedMps;
        float rideAccelMps2;
        float rideSteer;
        Vector3 restFootLocal;
        bool restFootCached;

        // Procedural arm + leg posing for the static stickman. The FBX has no bones,
        // so vertex islands are rotated/scaled around their shoulder / hip joints.
        MeshFilter modelFilter;
        Mesh modelMesh;
        Vector3[] restVerts;
        Vector3[] restNormals;
        Vector3[] posedVerts;
        Vector3[] posedNormals;
        int[] armAVerts;
        int[] armBVerts;
        Vector3 armAShoulder;
        Vector3 armATip;
        Vector3 armBShoulder;
        Vector3 armBTip;
        float armALength;
        float armBLength;
        Vector3 armADir;
        Vector3 armBDir;
        Vector3 armARestDir;
        Vector3 armBRestDir;
        float armAScale = 1f;
        float armBScale = 1f;
        bool armPoseWarned;

        int[] legFrontVerts;
        int[] legRearVerts;
        Vector3 legFrontHip;
        Vector3 legRearHip;
        Vector3 legFrontRestDir;
        Vector3 legRearRestDir;
        float legFrontRestLen;
        float legRearRestLen;
        Vector3 legFrontDir;
        Vector3 legRearDir;
        float legFrontScale = 1f;
        float legRearScale = 1f;

        readonly List<Transform> bones = new List<Transform>();
        readonly List<Quaternion> restRot = new List<Quaternion>();
        readonly List<Vector3> restPos = new List<Vector3>();

        void Awake()
        {
            Transform[] all =
            {
                rootBone, spine, neck, head,
                shoulderL, upperArmL, lowerArmL, handL,
                shoulderR, upperArmR, lowerArmR, handR,
                thighL, shinL, footL, thighR, shinR, footR
            };
            foreach (Transform b in all)
            {
                if (b == null) continue;
                bones.Add(b);
                restRot.Add(b.localRotation);
                restPos.Add(b.localPosition);
            }

            CacheArmMesh();
        }

        public void ToggleArms(ArmPose pose)
        {
            Arms = Arms == pose ? ArmPose.NORMAL : pose;
        }

        public void ToggleFeetSwap()
        {
            FeetSwapped = !FeetSwapped;
        }

        public void ToggleHandlebarStand()
        {
            HandlebarStand = !HandlebarStand;
            if (HandlebarStand)
            {
                // Standing on the bars is a T-pose balance: clear hand tricks and
                // the stance swap so the rider stands square on the handlebar.
                Arms = ArmPose.NORMAL;
                FeetSwapped = false;
            }
        }

        public void ResetStunts()
        {
            Arms = ArmPose.NORMAL;
            FeetSwapped = false;
            HandlebarStand = false;
        }

        // Fed by ScooterController every frame while riding.
        public void SetLean(float wheelieAngleDeg, float steer)
        {
            wheelieDeg = wheelieAngleDeg;
            steerAmount = steer;
        }

        // Fed by ScooterController for the handlebar-stand balance animation:
        // speed, actual longitudinal acceleration (m/s^2) and steering (-1..1).
        public void SetRideDynamics(float speedMps, float accelMps2, float steer)
        {
            rideSpeedMps = speedMps;
            rideAccelMps2 = Mathf.Clamp(accelMps2, -25f, 25f);
            rideSteer = Mathf.Clamp(steer, -1f, 1f);
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(0f, Time.deltaTime);
            ApplyHandlebarRoot(dt);
            if (bones.Count > 0) ApplyBoneRig();
            if (modelRoot != null) ApplyStaticModelPose();
            PoseHands();
            PoseLegs();
            UploadPose();
        }

        // While the handlebar stand is active the player root (which carries the
        // camera) climbs from the deck onto the bars: it eases to a local offset on
        // RIDE_ANCHOR that puts the rider's feet at the midpoint between GRIP_L and
        // GRIP_R. Cancelling the trick, crashing or dismounting eases it back to
        // the deck's local zero.
        void ApplyHandlebarRoot(float dt)
        {
            if (!Mounted)
            {
                HandlebarClimb01 = 0f;
                return;
            }
            Transform anchor = transform.parent;
            if (anchor == null) return;

            Vector3 target = Vector3.zero;
            if (HandlebarStanding && leftGrip != null && rightGrip != null && restFootCached)
            {
                Vector3 barsWorld = (leftGrip.position + rightGrip.position) * 0.5f;
                Vector3 barsLocal = anchor.InverseTransformPoint(barsWorld);
                Vector3 footLocal = restFootLocal * GameSettings.PlayerHeightScale;
                target = barsLocal - footLocal;
            }

            float k = dt <= 0f ? 1f : 1f - Mathf.Exp(-handlebarClimbLerp * dt);
            Vector3 next = Vector3.Lerp(transform.localPosition, target, k);
            if (target.sqrMagnitude < 1e-6f && next.sqrMagnitude < 1e-5f) next = Vector3.zero;
            transform.localPosition = next;

            if (target.sqrMagnitude > 0.01f)
                HandlebarClimb01 = Mathf.Clamp01(Vector3.Dot(next, target) / target.sqrMagnitude);
            else
                HandlebarClimb01 = 0f;
        }

        void OnDestroy()
        {
            if (modelMesh != null) Destroy(modelMesh);
        }

        // ---------------- static mesh presentation ----------------

        void ApplyStaticModelPose()
        {
            Quaternion targetRot = Quaternion.identity;
            Vector3 targetPos = Vector3.zero;

            if (Mounted && !Crashed)
            {
                if (HandlebarStand)
                {
                    // Stand-up balance on the bars: arms stay in the rest T-pose
                    // (PoseHands), the body leans and shifts with acceleration,
                    // steering and travel speed so it tracks where the scooter goes.
                    float accelLean = Mathf.Clamp(rideAccelMps2 * handlebarLeanScale,
                        -handlebarMaxLeanDeg, handlebarMaxLeanDeg);
                    float steerLean = rideSteer * handlebarSteerLeanDeg;
                    float speed01 = Mathf.Clamp01(Mathf.Abs(rideSpeedMps) / 8f);
                    float t = Time.time;
                    float sway = Mathf.Sin(t * 5.2f) * 2.2f * speed01;
                    HandlebarLeanDeg = accelLean;
                    HandlebarShiftLocal = new Vector3(
                        rideSteer * 0.12f + Mathf.Sin(t * 4.1f) * 0.03f * speed01,
                        Mathf.Sin(t * 6.3f) * 0.018f * speed01,
                        Mathf.Clamp(rideAccelMps2 * 0.008f, -0.08f, 0.08f));
                    targetRot = Quaternion.Euler(accelLean, 0f, steerLean + sway);
                    targetPos = HandlebarShiftLocal;
                }
                else
                {
                    float wheelie01 = Mathf.Clamp01(Mathf.Abs(wheelieDeg) / 45f);

                    // Lean into the turn + tuck with the wheelie.
                    targetRot = Quaternion.Euler(wheelieDeg * 0.08f, 0f, steerAmount * steerLeanDeg);

                    // Staggered scooter stance: hips drop and shift back so the rest leg
                    // reaches the foot rest and the deck leg sits forward on the deck.
                    // Feet swap flips which leg takes which role (see PoseLegs) and shifts
                    // the hips to the other side; the torso still faces forward so arm
                    // tricks (one-hander / no-hander) overlap cleanly with it.
                    targetPos += new Vector3(FeetSwapped ? 0.035f : -0.035f, -stanceCrouch, -stanceShiftBack);

                    switch (Arms)
                    {
                        case ArmPose.ONE_HANDER:
                            targetRot = Quaternion.Euler(0f, -16f, 15f) * targetRot;
                            targetPos += new Vector3(-0.16f, 0.01f, 0f);
                            break;
                        case ArmPose.NO_HANDER:
                            targetRot = Quaternion.Euler(-11f, 0f, 0f) * targetRot;
                            targetPos += new Vector3(0f, -0.015f, -0.13f);
                            break;
                    }

                    // Balance wobble while the front wheel is up.
                    if (wheelieDeg > 2f)
                    {
                        float t = Time.time;
                        float wobble = Mathf.Sin(t * 6.5f) * 3.2f * wheelie01;
                        targetRot = Quaternion.Euler(0f, 0f, wobble) * targetRot;
                        targetPos.y += Mathf.Sin(t * 8.2f) * 0.012f * wheelie01;
                    }
                }
            }
            else if (Crashed)
            {
                // Rider goes down with the bike: body sags sideways and low.
                targetRot = Quaternion.Euler(-24f, 0f, 58f);
                targetPos = new Vector3(0.10f, -0.30f, -0.16f);
            }

            float k = 1f - Mathf.Exp(-trickLerp * Mathf.Max(0f, Time.deltaTime));
            float heightScale = GameSettings.PlayerHeightScale;
            modelRoot.localScale = Vector3.one * heightScale;
            modelRoot.localRotation = Quaternion.Slerp(modelRoot.localRotation, targetRot, k);
            modelRoot.localPosition = Vector3.Lerp(modelRoot.localPosition, targetPos * heightScale, k);
        }

        // ---------------- static mesh hand posing ----------------
        //
        // The stickman FBX is one mesh with no bones. Its arm islands are found by
        // connected components, then each arm is rotated and scaled around its
        // shoulder so the hand end lands on the scooter's GRIP_L / GRIP_R anchors.
        // Arms hang down when on foot, when no-hander is active, or while crashed.
        // Feet swap is a leg/stance change only and never removes the hands from the bars.

        class MeshIsland
        {
            public readonly List<int> verts = new List<int>();
            public Vector3 min;
            public Vector3 max;
            public Vector3 center;
            public Vector3 size;
        }

        void CacheArmMesh()
        {
            if (modelRoot == null) return;
            modelFilter = modelRoot.GetComponentInChildren<MeshFilter>(true);
            if (modelFilter == null || modelFilter.sharedMesh == null)
            {
                Debug.LogWarning("[CASS] No MeshFilter under PLAYER_MODEL - static hand pose skipped.");
                return;
            }

            Mesh src = modelFilter.sharedMesh;
            if (!src.isReadable)
            {
                if (!armPoseWarned)
                {
                    armPoseWarned = true;
                    Debug.LogWarning("[CASS] Player mesh is not readable - enable Read/Write on player model.fbx to pose hands on the bars.");
                }
                return;
            }

            int[] tris = src.triangles;
            int n = src.vertexCount;
            if (tris == null || tris.Length == 0 || n == 0) return;

            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = Find(tris[i]);
                int b = Find(tris[i + 1]);
                int c = Find(tris[i + 2]);
                if (a != b) parent[a] = b;
                if (b != c) parent[b] = c;
            }

            Dictionary<int, MeshIsland> islands = new Dictionary<int, MeshIsland>();
            Vector3[] srcVerts = src.vertices;
            for (int i = 0; i < n; i++)
            {
                int root = Find(i);
                MeshIsland island;
                if (!islands.TryGetValue(root, out island))
                {
                    island = new MeshIsland();
                    island.min = srcVerts[i];
                    island.max = srcVerts[i];
                    islands[root] = island;
                }
                island.verts.Add(i);
                island.min = Vector3.Min(island.min, srcVerts[i]);
                island.max = Vector3.Max(island.max, srcVerts[i]);
            }

            foreach (MeshIsland island in islands.Values)
            {
                island.center = (island.min + island.max) * 0.5f;
                island.size = island.max - island.min;
            }

            List<MeshIsland> cores = new List<MeshIsland>();
            foreach (MeshIsland island in islands.Values)
            {
                if (island.size.x > 0.08f && island.size.z < 0.05f &&
                    island.center.z > 0.04f && island.center.z < 0.16f)
                    cores.Add(island);
            }
            if (cores.Count != 2)
            {
                Debug.LogWarning("[CASS] Expected 2 arm islands, found " + cores.Count + " - static hand pose skipped.");
                return;
            }

            cores.Sort((a, b) => a.center.x.CompareTo(b.center.x));
            BuildArm(cores[0], islands, out armAVerts, out armAShoulder, out armATip);
            BuildArm(cores[1], islands, out armBVerts, out armBShoulder, out armBTip);
            armALength = Vector3.Distance(armATip, armAShoulder);
            armBLength = Vector3.Distance(armBTip, armBShoulder);
            if (armALength < 1e-4f || armBLength < 1e-4f) return;
            armADir = (armATip - armAShoulder) / armALength;
            armBDir = (armBTip - armBShoulder) / armBLength;
            armARestDir = armADir;
            armBRestDir = armBDir;
            armAScale = 1f;
            armBScale = 1f;

            modelMesh = Instantiate(src);
            modelMesh.name = src.name + "_CASS_POSE";
            modelMesh.MarkDynamic();
            modelFilter.mesh = modelMesh;

            restVerts = modelMesh.vertices;
            restNormals = modelMesh.normals;
            if (restNormals == null || restNormals.Length != restVerts.Length)
            {
                modelMesh.RecalculateNormals();
                restNormals = modelMesh.normals;
            }
            posedVerts = (Vector3[])restVerts.Clone();
            posedNormals = (Vector3[])restNormals.Clone();
            HandsReady = true;

            Debug.Log("[CASS] HAND POSE ready: armA=" + armAVerts.Length + " verts len=" + armALength.ToString("0.000") +
                      " armB=" + armBVerts.Length + " verts len=" + armBLength.ToString("0.000"));

            CacheLegs(islands, srcVerts, modelFilter.transform);
        }

        // Leg islands: two long vertical shafts (mesh Z is up) with a hip cap and a
        // foot ball each. Left leg becomes the front leg (deck), right leg the rear
        // leg (foot rest). Hip pivot is the centre of the hip cap; the foot tip is
        // the centre of the foot ball.
        void CacheLegs(Dictionary<int, MeshIsland> islands, Vector3[] srcVerts, Transform meshT)
        {
            List<MeshIsland> cores = new List<MeshIsland>();
            foreach (MeshIsland island in islands.Values)
            {
                if (island.size.z > 0.10f && island.size.x < 0.035f && island.size.y < 0.05f)
                    cores.Add(island);
            }
            if (cores.Count != 2)
            {
                Debug.LogWarning("[CASS] Expected 2 leg islands, found " + cores.Count + " - static leg stance skipped.");
                return;
            }

            int cached = 0;
            foreach (MeshIsland core in cores)
            {
                List<int> verts = new List<int>(core.verts);
                MeshIsland topCap = null;
                MeshIsland footBall = null;
                foreach (MeshIsland island in islands.Values)
                {
                    if (island == core) continue;
                    if (Mathf.Abs(island.center.x - core.center.x) > 0.02f) continue;

                    // Foot ball sits at the bottom of the shaft (lowest Z blob, thicker than a cap).
                    if (island.center.z <= core.min.z + 0.02f && island.size.z > 0.005f)
                    {
                        if (footBall == null || island.center.z < footBall.center.z) footBall = island;
                        verts.AddRange(island.verts);
                        continue;
                    }

                    // Hip cap: flat disc at the top of the shaft.
                    if (island.center.z >= core.max.z - 0.005f && island.center.z <= core.max.z + 0.01f &&
                        island.size.z < 0.005f && island.size.y < 0.03f)
                    {
                        if (topCap == null || island.center.z > topCap.center.z) topCap = island;
                        verts.AddRange(island.verts);
                    }
                }
                if (footBall == null)
                {
                    Debug.LogWarning("[CASS] Leg foot ball missing on core x=" + core.center.x.ToString("0.000") + " - leg skipped.");
                    continue;
                }

                Vector3 hip = topCap != null ? topCap.center : new Vector3(core.center.x, core.min.y, core.max.z);
                // Snap the hip onto the shaft centreline at the top cap's height.
                hip = new Vector3(core.center.x, hip.y, hip.z);
                Vector3 restVec = footBall.center - hip;
                float restLen = restVec.magnitude;
                if (restLen < 1e-4f) continue;

                // Which side of the rider is this leg on? Player-local X < 0 is the left leg.
                Vector3 hipWorld = meshT.TransformPoint(hip);
                float sideX = transform.InverseTransformPoint(hipWorld).x;
                if (sideX < 0f)
                {
                    legFrontVerts = verts.ToArray();
                    legFrontHip = hip;
                    legFrontRestDir = restVec / restLen;
                    legFrontRestLen = restLen;
                    legFrontDir = legFrontRestDir;
                    legFrontScale = 1f;
                }
                else
                {
                    legRearVerts = verts.ToArray();
                    legRearHip = hip;
                    legRearRestDir = restVec / restLen;
                    legRearRestLen = restLen;
                    legRearDir = legRearRestDir;
                    legRearScale = 1f;
                }
                cached++;
            }

            LegsReady = legFrontVerts != null && legRearVerts != null && cached == 2;
            if (LegsReady)
            {
                // Rest foot position in player-root space at model scale 1, used to
                // place the rider's feet exactly on the handlebar during trick 4.
                float scale = modelRoot != null ? Mathf.Max(0.01f, modelRoot.localScale.y) : 1f;
                Vector3 footL = meshT.TransformPoint(legFrontHip + legFrontRestDir * legFrontRestLen);
                Vector3 footR = meshT.TransformPoint(legRearHip + legRearRestDir * legRearRestLen);
                restFootLocal = transform.InverseTransformPoint((footL + footR) * 0.5f) / scale;
                restFootCached = true;
                Debug.Log("[CASS] LEG STANCE ready: front=" + legFrontVerts.Length + " verts len=" + legFrontRestLen.ToString("0.000") +
                          " rear=" + legRearVerts.Length + " verts len=" + legRearRestLen.ToString("0.000") +
                          " restFootLocal=" + restFootLocal.ToString("0.000"));
            }
            else
            {
                Debug.LogWarning("[CASS] Leg stance incomplete (cached " + cached + "/2) - static leg pose skipped.");
            }
        }

        static void BuildArm(MeshIsland core, Dictionary<int, MeshIsland> islands,
            out int[] indices, out Vector3 shoulder, out Vector3 tip)
        {
            List<int> list = new List<int>(core.verts);
            foreach (MeshIsland island in islands.Values)
            {
                if (island == core) continue;
                if (Mathf.Abs(island.center.z - core.center.z) > 0.02f) continue;
                if (island.center.x < core.min.x - 0.012f || island.center.x > core.max.x + 0.012f) continue;
                if (island.size.z > 0.02f) continue;
                list.AddRange(island.verts);
            }

            bool positive = core.center.x >= 0f;
            float sx = positive ? core.min.x : core.max.x;
            float tx = positive ? core.max.x : core.min.x;
            shoulder = new Vector3(sx, core.center.y, core.center.z);
            tip = new Vector3(tx, core.center.y, core.center.z);
            indices = list.ToArray();
        }

        void PoseHands()
        {
            if (!HandsReady || modelMesh == null || modelFilter == null) return;
            Transform meshT = modelFilter.transform;
            if (meshT == null) return;

            float dt = Mathf.Max(0f, Time.deltaTime);
            float k = dt <= 0f ? 1f : 1f - Mathf.Exp(-armPoseLerp * dt);

            bool barsA = false;
            bool barsB = false;
            bool tpose = HandlebarStanding;
            // Feet swap never touches the arms: one-hander / no-hander stay live
            // while the stance is swapped, and a crash drops both hands.
            // Handlebar stand keeps both arms out in the rest T-pose for balance.
            if (Mounted && !Crashed && !tpose)
            {
                if (Arms == ArmPose.NORMAL)
                {
                    barsA = true;
                    barsB = true;
                }
                else if (Arms == ArmPose.ONE_HANDER)
                {
                    barsA = true;
                }
            }

            if (tpose)
            {
                PoseOneArmRest(armAVerts, armAShoulder, armATip, armALength, ref armADir, ref armAScale, k, meshT);
                PoseOneArmRest(armBVerts, armBShoulder, armBTip, armBLength, ref armBDir, ref armBScale, k, meshT);
                HandAOnBars = false;
                HandBOnBars = false;
                ArmsInTPose = Vector3.Angle(armADir, armARestDir) < 6f && Vector3.Angle(armBDir, armBRestDir) < 6f;
            }
            else
            {
                Transform gripA = barsA ? FindGripForArm(meshT.TransformPoint(armATip)) : null;
                Transform gripB = barsB ? FindGripForArm(meshT.TransformPoint(armBTip)) : null;

                PoseOneArm(armAVerts, armAShoulder, armATip, armALength, ref armADir, ref armAScale, gripA, k, meshT);
                PoseOneArm(armBVerts, armBShoulder, armBTip, armBLength, ref armBDir, ref armBScale, gripB, k, meshT);

                HandAOnBars = gripA != null;
                HandBOnBars = gripB != null;
                ArmsInTPose = false;
            }
            HandAWorld = meshT.TransformPoint(armAShoulder + armADir * armALength * armAScale);
            HandBWorld = meshT.TransformPoint(armBShoulder + armBDir * armBLength * armBScale);
        }

        void UploadPose()
        {
            if (modelMesh == null) return;
            if (!HandsReady && !LegsReady) return;
            modelMesh.SetVertices(posedVerts);
            modelMesh.SetNormals(posedNormals);
            modelMesh.RecalculateBounds();
        }

        // ---------------- static mesh leg posing ----------------
        //
        // Mounted stance: one foot planted forward on the deck, the other planted on
        // the rear foot rest behind the deck. Normal stance = left leg on the deck,
        // right leg on the rest. Feet swap exchanges the roles: right leg on the deck,
        // left leg on the rest. During a wheelie whichever leg is on the deck leaves
        // the deck and dangles off the left side under gravity while the rest foot
        // stays planted. Feet swap is independent of the arm tricks (Arms), so the
        // stance can be swapped at the same time as one-hander / no-hander.

        void PoseLegs()
        {
            if (!LegsReady || modelMesh == null || modelFilter == null) return;
            Transform meshT = modelFilter.transform;
            if (meshT == null) return;

            float dt = Mathf.Max(0f, Time.deltaTime);
            float k = dt <= 0f ? 1f : 1f - Mathf.Exp(-legPoseLerp * dt);

            bool stance = Mounted && !Crashed;
            bool handlebar = HandlebarStanding;
            bool hanging = stance && !handlebar && Mathf.Abs(wheelieDeg) >= wheelieHangAngle;

            Vector3 deckWorld = transform.TransformPoint(new Vector3(frontFootLocalX, frontFootBallRadius, frontFootLocalZ));
            Vector3 restWorld = transform.TransformPoint(new Vector3(rearFootLocalX, rearFootLocalY, rearFootLocalZ));
            DeckFootTarget = deckWorld;
            RestFootTarget = restWorld;

            Vector3 hangLocal = Vector3.down;
            if (hanging)
            {
                // Gravity-down in world space, pushed out to the rider's left and slightly back.
                Vector3 hangWorld = Vector3.down - transform.right * wheelieHangOut - transform.forward * wheelieHangBack;
                if (hangWorld.sqrMagnitude < 1e-6f) hangWorld = Vector3.down;
                hangLocal = meshT.InverseTransformDirection(hangWorld.normalized);
            }

            if (handlebar)
            {
                // Standing on the bars: both legs straight and planted on the bar.
                // The root offset (ApplyHandlebarRoot) puts the rest feet on the grips.
                PoseLegRest(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen, ref legFrontDir, ref legFrontScale, k);
                PoseLegRest(legRearVerts, legRearHip, legRearRestDir, legRearRestLen, ref legRearDir, ref legRearScale, k);
            }
            else if (!FeetSwapped)
            {
                // Normal stance: left leg (legFront) on deck, right leg (legRear) on rest.
                if (stance && hanging)
                    PoseLegToDirection(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen,
                        ref legFrontDir, ref legFrontScale, hangLocal, wheelieHangScale, k);
                else if (stance)
                    PoseLegToPoint(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen,
                        ref legFrontDir, ref legFrontScale, meshT.InverseTransformPoint(deckWorld), k);
                else
                    PoseLegRest(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen, ref legFrontDir, ref legFrontScale, k);

                if (stance)
                    PoseLegToPoint(legRearVerts, legRearHip, legRearRestDir, legRearRestLen,
                        ref legRearDir, ref legRearScale, meshT.InverseTransformPoint(restWorld), k);
                else
                    PoseLegRest(legRearVerts, legRearHip, legRearRestDir, legRearRestLen, ref legRearDir, ref legRearScale, k);
            }
            else
            {
                // Swapped stance: right leg (legRear) takes the deck, left leg (legFront) takes the rest.
                if (stance && hanging)
                    PoseLegToDirection(legRearVerts, legRearHip, legRearRestDir, legRearRestLen,
                        ref legRearDir, ref legRearScale, hangLocal, wheelieHangScale, k);
                else if (stance)
                    PoseLegToPoint(legRearVerts, legRearHip, legRearRestDir, legRearRestLen,
                        ref legRearDir, ref legRearScale, meshT.InverseTransformPoint(deckWorld), k);
                else
                    PoseLegRest(legRearVerts, legRearHip, legRearRestDir, legRearRestLen, ref legRearDir, ref legRearScale, k);

                if (stance)
                    PoseLegToPoint(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen,
                        ref legFrontDir, ref legFrontScale, meshT.InverseTransformPoint(restWorld), k);
                else
                    PoseLegRest(legFrontVerts, legFrontHip, legFrontRestDir, legFrontRestLen, ref legFrontDir, ref legFrontScale, k);
            }

            LeftFootWorld = meshT.TransformPoint(legFrontHip + legFrontDir * legFrontRestLen * legFrontScale);
            RightFootWorld = meshT.TransformPoint(legRearHip + legRearDir * legRearRestLen * legRearScale);
            // Front/Rear report the stance roles so FeetSwapped simply flips which
            // physical leg lands on DeckFootTarget / RestFootTarget.
            FrontFootWorld = FeetSwapped ? RightFootWorld : LeftFootWorld;
            RearFootWorld = FeetSwapped ? LeftFootWorld : RightFootWorld;
            StanceActive = stance;
            FrontFootOnDeck = stance && !hanging && !handlebar;
            RearFootOnRest = stance && !handlebar;
            FrontLegHanging = hanging;
        }

        void PoseLegRest(int[] verts, Vector3 hip, Vector3 restDir, float restLen,
            ref Vector3 currentDir, ref float currentScale, float k)
        {
            ApplyLegBlend(verts, hip, restDir, restLen, ref currentDir, ref currentScale, restDir, 1f, k);
        }

        void PoseLegToDirection(int[] verts, Vector3 hip, Vector3 restDir, float restLen,
            ref Vector3 currentDir, ref float currentScale, Vector3 targetDirLocal, float targetScale, float k)
        {
            if (targetDirLocal.sqrMagnitude < 1e-8f) targetDirLocal = restDir;
            ApplyLegBlend(verts, hip, restDir, restLen, ref currentDir, ref currentScale, targetDirLocal.normalized, targetScale, k);
        }

        void PoseLegToPoint(int[] verts, Vector3 hip, Vector3 restDir, float restLen,
            ref Vector3 currentDir, ref float currentScale, Vector3 targetLocal, float k)
        {
            if (restLen < 1e-4f) return;
            Vector3 delta = targetLocal - hip;
            float dist = delta.magnitude;
            if (dist < 1e-5f)
            {
                PoseLegRest(verts, hip, restDir, restLen, ref currentDir, ref currentScale, k);
                return;
            }
            ApplyLegBlend(verts, hip, restDir, restLen, ref currentDir, ref currentScale, delta / dist, dist / restLen, k);
        }

        void ApplyLegBlend(int[] verts, Vector3 hip, Vector3 restDir, float restLen,
            ref Vector3 currentDir, ref float currentScale, Vector3 targetDir, float targetScale, float k)
        {
            if (verts == null || verts.Length == 0 || restLen < 1e-4f) return;

            targetScale = Mathf.Clamp(targetScale, legScaleMin, legScaleMax);
            if (currentDir.sqrMagnitude < 1e-6f) currentDir = restDir;
            currentDir = Vector3.Slerp(currentDir, targetDir, k).normalized;
            currentScale = Mathf.Lerp(currentScale, targetScale, k);

            Quaternion rot = Quaternion.FromToRotation(restDir, currentDir);
            for (int i = 0; i < verts.Length; i++)
            {
                int vi = verts[i];
                posedVerts[vi] = hip + rot * (restVerts[vi] - hip) * currentScale;
                posedNormals[vi] = rot * restNormals[vi];
            }
        }

        Transform FindGripForArm(Vector3 tipWorld)
        {
            if (leftGrip == null && rightGrip == null) return null;
            if (leftGrip == null) return rightGrip;
            if (rightGrip == null) return leftGrip;

            Vector3 origin = transform.position;
            Vector3 right = transform.right;
            float tipSide = Vector3.Dot(tipWorld - origin, right);
            float leftSide = Vector3.Dot(leftGrip.position - origin, right);
            float rightSide = Vector3.Dot(rightGrip.position - origin, right);
            if (tipSide >= 0f) return leftSide >= rightSide ? leftGrip : rightGrip;
            return leftSide < rightSide ? leftGrip : rightGrip;
        }

        // Blends an arm back to its rest (T-pose) direction and full length.
        void PoseOneArmRest(int[] indices, Vector3 shoulder, Vector3 restTip, float restLength,
            ref Vector3 currentDir, ref float currentScale, float k, Transform meshT)
        {
            if (indices == null || indices.Length == 0 || restLength < 1e-4f) return;

            Vector3 restDir = (restTip - shoulder) / restLength;
            if (currentDir.sqrMagnitude < 1e-6f) currentDir = restDir;
            currentDir = Vector3.Slerp(currentDir, restDir, k).normalized;
            currentScale = Mathf.Lerp(currentScale, 1f, k);

            Quaternion rot = Quaternion.FromToRotation(restDir, currentDir);
            for (int i = 0; i < indices.Length; i++)
            {
                int vi = indices[i];
                posedVerts[vi] = shoulder + rot * (restVerts[vi] - shoulder) * currentScale;
                posedNormals[vi] = rot * restNormals[vi];
            }
        }

        void PoseOneArm(int[] indices, Vector3 shoulder, Vector3 restTip, float restLength,
            ref Vector3 currentDir, ref float currentScale, Transform grip, float k, Transform meshT)
        {
            if (indices == null || indices.Length == 0 || restLength < 1e-4f) return;

            Vector3 restDir = (restTip - shoulder) / restLength;
            Vector3 targetDir;
            float targetScale;

            if (grip != null)
            {
                Vector3 targetLocal = meshT.InverseTransformPoint(grip.position);
                Vector3 delta = targetLocal - shoulder;
                float dist = delta.magnitude;
                if (dist < 1e-4f)
                {
                    targetDir = restDir;
                    targetScale = 1f;
                }
                else
                {
                    targetDir = delta / dist;
                    targetScale = Mathf.Clamp(dist / restLength, 0.55f, 1.15f);
                }
            }
            else
            {
                Vector3 downLocal = meshT.InverseTransformDirection(Vector3.down);
                if (downLocal.sqrMagnitude < 1e-6f) downLocal = Vector3.down;
                targetDir = downLocal.normalized;
                targetScale = armHangLengthScale;
            }

            if (currentDir.sqrMagnitude < 1e-6f) currentDir = restDir;
            currentDir = Vector3.Slerp(currentDir, targetDir, k).normalized;
            currentScale = Mathf.Lerp(currentScale, targetScale, k);

            Quaternion rot = Quaternion.FromToRotation(restDir, currentDir);
            for (int i = 0; i < indices.Length; i++)
            {
                int vi = indices[i];
                posedVerts[vi] = shoulder + rot * (restVerts[vi] - shoulder) * currentScale;
                posedNormals[vi] = rot * restNormals[vi];
            }
        }

        // ---------------- legacy rigged-bone path ----------------

        void ApplyBoneRig()
        {
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].localRotation = restRot[i];
                bones[i].localPosition = restPos[i];
            }

            if (!Mounted || Crashed) return;

            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 fwd = transform.forward;

            float sign = FeetSwapped ? -1f : 1f;
            if (spine != null)
                spine.localRotation = spine.localRotation * Quaternion.Euler(-4f, stanceYaw * sign, -stanceRoll * sign);

            if (thighL != null && thighR != null)
            {
                float frontSwing = 24f;
                float backSwing = 16f;
                float forwardL = FeetSwapped ? -backSwing : frontSwing;
                float forwardR = FeetSwapped ? frontSwing : -backSwing;
                RotateWorld(thighL, right, -forwardL);
                RotateWorld(thighR, right, -forwardR);
                if (shinL != null) RotateWorld(shinL, right, Mathf.Abs(forwardL) * 0.4f);
                if (shinR != null) RotateWorld(shinR, right, Mathf.Abs(forwardR) * 0.4f);
                if (footL != null) RotateWorld(footL, right, forwardL * 0.85f);
                if (footR != null) RotateWorld(footR, right, forwardR * 0.85f);
            }

            if (head != null && Mathf.Abs(wheelieDeg) > 0.01f)
                head.rotation = Quaternion.AngleAxis(wheelieDeg * 0.55f, right) * head.rotation;

            Vector3 headPos = head != null ? head.position : transform.position + up * 1.15f;
            Vector3 leftPole = (-right * elbowOut - up * elbowDown - fwd * 0.30f).normalized;
            Vector3 rightPole = (right * elbowOut - up * elbowDown - fwd * 0.30f).normalized;

            Vector3 lTarget = Vector3.zero;
            Vector3 rTarget = Vector3.zero;
            bool solveL = false;
            bool solveR = false;

            switch (Arms)
            {
                case ArmPose.ONE_HANDER:
                    lTarget = headPos - right * 0.42f + up * 0.52f + fwd * 0.05f;
                    solveL = true;
                    if (rightGrip != null) { rTarget = rightGrip.position; solveR = true; }
                    break;

                case ArmPose.NO_HANDER:
                    lTarget = headPos - right * 0.60f + up * 0.16f - fwd * 0.10f;
                    rTarget = headPos + right * 0.60f + up * 0.16f - fwd * 0.10f;
                    solveL = true;
                    solveR = true;
                    break;

                default:
                    if (leftGrip != null) { lTarget = leftGrip.position; solveL = true; }
                    if (rightGrip != null) { rTarget = rightGrip.position; solveR = true; }
                    break;
            }

            if (solveL && upperArmL != null && lowerArmL != null && handL != null)
                SolveArm(upperArmL, lowerArmL, handL, lTarget, leftPole);
            if (solveR && upperArmR != null && lowerArmR != null && handR != null)
                SolveArm(upperArmR, lowerArmR, handR, rTarget, rightPole);
        }

        static void RotateWorld(Transform bone, Vector3 axis, float degrees)
        {
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        // Rotates the upper and lower arm so hand lands on target, elbow pointing toward pole.
        static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 poleWorld)
        {
            Vector3 shoulderPos = upper.position;
            Vector3 elbowPos = lower.position;
            Vector3 handPos = hand.position;

            float a = Vector3.Distance(shoulderPos, elbowPos);
            float b = Vector3.Distance(elbowPos, handPos);
            if (a < 1e-4f || b < 1e-4f) return;

            Vector3 toTarget = target - shoulderPos;
            float rawDist = toTarget.magnitude;
            if (rawDist < 1e-4f) return;

            float d = Mathf.Clamp(rawDist, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.995f);
            Vector3 dDir = toTarget / rawDist;
            Vector3 reachable = shoulderPos + dDir * d;

            float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            float angleA = Mathf.Acos(cosA);

            Vector3 pole = poleWorld - dDir * Vector3.Dot(poleWorld, dDir);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.Cross(dDir, Vector3.up);
            pole.Normalize();

            Vector3 bendAxis = Vector3.Cross(dDir, pole).normalized;
            Vector3 upperDesired = Quaternion.AngleAxis(angleA * Mathf.Rad2Deg, bendAxis) * dDir;

            Vector3 curUpper = (elbowPos - shoulderPos).normalized;
            upper.rotation = Quaternion.FromToRotation(curUpper, upperDesired) * upper.rotation;

            Vector3 curLower = (hand.position - lower.position).normalized;
            Vector3 wantLower = (reachable - lower.position).normalized;
            if (curLower.sqrMagnitude > 1e-8f && wantLower.sqrMagnitude > 1e-8f)
                lower.rotation = Quaternion.FromToRotation(curLower, wantLower) * lower.rotation;
        }
    }
}
