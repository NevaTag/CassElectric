using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Bottom-left CITY MAP widget. The static town layout (grid roads, pavements, city
    // towers, suburban houses, outer strips, river, curved highway and bridge) is
    // mirrored from CassWorldLayout - the same numbers CassEnvironmentBuilder bakes from,
    // so the minimap always matches the world. Every refresh copies the baked raster and
    // stamps the local rider (orange arrow) plus every other rider in the Photon room
    // (CassNetwork.RemotePlayers, coloured dots at live positions).
    public class CassMinimap : MonoBehaviour
    {
        public PlayerController player;
        public CassNetwork network;
        public RawImage mapImage;
        public Text headerText;
        public Text footerText;

        [Header("MAP TEXTURE")]
        public int texWidth = 575;    // matches the 910 x 410 world extent at ~0.63 px/m both axes
        public int texHeight = 259;
        public float refreshInterval = 0.08f;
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
        static readonly Color32 LocalCol = new Color32(255, 122, 20, 255);
        static readonly Color32 LocalCore = new Color32(255, 248, 236, 255);
        static readonly Color32 InkCol = new Color32(5, 7, 9, 255);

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

        Color32[] basePixels;
        Color32[] pixels;
        Texture2D tex;
        float timer;

        public int RemoteMarkerCount { get; private set; }
        public int TotalPlayers { get; private set; }
        public Texture2D MapTexture { get { return tex; } }

        void Start()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            EnsureTexture();
            Redraw();
        }

        void OnDestroy()
        {
            if (tex != null)
            {
                if (mapImage != null && mapImage.texture == tex) mapImage.texture = null;
                Destroy(tex);
                tex = null;
            }
        }

        void Update()
        {
            if (tex == null) return;
            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = Mathf.Max(0.02f, refreshInterval);
            Redraw();
        }

        void EnsureTexture()
        {
            if (tex != null) return;
            SyncExtents();
            texWidth = Mathf.Clamp(texWidth, 64, 1024);
            texHeight = Mathf.Clamp(texHeight, 64, 1024);
            BuildBase();
            pixels = new Color32[basePixels.Length];
            tex = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false);
            tex.name = "CASS_MINIMAP";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (mapImage != null)
            {
                mapImage.texture = tex;
                mapImage.color = Color.white;
                mapImage.raycastTarget = false;
            }
            if (headerText != null) headerText.text = "CITY MAP";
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

        bool InWorld(float worldX, float worldZ)
        {
            return worldX >= worldMinX && worldX <= worldMaxX && worldZ >= worldMinZ && worldZ <= worldMaxZ;
        }

        public void Redraw()
        {
            if (tex == null) EnsureTexture();
            if (tex == null || basePixels == null) return;
            System.Array.Copy(basePixels, pixels, basePixels.Length);

            RemoteMarkerCount = 0;
            float now = Time.unscaledTime;
            if (network != null)
            {
                List<CassNetwork.RemotePlayerInfo> remotes = network.RemotePlayers;
                for (int i = 0; i < remotes.Count; i++)
                {
                    CassNetwork.RemotePlayerInfo rp = remotes[i];
                    if (now - rp.LastSeen > remoteTimeout) continue;
                    if (!InWorld(rp.Position.x, rp.Position.z)) continue;
                    Vector2 p = WorldToTexture(rp.Position.x, rp.Position.z);
                    Color32 col = RemoteColours[Mathf.Abs(rp.ActorNumber) % RemoteColours.Length];
                    DrawDisc(p.x, p.y, 3.6f, InkCol);
                    DrawDisc(p.x, p.y, 2.6f, col);
                    RemoteMarkerCount++;
                }
            }

            bool localDrawn = false;
            if (player != null)
            {
                Vector3 wp = player.transform.position;
                if (InWorld(wp.x, wp.z))
                {
                    Vector3 fwd = player.transform.forward;
                    float len = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
                    float dx = len > 1e-4f ? fwd.x / len : 0f;
                    float dy = len > 1e-4f ? fwd.z / len : 1f;
                    Vector2 p = WorldToTexture(wp.x, wp.z);
                    DrawArrow(p.x, p.y, dx, dy, 10.5f, 8.0f, InkCol);
                    DrawArrow(p.x, p.y, dx, dy, 8.2f, 6.0f, LocalCol);
                    DrawDisc(p.x, p.y, 1.5f, LocalCore);
                    localDrawn = true;
                }
            }

            TotalPlayers = RemoteMarkerCount + (localDrawn ? 1 : 0);

            if (footerText != null)
            {
                bool inRoom = network != null && network.InRoom;
                footerText.text = (inRoom || RemoteMarkerCount > 0) ? "PLAYERS: " + TotalPlayers : "SOLO";
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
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
                bool city = CassWorldLayout.IsCityBlock(bx0, bx1, bz0, bz1);
                DrawBlock(b, bx0, bx1, bz0, bz1, city, ref hi);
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

        void DrawBlock(Color32[] b, float x0, float x1, float z0, float z1, bool city, ref int houseIndex)
        {
            const float Sidewalk = CassWorldLayout.SidewalkW;
            const float Yard = CassWorldLayout.Yard;
            FillWorld(b, x0, x1, z0, z1, SidewalkCol);
            float ix0 = x0 + Sidewalk, ix1 = x1 - Sidewalk, iz0 = z0 + Sidewalk, iz1 = z1 - Sidewalk;
            FillWorld(b, ix0, ix1, iz0, iz1, city ? CityCol : SuburbCol);

            if (city)
            {
                float cw = (ix1 - ix0) * 0.5f, cd = (iz1 - iz0) * 0.5f;
                for (int col = 0; col < 2; col++)
                for (int row = 0; row < 2; row++)
                {
                    float cx = ix0 + cw * (col + 0.5f);
                    float cz = iz0 + cd * (row + 0.5f);
                    float hw = cw * 0.36f, hd = cd * 0.36f;
                    FillWorld(b, cx - hw, cx + hw, cz - hd, cz + hd, BuildingCol);
                    FillWorld(b, cx - hw * 0.30f, cx + hw * 0.30f, cz - hd * 0.30f, cz + hd * 0.30f, BuildingTopCol);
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

            // Deep blocks also carry a south row and one house on each side.
            if (z1 - z0 >= 28f)
            {
                float southRowZ = (z0 + Sidewalk + Yard) + 3.7f;
                for (int k = 0; k < 3; k++)
                {
                    float cx = ix0 + (ix1 - ix0) * (k * 2f + 1f) / 6f;
                    DrawHouse(b, cx, southRowZ, 7.0f, 7.4f, HouseColour(houseIndex++));
                }
                float cz = (iz0 + iz1) * 0.5f;
                DrawHouse(b, (x0 + Sidewalk + Yard) + 3.7f, cz, 7.2f, 7.0f, HouseColour(houseIndex++));
                DrawHouse(b, (x1 - Sidewalk - Yard) - 3.7f, cz, 7.2f, 7.0f, HouseColour(houseIndex++));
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

        void DrawDisc(float cx, float cy, float r, Color32 col)
        {
            int w = texWidth, h = texHeight;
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
                    if (ox * ox + oy * oy <= r2) pixels[row + x] = col;
                }
            }
        }

        void DrawArrow(float cx, float cy, float dx, float dy, float tipLen, float halfW, Color32 col)
        {
            float tx = cx + dx * tipLen, ty = cy + dy * tipLen;
            float back = tipLen * 0.52f;
            float bx = cx - dx * back, by = cy - dy * back;
            float rx = dy, ry = -dx;
            float lx = bx + rx * halfW, ly = by + ry * halfW;
            float qx = bx - rx * halfW, qy = by - ry * halfW;

            int w = texWidth, h = texHeight;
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
                    if (PointInTri(px, py, tx, ty, lx, ly, qx, qy)) pixels[row + x] = col;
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
