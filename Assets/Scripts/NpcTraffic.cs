using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype
{
    // Ambient traffic. A fixed pool of 24 unique cars (6 body styles x 9 paint
    // colours) is built at runtime; GameSettings.NpcCars decides how many are
    // active (OFF / PERFORMANCE / NORMAL / BUSY). Street cars cruise the grid at
    // 40 km/h on the right-hand lane, every fourth slot runs a highway at 80 km/h.
    // Colliders can be switched off from the pause menu (NPC COLLISIONS).
    public class NpcTraffic : MonoBehaviour
    {
        public const int PoolSize = GameSettings.NPC_CARS_BUSY;
        public const int ModelVariantCount = 6;
        public const int PaintVariantCount = 9;
        public const float LaneOffset = 2.6f;
        public const float HighwayLaneOffset = 2.4f;

        // ---- public read surface (smoke + diagnostics) ----
        public int ActiveCars { get; private set; }
        public int ActiveColliders { get; private set; }
        public int ActiveHighwayCars { get; private set; }
        public int UniqueModelsActive { get; private set; }
        public int UniquePaintsActive { get; private set; }
        public float StreetSpeedKmh => GameSettings.NPC_STREET_SPEED_KMH;
        public float HighwaySpeedKmh => GameSettings.NPC_HIGHWAY_SPEED_KMH;

        sealed class Car
        {
            public GameObject go;
            public Transform tr;
            public BoxCollider col;
            public MeshRenderer mr;
            public int model;
            public int paint;
            public bool highway;
            public bool curved;
            public float s;
            public float dir;
            public int fromId;
            public int toId;
            public float t;
            public float segLen;
            public bool active;
        }

        // Project materials the editor installer binds (ENV_PROP_* with the generated
        // env textures). When set, the pool renders straight from them; when missing
        // (runtime-only test scenes) flat fallbacks are created instead.
        public Material[] paintSourceMats;
        public Material glassSourceMat;
        public Material tyreSourceMat;
        public Material chromeSourceMat;
        public Material lampSourceMat;
        public Material tailSourceMat;

        readonly List<Car> pool = new List<Car>(PoolSize);
        readonly List<Car> active = new List<Car>(PoolSize);
        Material[] paintMats;
        Material glassMat, tyreMat, chromeMat, lampMat, tailMat;
        Mesh[] modelMeshes;
        System.Random rng;
        bool built;
        bool subscribed;

        static readonly Color[] PaintColors =
        {
            new Color(0.60f, 0.64f, 0.68f), new Color(0.46f, 0.12f, 0.11f), new Color(0.82f, 0.83f, 0.80f),
            new Color(0.06f, 0.065f, 0.075f), new Color(0.55f, 0.58f, 0.62f), new Color(0.10f, 0.22f, 0.44f),
            new Color(0.12f, 0.30f, 0.20f), new Color(0.80f, 0.62f, 0.10f), new Color(0.72f, 0.30f, 0.07f)
        };

        void OnEnable()
        {
            EnsureBuilt();
            if (!subscribed) { GameSettings.Changed += OnSettingsChanged; subscribed = true; }
            SyncActive();
        }

        void OnDisable()
        {
            if (subscribed) { GameSettings.Changed -= OnSettingsChanged; subscribed = false; }
        }

        void OnDestroy()
        {
            // Source materials belong to the project; only destroy owned fallbacks.
            if (paintMats != null && paintMats != paintSourceMats) foreach (Material m in paintMats) if (m != null) Destroy(m);
            if (glassMat != null && glassMat != glassSourceMat) Destroy(glassMat);
            if (tyreMat != null && tyreMat != tyreSourceMat) Destroy(tyreMat);
            if (chromeMat != null && chromeMat != chromeSourceMat) Destroy(chromeMat);
            if (lampMat != null && lampMat != lampSourceMat) Destroy(lampMat);
            if (tailMat != null && tailMat != tailSourceMat) Destroy(tailMat);
            if (modelMeshes != null) foreach (Mesh m in modelMeshes) if (m != null) Destroy(m);
        }

        void OnSettingsChanged()
        {
            if (!built) return;
            SyncActive();
        }

        void EnsureBuilt()
        {
            if (built) return;
            built = true;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            if (paintSourceMats != null && paintSourceMats.Length >= PaintVariantCount &&
                paintSourceMats[0] != null && glassSourceMat != null && tyreSourceMat != null &&
                chromeSourceMat != null && lampSourceMat != null && tailSourceMat != null)
            {
                paintMats = paintSourceMats;
                glassMat = glassSourceMat;
                tyreMat = tyreSourceMat;
                chromeMat = chromeSourceMat;
                lampMat = lampSourceMat;
                tailMat = tailSourceMat;
            }
            else
            {
                paintMats = new Material[PaintVariantCount];
                for (int i = 0; i < PaintVariantCount; i++)
                {
                    Material m = new Material(sh) { name = "NPC_PAINT_" + i };
                    Color c = PaintColors[i];
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    m.color = c;
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.62f);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.15f);
                    paintMats[i] = m;
                }
                glassMat = MakeMat(sh, "NPC_GLASS", new Color(0.06f, 0.09f, 0.12f), 0.90f, false);
                tyreMat = MakeMat(sh, "NPC_TYRE", new Color(0.035f, 0.036f, 0.04f), 0.10f, false);
                chromeMat = MakeMat(sh, "NPC_CHROME", new Color(0.72f, 0.74f, 0.78f), 0.86f, false);
                lampMat = MakeMat(sh, "NPC_LAMP", new Color(1f, 0.92f, 0.72f), 0.55f, true);
                tailMat = MakeMat(sh, "NPC_TAIL", new Color(0.70f, 0.08f, 0.06f), 0.45f, true);
            }

            modelMeshes = new Mesh[ModelVariantCount];
            for (int m = 0; m < ModelVariantCount; m++) modelMeshes[m] = BuildCarMesh(m);

            // Deterministic variant spread: model cycles 0..5 and paint cycles 0..8,
            // so NORMAL (14) already shows all 6 bodies and all 9 paints, and the
            // first 18 slots are 18 distinct model/paint pairs.
            for (int k = 0; k < PoolSize; k++)
            {
                int model = k % ModelVariantCount;
                int paint = k % PaintVariantCount;
                GameObject go = new GameObject("NPC_CAR_" + k.ToString("00"));
                go.layer = 0;
                go.transform.SetParent(transform, false);
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = modelMeshes[model];
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material[] mats = { paintMats[paint], glassMat, tyreMat, chromeMat, lampMat, tailMat };
                mr.sharedMaterials = mats;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                float len = ModelLength(model);
                bc.center = new Vector3(0f, 0.82f, 0f);
                bc.size = new Vector3(1.95f, 1.55f, len);
                Car car = new Car
                {
                    go = go, tr = go.transform, col = bc, mr = mr,
                    model = model, paint = paint
                };
                pool.Add(car);
            }
        }

        static Material MakeMat(Shader sh, string name, Color color, float smoothness, bool emissive)
        {
            Material m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * 1.2f);
            }
            return m;
        }

        static float ModelLength(int model)
        {
            switch (model)
            {
                case 1: return 3.95f;   // hatch
                case 2: return 5.35f;   // pickup
                case 3: return 5.00f;   // van
                case 4: return 4.35f;   // sports
                case 5: return 4.72f;   // classic
                default: return 4.55f;  // sedan
            }
        }

        // ---------------- runtime car meshes (nose = +Z) ----------------

        sealed class MB
        {
            readonly List<Vector3>[] v;
            readonly List<int>[] t;
            public MB(int subs)
            {
                v = new List<Vector3>[subs];
                t = new List<int>[subs];
                for (int i = 0; i < subs; i++) { v[i] = new List<Vector3>(); t[i] = new List<int>(); }
            }
            void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
            {
                int i0 = v[sub].Count;
                v[sub].Add(a); v[sub].Add(b); v[sub].Add(c);
                t[sub].Add(i0); t[sub].Add(i0 + 1); t[sub].Add(i0 + 2);
            }
            void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(sub, a, b, c); Tri(sub, a, c, d); }
            void Face(int sub, Vector3 centre, Vector3 o, float ho, Vector3 t1, float h1, Vector3 t2, float h2)
            {
                Vector3 fc = centre + o * ho;
                Quad(sub, fc - t1 * h1 - t2 * h2, fc + t1 * h1 - t2 * h2,
                    fc + t1 * h1 + t2 * h2, fc - t1 * h1 + t2 * h2);
            }
            public void Box(int sub, float cx, float cy, float cz, float sx, float sy, float sz)
            {
                Vector3 centre = new Vector3(cx, cy, cz);
                Vector3 right = Vector3.right, normal = Vector3.forward, up = Vector3.up;
                float hRight = sx * 0.5f, hNormal = sz * 0.5f, hUp = sy * 0.5f;
                Face(sub, centre, up, hUp, normal, hNormal, right, hRight);
                Face(sub, centre, -up, hUp, right, hRight, normal, hNormal);
                Face(sub, centre, normal, hNormal, right, hRight, up, hUp);
                Face(sub, centre, -normal, hNormal, -right, hRight, up, hUp);
                Face(sub, centre, right, hRight, -normal, hNormal, up, hUp);
                Face(sub, centre, -right, hRight, normal, hNormal, up, hUp);
            }
            public Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh { name = name };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                List<Vector3> all = new List<Vector3>();
                int subs = v.Length;
                List<int>[] final = new List<int>[subs];
                for (int s = 0; s < subs; s++)
                {
                    int baseIndex = all.Count;
                    all.AddRange(v[s]);
                    final[s] = new List<int>(t[s].Count);
                    for (int i = 0; i < t[s].Count; i++) final[s].Add(t[s][i] + baseIndex);
                }
                mesh.SetVertices(all);
                mesh.subMeshCount = subs;
                for (int s = 0; s < subs; s++) mesh.SetTriangles(final[s], s);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        const int S_Paint = 0, S_Glass = 1, S_Tyre = 2, S_Chrome = 3, S_Lamp = 4, S_Tail = 5;

        static Mesh BuildCarMesh(int model)
        {
            MB m = new MB(6);
            float halfLen;
            switch (model)
            {
                case 1: // hatch
                    halfLen = 1.95f;
                    m.Box(S_Paint, 0f, 0.63f, 0f, 1.76f, 0.66f, 3.90f);
                    m.Box(S_Glass, 0f, 1.23f, -0.22f, 1.58f, 0.54f, 2.35f);
                    m.Box(S_Paint, 0f, 1.54f, -0.22f, 1.48f, 0.08f, 2.15f);
                    Wheels(m, 0.83f, 1.24f, 0.62f, 0.22f);
                    Bumpers(m, 1.98f, 0.50f, 1.80f, S_Chrome);
                    Lamps(m, 1.975f, 0.58f, 0.79f, 0.36f);
                    m.Box(S_Tyre, 0f, 0.67f, 1.975f, 0.62f, 0.14f, 0.05f);
                    break;
                case 2: // pickup
                    halfLen = 2.675f;
                    m.Box(S_Paint, 0f, 0.71f, 0f, 1.94f, 0.62f, 5.35f);
                    m.Box(S_Tyre, 0f, 1.035f, -1.55f, 1.62f, 0.04f, 2.00f);
                    m.Box(S_Paint, -0.86f, 1.10f, -1.55f, 0.12f, 0.16f, 2.20f);
                    m.Box(S_Paint, 0.86f, 1.10f, -1.55f, 0.12f, 0.16f, 2.20f);
                    m.Box(S_Paint, 0f, 1.10f, -2.55f, 1.84f, 0.16f, 0.12f);
                    m.Box(S_Glass, 0f, 1.32f, 0.55f, 1.78f, 0.60f, 1.75f);
                    m.Box(S_Paint, 0f, 1.66f, 0.55f, 1.66f, 0.08f, 1.60f);
                    Wheels(m, 0.90f, 1.68f, 0.72f, 0.28f);
                    Bumpers(m, 2.62f, 0.62f, 1.98f, S_Chrome);
                    Lamps(m, 2.665f, 0.66f, 0.88f, 0.38f);
                    m.Box(S_Tyre, 0f, 0.83f, 2.665f, 0.80f, 0.22f, 0.06f);
                    break;
                case 3: // van
                    halfLen = 2.5f;
                    m.Box(S_Paint, 0f, 0.79f, 0f, 1.98f, 0.86f, 5.00f);
                    m.Box(S_Glass, 0f, 1.48f, -0.15f, 1.88f, 0.52f, 4.50f);
                    m.Box(S_Paint, 0f, 1.90f, -0.15f, 1.82f, 0.32f, 4.56f);
                    Wheels(m, 0.90f, 1.62f, 0.70f, 0.26f);
                    Bumpers(m, 2.48f, 0.54f, 2.00f, S_Chrome);
                    Lamps(m, 2.485f, 0.68f, 0.86f, 0.38f);
                    m.Box(S_Tyre, 0f, 0.69f, 2.485f, 0.78f, 0.14f, 0.06f);
                    break;
                case 4: // sports
                    halfLen = 2.175f;
                    m.Box(S_Paint, 0f, 0.53f, 0f, 1.90f, 0.54f, 4.35f);
                    m.Box(S_Glass, 0f, 0.98f, -0.12f, 1.62f, 0.36f, 1.80f);
                    m.Box(S_Paint, 0f, 1.19f, -0.12f, 1.46f, 0.06f, 1.42f);
                    m.Box(S_Tyre, -0.62f, 1.08f, -2.00f, 0.10f, 0.16f, 0.12f);
                    m.Box(S_Tyre, 0.62f, 1.08f, -2.00f, 0.10f, 0.16f, 0.12f);
                    m.Box(S_Paint, 0f, 1.19f, -2.02f, 1.72f, 0.06f, 0.30f);
                    Wheels(m, 0.88f, 1.36f, 0.66f, 0.26f);
                    m.Box(S_Tyre, 0f, 0.31f, 2.16f, 1.84f, 0.10f, 0.14f);
                    Lamps(m, 2.18f, 0.64f, 0.62f, 0.40f);
                    m.Box(S_Tyre, 0f, 0.51f, 2.16f, 1.50f, 0.10f, 0.06f);
                    break;
                case 5: // classic
                    halfLen = 2.36f;
                    m.Box(S_Paint, 0f, 0.70f, 0f, 1.86f, 0.60f, 4.72f);
                    m.Box(S_Glass, 0f, 1.26f, -0.10f, 1.62f, 0.52f, 2.25f);
                    m.Box(S_Paint, 0f, 1.56f, -0.10f, 1.54f, 0.08f, 2.05f);
                    Wheels(m, 0.88f, 1.48f, 0.68f, 0.26f);
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            m.Box(S_Chrome, sx * 0.90f, 0.35f, sz * 1.48f, 0.30f, 0.10f, 0.16f);
                            m.Box(S_Chrome, sx * 0.88f, 0.35f, sz * 1.48f, 0.28f, 0.30f, 0.30f);
                        }
                    Bumpers(m, 2.40f, 0.50f, 1.94f, S_Chrome);
                    Lamps(m, 2.365f, 0.62f, 0.81f, 0.32f);
                    m.Box(S_Chrome, 0f, 0.74f, 2.365f, 0.70f, 0.24f, 0.06f);
                    m.Box(S_Chrome, 0f, 1.02f, 2.20f, 1.60f, 0.08f, 0.08f);
                    break;
                default: // sedan
                    halfLen = 2.275f;
                    m.Box(S_Paint, 0f, 0.62f, 0f, 1.82f, 0.64f, 4.55f);
                    m.Box(S_Glass, 0f, 1.20f, 0.10f, 1.60f, 0.52f, 2.30f);
                    m.Box(S_Paint, 0f, 1.50f, 0.10f, 1.50f, 0.08f, 2.10f);
                    Wheels(m, 0.86f, 1.42f, 0.64f, 0.24f);
                    Bumpers(m, 2.30f, 0.52f, 1.88f, S_Chrome);
                    Lamps(m, 2.285f, 0.62f, 0.79f, 0.36f);
                    m.Box(S_Tyre, 0f, 0.73f, 2.285f, 0.66f, 0.18f, 0.05f);
                    break;
            }
            return m.ToMesh("NPC_CAR_MESH_" + model);
        }

        static void Wheels(MB m, float lx, float lz, float dia, float width)
        {
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    m.Box(S_Tyre, sx * lx, dia * 0.5f, sz * lz, width, dia, dia);
                    m.Box(S_Chrome, sx * (lx + 0.015f), dia * 0.5f, sz * lz, width + 0.03f, dia * 0.44f, dia * 0.44f);
                }
        }

        static void Bumpers(MB m, float lz, float y, float w, int sub)
        {
            m.Box(sub, 0f, y, lz, w, 0.16f, 0.15f);
            m.Box(sub, 0f, y, -lz, w, 0.16f, 0.15f);
        }

        static void Lamps(MB m, float lz, float lx, float y, float w)
        {
            for (int sx = -1; sx <= 1; sx += 2)
            {
                m.Box(S_Lamp, sx * lx, y, lz, w, 0.14f, 0.06f);
                m.Box(S_Tail, sx * lx, y, -lz, w * 0.94f, 0.14f, 0.06f);
            }
        }

        // ---------------- population + simulation ----------------

        void SyncActive()
        {
            int want = Mathf.Clamp(GameSettings.NpcCarCount(GameSettings.NpcCars), 0, PoolSize);
            bool collisions = GameSettings.NpcCarCollisions;
            active.Clear();
            for (int i = 0; i < pool.Count; i++)
            {
                Car c = pool[i];
                bool on = i < want;
                if (on != c.active)
                {
                    c.active = on;
                    if (on) InitCar(c, i);
                    c.go.SetActive(on);
                }
                c.col.enabled = on && collisions;
                if (on) active.Add(c);
            }
            // Counts refreshed before pose so queries work the same frame a mode flips.
            RebuildStats();
            ApplyPose();
            Physics.SyncTransforms();
        }

        void RebuildStats()
        {
            ActiveCars = active.Count;
            ActiveColliders = 0;
            ActiveHighwayCars = 0;
            bool[] seenModel = new bool[ModelVariantCount];
            bool[] seenPaint = new bool[PaintVariantCount];
            for (int i = 0; i < active.Count; i++)
            {
                Car c = active[i];
                if (c.col.enabled) ActiveColliders++;
                if (c.highway) ActiveHighwayCars++;
                seenModel[c.model] = true;
                seenPaint[c.paint] = true;
            }
            UniqueModelsActive = 0; UniquePaintsActive = 0;
            for (int i = 0; i < ModelVariantCount; i++) if (seenModel[i]) UniqueModelsActive++;
            for (int i = 0; i < PaintVariantCount; i++) if (seenPaint[i]) UniquePaintsActive++;
        }

        void InitCar(Car c, int slot)
        {
            System.Random r = new System.Random(20261219 + slot * 977);
            c.highway = slot % 4 == 0;
            c.curved = c.highway && ((slot / 4) % 2 == 0);
            if (c.highway)
            {
                float total = c.curved ? CassWorldLayout.HighwayTotalLength() : CassWorldLayout.LongHighwayTotalLength();
                c.dir = r.Next(2) == 0 ? 1f : -1f;
                c.s = (float)r.NextDouble() * total;
                return;
            }
            c.dir = 1f;
            // Pick a street edge away from the spawn house so cars never pop in on the rider.
            Vector3 spawn = new Vector3(22f, 0f, 8f);
            for (int attempt = 0; attempt < 64; attempt++)
            {
                int nx = CassWorldLayout.RoadX.Length, nz = CassWorldLayout.RoadZ.Length;
                int ix = r.Next(nx), iz = r.Next(nz);
                int d = r.Next(4);
                int jx = ix + (d == 0 ? 1 : d == 1 ? -1 : 0);
                int jz = iz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (jx < 0 || jx >= nx || jz < 0 || jz >= nz) continue;
                int a = CassWorldLayout.NodeId(ix, iz);
                int b = CassWorldLayout.NodeId(jx, jz);
                Vector3 wa = NodeWorld(a), wb = NodeWorld(b);
                float t = (float)r.NextDouble();
                Vector3 p = Vector3.Lerp(wa, wb, t);
                if ((p - spawn).sqrMagnitude < 30f * 30f) continue;
                c.fromId = a; c.toId = b; c.t = t;
                c.segLen = Vector3.Distance(wa, wb);
                return;
            }
            c.fromId = CassWorldLayout.NodeId(0, 0);
            c.toId = CassWorldLayout.NodeId(1, 0);
            c.t = 0.5f;
            c.segLen = 40f;
        }

        static Vector3 NodeWorld(int id)
        {
            int nx = CassWorldLayout.RoadX.Length;
            int ix = Mathf.Clamp(id % nx, 0, nx - 1);
            int iz = Mathf.Clamp(id / nx, 0, CassWorldLayout.RoadZ.Length - 1);
            return new Vector3(CassWorldLayout.RoadX[ix], 0f, CassWorldLayout.RoadZ[iz]);
        }

        void Update()
        {
            if (!built || active.Count == 0) return;
            if (PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float streetSpeed = GameSettings.NPC_STREET_SPEED_KMH / 3.6f;
            float highwaySpeed = GameSettings.NPC_HIGHWAY_SPEED_KMH / 3.6f;
            for (int i = 0; i < active.Count; i++)
            {
                Car c = active[i];
                if (c.highway)
                {
                    float total = c.curved ? CassWorldLayout.HighwayTotalLength() : CassWorldLayout.LongHighwayTotalLength();
                    c.s += c.dir * highwaySpeed * dt;
                    if (c.s > total) c.s -= total;
                    else if (c.s < 0f) c.s += total;
                }
                else
                {
                    c.t += streetSpeed * dt / Mathf.Max(1f, c.segLen);
                    int guard = 0;
                    while (c.t >= 1f && guard++ < 4)
                    {
                        c.t -= 1f;
                        AdvanceNode(c);
                    }
                    if (c.t >= 1f) c.t = 0f;
                }
            }
            ApplyPose();
            Physics.SyncTransforms();
        }

        void AdvanceNode(Car c)
        {
            int nx = CassWorldLayout.RoadX.Length, nz = CassWorldLayout.RoadZ.Length;
            int curIx = c.toId % nx, curIz = c.toId / nx;
            int prevIx = c.fromId % nx, prevIz = c.fromId / nx;
            int dirIx = curIx - prevIx, dirIz = curIz - prevIz;

            // Deterministic per-car rng from progress so behaviour stays varied.
            uint h = (uint)(c.fromId * 73856093) ^ (uint)(c.toId * 19349663) ^ (uint)(c.t * 1000f);
            System.Random r = new System.Random((int)(h & 0x7fffffff));

            int bestX = curIx, bestZ = curIz, straightX = 0, straightZ = 0;
            bool hasStraight = false, picked = false;
            int count = 0;
            int[] candX = new int[4], candZ = new int[4];
            int[] cdx = new int[4], cdz = new int[4];
            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0;
                int dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                int jx = curIx + dx, jz = curIz + dz;
                if (jx < 0 || jx >= nx || jz < 0 || jz >= nz) continue;
                if (dx == -dirIx && dz == -dirIz) continue; // no U-turns unless dead end
                candX[count] = jx; candZ[count] = jz; cdx[count] = dx; cdz[count] = dz; count++;
                if (dx == dirIx && dz == dirIz) { hasStraight = true; straightX = dx; straightZ = dz; }
            }
            if (count == 0)
            {
                // Dead end (map edge): reverse.
                int tmp = c.fromId; c.fromId = c.toId; c.toId = tmp;
                return;
            }
            if (hasStraight && r.NextDouble() < 0.58)
            {
                bestX = curIx + straightX; bestZ = curIz + straightZ;
                picked = true;
            }
            else
            {
                int pick = r.Next(count);
                for (int k = 0; k < count; k++)
                {
                    if (k == pick) { bestX = candX[k]; bestZ = candZ[k]; picked = true; break; }
                }
            }
            if (!picked) { bestX = curIx + cdx[0]; bestZ = curIz + cdz[0]; }
            int next = CassWorldLayout.NodeId(bestX, bestZ);
            int oldTo = c.toId;
            c.fromId = oldTo;
            c.toId = next;
            Vector3 a = NodeWorld(c.fromId), b = NodeWorld(c.toId);
            c.segLen = Mathf.Max(1f, Vector3.Distance(a, b));
        }

        void ApplyPose()
        {
            float ground = CassSpawnLayout.GroundY + CassWorldLayout.RoadLift;
            for (int i = 0; i < active.Count; i++)
            {
                Car c = active[i];
                Vector3 pos;
                float yaw;
                if (c.highway)
                {
                    CassWorldLayout.HighwayPoint p;
                    if (c.curved)
                    {
                        List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleHighway();
                        p = CassWorldLayout.EvaluateHighway(pts, c.s);
                        pos = new Vector3(p.Pos.x, ground + p.Height, p.Pos.y);
                    }
                    else
                    {
                        List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleLongHighway();
                        p = CassWorldLayout.EvaluateLongHighway(pts, c.s);
                        pos = new Vector3(p.Pos.x, ground + p.Height, p.Pos.y);
                    }
                    Vector2 travel = p.Tangent * c.dir;
                    pos += new Vector3(p.Right.x, 0f, p.Right.y) * (HighwayLaneOffset * c.dir);
                    yaw = Mathf.Atan2(travel.x, travel.y) * Mathf.Rad2Deg;
                }
                else
                {
                    Vector3 a = NodeWorld(c.fromId), b = NodeWorld(c.toId);
                    Vector3 d = b - a;
                    float len = d.magnitude;
                    if (len < 0.001f) { d = Vector3.forward; len = 1f; }
                    Vector3 dir = d / len;
                    Vector3 right = new Vector3(dir.z, 0f, -dir.x);
                    pos = a + d * Mathf.Clamp01(c.t) + right * LaneOffset;
                    pos.y = ground;
                    yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                }
                c.tr.position = pos;
                c.tr.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        // ---- queries for smoke / diagnostics ----
        public Vector3 CarPosition(int activeIndex)
        {
            return activeIndex >= 0 && activeIndex < active.Count ? active[activeIndex].tr.position : Vector3.zero;
        }

        public float CarYaw(int activeIndex)
        {
            return activeIndex >= 0 && activeIndex < active.Count ? active[activeIndex].tr.eulerAngles.y : 0f;
        }

        public bool CarIsHighway(int activeIndex)
        {
            return activeIndex >= 0 && activeIndex < active.Count && active[activeIndex].highway;
        }

        public bool CarColliderEnabled(int activeIndex)
        {
            return activeIndex >= 0 && activeIndex < active.Count && active[activeIndex].col.enabled;
        }

        public string CarLabel(int activeIndex)
        {
            if (activeIndex < 0 || activeIndex >= active.Count) return "";
            Car c = active[activeIndex];
            return "model" + c.model + "/paint" + c.paint + (c.highway ? (c.curved ? "/curved" : "/long") : "/street");
        }
    }
}
