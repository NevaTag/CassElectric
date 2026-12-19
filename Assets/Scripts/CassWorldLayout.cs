using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype
{
    // Single source of truth for the town layout. The editor environment builder
    // bakes meshes from these numbers, the HUD minimap rasterises them, and the
    // police patrol graph nodes come from RoadX / RoadZ. Change a number here and
    // the world, the map and the cops all move together.
    public static class CassWorldLayout
    {
        // ---- road grid (metres, world space) ----
        // RoadX[10] = 2 and RoadZ[9] = -10 keep the original spawn junction.
        // The grid is GTA-scale now: five extra columns west and three extra rows
        // north of the original town, so the spawn block never moved but the city
        // runs -398..122 m east-west and -370..220 m north-south.
        public static readonly float[] RoadX =
        {
            -398f, -358f, -318f, -278f, -238f, -198f, -158f, -118f, -78f, -38f, 2f, 42f, 82f, 122f
        };
        public static readonly float[] RoadZ =
        {
            -370f, -330f, -290f, -250f, -210f, -170f, -130f, -90f, -50f, -10f, 30f, 70f, 100f, 140f, 180f, 220f
        };

        public const float SpawnJunctionX = 2f;
        public const float SpawnJunctionZ = -10f;

        public const float RoadHalf = 6f;
        public const float SidewalkW = 2f;
        public const float SidewalkH = 0.115f;
        public const float Yard = 1.5f;

        // Road grid extents (edge of the outer asphalt).
        public const float GridXMin = -404f;   // RoadX[0] - RoadHalf
        public const float GridXMax = 128f;    // RoadX[last] + RoadHalf
        public const float GridZMin = -376f;   // RoadZ[0] - RoadHalf
        public const float GridZMax = 226f;    // RoadZ[last] + RoadHalf

        // Ground slab extents. CassEnvironmentBuilder resizes Map/Cube to these.
        // The west / south slabs also carry the outer house rows that sit 36 m
        // beyond the first road, so they run a little past the grid edge; the
        // west edge also has to clear the curved parkway bulge.
        public const float GroundXMin = -460f;
        public const float GroundXMax = 720f;
        public const float GroundZMin = -400f;
        public const float GroundZMax = 266f;
        // Outer house rows stay around the town footprint, not the highway spur.
        public const float OuterRowXMax = 300f;

        // ---- curved parkway (scenic west loop into the old town) ----
        // Leaves the south-west grid corner, bows outside the west edge and
        // rejoins the z=-210 street at the old town's north gate. Ground-level
        // asphalt baked into ROADS so the scooter treats it like any other road.
        public static readonly Vector2[] ParkwayControls =
        {
            new Vector2(-398f, -370f),
            new Vector2(-418f, -356f),
            new Vector2(-428f, -330f),
            new Vector2(-430f, -300f),
            new Vector2(-424f, -268f),
            new Vector2(-408f, -240f),
            new Vector2(-384f, -220f),
            new Vector2(-352f, -210f),
            new Vector2(-318f, -210f)
        };

        public const int ParkwaySubSteps = 14;
        public const float ParkwayHalfWidth = 5f;
        public const float ParkwayClearance = 15f;

        // ---- districts (POIs) ----
        // Old town: dense low-rise shopfronts west of the suburbs.
        public const float OldTownXMin = -358f, OldTownXMax = -238f;
        public const float OldTownZMin = -210f, OldTownZMax = -90f;
        // Industrial park: wide warehouses in the south-west.
        public const float IndustrialXMin = -238f, IndustrialXMax = -158f;
        public const float IndustrialZMin = -330f, IndustrialZMax = -250f;
        // Boarded-up dealership block directly east of the spawn block.
        public const float DealershipXMin = 48f, DealershipXMax = 76f;
        public const float DealershipZMin = -4f, DealershipZMax = 24f;

        // ---- extra districts (parks, skate park, forest, POI lots, curved avenue) ----
        // Interior block rects: road edge + RoadHalf .. next road edge - RoadHalf.
        public const float ParkXMin = -32f, ParkXMax = -4f, ParkZMin = -4f, ParkZMax = 24f;
        public static readonly Vector2 ParkPondCentre = new Vector2(-10.5f, 17f);

        public const float SkateXMin = -72f, SkateXMax = -44f, SkateZMin = -4f, SkateZMax = 24f;
        public static readonly Vector2 SkateBowlCentre = new Vector2(-58f, 6.5f);

        // Curved avenue showcase block (far north-east corner of the grid).
        public const float AvenueXMin = 88f, AvenueXMax = 116f, AvenueZMin = 146f, AvenueZMax = 174f;

        // Unique POI blocks.
        public const int PoiNone = 0, PoiDiner = 1, PoiGas = 2, PoiMotel = 3, PoiWaterTower = 4;
        public const float DinerXMin = 8f, DinerXMax = 36f, DinerZMin = 36f, DinerZMax = 64f;
        public const float GasXMin = 48f, GasXMax = 76f, GasZMin = 36f, GasZMax = 64f;
        public const float MotelXMin = 88f, MotelXMax = 116f, MotelZMin = -44f, MotelZMax = -16f;
        public const float WaterXMin = -112f, WaterXMax = -84f, WaterZMin = -284f, WaterZMax = -256f;

        // ---- forest (east expansion, north of the long highway and offroad hills) ----
        public const float ForestXMin = 320f, ForestXMax = 700f;
        public const float ForestZMin = 20f, ForestZMax = 250f;
        public static readonly Vector2 ForestClearingCentre = new Vector2(656f, 198f);
        public const int ForestSeed = 20261219;
        public const int ForestTreeCount = 520;
        public const float ForestRoadHalfWidth = 4.2f;

        // Extra curved ribbon indices (highway sampling cache).
        public const int CurveParkway = 0, CurveForest = 1, CurveAvenue = 2, ExtraCurveCount = 3;

        public static readonly Vector2[] ForestRoadControls =
        {
            new Vector2(128f, 70f),
            new Vector2(170f, 64f),
            new Vector2(215f, 74f),
            new Vector2(260f, 108f),
            new Vector2(305f, 142f),
            new Vector2(360f, 150f),
            new Vector2(415f, 126f),
            new Vector2(465f, 112f),
            new Vector2(510f, 128f),
            new Vector2(550f, 158f),
            new Vector2(600f, 186f),
            new Vector2(636f, 190f),
            new Vector2(652f, 194f)
        };

        public static readonly Vector2[] AvenueControls =
        {
            new Vector2(88f, 146f),
            new Vector2(92f, 156f),
            new Vector2(99f, 165f),
            new Vector2(107f, 171f),
            new Vector2(116f, 174f)
        };

        public const int ExtraCurveSubSteps = 12;

        // River running north-south through the eastern expansion; the highway
        // crosses it on the bridge. Stops at RiverZMax so the return leg of the
        // highway loop stays north of the water.
        public const float RiverXMin = 205f;
        public const float RiverXMax = 221f;
        public const float RiverZMin = -190f;
        public const float RiverZMax = 118f;

        // ---- curved highway loop ----
        // Leaves the east end of the z=-10 street, sweeps east, crosses the river
        // on the elevated deck, loops north and rejoins the z=140 street.
        public static readonly Vector2[] HighwayControls =
        {
            new Vector2(126.5f, -10f),
            new Vector2(152f, -10f),
            new Vector2(178f, -2f),
            new Vector2(202f, 14f),
            new Vector2(226f, 32f),
            new Vector2(254f, 46f),
            new Vector2(276f, 66f),
            new Vector2(284f, 92f),
            new Vector2(276f, 120f),
            new Vector2(256f, 142f),
            new Vector2(228f, 156f),
            new Vector2(198f, 158f),
            new Vector2(170f, 152f),
            new Vector2(146f, 142f),
            new Vector2(126.5f, 140f)
        };

        public const int HighwaySubSteps = 12;
        public const float HighwayHalfWidth = 5.5f;
        public const float HighwayEndHalfWidth = 4.5f;
        public const float HighwayMergeLength = 18f;
        public const float HighwayDeckHeight = 5.5f;
        public const float HighwayRampUpStart = 24f;
        public const float HighwayRampUpEnd = 74f;
        public const float HighwayRampDownStart = 292f;
        public const float HighwayRampDownEnd = 342f;
        public const float RoadLift = 0.006f;
        public const float MarkLift = 0.010f;

        // Bridge span (arc length along the highway) covering the river crossing.
        public const float BridgeStartS = 78f;
        public const float BridgeEndS = 118f;
        public const float BridgeHalfWidth = 5.95f;
        public const float BridgeParapetH = 0.9f;
        public const float BridgeSlabDepth = 0.88f;

        // ---- long straight highway (east extension + 180 turn + return leg) ----
        // Leaves the z=-90 street at the east grid edge, runs dead straight east
        // for ~530 m, turns around a 20 m radius hairpin and returns dead straight
        // west along z=-130 to rejoin the grid. Crosses the river on an elevated
        // viaduct spanning x=186..244 on both legs.
        public const int LongHighwaySubSteps = 12;
        public const float LongHighwayHalfWidth = 5.5f;
        public const float LongHighwayEndHalfWidth = 4.5f;
        public const float LongHighwayMergeLength = 18f;
        public const float LongHighwayDeckHeight = 5.5f;
        public const float LongHighwayRampUpStartX = 150f;
        public const float LongHighwayRampUpEndX = 186f;
        public const float LongHighwayRampDownStartX = 244f;
        public const float LongHighwayRampDownEndX = 280f;
        public const float LongHighwayBridgeXMin = 186f;
        public const float LongHighwayBridgeXMax = 244f;
        public const float LongHighwayBridgeHalfWidth = 5.95f;
        public const float LongHighwayBridgeParapetH = 0.9f;
        public const float LongHighwayBridgeSlabDepth = 0.88f;
        public const float LongHighwayTurnCenterX = 660f;
        public const float LongHighwayTurnCenterZ = -110f;
        public const float LongHighwayTurnRadius = 20f;

        public static readonly Vector2[] LongHighwayControls =
        {
            new Vector2(128f, -90f),
            new Vector2(240f, -90f),
            new Vector2(420f, -90f),
            new Vector2(600f, -90f),
            new Vector2(660f, -90f),
            new Vector2(665.1764f, -90.6815f),
            new Vector2(670f, -92.6795f),
            new Vector2(674.1421f, -95.8579f),
            new Vector2(677.3205f, -100f),
            new Vector2(679.3185f, -104.8236f),
            new Vector2(680f, -110f),
            new Vector2(679.3185f, -115.1764f),
            new Vector2(677.3205f, -120f),
            new Vector2(674.1421f, -124.1421f),
            new Vector2(670f, -127.6795f),
            new Vector2(665.1764f, -129.3185f),
            new Vector2(660f, -130f),
            new Vector2(600f, -130f),
            new Vector2(420f, -130f),
            new Vector2(240f, -130f),
            new Vector2(128f, -130f)
        };

        // ---- bumpy offroad hills + jumps (east of the curved highway, north of the long spur) ----
        public const float OffroadXMin = 310f;
        public const float OffroadXMax = 520f;
        public const float OffroadZMin = -84f;
        public const float OffroadZMax = -12f;
        public const float OffroadEdgeFade = 8f;

        public struct HighwayPoint
        {
            public Vector2 Pos;       // x, z centreline
            public Vector2 Tangent;   // unit, direction of travel
            public Vector2 Right;     // unit, right-hand side of travel
            public float S;           // arc length from the start, metres
            public float Height;      // metres above the road surface
        }

        static List<HighwayPoint> cachedHighway;
        static List<HighwayPoint> cachedLongHighway;

        public static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        public static float HighwayHeightAt(float s)
        {
            if (s <= HighwayRampUpStart) return 0f;
            if (s < HighwayRampUpEnd) return HighwayDeckHeight * Smooth01((s - HighwayRampUpStart) / (HighwayRampUpEnd - HighwayRampUpStart));
            if (s <= HighwayRampDownStart) return HighwayDeckHeight;
            if (s < HighwayRampDownEnd) return HighwayDeckHeight * (1f - Smooth01((s - HighwayRampDownStart) / (HighwayRampDownEnd - HighwayRampDownStart)));
            return 0f;
        }

        public static float HighwayHalfWidthAt(float s, float totalLength)
        {
            float edge = Mathf.Min(s, totalLength - s);
            return Mathf.Lerp(HighwayEndHalfWidth, HighwayHalfWidth, Smooth01(edge / HighwayMergeLength));
        }

        public static List<HighwayPoint> SampleHighway()
        {
            if (cachedHighway != null) return cachedHighway;

            Vector2[] c = HighwayControls;
            int n = c.Length;
            List<Vector2> raw = new List<Vector2>((n - 1) * HighwaySubSteps + 1);
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = c[Mathf.Max(i - 1, 0)];
                Vector2 p1 = c[i];
                Vector2 p2 = c[i + 1];
                Vector2 p3 = c[Mathf.Min(i + 2, n - 1)];
                for (int k = 0; k < HighwaySubSteps; k++)
                {
                    float t = k / (float)HighwaySubSteps;
                    float t2 = t * t, t3 = t2 * t;
                    Vector2 p = 0.5f * ((2f * p1) + (-p0 + p2) * t +
                                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    raw.Add(p);
                }
            }
            raw.Add(c[n - 1]);

            int count = raw.Count;
            float[] sArr = new float[count];
            for (int i = 1; i < count; i++) sArr[i] = sArr[i - 1] + Vector2.Distance(raw[i], raw[i - 1]);

            List<HighwayPoint> pts = new List<HighwayPoint>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = raw[Mathf.Max(i - 1, 0)];
                Vector2 b = raw[Mathf.Min(i + 1, count - 1)];
                Vector2 tan = b - a;
                if (tan.sqrMagnitude < 1e-8f) tan = Vector2.up;
                tan.Normalize();
                Vector2 right = new Vector2(tan.y, -tan.x);
                pts.Add(new HighwayPoint
                {
                    Pos = raw[i],
                    Tangent = tan,
                    Right = right,
                    S = sArr[i],
                    Height = HighwayHeightAt(sArr[i])
                });
            }
            cachedHighway = pts;
            return pts;
        }

        public static float HighwayTotalLength()
        {
            List<HighwayPoint> pts = SampleHighway();
            return pts[pts.Count - 1].S;
        }

        public static HighwayPoint EvaluateHighway(List<HighwayPoint> pts, float s)
        {
            if (s <= pts[0].S) return pts[0];
            int last = pts.Count - 1;
            if (s >= pts[last].S) return pts[last];
            for (int i = 0; i < last; i++)
            {
                if (pts[i + 1].S < s) continue;
                float span = Mathf.Max(1e-5f, pts[i + 1].S - pts[i].S);
                float t = Mathf.Clamp01((s - pts[i].S) / span);
                Vector2 pos = Vector2.Lerp(pts[i].Pos, pts[i + 1].Pos, t);
                Vector2 tan = Vector2.Lerp(pts[i].Tangent, pts[i + 1].Tangent, t).normalized;
                if (tan.sqrMagnitude < 1e-5f) tan = pts[i].Tangent;
                return new HighwayPoint
                {
                    Pos = pos,
                    Tangent = tan,
                    Right = new Vector2(tan.y, -tan.x),
                    S = s,
                    Height = HighwayHeightAt(s)
                };
            }
            return pts[last];
        }

        // Y of the drivable highway surface for a given ground top height.
        public static float HighwaySurfaceY(float groundY, float height)
        {
            return groundY + RoadLift + height;
        }

        // ---- long straight highway sampling ----

        public static float LongHighwayHeightAtX(float x)
        {
            if (x <= LongHighwayRampUpStartX) return 0f;
            if (x < LongHighwayRampUpEndX)
                return LongHighwayDeckHeight * Smooth01((x - LongHighwayRampUpStartX) / (LongHighwayRampUpEndX - LongHighwayRampUpStartX));
            if (x <= LongHighwayRampDownStartX) return LongHighwayDeckHeight;
            if (x < LongHighwayRampDownEndX)
                return LongHighwayDeckHeight * (1f - Smooth01((x - LongHighwayRampDownStartX) / (LongHighwayRampDownEndX - LongHighwayRampDownStartX)));
            return 0f;
        }

        public static float LongHighwayHalfWidthAt(float s, float totalLength)
        {
            float edge = Mathf.Min(s, totalLength - s);
            return Mathf.Lerp(LongHighwayEndHalfWidth, LongHighwayHalfWidth, Smooth01(edge / LongHighwayMergeLength));
        }

        public static List<HighwayPoint> SampleLongHighway()
        {
            if (cachedLongHighway != null) return cachedLongHighway;

            Vector2[] c = LongHighwayControls;
            int n = c.Length;
            List<Vector2> raw = new List<Vector2>((n - 1) * LongHighwaySubSteps + 1);
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = c[Mathf.Max(i - 1, 0)];
                Vector2 p1 = c[i];
                Vector2 p2 = c[i + 1];
                Vector2 p3 = c[Mathf.Min(i + 2, n - 1)];
                for (int k = 0; k < LongHighwaySubSteps; k++)
                {
                    float t = k / (float)LongHighwaySubSteps;
                    float t2 = t * t, t3 = t2 * t;
                    Vector2 p = 0.5f * ((2f * p1) + (-p0 + p2) * t +
                                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    raw.Add(p);
                }
            }
            raw.Add(c[n - 1]);

            int count = raw.Count;
            float[] sArr = new float[count];
            for (int i = 1; i < count; i++) sArr[i] = sArr[i - 1] + Vector2.Distance(raw[i], raw[i - 1]);

            List<HighwayPoint> pts = new List<HighwayPoint>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = raw[Mathf.Max(i - 1, 0)];
                Vector2 b = raw[Mathf.Min(i + 1, count - 1)];
                Vector2 tan = b - a;
                if (tan.sqrMagnitude < 1e-8f) tan = Vector2.right;
                tan.Normalize();
                Vector2 right = new Vector2(tan.y, -tan.x);
                pts.Add(new HighwayPoint
                {
                    Pos = raw[i],
                    Tangent = tan,
                    Right = right,
                    S = sArr[i],
                    Height = LongHighwayHeightAtX(raw[i].x)
                });
            }
            cachedLongHighway = pts;
            return pts;
        }

        public static float LongHighwayTotalLength()
        {
            List<HighwayPoint> pts = SampleLongHighway();
            return pts[pts.Count - 1].S;
        }

        public static HighwayPoint EvaluateLongHighway(List<HighwayPoint> pts, float s)
        {
            if (s <= pts[0].S) return pts[0];
            int last = pts.Count - 1;
            if (s >= pts[last].S) return pts[last];
            for (int i = 0; i < last; i++)
            {
                if (pts[i + 1].S < s) continue;
                float span = Mathf.Max(1e-5f, pts[i + 1].S - pts[i].S);
                float t = Mathf.Clamp01((s - pts[i].S) / span);
                Vector2 pos = Vector2.Lerp(pts[i].Pos, pts[i + 1].Pos, t);
                Vector2 tan = Vector2.Lerp(pts[i].Tangent, pts[i + 1].Tangent, t).normalized;
                if (tan.sqrMagnitude < 1e-5f) tan = pts[i].Tangent;
                return new HighwayPoint
                {
                    Pos = pos,
                    Tangent = tan,
                    Right = new Vector2(tan.y, -tan.x),
                    S = s,
                    Height = LongHighwayHeightAtX(pos.x)
                };
            }
            return pts[last];
        }

        // ---- bumpy offroad terrain height (metres above ground, 0 at the edges) ----
        static float OffroadHill(float x, float z, float cx, float cz, float amp, float sigma)
        {
            float dx = x - cx, dz = z - cz;
            return amp * Mathf.Exp(-(dx * dx + dz * dz) / (2f * sigma * sigma));
        }

        static float OffroadRidge(float x, float z, float cx, float cz, float amp, float sigmaX, float sigmaZ)
        {
            float dx = x - cx, dz = z - cz;
            return amp * Mathf.Exp(-(dx * dx / (2f * sigmaX * sigmaX) + dz * dz / (2f * sigmaZ * sigmaZ)));
        }

        public static float OffroadHeightAt(float x, float z)
        {
            float raw = OffroadHill(x, z, 352f, -46f, 2.4f, 16f)
                      + OffroadHill(x, z, 398f, -56f, 4.3f, 15f)
                      + OffroadHill(x, z, 432f, -33f, 2.9f, 11f)
                      + OffroadHill(x, z, 476f, -48f, 4.8f, 17f)
                      + OffroadHill(x, z, 500f, -66f, 2.2f, 10f)
                      + OffroadRidge(x, z, 370f, -58f, 2.0f, 2.6f, 9f)
                      + OffroadRidge(x, z, 414f, -24f, 2.0f, 2.2f, 7f)
                      + OffroadRidge(x, z, 456f, -64f, 2.2f, 2.3f, 8f)
                      + 0.22f * Mathf.Sin(x * 0.62f) * Mathf.Cos(z * 0.71f)
                      + 0.12f * Mathf.Sin((x + z) * 1.13f);
            float fx = Smooth01(Mathf.Min(x - OffroadXMin, OffroadXMax - x) / OffroadEdgeFade);
            float fz = Smooth01(Mathf.Min(z - OffroadZMin, OffroadZMax - z) / OffroadEdgeFade);
            return Mathf.Max(0f, raw * fx * fz);
        }

        public static bool InOffroadBounds(float x, float z)
        {
            return x >= OffroadXMin && x <= OffroadXMax && z >= OffroadZMin && z <= OffroadZMax;
        }

        // ---- curved parkway sampling ----
        static List<HighwayPoint> cachedParkway;

        public static List<HighwayPoint> SampleParkway()
        {
            if (cachedParkway != null) return cachedParkway;

            Vector2[] c = ParkwayControls;
            int n = c.Length;
            List<Vector2> raw = new List<Vector2>((n - 1) * ParkwaySubSteps + 1);
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = c[Mathf.Max(i - 1, 0)];
                Vector2 p1 = c[i];
                Vector2 p2 = c[i + 1];
                Vector2 p3 = c[Mathf.Min(i + 2, n - 1)];
                for (int k = 0; k < ParkwaySubSteps; k++)
                {
                    float t = k / (float)ParkwaySubSteps;
                    float t2 = t * t, t3 = t2 * t;
                    Vector2 p = 0.5f * ((2f * p1) + (-p0 + p2) * t +
                                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    raw.Add(p);
                }
            }
            raw.Add(c[n - 1]);

            int count = raw.Count;
            float[] sArr = new float[count];
            for (int i = 1; i < count; i++) sArr[i] = sArr[i - 1] + Vector2.Distance(raw[i], raw[i - 1]);

            List<HighwayPoint> pts = new List<HighwayPoint>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = raw[Mathf.Max(i - 1, 0)];
                Vector2 b = raw[Mathf.Min(i + 1, count - 1)];
                Vector2 tan = b - a;
                if (tan.sqrMagnitude < 1e-8f) tan = Vector2.up;
                tan.Normalize();
                pts.Add(new HighwayPoint
                {
                    Pos = raw[i],
                    Tangent = tan,
                    Right = new Vector2(tan.y, -tan.x),
                    S = sArr[i],
                    Height = 0f
                });
            }
            cachedParkway = pts;
            return pts;
        }

        // True when a block rectangle comes within `clearance` metres of the
        // parkway centreline (used to skip buildings the ribbon would clip).
        public static bool ParkwayNearRect(float x0, float x1, float z0, float z1, float clearance)
        {
            List<HighwayPoint> pts = SampleParkway();
            float c2 = clearance * clearance;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pts[i].Pos;
                float dx = Mathf.Max(x0 - p.x, 0f, p.x - x1);
                float dz = Mathf.Max(z0 - p.y, 0f, p.y - z1);
                if (dx * dx + dz * dz < c2) return true;
            }
            return false;
        }

        // ---- districts ----

        public static bool IsOldTownBlock(float x0, float x1, float z0, float z1)
        {
            return x0 >= OldTownXMin - 0.1f && x1 <= OldTownXMax + 0.1f &&
                   z0 >= OldTownZMin - 0.1f && z1 <= OldTownZMax + 0.1f;
        }

        public static bool IsIndustrialBlock(float x0, float x1, float z0, float z1)
        {
            return x0 >= IndustrialXMin - 0.1f && x1 <= IndustrialXMax + 0.1f &&
                   z0 >= IndustrialZMin - 0.1f && z1 <= IndustrialZMax + 0.1f;
        }

        public static bool IsDealershipBlock(float x0, float x1, float z0, float z1)
        {
            return Mathf.Abs(x0 - DealershipXMin) < 0.1f && Mathf.Abs(x1 - DealershipXMax) < 0.1f &&
                   Mathf.Abs(z0 - DealershipZMin) < 0.1f && Mathf.Abs(z1 - DealershipZMax) < 0.1f;
        }

        // ---- extra curved ribbons ----

        static readonly List<HighwayPoint>[] cachedExtraCurves = new List<HighwayPoint>[ExtraCurveCount];

        static Vector2[] ExtraCurveControls(int curve)
        {
            if (curve == CurveForest) return ForestRoadControls;
            if (curve == CurveAvenue) return AvenueControls;
            return ParkwayControls;
        }

        public static float ExtraCurveHalfWidth(int curve)
        {
            if (curve == CurveForest) return ForestRoadHalfWidth;
            return ParkwayHalfWidth;
        }

        public static bool ExtraCurveDashed(int curve) { return true; }

        public static List<HighwayPoint> SampleExtraCurve(int curve)
        {
            if (curve == CurveParkway) return SampleParkway();
            if (curve < 0 || curve >= ExtraCurveCount) return SampleParkway();
            if (cachedExtraCurves[curve] != null) return cachedExtraCurves[curve];

            Vector2[] c = ExtraCurveControls(curve);
            int n = c.Length;
            List<Vector2> raw = new List<Vector2>((n - 1) * ExtraCurveSubSteps + 1);
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = c[Mathf.Max(i - 1, 0)];
                Vector2 p1 = c[i];
                Vector2 p2 = c[i + 1];
                Vector2 p3 = c[Mathf.Min(i + 2, n - 1)];
                for (int k = 0; k < ExtraCurveSubSteps; k++)
                {
                    float t = k / (float)ExtraCurveSubSteps;
                    float t2 = t * t, t3 = t2 * t;
                    Vector2 p = 0.5f * ((2f * p1) + (-p0 + p2) * t +
                                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    raw.Add(p);
                }
            }
            raw.Add(c[n - 1]);

            int count = raw.Count;
            float[] sArr = new float[count];
            for (int i = 1; i < count; i++) sArr[i] = sArr[i - 1] + Vector2.Distance(raw[i], raw[i - 1]);

            List<HighwayPoint> pts = new List<HighwayPoint>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = raw[Mathf.Max(i - 1, 0)];
                Vector2 b = raw[Mathf.Min(i + 1, count - 1)];
                Vector2 tan = b - a;
                if (tan.sqrMagnitude < 1e-8f) tan = Vector2.up;
                tan.Normalize();
                pts.Add(new HighwayPoint
                {
                    Pos = raw[i],
                    Tangent = tan,
                    Right = new Vector2(tan.y, -tan.x),
                    S = sArr[i],
                    Height = 0f
                });
            }
            cachedExtraCurves[curve] = pts;
            return pts;
        }

        public static HighwayPoint EvaluateAlong(List<HighwayPoint> pts, float s)
        {
            if (s <= pts[0].S) return pts[0];
            int last = pts.Count - 1;
            if (s >= pts[last].S) return pts[last];
            for (int i = 0; i < last; i++)
            {
                if (pts[i + 1].S < s) continue;
                float span = Mathf.Max(1e-5f, pts[i + 1].S - pts[i].S);
                float t = Mathf.Clamp01((s - pts[i].S) / span);
                Vector2 pos = Vector2.Lerp(pts[i].Pos, pts[i + 1].Pos, t);
                Vector2 tan = Vector2.Lerp(pts[i].Tangent, pts[i + 1].Tangent, t).normalized;
                if (tan.sqrMagnitude < 1e-5f) tan = pts[i].Tangent;
                return new HighwayPoint
                {
                    Pos = pos,
                    Tangent = tan,
                    Right = new Vector2(tan.y, -tan.x),
                    S = s,
                    Height = 0f
                };
            }
            return pts[last];
        }

        // True when a rectangle comes within `clearance` metres of an extra curve centreline.
        public static bool NearExtraCurve(int curve, float x0, float x1, float z0, float z1, float clearance)
        {
            List<HighwayPoint> pts = SampleExtraCurve(curve);
            float c2 = clearance * clearance;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pts[i].Pos;
                float dx = Mathf.Max(x0 - p.x, 0f, p.x - x1);
                float dz = Mathf.Max(z0 - p.y, 0f, p.y - z1);
                if (dx * dx + dz * dz < c2) return true;
            }
            return false;
        }

        public static bool NearForestTrack(float x, float z, float clearance)
        {
            return NearExtraCurve(CurveForest, x, x, z, z, clearance);
        }

        // ---- extra district predicates ----

        static bool InRect(float x0, float x1, float z0, float z1, float rx0, float rx1, float rz0, float rz1)
        {
            return Mathf.Abs(x0 - rx0) < 0.6f && Mathf.Abs(x1 - rx1) < 0.6f &&
                   Mathf.Abs(z0 - rz0) < 0.6f && Mathf.Abs(z1 - rz1) < 0.6f;
        }

        public static bool IsParkBlock(float x0, float x1, float z0, float z1)
        {
            return InRect(x0, x1, z0, z1, ParkXMin, ParkXMax, ParkZMin, ParkZMax);
        }

        public static bool IsSkateBlock(float x0, float x1, float z0, float z1)
        {
            return InRect(x0, x1, z0, z1, SkateXMin, SkateXMax, SkateZMin, SkateZMax);
        }

        public static bool IsAvenueBlock(float x0, float x1, float z0, float z1)
        {
            return InRect(x0, x1, z0, z1, AvenueXMin, AvenueXMax, AvenueZMin, AvenueZMax);
        }

        public static int PoiKindForBlock(float x0, float x1, float z0, float z1)
        {
            if (InRect(x0, x1, z0, z1, DinerXMin, DinerXMax, DinerZMin, DinerZMax)) return PoiDiner;
            if (InRect(x0, x1, z0, z1, GasXMin, GasXMax, GasZMin, GasZMax)) return PoiGas;
            if (InRect(x0, x1, z0, z1, MotelXMin, MotelXMax, MotelZMin, MotelZMax)) return PoiMotel;
            if (InRect(x0, x1, z0, z1, WaterXMin, WaterXMax, WaterZMin, WaterZMax)) return PoiWaterTower;
            return PoiNone;
        }

        // Alleys: every downtown tower block and a deterministic third of the deep suburb blocks.
        public static bool HasAlley(float x0, float x1, float z0, float z1)
        {
            if (IsCityBlock(x0, x1, z0, z1)) return true;
            if (z1 - z0 < 37.5f) return false;
            int h = Mathf.Abs(Mathf.RoundToInt(x0) * 31 + Mathf.RoundToInt(z0) * 57);
            return h % 3 == 0;
        }

        // ---- grid helpers (shared with police patrol / chase) ----

        public static bool IsCityBlock(float x0, float x1, float z0, float z1)
        {
            return x0 >= -38f - 0.1f && x1 <= 42f + 0.1f && z0 >= -50f - 0.1f && z1 <= 30f + 0.1f;
        }

        public static int NodeCount { get { return RoadX.Length * RoadZ.Length; } }

        public static int NodeId(int ix, int iz) { return iz * RoadX.Length + ix; }

        public static Vector3 NodeWorld(int id)
        {
            int nx = RoadX.Length;
            int ix = Mathf.Clamp(id % nx, 0, nx - 1);
            int iz = Mathf.Clamp(id / nx, 0, RoadZ.Length - 1);
            return new Vector3(RoadX[ix], 0f, RoadZ[iz]);
        }

        public static int NearestNodeId(float x, float z)
        {
            int bi = 0, bj = 0;
            float best = float.MaxValue;
            for (int i = 0; i < RoadX.Length; i++)
            for (int j = 0; j < RoadZ.Length; j++)
            {
                float dx = RoadX[i] - x, dz = RoadZ[j] - z;
                float d = dx * dx + dz * dz;
                if (d < best) { best = d; bi = i; bj = j; }
            }
            return NodeId(bi, bj);
        }

        // Snap an arbitrary point onto the nearest road centreline (grid streets only).
        // axisOut 0 = X-running road (tangent +X), 1 = Z-running road (tangent +Z).
        public static Vector3 ProjectToRoad(float x, float z, out int axisOut)
        {
            float best = float.MaxValue;
            float bx = 0f, bz = 0f;
            int axis = 0;
            float cx = Mathf.Clamp(x, RoadX[0], RoadX[RoadX.Length - 1]);
            for (int j = 0; j < RoadZ.Length; j++)
            {
                float d = Mathf.Abs(z - RoadZ[j]);
                if (d < best) { best = d; bx = cx; bz = RoadZ[j]; axis = 0; }
            }
            float cz = Mathf.Clamp(z, RoadZ[0], RoadZ[RoadZ.Length - 1]);
            for (int i = 0; i < RoadX.Length; i++)
            {
                float d = Mathf.Abs(x - RoadX[i]);
                if (d < best) { best = d; bx = RoadX[i]; bz = cz; axis = 1; }
            }
            axisOut = axis;
            return new Vector3(bx, 0f, bz);
        }

        // First step from `from` to `goal` along the 4-connected grid (BFS, deterministic).
        public static int NextStepToward(int from, int goal)
        {
            if (from == goal) return from;
            int nx = RoadX.Length, nz = RoadZ.Length, total = nx * nz;
            int[] prev = new int[total];
            for (int i = 0; i < total; i++) prev[i] = -1;
            int[] queue = new int[total];
            int head = 0, tail = 0;
            queue[tail++] = from;
            prev[from] = from;
            while (head < tail)
            {
                int cur = queue[head++];
                if (cur == goal) break;
                int cx = cur % nx, cz = cur / nx;
                for (int d = 0; d < 4; d++)
                {
                    int nxi = cx + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int nzi = cz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nxi < 0 || nxi >= nx || nzi < 0 || nzi >= nz) continue;
                    int nb = nzi * nx + nxi;
                    if (prev[nb] != -1) continue;
                    prev[nb] = cur;
                    queue[tail++] = nb;
                }
            }
            if (prev[goal] == -1) return from;
            int step = goal;
            while (prev[step] != from && prev[step] != step) step = prev[step];
            return step;
        }
    }
}
