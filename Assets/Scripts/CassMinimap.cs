using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CassPrototype
{
    // Bottom-left VICINITY radar + M-key full CITY MAP overlay. The static town
    // layout (grid roads, curved lanes, alleys, parks, skate park, forest, city
    // towers, suburban houses, outer strips, river, highways and bridge) is
    // mirrored from CassWorldLayout - the same numbers CassEnvironmentBuilder
    // bakes from, so the map always matches the world. The radar is a circular
    // window of the baked raster centred on the local rider (north up, arrow
    // shows heading), plus nearby riders in the Photon room. M blows the whole
    // raster up into the full map overlay.
    public class CassMinimap : MonoBehaviour
    {
        public PlayerController player;
        public CassNetwork network;
        public RawImage mapImage;
        public Text headerText;
        public Text footerText;

        [Header("FULL MAP OVERLAY (M)")]
        public GameObject fullMapRoot;
        public RawImage fullMapImage;
        public Text fullMapFooter;
        public Text fullMapHint;

        [Header("MAP TEXTURE (full raster)")]
        public int texWidth = 1024;
        public int texHeight = 578;
        public int radarSize = 320;
        public float radarRadiusMeters = 70f;
        public float refreshInterval = 0.1f;
        public float remoteTimeout = 5f;

        [Header("WORLD EXTENTS")]
        public float worldMinX = CassWorldLayout.GroundXMin;
        public float worldMaxX = CassWorldLayout.GroundXMax;
        public float worldMinZ = CassWorldLayout.GroundZMin;
        public float worldMaxZ = CassWorldLayout.GroundZMax;
        public float mapPadding = 6f;

        static readonly Color32 GroundCol = new Color32(13, 19, 15, 255);
        static readonly Color32 SuburbCol = new Color32(23, 40, 28, 255);
        static readonly Color32 CityCol = new Color32(29, 32, 39, 255);
        static readonly Color32 SidewalkCol = new Color32(98, 100, 96, 255);
        static readonly Color32 RoadCol = new Color32(58, 62, 72, 255);
        static readonly Color32 RoadEdgeCol = new Color32(28, 31, 38, 255);
        static readonly Color32 DashCol = new Color32(206, 196, 152, 255);
        static readonly Color32 BuildingCol = new Color32(124, 136, 156, 255);
        static readonly Color32 BuildingTopCol = new Color32(82, 92, 110, 255);
        static readonly Color32 HouseA = new Color32(158, 88, 58, 255);
        static readonly Color32 HouseB = new Color32(112, 100, 92, 255);
        static readonly Color32 HouseC = new Color32(188, 158, 112, 255);
        static readonly Color32 WaterCol = new Color32(28, 78, 120, 255);
        static readonly Color32 WaterHiCol = new Color32(42, 100, 146, 255);
        static readonly Color32 OffroadLowCol = new Color32(50, 62, 32, 255);
        static readonly Color32 OffroadHighCol = new Color32(118, 104, 58, 255);
        static readonly Color32 BridgeCol = new Color32(176, 180, 188, 255);
        static readonly Color32 ParkCol = new Color32(38, 84, 46, 255);
        static readonly Color32 ParkPathCol = new Color32(150, 134, 102, 255);
        static readonly Color32 PondCol = new Color32(30, 86, 130, 255);
        static readonly Color32 SkateCol = new Color32(168, 164, 148, 255);
        static readonly Color32 SkateBowlCol = new Color32(118, 112, 98, 255);
        static readonly Color32 ForestCol = new Color32(18, 46, 28, 255);
        static readonly Color32 ForestTrackCol = new Color32(96, 78, 54, 255);
        static readonly Color32 ForestFloorCol = new Color32(16, 42, 25, 255);
        static readonly Color32 ForestClearingCol = new Color32(98, 86, 58, 255);
        static readonly Color32 AlleyCol = new Color32(44, 44, 48, 255);
        static readonly Color32 PoiCol = new Color32(190, 132, 70, 255);
        static readonly Color32 PoiRoofCol = new Color32(120, 74, 40, 255);
        static readonly Color32 LocalCol = new Color32(255, 122, 20, 255);
        static readonly Color32 LocalCore = new Color32(255, 248, 236, 255);
        static readonly Color32 InkCol = new Color32(5, 7, 9, 255);
        static readonly Color32 ClearCol = new Color32(0, 0, 0, 0);
        static readonly Color32 RimCol = new Color32(255, 132, 36, 255);
        static readonly Color32 RimDarkCol = new Color32(8, 10, 14, 230);

        static readonly Color32[] RemoteColours =
        {
            new Color32(80, 214, 255, 255),   // cyan
            new Color32(255, 226, 90, 255),   // yellow
            new Color32(255, 122, 184, 255),  // pink
            new Color32(118, 240, 132, 255),  // green
            new Color32(190, 145, 255, 255),  // violet
            new Color32(110, 238, 222, 255),  // mint
            new Color32(255, 130, 96, 255),   // coral
        };

        static CassMinimap activeInstance;

        Color32[] basePixels;      // full raster, texWidth x texHeight
        Color32[] radarTerrain;    // cached circular terrain window, radarSize^2
        Color32[] radarPixels;     // output buffer for the radar texture
        Color32[] fullPixels;      // output buffer for the full map texture
        Texture2D tex;             // radar texture on mapImage
        Texture2D fullTex;         // full map overlay texture
        float timer;
        float cachedPx = float.NaN, cachedPz = float.NaN, cachedFwdX = float.NaN, cachedFwdZ = float.NaN;
        float lastPlayerX, lastPlayerZ;

        public int RemoteMarkerCount { get; private set; }
        public int TotalPlayers { get; private set; }
        public Texture2D MapTexture { get { return tex; } }
        public Texture2D FullMapTexture { get { return fullTex; } }
        public bool FullMapOpen { get { return fullMapRoot != null && fullMapRoot.activeSelf; } }
        public static bool AnyFullMapOpen { get { return activeInstance != null && activeInstance.FullMapOpen; } }
        public static void CloseAnyFullMap() { if (activeInstance != null) activeInstance.SetFullMapOpen(false); }

        void Awake()
        {
            activeInstance = this;
        }

        void Start()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            EnsureTexture();
            Redraw();
        }

        void OnEnable()
        {
            activeInstance = this;
        }

        void OnDestroy()
        {
            if (activeInstance == this) activeInstance = null;
            if (tex != null)
            {
                if (mapImage != null && mapImage.texture == tex) mapImage.texture = null;
                Destroy(tex);
                tex = null;
            }
            if (fullTex != null)
            {
                if (fullMapImage != null && fullMapImage.texture == fullTex) fullMapImage.texture = null;
                Destroy(fullTex);
                fullTex = null;
            }
        }

        bool mHeldLast;

        void Update()
        {
            // M toggles the full city map overlay; blocked while typing or paused.
            // Edge-tracked from isPressed so manual step tests see the same press as play mode.
            bool mHeld = Keyboard.current != null && Keyboard.current.mKey.isPressed;
            if (mHeld && !mHeldLast && !PauseMenu.IsPaused && !CassNetworkUI.BlocksGameplay)
            {
                SetFullMapOpen(!FullMapOpen);
            }
            mHeldLast = mHeld;
            if (tex == null) return;
            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = Mathf.Max(0.02f, refreshInterval);
            Redraw();
        }

        public void SetFullMapOpen(bool open)
        {
            if (fullMapRoot != null) fullMapRoot.SetActive(open);
            if (open)
            {
                EnsureTexture();
                Redraw();
            }
        }

        void EnsureTexture()
        {
            if (tex != null) return;
            SyncExtents();
            texWidth = Mathf.Clamp(texWidth, 64, 2048);
            texHeight = Mathf.Clamp(texHeight, 64, 2048);
            radarSize = Mathf.Clamp(radarSize, 64, 512);
            BuildBase();
            radarPixels = new Color32[radarSize * radarSize];
            radarTerrain = new Color32[radarSize * radarSize];
            tex = new Texture2D(radarSize, radarSize, TextureFormat.RGBA32, false);
            tex.name = "CASS_MINIMAP_RADAR";
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (mapImage != null)
            {
                mapImage.texture = tex;
                mapImage.color = Color.white;
                mapImage.raycastTarget = false;
            }
            fullPixels = new Color32[texWidth * texHeight];
            fullTex = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false);
            fullTex.name = "CASS_MINIMAP_FULL";
            fullTex.filterMode = FilterMode.Bilinear;
            fullTex.wrapMode = TextureWrapMode.Clamp;
            fullTex.hideFlags = HideFlags.HideAndDontSave;
            fullTex.SetPixels32(basePixels);
            fullTex.Apply(false, false);
            if (fullMapImage != null)
            {
                fullMapImage.texture = fullTex;
                fullMapImage.color = Color.white;
                fullMapImage.raycastTarget = false;
            }
            if (headerText != null) headerText.text = "VICINITY";
            if (fullMapRoot != null) fullMapRoot.SetActive(false);
        }

        void SyncExtents()
        {
            worldMinX = CassWorldLayout.GroundXMin;
            worldMaxX = CassWorldLayout.GroundXMax;
            worldMinZ = CassWorldLayout.GroundZMin;
            worldMaxZ = CassWorldLayout.GroundZMax;
        }

        public Vector2 WorldToTexture(float worldX, float worldZ)
        {
            float x = mapPadding + (worldX - worldMinX) / (worldMaxX - worldMinX) * (texWidth - 1f - 2f * mapPadding);
            float y = mapPadding + (worldZ - worldMinZ) / (worldMaxZ - worldMinZ) * (texHeight - 1f - 2f * mapPadding);
            return new Vector2(x, y);
        }

        // Pixel position of a world point on the radar, relative to the last drawn player position.
        public Vector2 WorldToRadar(float worldX, float worldZ)
        {
            float c = radarSize * 0.5f;
            float scale = (c - 2f) / Mathf.Max(1f, radarRadiusMeters);
            return new Vector2(c + (worldX - lastPlayerX) * scale, c + (worldZ - lastPlayerZ) * scale);
        }

        bool InWorld(float worldX, float worldZ)
        {
            return worldX >= worldMinX && worldX <= worldMaxX && worldZ >= worldMinZ && worldZ <= worldMaxZ;
        }

        public void Redraw()
        {
            if (tex == null) EnsureTexture();
            if (tex == null || basePixels == null) return;

            Vector3 wp = player != null ? player.transform.position : Vector3.zero;
            Vector3 fwd = player != null ? player.transform.forward : Vector3.forward;
            float flen = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
            float fdx = flen > 1e-4f ? fwd.x / flen : 0f;
            float fdz = flen > 1e-4f ? fwd.z / flen : 1f;
            lastPlayerX = wp.x;
            lastPlayerZ = wp.z;

            // Rebuild the circular terrain window only when the rider moved or turned enough.
            bool moved = float.IsNaN(cachedPx) || Mathf.Abs(wp.x - cachedPx) > 0.5f || Mathf.Abs(wp.z - cachedPz) > 0.5f ||
                         Mathf.Abs(fdx - cachedFwdX) + Mathf.Abs(fdz - cachedFwdZ) > 0.04f;
            if (moved)
            {
                cachedPx = wp.x; cachedPz = wp.z; cachedFwdX = fdx; cachedFwdZ = fdz;
                BuildRadarTerrain(wp.x, wp.z);
            }
            System.Array.Copy(radarTerrain, radarPixels, radarPixels.Length);

            // Full map buffer resets to the base raster when the overlay is up.
            bool fullOpen = FullMapOpen && fullTex != null;
            if (fullOpen) System.Array.Copy(basePixels, fullPixels, basePixels.Length);

            RemoteMarkerCount = 0;
            float now = Time.unscaledTime;
            float c = radarSize * 0.5f;
            float scale = (c - 2f) / Mathf.Max(1f, radarRadiusMeters);
            float fullW = texWidth - 1f - 2f * mapPadding, fullH = texHeight - 1f - 2f * mapPadding;
            if (network != null)
            {
                List<CassNetwork.RemotePlayerInfo> remotes = network.RemotePlayers;
                for (int i = 0; i < remotes.Count; i++)
                {
                    CassNetwork.RemotePlayerInfo rp = remotes[i];
                    if (now - rp.LastSeen > remoteTimeout) continue;
                    if (!InWorld(rp.Position.x, rp.Position.z)) continue;
                    Color32 col = RemoteColours[Mathf.Abs(rp.ActorNumber) % RemoteColours.Length];

                    // Radar: nearby riders only (clamped to the rim when just outside).
                    float ox = (rp.Position.x - wp.x) * scale;
                    float oz = (rp.Position.z - wp.z) * scale;
                    float dist = Mathf.Sqrt(ox * ox + oz * oz);
                    float maxR = c - 3.5f;
                    bool nearby = dist <= maxR;
                    if (!nearby && dist > 1e-4f)
                    {
                        if (dist > maxR * 1.35f) { /* far rider: full map only */ }
                        else
                        {
                            ox = ox / dist * maxR; oz = oz / dist * maxR;
                            DrawRadarDisc(c + ox, c + oz, 3.2f, InkCol);
                            DrawRadarDisc(c + ox, c + oz, 2.0f, col);
                            RemoteMarkerCount++;
                        }
                    }
                    else
                    {
                        DrawRadarDisc(c + ox, c + oz, 4.2f, InkCol);
                        DrawRadarDisc(c + ox, c + oz, 3.0f, col);
                        RemoteMarkerCount++;
                    }

                    if (fullOpen)
                    {
                        Vector2 fp = WorldToTexture(rp.Position.x, rp.Position.z);
                        DrawDiscOn(fullPixels, texWidth, texHeight, fp.x, fp.y, 4.0f, InkCol);
                        DrawDiscOn(fullPixels, texWidth, texHeight, fp.x, fp.y, 2.8f, col);
                    }
                }
            }

            bool localDrawn = false;
            if (player != null && InWorld(wp.x, wp.z))
            {
                DrawArrowOn(radarPixels, radarSize, radarSize, c, c, fdx, fdz, 11.5f, 8.6f, InkCol);
                DrawArrowOn(radarPixels, radarSize, radarSize, c, c, fdx, fdz, 8.6f, 6.2f, LocalCol);
                DrawDiscOn(radarPixels, radarSize, radarSize, c, c, 1.6f, LocalCore);
                if (fullOpen)
                {
                    Vector2 fp = WorldToTexture(wp.x, wp.z);
                    DrawArrowOn(fullPixels, texWidth, texHeight, fp.x, fp.y, fdx, fdz, 12.0f, 8.8f, InkCol);
                    DrawArrowOn(fullPixels, texWidth, texHeight, fp.x, fp.y, fdx, fdz, 9.0f, 6.4f, LocalCol);
                    DrawDiscOn(fullPixels, texWidth, texHeight, fp.x, fp.y, 1.7f, LocalCore);
                }
                localDrawn = true;
            }
            // Wall clock marker north tick on the rim (helps orientation on the radar).
            DrawRadarTick(Mathf.RoundToInt(c), Mathf.RoundToInt(c - (c - 6.5f)));

            TotalPlayers = RemoteMarkerCount + (localDrawn ? 1 : 0);

            bool inRoom = network != null && network.InRoom;
            string footer = (inRoom || RemoteMarkerCount > 0) ? "PLAYERS: " + TotalPlayers : "SOLO";
            if (footerText != null) footerText.text = footer;
            if (fullMapFooter != null) fullMapFooter.text = footer + "   -   " + (inRoom || RemoteMarkerCount > 0 ? "NEARBY + REMOTE RIDERS" : "LOCAL RIDER");

            tex.SetPixels32(radarPixels);
            tex.Apply(false, false);
            if (fullOpen)
            {
                fullTex.SetPixels32(fullPixels);
                fullTex.Apply(false, false);
            }
        }

        void BuildRadarTerrain(float px, float pz)
        {
            int S = radarSize;
            float c = S * 0.5f;
            float R = Mathf.Max(4f, radarRadiusMeters);
            float scale = (c - 2f) / R;
            int w = texWidth, h = texHeight;
            Color32[] dst = radarTerrain;
            float edgeInner = R - 1.6f;
            for (int y = 0; y < S; y++)
            {
                int row = y * S;
                float rz = (y + 0.5f - c) / scale;
                for (int x = 0; x < S; x++)
                {
                    float rx = (x + 0.5f - c) / scale;
                    float r = Mathf.Sqrt(rx * rx + rz * rz);
                    if (r > R)
                    {
                        dst[row + x] = ClearCol;
                        continue;
                    }
                    if (r > edgeInner)
                    {
                        // Orange rim ring with a dark outer lip.
                        dst[row + x] = r > R - 0.45f ? RimDarkCol : RimCol;
                        continue;
                    }
                    float wx = px + rx, wz = pz + rz;
                    if (wx < worldMinX || wx > worldMaxX || wz < worldMinZ || wz > worldMaxZ)
                    {
                        dst[row + x] = GroundCol;
                        continue;
                    }
                    float tx = mapPadding + (wx - worldMinX) / (worldMaxX - worldMinX) * (w - 1f - 2f * mapPadding);
                    float tz = mapPadding + (wz - worldMinZ) / (worldMaxZ - worldMinZ) * (h - 1f - 2f * mapPadding);
                    int ix = Mathf.Clamp(Mathf.RoundToInt(tx), 0, w - 1);
                    int iy = Mathf.Clamp(Mathf.RoundToInt(tz), 0, h - 1);
                    Color32 col = basePixels[iy * w + ix];
                    // Slight edge vignette keeps the rider focus in the middle.
                    float norm = r / R;
                    if (norm > 0.72f)
                    {
                        float k = 1f - (norm - 0.72f) / (1f - 0.72f) * 0.38f;
                        col.r = (byte)(col.r * k); col.g = (byte)(col.g * k); col.b = (byte)(col.b * k);
                        col.a = 255;
                    }
                    dst[row + x] = col;
                }
            }
        }

        void DrawRadarTick(int x, int y)
        {
            int S = radarSize;
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (dx * dx + dy * dy > 4) continue;
                int ix = x + dx, iy = y + dy;
                if (ix < 0 || iy < 0 || ix >= S || iy >= S) continue;
                radarPixels[iy * S + ix] = LocalCore;
            }
        }

        void DrawRadarDisc(float cx, float cy, float r, Color32 col)
        {
            DrawDiscOn(radarPixels, radarSize, radarSize, cx, cy, r, col);
        }

        // ---------------- static town raster ----------------

        void BuildBase()
        {
            float[] RoadX = CassWorldLayout.RoadX;
            float[] RoadZ = CassWorldLayout.RoadZ;
            const float RoadHalf = CassWorldLayout.RoadHalf;
            const float Sidewalk = CassWorldLayout.SidewalkW;
            const float Yard = CassWorldLayout.Yard;
            float gridXMin = RoadX[0] - RoadHalf, gridXMax = RoadX[RoadX.Length - 1] + RoadHalf;
            float gridZMin = RoadZ[0] - RoadHalf, gridZMax = RoadZ[RoadZ.Length - 1] + RoadHalf;

            int w = texWidth, h = texHeight;
            basePixels = new Color32[w * h];
            Color32[] b = basePixels;
            FillPx(b, 0, 0, w - 1, h - 1, GroundCol);

            // Outer house strips: west column beside the first x street, south row below the first z street.
            int hi = 0;
            float westX = (RoadX[0] - RoadHalf) - Sidewalk - Yard - 3.7f;
            float zFrom = RoadZ[0] - 32f, zTo = RoadZ[RoadZ.Length - 1] + 10f;
            for (float z = zFrom; z < zTo; z += 8.9f)
                DrawHouse(b, westX, z, 7.2f, 7.2f, HouseColour(hi++));
            float southZ = (RoadZ[0] - RoadHalf) - Sidewalk - Yard - 3.7f;
            float xTo = CassWorldLayout.OuterRowXMax - 8f;
            for (float x = RoadX[0] - 32f; x <= xTo; x += 9.1f)
            {
                if (x + 3.8f > CassWorldLayout.RiverXMin - 4f && x - 3.8f < CassWorldLayout.RiverXMax + 4f) continue;
                DrawHouse(b, x, southZ, 7.0f, 7.4f, HouseColour(hi++));
            }

            // Blocks between the grid roads.
            for (int i = 0; i < RoadX.Length - 1; i++)
            for (int j = 0; j < RoadZ.Length - 1; j++)
            {
                float bx0 = RoadX[i] + RoadHalf, bx1 = RoadX[i + 1] - RoadHalf;
                float bz0 = RoadZ[j] + RoadHalf, bz1 = RoadZ[j + 1] - RoadHalf;
                if (CassSpawnLayout.IsSpawnBlock(bx0, bx1, bz0, bz1)) { DrawSpawnBlock(b, bx0, bx1, bz0, bz1); continue; }
                if (CassWorldLayout.IsDealershipBlock(bx0, bx1, bz0, bz1)) { DrawDealershipBlock(b, bx0, bx1, bz0, bz1); continue; }
                if (CassWorldLayout.IsParkBlock(bx0, bx1, bz0, bz1)) { DrawPark(b, bx0, bx1, bz0, bz1); continue; }
                if (CassWorldLayout.IsSkateBlock(bx0, bx1, bz0, bz1)) { DrawSkatePark(b, bx0, bx1, bz0, bz1); continue; }
                if (CassWorldLayout.IsAvenueBlock(bx0, bx1, bz0, bz1)) { DrawAvenueBlock(b, bx0, bx1, bz0, bz1); continue; }
                int poi = CassWorldLayout.PoiKindForBlock(bx0, bx1, bz0, bz1);
                if (poi > 0) { DrawPoiBlock(b, bx0, bx1, bz0, bz1, poi); continue; }
                bool city = CassWorldLayout.IsCityBlock(bx0, bx1, bz0, bz1);
                bool alley = CassWorldLayout.HasAlley(bx0, bx1, bz0, bz1);
                DrawBlock(b, bx0, bx1, bz0, bz1, city, alley, ref hi);
            }

            // River channel (the highway bridge spans it further down the raster pass).
            FillWorld(b, CassWorldLayout.RiverXMin, CassWorldLayout.RiverXMax, CassWorldLayout.RiverZMin, CassWorldLayout.RiverZMax, WaterCol);
            float riverMid = (CassWorldLayout.RiverXMin + CassWorldLayout.RiverXMax) * 0.5f;
            FillWorld(b, riverMid - 1.1f, riverMid + 1.1f, CassWorldLayout.RiverZMin, CassWorldLayout.RiverZMax, WaterHiCol);

            // Road grid.
            for (int j = 0; j < RoadZ.Length; j++)
                FillWorld(b, gridXMin, gridXMax, RoadZ[j] - RoadHalf, RoadZ[j] + RoadHalf, RoadCol);
            for (int i = 0; i < RoadX.Length; i++)
                FillWorld(b, RoadX[i] - RoadHalf, RoadX[i] + RoadHalf, gridZMin, gridZMax, RoadCol);

            // Bumpy off-road hills: elevation-shaded cells across the dirt bowl.
            const float offCell = 4f;
            float ox0 = CassWorldLayout.OffroadXMin, ox1 = CassWorldLayout.OffroadXMax;
            float oz0 = CassWorldLayout.OffroadZMin, oz1 = CassWorldLayout.OffroadZMax;
            for (float z = oz0; z < oz1 - 0.01f; z += offCell)
            for (float x = ox0; x < ox1 - 0.01f; x += offCell)
            {
                float cx = x + offCell * 0.5f, cz = z + offCell * 0.5f;
                float hNorm = Mathf.Clamp01(CassWorldLayout.OffroadHeightAt(cx, cz) / 4.8f);
                Color32 col = Color32.Lerp(OffroadLowCol, OffroadHighCol, hNorm);
                FillWorld(b, x, Mathf.Min(x + offCell, ox1), z, Mathf.Min(z + offCell, oz1), col);
            }

            // Curved highway: casing, asphalt ribbon, edge lines, then centre dashes.
            List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleHighway();
            int n = pts.Count;
            float total = pts[n - 1].S;

            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i], p1 = pts[i + 1];
                float hw0 = CassWorldLayout.HighwayHalfWidthAt(p0.S, total);
                float hw1 = CassWorldLayout.HighwayHalfWidthAt(p1.S, total);
                float midS = (p0.S + p1.S) * 0.5f;
                bool bridgeSpan = midS >= CassWorldLayout.BridgeStartS && midS <= CassWorldLayout.BridgeEndS;
                Color32 edge = bridgeSpan ? BridgeCol : RoadEdgeCol;
                float pad = bridgeSpan ? 2.1f : 1.25f;
                FillRibbonSeg(b, p0, p1, hw0 + pad, hw1 + pad, edge);
            }
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i], p1 = pts[i + 1];
                float hw0 = CassWorldLayout.HighwayHalfWidthAt(p0.S, total);
                float hw1 = CassWorldLayout.HighwayHalfWidthAt(p1.S, total);
                FillRibbonSeg(b, p0, p1, hw0, hw1, RoadCol);
            }
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i], p1 = pts[i + 1];
                if ((p0.S + p1.S) * 0.5f >= CassWorldLayout.BridgeStartS && (p0.S + p1.S) * 0.5f <= CassWorldLayout.BridgeEndS) continue;
                float hw0 = CassWorldLayout.HighwayHalfWidthAt(p0.S, total) - 0.75f;
                float hw1 = CassWorldLayout.HighwayHalfWidthAt(p1.S, total) - 0.75f;
                FillRibbonLine(b, p0, p1, hw0, hw1, 0.28f, DashCol);
                FillRibbonLine(b, p0, p1, -hw0, -hw1, 0.28f, DashCol);
            }
            for (float s = 1.2f; s + 2.2f <= total - 1.2f; s += 5.2f)
            {
                CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateHighway(pts, s);
                CassWorldLayout.HighwayPoint b2 = CassWorldLayout.EvaluateHighway(pts, s + 2.2f);
                FillRibbonLine(b, a, b2, 0f, 0f, 0.5f, DashCol);
            }

            // Long straight highway: outbound/return legs + hairpin, river viaduct in bridge colour.
            List<CassWorldLayout.HighwayPoint> lpts = CassWorldLayout.SampleLongHighway();
            int ln = lpts.Count;
            float ltotal = lpts[ln - 1].S;
            for (int i = 0; i < ln - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = lpts[i], p1 = lpts[i + 1];
                float hw0 = CassWorldLayout.LongHighwayHalfWidthAt(p0.S, ltotal);
                float hw1 = CassWorldLayout.LongHighwayHalfWidthAt(p1.S, ltotal);
                float midX = (p0.Pos.x + p1.Pos.x) * 0.5f;
                bool bridgeSpan = midX >= CassWorldLayout.LongHighwayBridgeXMin && midX <= CassWorldLayout.LongHighwayBridgeXMax;
                Color32 edge = bridgeSpan ? BridgeCol : RoadEdgeCol;
                float pad = bridgeSpan ? 3.5f : 1.25f;
                FillRibbonSeg(b, p0, p1, hw0 + pad, hw1 + pad, edge);
            }
            for (int i = 0; i < ln - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = lpts[i], p1 = lpts[i + 1];
                float hw0 = CassWorldLayout.LongHighwayHalfWidthAt(p0.S, ltotal);
                float hw1 = CassWorldLayout.LongHighwayHalfWidthAt(p1.S, ltotal);
                FillRibbonSeg(b, p0, p1, hw0, hw1, RoadCol);
            }
            for (int i = 0; i < ln - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = lpts[i], p1 = lpts[i + 1];
                float midX = (p0.Pos.x + p1.Pos.x) * 0.5f;
                if (midX >= CassWorldLayout.LongHighwayBridgeXMin && midX <= CassWorldLayout.LongHighwayBridgeXMax) continue;
                float hw0 = CassWorldLayout.LongHighwayHalfWidthAt(p0.S, ltotal) - 0.75f;
                float hw1 = CassWorldLayout.LongHighwayHalfWidthAt(p1.S, ltotal) - 0.75f;
                FillRibbonLine(b, p0, p1, hw0, hw1, 0.28f, DashCol);
                FillRibbonLine(b, p0, p1, -hw0, -hw1, 0.28f, DashCol);
            }
            for (float s = 1.2f; s + 2.2f <= ltotal - 1.2f; s += 5.2f)
            {
                CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateLongHighway(lpts, s);
                CassWorldLayout.HighwayPoint b2 = CassWorldLayout.EvaluateLongHighway(lpts, s + 2.2f);
                FillRibbonLine(b, a, b2, 0f, 0f, 0.5f, DashCol);
            }

            // Forest floor tint + clearing before the curved ribbons paint over it.
            FillWorld(b, CassWorldLayout.ForestXMin, CassWorldLayout.ForestXMax,
                CassWorldLayout.ForestZMin, CassWorldLayout.ForestZMax, ForestFloorCol);
            DrawWorldDisc(b, CassWorldLayout.ForestClearingCentre.x, CassWorldLayout.ForestClearingCentre.y, 15f, ForestClearingCol);

            // Extra curved ribbons (parkway, forest road, curved avenue).
            for (int c = 0; c < CassWorldLayout.ExtraCurveCount; c++)
            {
                List<CassWorldLayout.HighwayPoint> cp = CassWorldLayout.SampleExtraCurve(c);
                float halfW = CassWorldLayout.ExtraCurveHalfWidth(c);
                for (int i = 0; i < cp.Count - 1; i++)
                    FillRibbonSeg(b, cp[i], cp[i + 1], halfW + 1.0f, halfW + 1.0f, RoadEdgeCol);
                for (int i = 0; i < cp.Count - 1; i++)
                    FillRibbonSeg(b, cp[i], cp[i + 1], halfW, halfW, RoadCol);
                if (CassWorldLayout.ExtraCurveDashed(c))
                {
                    for (float s = 1.2f; s + 2.2f <= cp[cp.Count - 1].S - 1.2f; s += 5.2f)
                    {
                        CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateAlong(cp, s);
                        CassWorldLayout.HighwayPoint b2 = CassWorldLayout.EvaluateAlong(cp, s + 2.2f);
                        FillRibbonLine(b, a, b2, 0f, 0f, 0.42f, DashCol);
                    }
                }
            }

            // Alleys and the forest clearing floor tint.
            DrawForestFloor(b);

            // Grid centre dashes, skipping junctions.
            for (int j = 0; j < RoadZ.Length; j++)
            {
                float zc = RoadZ[j];
                for (float x = gridXMin + 1.2f; x + 2.2f <= gridXMax - 0.6f; x += 5.2f)
                {
                    if (NearAny(x + 1.1f, RoadX, 6.9f)) continue;
                    FillWorld(b, x, x + 2.2f, zc - 0.35f, zc + 0.35f, DashCol);
                }
            }
            for (int i = 0; i < RoadX.Length; i++)
            {
                float xc = RoadX[i];
                for (float z = gridZMin + 1.2f; z + 2.2f <= gridZMax - 0.6f; z += 5.2f)
                {
                    if (NearAny(z + 1.1f, RoadZ, 6.9f)) continue;
                    FillWorld(b, xc - 0.35f, xc + 0.35f, z, z + 2.2f, DashCol);
                }
            }
        }

        void DrawBlock(Color32[] b, float x0, float x1, float z0, float z1, bool city, bool alley, ref int houseIndex)
        {
            const float Sidewalk = CassWorldLayout.SidewalkW;
            const float Yard = CassWorldLayout.Yard;
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            float ix0 = x0 + Sidewalk, ix1 = x1 - Sidewalk, iz0 = z0 + Sidewalk, iz1 = z1 - Sidewalk;
            FillWorld(b, ix0, ix1, iz0, iz1, city ? CityCol : SuburbCol);

            if (city)
            {
                float cw = (ix1 - ix0) * 0.5f, cd = (iz1 - iz0) * 0.5f;
                float gapHalf = alley ? 2.1f : 0f;
                for (int col = 0; col < 2; col++)
                for (int row = 0; row < 2; row++)
                {
                    float cx = ix0 + cw * (col + 0.5f);
                    float cz = iz0 + cd * (row + 0.5f);
                    float hw = cw * 0.36f, hd = cd * 0.36f;
                    FillWorld(b, cx - hw, cx + hw, cz - hd, cz + hd, BuildingCol);
                    FillWorld(b, cx - hw * 0.30f, cx + hw * 0.30f, cz - hd * 0.30f, cz + hd * 0.30f, BuildingTopCol);
                }
                if (alley)
                {
                    float mx = (ix0 + ix1) * 0.5f, mz = (iz0 + iz1) * 0.5f;
                    FillWorld(b, ix0, ix1, mz - gapHalf, mz + gapHalf, AlleyCol);
                    FillWorld(b, mx - gapHalf, mx + gapHalf, iz0, iz1, AlleyCol);
                }
                return;
            }

            // North row (+Z edge), three houses facing the street.
            float northRowZ = (z1 - Sidewalk - Yard) - 3.7f;
            for (int k = 0; k < 3; k++)
            {
                float cx = ix0 + (ix1 - ix0) * (k * 2f + 1f) / 6f;
                DrawHouse(b, cx, northRowZ, 7.0f, 7.4f, HouseColour(houseIndex++));
            }

            // Deep blocks also carry a south row and one house on each side (unless an alley replaces the side rows).
            if (z1 - z0 >= 28f)
            {
                float southRowZ = (z0 + Sidewalk + Yard) + 3.7f;
                for (int k = 0; k < 3; k++)
                {
                    float cx = ix0 + (ix1 - ix0) * (k * 2f + 1f) / 6f;
                    DrawHouse(b, cx, southRowZ, 7.0f, 7.4f, HouseColour(houseIndex++));
                }
                if (!alley)
                {
                    float cz = (iz0 + iz1) * 0.5f;
                    DrawHouse(b, (x0 + Sidewalk + Yard) + 3.7f, cz, 7.2f, 7.0f, HouseColour(houseIndex++));
                    DrawHouse(b, (x1 - Sidewalk - Yard) - 3.7f, cz, 7.2f, 7.0f, HouseColour(houseIndex++));
                }
            }
            if (alley)
            {
                float mz = (iz0 + iz1) * 0.5f;
                FillWorld(b, ix0, ix1, mz - 1.6f, mz + 1.6f, AlleyCol);
            }
        }

        // ---- district miniature drawings (mirror CassEnvironmentExtras) ----

        void DrawPark(Color32[] b, float x0, float x1, float z0, float z1)
        {
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            const float sw = CassWorldLayout.SidewalkW;
            float ix0 = x0 + sw, ix1 = x1 - sw, iz0 = z0 + sw, iz1 = z1 - sw;
            FillWorld(b, ix0, ix1, iz0, iz1, ParkCol);
            // Perimeter path + cross paths.
            FillWorld(b, x0 + 4.5f, x1 - 4.5f, z0 + 4.5f, z0 + 7.2f, ParkPathCol);
            FillWorld(b, x0 + 4.5f, x1 - 4.5f, z1 - 7.2f, z1 - 4.5f, ParkPathCol);
            FillWorld(b, x0 + 4.5f, x0 + 7.2f, z0 + 7.2f, z1 - 7.2f, ParkPathCol);
            FillWorld(b, x1 - 7.2f, x1 - 4.5f, z0 + 7.2f, z1 - 7.2f, ParkPathCol);
            float mx = (x0 + x1) * 0.5f, mz = (z0 + z1) * 0.5f;
            FillWorld(b, x0 + 4.5f, x1 - 4.5f, mz - 1.35f, mz + 1.35f, ParkPathCol);
            FillWorld(b, mx - 1.35f, mx + 1.35f, z0 + 4.5f, z1 - 4.5f, ParkPathCol);
            // Pond in the south-east quadrant + fountain disc in the centre.
            Vector2 pond = CassWorldLayout.ParkPondCentre;
            DrawWorldDisc(b, pond.x, pond.y, 5.2f, PondCol);
            DrawWorldDisc(b, mx, mz, 3.2f, ParkPathCol);
            DrawWorldDisc(b, mx, mz, 2.1f, PondCol);
        }

        void DrawSkatePark(Color32[] b, float x0, float x1, float z0, float z1)
        {
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            const float sw = CassWorldLayout.SidewalkW;
            float ix0 = x0 + sw, ix1 = x1 - sw, iz0 = z0 + sw, iz1 = z1 - sw;
            FillWorld(b, ix0, ix1, iz0, iz1, SkateCol);
            // Street-course ledges drawn before the bowl discs so the bowl stays clean.
            float mx = (x0 + x1) * 0.5f, mz = (z0 + z1) * 0.5f;
            FillWorld(b, ix0 + 3f, ix1 - 3f, mz + 9.0f, mz + 10.4f, SkateBowlCol);
            FillWorld(b, mx - 0.8f, mx + 0.8f, iz0 + 2f, mz + 6f, SkateBowlCol);
            FillWorld(b, ix0 + 3f, ix0 + 8.5f, iz0 + 2.5f, iz0 + 4f, SkateBowlCol);
            // Bowl rings: concrete coping, transition, flat bottom.
            Vector2 bowl = CassWorldLayout.SkateBowlCentre;
            DrawWorldDisc(b, bowl.x, bowl.y, 7.5f, SkateBowlCol);
            DrawWorldDisc(b, bowl.x, bowl.y, 5.0f, SkateCol);
            DrawWorldDisc(b, bowl.x, bowl.y, 1.8f, SkateBowlCol);
        }

        void DrawAvenueBlock(Color32[] b, float x0, float x1, float z0, float z1)
        {
            const float sw = CassWorldLayout.SidewalkW;
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            FillWorld(b, x0 + sw, x1 - sw, z0 + sw, z1 - sw, ParkCol);
            List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleExtraCurve(CassWorldLayout.CurveAvenue);
            float hw = CassWorldLayout.ExtraCurveHalfWidth(CassWorldLayout.CurveAvenue);
            for (int i = 0; i < pts.Count - 1; i++)
                FillRibbonSeg(b, pts[i], pts[i + 1], hw + 0.9f, hw + 0.9f, RoadEdgeCol);
            for (int i = 0; i < pts.Count - 1; i++)
                FillRibbonSeg(b, pts[i], pts[i + 1], hw, hw, RoadCol);
            for (float s = 1.2f; s + 2.2f <= pts[pts.Count - 1].S - 1.2f; s += 5.2f)
                FillRibbonLine(b, CassWorldLayout.EvaluateAlong(pts, s), CassWorldLayout.EvaluateAlong(pts, s + 2.2f), 0f, 0f, 0.42f, DashCol);
        }

        void DrawPoiBlock(Color32[] b, float x0, float x1, float z0, float z1, int poi)
        {
            const float sw = CassWorldLayout.SidewalkW;
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            float ix0 = x0 + sw, ix1 = x1 - sw, iz0 = z0 + sw, iz1 = z1 - sw;
            FillWorld(b, ix0, ix1, iz0, iz1, SkateCol);
            float cx = (ix0 + ix1) * 0.5f, cz = (iz0 + iz1) * 0.5f;
            switch (poi)
            {
                case CassWorldLayout.PoiDiner:
                    FillWorld(b, cx - 9f, cx + 9f, cz - 5f, cz + 5f, PoiCol);
                    FillWorld(b, cx - 9.6f, cx + 9.6f, cz + 5f, cz + 6.6f, PoiRoofCol);
                    break;
                case CassWorldLayout.PoiGas:
                    FillWorld(b, cx - 10f, cx + 4f, cz - 4.5f, cz + 4.5f, PoiRoofCol);
                    FillWorld(b, cx + 5f, cx + 11f, cz - 5f, cz + 5f, PoiCol);
                    break;
                case CassWorldLayout.PoiMotel:
                    FillWorld(b, ix0 + 2f, ix1 - 2f, iz0 + 2f, iz0 + 8f, PoiCol);
                    FillWorld(b, ix0 + 2f, ix0 + 8f, iz0 + 8f, iz1 - 2f, PoiCol);
                    break;
                default: // water tower / utility lot
                    DrawWorldDisc(b, cx, cz, 6.0f, PoiRoofCol);
                    DrawWorldDisc(b, cx, cz, 3.4f, PoiCol);
                    break;
            }
        }

        void DrawSpawnBlock(Color32[] b, float x0, float x1, float z0, float z1)
        {
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            FillWorld(b, x0 + 2f, x1 - 2f, z0 + 2f, z1 - 2f, SuburbCol);
            // Garage + house footprint claim the preserved spawn lot.
            FillWorld(b, CassSpawnLayout.GarageMinX, CassSpawnLayout.GarageMaxX,
                CassSpawnLayout.GarageMinZ, CassSpawnLayout.GarageMaxZ, BuildingCol);
            FillWorld(b, CassSpawnLayout.HouseMinX, CassSpawnLayout.HouseMaxX,
                CassSpawnLayout.HouseMinZ, CassSpawnLayout.HouseMaxZ, HouseA);
        }

        void DrawDealershipBlock(Color32[] b, float x0, float x1, float z0, float z1)
        {
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            FillWorld(b, x0 + 2f, x1 - 2f, z0 + 2f, z1 - 2f, SkateCol);
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            // Boarded showroom and the two unsold cars in the lot.
            FillWorld(b, cx - 11f, cx + 11f, cz - 7f, cz + 7f, PoiCol);
            FillWorld(b, cx - 11f, cx + 11f, cz + 1f, cz + 7f, PoiRoofCol);
            FillWorld(b, cx - 8f, cx - 4f, cz - 6f, cz - 3f, HouseC);
            FillWorld(b, cx + 2f, cx + 8f, cz - 6f, cz - 3f, BuildingTopCol);
        }

        void DrawForestFloor(Color32[] b)
        {
            float fx0 = CassWorldLayout.ForestXMin, fx1 = CassWorldLayout.ForestXMax;
            float fz0 = CassWorldLayout.ForestZMin, fz1 = CassWorldLayout.ForestZMax;
            // Tree-canopy stipple so the forest reads as woodland on the map.
            System.Random rng = new System.Random(CassWorldLayout.ForestSeed);
            int trees = CassWorldLayout.ForestTreeCount;
            for (int i = 0; i < trees; i++)
            {
                float x = fx0 + (float)rng.NextDouble() * (fx1 - fx0);
                float z = fz0 + (float)rng.NextDouble() * (fz1 - fz0);
                if (CassWorldLayout.NearForestTrack(x, z, 6.5f)) continue;
                if (Vector2.Distance(new Vector2(x, z), CassWorldLayout.ForestClearingCentre) < 16f) continue;
                DrawWorldDisc(b, x, z, 2.1f, ForestCol);
            }
        }

        static Color32 HouseColour(int i)
        {
            switch (((i % 3) + 3) % 3)
            {
                case 0: return HouseA;
                case 1: return HouseB;
                default: return HouseC;
            }
        }

        void DrawHouse(Color32[] b, float cx, float cz, float sx, float sz, Color32 col)
        {
            FillWorld(b, cx - sx * 0.5f, cx + sx * 0.5f, cz - sz * 0.5f, cz + sz * 0.5f, col);
        }

        static bool NearAny(float v, float[] centres, float clear)
        {
            for (int i = 0; i < centres.Length; i++)
                if (Mathf.Abs(v - centres[i]) < clear) return true;
            return false;
        }

        // ---------------- pixel drawing ----------------

        void FillRibbonSeg(Color32[] b, CassWorldLayout.HighwayPoint p0, CassWorldLayout.HighwayPoint p1,
            float lat0, float lat1, Color32 col)
        {
            Vector2 r0 = p0.Pos + p0.Right * lat0;
            Vector2 l0 = p0.Pos - p0.Right * lat0;
            Vector2 r1 = p1.Pos + p1.Right * lat1;
            Vector2 l1 = p1.Pos - p1.Right * lat1;
            FillWorldQuad(b,
                WorldToTexture(r0.x, r0.y), WorldToTexture(l0.x, l0.y),
                WorldToTexture(l1.x, l1.y), WorldToTexture(r1.x, r1.y), col);
        }

        void FillRibbonLine(Color32[] b, CassWorldLayout.HighwayPoint p0, CassWorldLayout.HighwayPoint p1,
            float lat0, float lat1, float halfW, Color32 col)
        {
            Vector2 r0 = p0.Pos + p0.Right * (lat0 + halfW);
            Vector2 l0 = p0.Pos + p0.Right * (lat0 - halfW);
            Vector2 r1 = p1.Pos + p1.Right * (lat1 + halfW);
            Vector2 l1 = p1.Pos + p1.Right * (lat1 - halfW);
            FillWorldQuad(b,
                WorldToTexture(r0.x, r0.y), WorldToTexture(l0.x, l0.y),
                WorldToTexture(l1.x, l1.y), WorldToTexture(r1.x, r1.y), col);
        }

        void FillWorld(Color32[] b, float x0, float x1, float z0, float z1, Color32 col)
        {
            Vector2 a = WorldToTexture(x0, z0);
            Vector2 c = WorldToTexture(x1, z1);
            int px0 = Mathf.FloorToInt(a.x);
            int px1 = Mathf.CeilToInt(c.x) - 1;
            int py0 = Mathf.FloorToInt(a.y);
            int py1 = Mathf.CeilToInt(c.y) - 1;
            if (px1 < px0) px1 = px0;
            if (py1 < py0) py1 = py0;
            FillPx(b, px0, py0, px1, py1, col);
        }

        void FillWorldQuad(Color32[] b, Vector2 a, Vector2 b2, Vector2 c, Vector2 d, Color32 col)
        {
            FillTexTri(b, a, b2, c, col);
            FillTexTri(b, a, c, d, col);
        }

        void FillTexTri(Color32[] b, Vector2 pa, Vector2 pb, Vector2 pc, Color32 col)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
            int x1 = Mathf.Min(texWidth - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
            int y1 = Mathf.Min(texHeight - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
            for (int y = y0; y <= y1; y++)
            {
                int row = y * texWidth;
                float py = y + 0.5f;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    if (PointInTri(px, py, pa.x, pa.y, pb.x, pb.y, pc.x, pc.y)) b[row + x] = col;
                }
            }
        }

        void FillPx(Color32[] b, int x0, int y0, int x1, int y1, Color32 col)
        {
            int w = texWidth, h = texHeight;
            x0 = Mathf.Max(0, x0); y0 = Mathf.Max(0, y0);
            x1 = Mathf.Min(w - 1, x1); y1 = Mathf.Min(h - 1, y1);
            for (int y = y0; y <= y1; y++)
            {
                int row = y * w;
                for (int x = x0; x <= x1; x++) b[row + x] = col;
            }
        }

        void DrawWorldDisc(Color32[] b, float worldX, float worldZ, float radiusMeters, Color32 col)
        {
            Vector2 c = WorldToTexture(worldX, worldZ);
            float pxPerMeter = (texWidth - 1f - 2f * mapPadding) / (worldMaxX - worldMinX);
            float r = Mathf.Max(0.75f, radiusMeters * pxPerMeter);
            DrawDiscOn(b, texWidth, texHeight, c.x, c.y, r, col);
        }

        static void DrawDiscOn(Color32[] buf, int w, int h, float cx, float cy, float r, Color32 col)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r - 1f));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(cx + r + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r - 1f));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(cy + r + 1f));
            float r2 = r * r;
            for (int y = y0; y <= y1; y++)
            {
                float oy = y + 0.5f - cy;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float ox = x + 0.5f - cx;
                    if (ox * ox + oy * oy <= r2) buf[row + x] = col;
                }
            }
        }

        static void DrawArrowOn(Color32[] buf, int w, int h, float cx, float cy, float dx, float dy,
            float tipLen, float halfW, Color32 col)
        {
            float tx = cx + dx * tipLen, ty = cy + dy * tipLen;
            float back = tipLen * 0.52f;
            float bx = cx - dx * back, by = cy - dy * back;
            float rx = dy, ry = -dx;
            float lx = bx + rx * halfW, ly = by + ry * halfW;
            float qx = bx - rx * halfW, qy = by - ry * halfW;

            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(tx, Mathf.Min(lx, qx))) - 1);
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(tx, Mathf.Max(lx, qx))) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ty, Mathf.Min(ly, qy))) - 1);
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(ty, Mathf.Max(ly, qy))) + 1);
            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    if (PointInTri(px, py, tx, ty, lx, ly, qx, qy)) buf[row + x] = col;
                }
            }
        }

        static float Edge(float ax, float ay, float bx, float by, float px, float py)
        {
            return (px - ax) * (by - ay) - (py - ay) * (bx - ax);
        }

        static bool PointInTri(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = Edge(ax, ay, bx, by, px, py);
            float d2 = Edge(bx, by, cx, cy, px, py);
            float d3 = Edge(cx, cy, ax, ay, px, py);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }
    }
}
