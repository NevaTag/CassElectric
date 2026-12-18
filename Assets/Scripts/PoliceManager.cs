using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype
{
    // CASS'S PROTOTYPE police units. Driven by GameSettings.PoliceMode:
    //   OFF    - no cars exist at all (none patrol, none chase).
    //   EASY   - patrol at 28 km/h, chase capped at 50 km/h.
    //   MEDIUM - patrol at 28 km/h, chase capped at 80 km/h.
    //   HARD   - patrol at 28 km/h, chase capped at 120 km/h, unit 0 runs an intercept:
    //            it aims for a road point ahead of the rider's velocity and parks
    //            broadside across the lane to cut the rider off (solid BoxCollider,
    //            the scooter's obstacle sweep stops dead against it).
    // Pursuit rules:
    //   - Cops only start chasing when the rider is mounted, going over 45 km/h and
    //     inside a unit's detection range. Slow / parked / on-foot riders are ignored.
    //   - Chasing units pace the rider's speed (a hair above) up to the mode cap, so
    //     they slow down when the rider slows and speed up when the rider speeds up.
    //   - Every car has a solid BoxCollider. If a car touches the rider, the rider
    //     crashes. While police are on them, the rider has 3 seconds to get back on
    //     (hold/press W) before being caught and losing $1000.
    // Cars follow the CassWorldLayout street grid (BFS next-node routing) and switch
    // to direct pursuit inside the final 46 m. Mode changes rebuild the fleet live.
    public class PoliceManager : MonoBehaviour
    {
        [Header("REFS")]
        public PlayerController player;
        public ScooterController scooter;
        public CashLevelSystem economy;

        [Header("TUNING")]
        public int unitCount = 4;
        public float patrolKmh = GameSettings.POLICE_PATROL_KMH;
        public float chaseMemory = 6f;
        public float chaseSpeedTriggerKmh = GameSettings.POLICE_CHASE_TRIGGER_KMH;
        public float detectRange = GameSettings.POLICE_DETECT_RANGE;
        public float loseRange = GameSettings.POLICE_LOSE_RANGE;
        public float speedMatchBonusKmh = GameSettings.POLICE_SPEED_MATCH_BONUS_KMH;
        public float caughtWindow = GameSettings.POLICE_CAUGHT_WINDOW;
        public int caughtPenalty = GameSettings.POLICE_CAUGHT_PENALTY;
        public float caughtCooldownDuration = 3f;
        // Half-footprint of the scooter + rider used for the car-touch test. The
        // scooter's own sweep stops ~0.7 m short of a car, so the touch radius must
        // reach a little further than that to register contact on a head-on hit.
        public float riderHitRadius = 0.8f;
        public LayerMask groundMask = 1;

        // Spawn corners are stored in world metres and resolved to grid nodes, so adding
        // rows or columns to CassWorldLayout.RoadX / RoadZ never shifts the fleet.
        static readonly Vector2[] Spawns =
        {
            new Vector2(42f, -10f),    // just east of the spawn junction
            new Vector2(-38f, -90f),
            new Vector2(82f, 70f),
            new Vector2(-78f, 30f),
            new Vector2(-118f, 100f),
            new Vector2(2f, -170f)
        };

        readonly List<PoliceController> units = new List<PoliceController>();
        readonly List<Material> runtimeMats = new List<Material>();
        System.Random rng = new System.Random(1337);
        PoliceMode appliedMode = (PoliceMode)(-1);
        bool groundProbed;
        float groundY = 0.0367f;
        float chaseTimer;
        float caughtCooldown;

        public int ActiveUnits => units.Count;
        public List<PoliceController> Units => units;
        public PoliceMode AppliedMode => appliedMode;
        public float GroundY => groundY;
        public bool AnyChasing { get; private set; }
        public bool Detected { get; private set; }
        public bool HardCutoffActive { get; private set; }
        public Vector3 InterceptorTarget { get; private set; }
        public float NearestUnitDistance { get; private set; } = float.MaxValue;
        public float CaughtTimer { get; private set; }
        public bool CaughtWindowActive => CaughtTimer > 0f;
        public int CaughtCount { get; private set; }
        public int TouchCrashCount { get; private set; }
        // km/h the chasing units are pacing towards this tick (player speed + bonus,
        // capped by the mode limit).
        public float PaceKmh { get; private set; }
        public float MaxActiveSpeedKmh
        {
            get
            {
                float m = 0f;
                for (int i = 0; i < units.Count; i++)
                    if (units[i] != null) m = Mathf.Max(m, units[i].CurrentKmh);
                return m;
            }
        }

        void Awake()
        {
            EnsureRefs();
        }

        void Start()
        {
            EnsureRefs();
            ProbeGround();
            ApplyMode();
        }

        void OnDestroy()
        {
            ClearUnits();
        }

        void Update()
        {
            if (Time.timeScale <= 0f) return;
            Tick(Time.deltaTime);
        }

        void EnsureRefs()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (scooter == null && player != null) scooter = player.scooter;
            if (scooter == null) scooter = FindFirstObjectByType<ScooterController>();
            if (economy == null && scooter != null) economy = scooter.economy;
            if (economy == null) economy = FindFirstObjectByType<CashLevelSystem>();
        }

        void ProbeGround()
        {
            if (groundProbed) return;
            groundProbed = true;
            Vector3 origin = new Vector3(CassWorldLayout.SpawnJunctionX, 100f, CassWorldLayout.SpawnJunctionZ);
            RaycastHit hit;
            if (Physics.Raycast(origin, Vector3.down, out hit, 300f, groundMask, QueryTriggerInteraction.Ignore))
                groundY = hit.point.y;
            else
                groundY = 0.0367f;
        }

        // Rebuild the fleet for the current GameSettings.PoliceMode (OFF clears everything).
        public void ApplyMode()
        {
            EnsureRefs();
            ProbeGround();
            Rebuild(GameSettings.PoliceMode);
        }

        void Rebuild(PoliceMode mode)
        {
            appliedMode = mode;
            ClearUnits();
            AnyChasing = false;
            Detected = false;
            HardCutoffActive = false;
            chaseTimer = 0f;
            CaughtTimer = 0f;
            caughtCooldown = 0f;
            NearestUnitDistance = float.MaxValue;
            // A fleet rebuild drops any active get-back-on hold so the scooter can recover.
            if (scooter != null) scooter.ReleasePoliceHold();
            if (mode == PoliceMode.OFF)
            {
                InterceptorTarget = PlayerPos();
                return;
            }

            int want = Mathf.Clamp(unitCount, 1, Spawns.Length);
            for (int i = 0; i < want; i++)
            {
                Vector2 sp = Spawns[i];
                int node = CassWorldLayout.NearestNodeId(sp.x, sp.y);
                Vector3 pos = CassWorldLayout.NodeWorld(node);
                pos.y = groundY;

                GameObject go = new GameObject("POLICE_CAR_" + i);
                go.layer = 0;
                go.transform.SetParent(transform, false);
                go.transform.position = pos;

                PoliceController car = go.AddComponent<PoliceController>();
                car.unitIndex = i;
                car.role = PoliceRole.Patrol;
                car.currentNode = node;
                car.prevNode = node;
                car.nextNode = -1;
                car.yaw = i == 0 ? 90f : (i % 2 == 0 ? 0f : 180f);
                car.targetPoint = pos;
                go.transform.rotation = Quaternion.Euler(0f, car.yaw, 0f);

                // Solid body so the scooter's obstacle sweep (mask layer 0) stops against it.
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.86f, 0f);
                box.size = new Vector3(car.halfWidth * 2f, 1.5f, car.halfLength * 2f);

                BuildCarVisual(go.transform);
                units.Add(car);
            }
            Physics.SyncTransforms();
        }

        void ClearUnits()
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] == null) continue;
                units[i].gameObject.SetActive(false);
                DestroySafe(units[i].gameObject);
            }
            units.Clear();
            for (int i = 0; i < runtimeMats.Count; i++)
                if (runtimeMats[i] != null) DestroySafe(runtimeMats[i]);
            runtimeMats.Clear();
        }

        Vector3 PlayerPos()
        {
            if (player != null) return player.transform.position;
            if (scooter != null) return scooter.transform.position;
            return Vector3.zero;
        }

        static float Dist2D(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // Advance the whole fleet by dt (called from Update, and directly by the smoke test).
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            EnsureRefs();
            PoliceMode mode = GameSettings.PoliceMode;
            if (mode != appliedMode) Rebuild(mode);

            Vector3 playerPos = PlayerPos();
            if (mode == PoliceMode.OFF || units.Count == 0)
            {
                AnyChasing = false;
                Detected = false;
                HardCutoffActive = false;
                InterceptorTarget = playerPos;
                NearestUnitDistance = float.MaxValue;
                CaughtTimer = 0f;
                PaceKmh = 0f;
                if (scooter != null) scooter.ReleasePoliceHold();
                return;
            }

            Vector3 playerVel = Vector3.zero;
            float playerSpeed = 0f;
            bool mounted = scooter != null && scooter.IsMounted;
            if (mounted)
            {
                Vector3 fwd = Quaternion.Euler(0f, scooter.transform.eulerAngles.y, 0f) * Vector3.forward;
                playerSpeed = Mathf.Abs(scooter.SpeedMps);
                playerVel = fwd * scooter.SpeedMps;
            }
            float playerKmh = playerSpeed * 3.6f;
            bool crashed = scooter != null && scooter.IsCrashed;

            float nearest = float.MaxValue;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] == null) continue;
                nearest = Mathf.Min(nearest, Dist2D(units[i].transform.position, playerPos));
            }
            NearestUnitDistance = nearest;

            // Detection: only a mounted, upright rider going OVER 45 km/h and inside a
            // unit's range starts or extends the pursuit. Slow / parked / on-foot riders
            // are ignored. Once a chase is live it remembers the rider for chaseMemory
            // seconds and drops if the gap grows past loseRange.
            float triggerKmh = GameSettings.POLICE_CHASE_TRIGGER_KMH;
            Detected = mounted && !crashed && playerKmh > triggerKmh && nearest <= detectRange;
            if (Detected) chaseTimer = chaseMemory;
            else if (!crashed && nearest > loseRange) chaseTimer = 0f;
            else chaseTimer -= dt;
            if (chaseTimer < 0f) chaseTimer = 0f;
            bool chasing = chaseTimer > 0f;

            float chaseCapKmh = GameSettings.PoliceChaseKmh(mode);
            float patrolMps = patrolKmh / 3.6f;
            // Speed matching: pacing target follows the rider's live speed (+bonus)
            // and never exceeds the mode cap. Cops slow down when the rider slows and
            // speed up when the rider speeds up. A downed rider makes them roll up at
            // least a crawl so they can close in for the bust.
            float paceKmh = Mathf.Min(chaseCapKmh, playerKmh + speedMatchBonusKmh);
            if (crashed) paceKmh = Mathf.Min(chaseCapKmh, Mathf.Max(paceKmh, 22f));
            else if (mounted || chasing) paceKmh = Mathf.Max(paceKmh, 12f);
            paceKmh = Mathf.Max(0f, paceKmh);
            float paceMps = paceKmh / 3.6f;
            PaceKmh = paceKmh;

            bool hard = mode == PoliceMode.HARD;
            bool anyChasing = false;
            bool cutoff = false;
            Vector3 interceptorTarget = playerPos;

            for (int i = 0; i < units.Count; i++)
            {
                PoliceController car = units[i];
                if (car == null) continue;
                Vector3 cpos = car.transform.position;

                if (!chasing)
                {
                    car.chasing = false;
                    car.role = PoliceRole.Patrol;
                    if (car.nextNode < 0)
                    {
                        car.currentNode = CassWorldLayout.NearestNodeId(cpos.x, cpos.z);
                        car.prevNode = car.currentNode;
                        car.nextNode = PickPatrolNeighbour(car);
                    }
                    Vector3 nodePos = CassWorldLayout.NodeWorld(car.nextNode);
                    if (Dist2D(cpos, nodePos) < 3.2f)
                    {
                        car.prevNode = car.currentNode;
                        car.currentNode = car.nextNode;
                        car.nextNode = PickPatrolNeighbour(car);
                        nodePos = CassWorldLayout.NodeWorld(car.nextNode);
                    }
                    car.targetPoint = nodePos;
                    car.targetSpeed = patrolMps;
                }
                else
                {
                    car.chasing = true;
                    anyChasing = true;

                    if (hard && car.unitIndex == 0)
                    {
                        car.role = PoliceRole.Intercept;
                        Vector3 intercept = playerPos;
                        bool moving = playerSpeed > 4f;
                        if (moving)
                        {
                            float dCar = Dist2D(cpos, playerPos);
                            float lead = Mathf.Clamp(dCar / Mathf.Max(18f, paceMps), 0.5f, 2.2f);
                            Vector3 pred = playerPos + playerVel * lead;
                            int axis;
                            intercept = CassWorldLayout.ProjectToRoad(pred.x, pred.z, out axis);
                            intercept.y = groundY;
                            car.interceptAxis = axis;
                        }
                        float distToIntercept = Dist2D(cpos, intercept);

                        if (moving && !car.Holding && distToIntercept < 5.5f)
                        {
                            car.holdTimer = 2.2f;
                            // Park broadside: car forward (+Z, its long axis) across the lane.
                            car.holdYaw = car.interceptAxis == 0 ? 0f : 90f;
                            car.targetPoint = intercept;
                            car.targetSpeed = 0f;
                        }
                        else if (car.Holding)
                        {
                            car.targetPoint = intercept;
                            car.targetSpeed = 0f;
                        }
                        else if (distToIntercept > 24f)
                        {
                            int from = CassWorldLayout.NearestNodeId(cpos.x, cpos.z);
                            int to = CassWorldLayout.NearestNodeId(intercept.x, intercept.z);
                            int step = CassWorldLayout.NextStepToward(from, to);
                            Vector3 np = CassWorldLayout.NodeWorld(step);
                            if (step != from && Dist2D(cpos, np) < 16f)
                            {
                                int step2 = CassWorldLayout.NextStepToward(step, to);
                                if (step2 != step) np = Vector3.Lerp(np, CassWorldLayout.NodeWorld(step2), 0.45f);
                            }
                            car.targetPoint = np;
                            car.targetSpeed = paceMps;
                        }
                        else
                        {
                            car.targetPoint = intercept;
                            car.targetSpeed = paceMps;
                        }

                        interceptorTarget = intercept;
                        if (hard && moving)
                        {
                            Vector3 ahead = intercept - playerPos;
                            ahead.y = 0f;
                            if (Vector3.Dot(ahead, playerVel) > 0f) cutoff = true;
                        }
                    }
                    else
                    {
                        car.role = PoliceRole.Chase;
                        float d = Dist2D(cpos, playerPos);
                        if (d < 46f)
                        {
                            car.targetPoint = playerPos;
                        }
                        else
                        {
                            int from = CassWorldLayout.NearestNodeId(cpos.x, cpos.z);
                            int to = CassWorldLayout.NearestNodeId(playerPos.x, playerPos.z);
                            int step = CassWorldLayout.NextStepToward(from, to);
                            if (step == from)
                            {
                                car.targetPoint = playerPos;
                            }
                            else
                            {
                                Vector3 np = CassWorldLayout.NodeWorld(step);
                                if (Dist2D(cpos, np) < 16f)
                                {
                                    int step2 = CassWorldLayout.NextStepToward(step, to);
                                    if (step2 != step) np = Vector3.Lerp(np, CassWorldLayout.NodeWorld(step2), 0.45f);
                                }
                                car.targetPoint = np;
                            }
                        }
                        car.targetSpeed = paceMps;
                    }
                }
                car.Step(dt, groundY);
            }

            Physics.SyncTransforms();

            // ---- SOLID CONTACT: a police car touching the rider puts them down ----
            // Box footprint test against the rider's scooter; works at any speed, so a
            // stopped rider clipped by a moving car still crashes.
            bool touchCrash = false;
            if (mounted && scooter != null && !scooter.IsCrashed)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    PoliceController car = units[i];
                    if (car == null) continue;
                    if (!TouchesRider(car, playerPos)) continue;
                    if (scooter.StartPoliceCrash())
                    {
                        TouchCrashCount++;
                        crashed = true;
                        touchCrash = true;
                    }
                    break;
                }
            }

            // ---- CAUGHT WINDOW: 3 seconds to get back on (W) while down ----
            if (caughtCooldown > 0f) caughtCooldown = Mathf.Max(0f, caughtCooldown - dt);
            bool caughtNow = false;
            if (CaughtTimer > 0f)
            {
                if (scooter == null || !scooter.IsCrashed)
                {
                    // Rider got back on in time.
                    CaughtTimer = 0f;
                    if (scooter != null) scooter.ReleasePoliceHold();
                }
                else
                {
                    CaughtTimer = Mathf.Max(0f, CaughtTimer - dt);
                    if (CaughtTimer <= 0f)
                    {
                        CaughtCount++;
                        caughtNow = true;
                        scooter.ReleasePoliceHold();
                        if (economy != null) economy.NotifyCaught(caughtPenalty);
                        scooter.ForceRecover();
                        chaseTimer = 0f;
                        caughtCooldown = caughtCooldownDuration;
                    }
                }
            }
            else if (mounted && crashed && caughtCooldown <= 0f && (chasing || touchCrash))
            {
                // Crashed with police on the rider (pursuit live or a car just hit them):
                // 3 seconds to get back on with W before the bust.
                CaughtTimer = Mathf.Max(0.1f, caughtWindow);
                scooter.HoldForPolice();
                if (economy != null) economy.NotifyGetBackOn(CaughtTimer);
            }

            AnyChasing = chasing && anyChasing && !caughtNow;
            HardCutoffActive = cutoff && !caughtNow;
            InterceptorTarget = interceptorTarget;
        }

        // Oriented car box expanded by the rider footprint, in the car's local space.
        bool TouchesRider(PoliceController car, Vector3 riderPos)
        {
            Vector3 local = car.transform.InverseTransformPoint(riderPos);
            float rx = car.halfWidth + riderHitRadius;
            float rz = car.halfLength + riderHitRadius;
            if (Mathf.Abs(local.x) > rx || Mathf.Abs(local.z) > rz) return false;
            return local.y > -1.5f && local.y < 3.5f;
        }

        int PickPatrolNeighbour(PoliceController car)
        {
            int nx = CassWorldLayout.RoadX.Length, nz = CassWorldLayout.RoadZ.Length;
            int cx = car.currentNode % nx, cz = car.currentNode / nx;
            int[] options = new int[4];
            int count = 0;
            if (cx > 0) options[count++] = CassWorldLayout.NodeId(cx - 1, cz);
            if (cx < nx - 1) options[count++] = CassWorldLayout.NodeId(cx + 1, cz);
            if (cz > 0) options[count++] = CassWorldLayout.NodeId(cx, cz - 1);
            if (cz < nz - 1) options[count++] = CassWorldLayout.NodeId(cx, cz + 1);
            if (count == 0) return car.currentNode;
            int choice = options[rng.Next(count)];
            if (count > 1 && choice == car.prevNode)
            {
                for (int tries = 0; tries < 4; tries++)
                {
                    int c2 = options[rng.Next(count)];
                    if (c2 != car.prevNode) { choice = c2; break; }
                }
            }
            return choice;
        }

        // ---------------- car visuals ----------------
        // White body, blue stripe, dark glass, roof light bar (red + blue), four wheels.
        // Child colliders are disabled; the single root BoxCollider is the solid hitbox.

        void BuildCarVisual(Transform root)
        {
            if (runtimeMats.Count == 0)
            {
                RuntimeMat(new Color(0.92f, 0.93f, 0.95f));   // 0 white body
                RuntimeMat(new Color(0.09f, 0.10f, 0.13f));   // 1 dark trim / glass / wheels
                RuntimeMat(new Color(0.10f, 0.32f, 0.86f));   // 2 blue stripe
                RuntimeMat(new Color(1f, 0.14f, 0.12f));      // 3 red light
                RuntimeMat(new Color(0.14f, 0.36f, 1f));      // 4 blue light
            }
            Material white = runtimeMats[0];
            Material dark = runtimeMats[1];
            Material blue = runtimeMats[2];
            Material red = runtimeMats[3];
            Material lightBlue = runtimeMats[4];

            Part(root, "BODY", PrimitiveType.Cube, white, new Vector3(0f, 0.70f, 0f), new Vector3(2.0f, 0.66f, 4.4f), Quaternion.identity);
            Part(root, "CABIN", PrimitiveType.Cube, dark, new Vector3(0f, 1.24f, -0.15f), new Vector3(1.72f, 0.52f, 2.1f), Quaternion.identity);
            Part(root, "STRIPE", PrimitiveType.Cube, blue, new Vector3(0f, 0.70f, 0f), new Vector3(2.04f, 0.20f, 4.42f), Quaternion.identity);
            Part(root, "LIGHTBAR", PrimitiveType.Cube, dark, new Vector3(0f, 1.56f, -0.05f), new Vector3(1.5f, 0.10f, 0.42f), Quaternion.identity);
            Part(root, "LIGHT_R", PrimitiveType.Cube, red, new Vector3(-0.46f, 1.66f, -0.05f), new Vector3(0.56f, 0.14f, 0.34f), Quaternion.identity);
            Part(root, "LIGHT_B", PrimitiveType.Cube, lightBlue, new Vector3(0.46f, 1.66f, -0.05f), new Vector3(0.56f, 0.14f, 0.34f), Quaternion.identity);
            Part(root, "BUMPER_F", PrimitiveType.Cube, dark, new Vector3(0f, 0.50f, 2.16f), new Vector3(2.02f, 0.26f, 0.18f), Quaternion.identity);
            Part(root, "BUMPER_B", PrimitiveType.Cube, dark, new Vector3(0f, 0.50f, -2.16f), new Vector3(2.02f, 0.26f, 0.18f), Quaternion.identity);

            Quaternion wheelRot = Quaternion.Euler(0f, 0f, 90f);
            float[] wx = { -0.98f, 0.98f };
            float[] wz = { -1.38f, 1.38f };
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                Part(root, "WHEEL", PrimitiveType.Cylinder, dark, new Vector3(wx[ix], 0.36f, wz[iz]),
                    new Vector3(0.72f, 0.14f, 0.72f), wheelRot);
        }

        Material RuntimeMat(Color c)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            m.color = c;
            runtimeMats.Add(m);
            return m;
        }

        // Destroy works at runtime; batch edit-mode smoke tests need DestroyImmediate.
        static void DestroySafe(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        static GameObject Part(Transform parent, string name, PrimitiveType type, Material mat,
            Vector3 localPos, Vector3 localScale, Quaternion localRot)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                DestroySafe(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.transform.localRotation = localRot;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }
    }
}
