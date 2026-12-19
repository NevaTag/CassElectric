using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    // Map variety layer: alleys, extra curved ribbons (forest road + curved
    // avenue), central park, skate park with bowl and ramps, forest, and the
    // unique POI lots (diner, gas station, motel, water tower). Everything is
    // deterministic and keyed off CassWorldLayout.
    public static partial class CassEnvironmentBuilder
    {
        const int ParkSubCount = 4;   // grass, path, water, concrete
        const int SkateSubCount = 3;  // concrete, metal, wood
        const int ParkGrass = 0, ParkPath = 1, ParkWater = 2, ParkConcrete = 3;
        const int SkateConc = 0, SkateMetal = 1, SkateWood = 2;

        static bool IsSpecialBlock(float bx0, float bx1, float bz0, float bz1)
        {
            return CassSpawnLayout.IsSpawnBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.IsDealershipBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.IsParkBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.IsSkateBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.IsAvenueBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.PoiKindForBlock(bx0, bx1, bz0, bz1) != CassWorldLayout.PoiNone ||
                   CassWorldLayout.IsOldTownBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.IsIndustrialBlock(bx0, bx1, bz0, bz1) ||
                   CassWorldLayout.ParkwayNearRect(bx0, bx1, bz0, bz1, CassWorldLayout.ParkwayClearance);
        }

        // ---------------- curved ribbons + alleys ----------------

        static void BuildExtraRoads(MeshData roads, MeshData marks, float groundY)
        {
            float y = groundY + CassWorldLayout.RoadLift + 0.0004f;
            float my = groundY + CassWorldLayout.MarkLift + 0.0010f;
            for (int curve = CassWorldLayout.CurveForest; curve <= CassWorldLayout.CurveAvenue; curve++)
            {
                List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleExtraCurve(curve);
                float hw = CassWorldLayout.ExtraCurveHalfWidth(curve);
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    CassWorldLayout.HighwayPoint a = pts[i], b = pts[i + 1];
                    roads.Quad(0,
                        V(a.Pos + a.Right * hw, y), V(a.Pos - a.Right * hw, y),
                        V(b.Pos - b.Right * hw, y), V(b.Pos + b.Right * hw, y));
                }
                float total = pts[pts.Count - 1].S;
                for (float s = 6f; s + 2.4f <= total - 6f; s += 5.2f)
                {
                    CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateAlong(pts, s);
                    CassWorldLayout.HighwayPoint b = CassWorldLayout.EvaluateAlong(pts, s + 2.4f);
                    Vector3 aL = new Vector3(a.Pos.x - a.Right.x * 0.2f, my, a.Pos.y - a.Right.y * 0.2f);
                    Vector3 aR = new Vector3(a.Pos.x + a.Right.x * 0.2f, my, a.Pos.y + a.Right.y * 0.2f);
                    Vector3 bR = new Vector3(b.Pos.x + b.Right.x * 0.2f, my, b.Pos.y + b.Right.y * 0.2f);
                    Vector3 bL = new Vector3(b.Pos.x - b.Right.x * 0.2f, my, b.Pos.y - b.Right.y * 0.2f);
                    marks.Quad(0, aR, aL, bL, bR);
                }
            }

            // Alleys: 3.2 m wide service lanes between the back of the blocks.
            float ay = groundY + CassWorldLayout.RoadLift + 0.0002f;
            const float alleyHalf = 1.6f;
            float sw = CassWorldLayout.SidewalkW;
            for (int i = 0; i < RoadX.Length - 1; i++)
            for (int j = 0; j < RoadZ.Length - 1; j++)
            {
                float bx0 = RoadX[i] + RoadHalf, bx1 = RoadX[i + 1] - RoadHalf;
                float bz0 = RoadZ[j] + RoadHalf, bz1 = RoadZ[j + 1] - RoadHalf;
                if (IsSpecialBlock(bx0, bx1, bz0, bz1)) continue;
                if (!CassWorldLayout.HasAlley(bx0, bx1, bz0, bz1)) continue;
                float mz = (bz0 + bz1) * 0.5f;
                float ax0 = bx0 + sw, ax1 = bx1 - sw;
                QuadTop(roads, 0, ax0, ax1, mz - alleyHalf, mz + alleyHalf, ay);
                // Downtown blocks also carry a cross alley so the lane runs through.
                if (CassWorldLayout.IsCityBlock(bx0, bx1, bz0, bz1))
                {
                    float mx = (bx0 + bx1) * 0.5f;
                    float az0 = bz0 + sw, az1 = bz1 - sw;
                    // Split into two halves so the quads never overlap the E-W lane.
                    QuadTop(roads, 0, mx - alleyHalf, mx + alleyHalf, az0, mz - alleyHalf, ay);
                    QuadTop(roads, 0, mx - alleyHalf, mx + alleyHalf, mz + alleyHalf, az1, ay);
                }
            }
        }

        // ---------------- central park ----------------

        static void BuildParkMesh(MeshData m, float groundY)
        {
            float x0 = CassWorldLayout.ParkXMin, x1 = CassWorldLayout.ParkXMax;
            float z0 = CassWorldLayout.ParkZMin, z1 = CassWorldLayout.ParkZMax;
            float gy = groundY + 0.012f;
            float py = groundY + 0.022f;
            QuadTop(m, ParkGrass, x0 + 2f, x1 - 2f, z0 + 2f, z1 - 2f, gy);

            // Perimeter promenade + cross paths.
            const float p0 = 4.5f, p1 = 7.2f;
            QuadTop(m, ParkPath, x0 + p0, x1 - p0, z0 + p0, z0 + p1, py);
            QuadTop(m, ParkPath, x0 + p0, x1 - p0, z1 - p1, z1 - p0, py);
            QuadTop(m, ParkPath, x0 + p0, x0 + p1, z0 + p1, z1 - p1, py);
            QuadTop(m, ParkPath, x1 - p1, x1 - p0, z0 + p1, z1 - p1, py);
            float mx = (x0 + x1) * 0.5f, mz = (z0 + z1) * 0.5f;
            // Split cross paths around the fountain plaza (radius 3.2).
            const float cw = 1.35f;
            float fountainR = 3.2f;
            QuadTop(m, ParkPath, x0 + p1, mx - fountainR, mz - cw, mz + cw, py);
            QuadTop(m, ParkPath, mx + fountainR, x1 - p1, mz - cw, mz + cw, py);
            QuadTop(m, ParkPath, mx - cw, mx + cw, z0 + p1, mz - fountainR, py);
            QuadTop(m, ParkPath, mx - cw, mx + cw, mz + fountainR, z1 - p1, py);

            // Fountain plaza + raised basin water.
            BuildDisc(m, ParkPath, mx, mz, fountainR, py, 20);
            BuildRingWall(m, ParkConcrete, mx, mz, 2.35f, py, py + 0.42f, 16);
            BuildDisc(m, ParkWater, mx, mz, 2.1f, py + 0.36f, 20);
            // Tiered centre fountain: two bowls on tapered stems with a spire
            // finial. Every support tapers, so nothing reads as a bare cylinder.
            float fy = py;
            BuildFrustum(m, ParkConcrete, mx, mz, 0.40f, 1.40f, fy + 0.34f, fy + 0.74f, 20);
            BuildCylinder(m, ParkConcrete, mx, mz, 1.40f, fy + 0.74f, fy + 0.88f, 20);
            BuildDisc(m, ParkConcrete, mx, mz, 1.40f, fy + 0.88f, 20);
            BuildDisc(m, ParkWater, mx, mz, 1.24f, fy + 0.92f, 20);
            BuildFrustum(m, ParkConcrete, mx, mz, 0.30f, 0.20f, fy + 0.88f, fy + 1.28f, 14);
            BuildFrustum(m, ParkConcrete, mx, mz, 0.20f, 0.78f, fy + 1.28f, fy + 1.56f, 18);
            BuildCylinder(m, ParkConcrete, mx, mz, 0.78f, fy + 1.56f, fy + 1.66f, 18);
            BuildDisc(m, ParkConcrete, mx, mz, 0.78f, fy + 1.66f, 18);
            BuildDisc(m, ParkWater, mx, mz, 0.68f, fy + 1.70f, 18);
            BuildFrustum(m, ParkConcrete, mx, mz, 0.16f, 0.03f, fy + 1.66f, fy + 2.10f, 12);
            BuildFrustum(m, ParkConcrete, mx, mz, 0.03f, 0.13f, fy + 2.10f, fy + 2.18f, 12);
            BuildFrustum(m, ParkConcrete, mx, mz, 0.13f, 0.03f, fy + 2.18f, fy + 2.26f, 12);
            BuildDisc(m, ParkConcrete, mx, mz, 0.03f, fy + 2.26f, 12);

            // Pond in the south-east quadrant with a stone kerb.
            Vector2 pond = CassWorldLayout.ParkPondCentre;
            BuildDisc(m, ParkWater, pond.x, pond.y, 5.2f, py - 0.004f, 22);
            BuildRingWall(m, ParkConcrete, pond.x, pond.y, 5.35f, py - 0.01f, py + 0.16f, 22);

            // Footbridge-ish stepping stones across the narrow channel.
            for (int k = 0; k < 4; k++)
                QuadTop(m, ParkPath, pond.x - 1.1f + k * 0.62f, pond.x - 0.72f + k * 0.62f, pond.y - 5.8f, pond.y - 4.3f, py + 0.03f);
        }

        // ---------------- skate park ----------------

        static void BuildSkateMesh(MeshData m, float groundY)
        {
            float gy = groundY + 0.014f;
            // Plaza slab across the block interior with a 2 m grass moat.
            QuadTop(m, SkateConc, CassWorldLayout.SkateXMin + 2f, CassWorldLayout.SkateXMax - 2f,
                CassWorldLayout.SkateZMin + 2f, CassWorldLayout.SkateZMax - 2f, gy);

            Vector2 bc = CassWorldLayout.SkateBowlCentre;
            float bx = bc.x, bz = bc.y;
            const float rimR = 7.5f, rimOut = 8.3f, rimH = 1.3f;
            const int N = 24;

            // Sunken bowl: outer wall, flat coping rim, transition dish, flat floor.
            float[] profR = { rimR, 6.7f, 5.7f, 4.7f, 3.8f, 3.0f };
            float[] profY = { rimH, 0.78f, 0.42f, 0.20f, 0.12f, 0.10f };
            for (int i = 0; i < N; i++)
            {
                float a0 = (i / (float)N) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)N) * Mathf.PI * 2f;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                // Outer wall (outward facing), ground -> rim height.
                Vector3 wTop0 = new Vector3(bx + c0 * rimR, gy + rimH, bz + s0 * rimR);
                Vector3 wTop1 = new Vector3(bx + c1 * rimR, gy + rimH, bz + s1 * rimR);
                Vector3 wBot0 = new Vector3(bx + c0 * rimR, gy, bz + s0 * rimR);
                Vector3 wBot1 = new Vector3(bx + c1 * rimR, gy, bz + s1 * rimR);
                m.Quad(SkateConc, wBot0, wTop0, wTop1, wBot1);

                // Rim annulus (rimR .. rimOut) at rim height, upward facing.
                Vector3 rIn0 = new Vector3(bx + c0 * rimR, gy + rimH, bz + s0 * rimR);
                Vector3 rIn1 = new Vector3(bx + c1 * rimR, gy + rimH, bz + s1 * rimR);
                Vector3 rOut0 = new Vector3(bx + c0 * rimOut, gy + rimH, bz + s0 * rimOut);
                Vector3 rOut1 = new Vector3(bx + c1 * rimOut, gy + rimH, bz + s1 * rimOut);
                m.Quad(SkateMetal, rOut0, rIn0, rIn1, rOut1);

                // Transition dish rings.
                for (int k = 0; k < profR.Length - 1; k++)
                {
                    Vector3 a0v = new Vector3(bx + c0 * profR[k], gy + profY[k], bz + s0 * profR[k]);
                    Vector3 a1v = new Vector3(bx + c1 * profR[k], gy + profY[k], bz + s1 * profR[k]);
                    Vector3 b0v = new Vector3(bx + c0 * profR[k + 1], gy + profY[k + 1], bz + s0 * profR[k + 1]);
                    Vector3 b1v = new Vector3(bx + c1 * profR[k + 1], gy + profY[k + 1], bz + s1 * profR[k + 1]);
                    m.Quad(SkateConc, a0v, b0v, b1v, a1v);
                }
            }
            BuildDisc(m, SkateConc, bx, bz, 3.05f, gy + 0.10f, N);

            // Entry ramp on the west side: rises from the plaza over the outer
            // wall to the metal coping deck so the bowl can be ridden in and out.
            float rampRun = 3.4f;
            float rampX0 = bx - rimOut - rampRun, rampX1 = bx - rimOut;
            float rampZ0 = bz - 2.5f, rampZ1 = bz + 2.5f;
            RampWedgeX(m, SkateConc, rampX0, rampX1, rampZ0, rampZ1, gy, gy + rimH, true);

            // Quarter pipe on the north edge (rises toward +Z, faces the plaza).
            float[] qpZ = { 17.3f, 17.9f, 18.5f, 19.1f, 19.7f, 20.3f, 20.9f };
            float[] qpY = { 0.00f, 0.22f, 0.62f, 1.15f, 1.72f, 2.02f, 2.10f };
            float qx0 = -68f, qx1 = -48f;
            for (int k = 0; k < qpZ.Length - 1; k++)
            {
                Vector3 a = new Vector3(qx0, gy + qpY[k], qpZ[k]);
                Vector3 b = new Vector3(qx0, gy + qpY[k + 1], qpZ[k + 1]);
                Vector3 c = new Vector3(qx1, gy + qpY[k + 1], qpZ[k + 1]);
                Vector3 d = new Vector3(qx1, gy + qpY[k], qpZ[k]);
                m.Quad(SkateConc, a, b, c, d);
            }
            // Deck behind the coping, back wall, side walls and metal coping pipe.
            QuadTop(m, SkateConc, qx0, qx1, 20.9f, 22.2f, gy + 2.10f);
            Vector3 bkA = new Vector3(qx0, gy, 22.2f), bkB = new Vector3(qx1, gy, 22.2f);
            Vector3 bkT0 = new Vector3(qx0, gy + 2.10f, 22.2f), bkT1 = new Vector3(qx1, gy + 2.10f, 22.2f);
            m.Quad(SkateConc, bkA, bkT0, bkT1, bkB);
            // West side wall (+ end caps), both x faces.
            PolygonSideWall(m, SkateConc, qx0, true, qpZ, qpY, gy);
            PolygonSideWall(m, SkateConc, qx1, false, qpZ, qpY, gy);
            // Coping pipe along the lip.
            AxisBox(m, SkateMetal, qx0, qx1, gy + 1.98f, gy + 2.12f, 20.84f, 21.0f);

            // Street-course: funbox with sloped sides, parked on the east strip
            // clear of the bowl transition.
            float fx = -47.8f, fz = 12.2f;
            float fhx = 1.8f, fhz = 1.8f, fh = 0.55f;
            QuadTop(m, SkateConc, fx - fhx, fx + fhx, fz - fhz, fz + fhz, gy + fh);
            // Kick ramps either side (wedges sloping up to the box).
            RampWedge(m, SkateConc, fx - fhx, fx + fhx, fz - fhz - 1.5f, fz - fhz, gy, gy + fh, true);
            RampWedge(m, SkateConc, fx - fhx, fx + fhx, fz + fhz, fz + fhz + 1.5f, gy, gy + fh, false);
            AxisBox(m, SkateMetal, fx - fhx - 0.05f, fx + fhx + 0.05f, gy + fh, gy + fh + 0.06f, fz - 0.06f + fhz * 0.3f, fz + 0.06f + fhz * 0.3f);

            // Flat grind rail on the east side of the plaza.
            float rx = -47.2f;
            for (int k = 0; k < 2; k++)
            {
                float rz = -0.4f + k * 5.0f;
                AxisBox(m, SkateMetal, rx - 0.07f, rx + 0.07f, gy, gy + 0.52f, rz - 0.07f, rz + 0.07f);
            }
            AxisBox(m, SkateMetal, rx - 0.06f, rx + 0.06f, gy + 0.50f, gy + 0.62f, -0.7f, 4.9f);

            // Small stair set + hubba ledge on the south-west plaza. The ledge
            // used to run straight through the bowl; keep it beside the stairs,
            // outside the rim.
            for (int k = 0; k < 3; k++)
                AxisBox(m, SkateConc, -70.0f, -67.2f, gy, gy + 0.17f * (k + 1), -2.0f + k * 0.7f, -1.3f + k * 0.7f);
            AxisBox(m, SkateWood, -66.7f, -64.1f, gy, gy + 0.45f, -2.0f, -1.65f);
        }

        static void PolygonSideWall(MeshData m, int sub, float x, bool faceNegX, float[] pz, float[] py, float gy)
        {
            // Fills the wedge profile under a ramp with a vertical side wall facing +/-X.
            List<Vector3> poly = new List<Vector3>();
            for (int k = 0; k < pz.Length; k++) poly.Add(new Vector3(x, gy + py[k], pz[k]));
            // Close the polygon down to the ground along the back, then front.
            poly.Add(new Vector3(x, gy + py[pz.Length - 1], 22.2f));
            poly.Add(new Vector3(x, gy, 22.2f));
            poly.Add(new Vector3(x, gy, pz[0]));
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                if (faceNegX) m.Tri(sub, poly[0], poly[i], poly[i + 1]);
                else m.Tri(sub, poly[0], poly[i + 1], poly[i]);
            }
        }

        // Sloped ramp joining a low edge to an elevated edge; lowAtMinZ chooses which side is low.
        static void RampWedge(MeshData m, int sub, float x0, float x1, float z0, float z1, float yLow, float yHigh, bool lowAtMinZ)
        {
            float yA = lowAtMinZ ? yLow : yHigh;
            float yB = lowAtMinZ ? yHigh : yLow;
            Vector3 a = new Vector3(x0, yA, z0), b = new Vector3(x0, yB, z1);
            Vector3 c = new Vector3(x1, yB, z1), d = new Vector3(x1, yA, z0);
            if (lowAtMinZ) m.Quad(sub, a, b, c, d);
            else m.Quad(sub, b, c, d, a);
            // Side cheeks down to the slab.
            if (lowAtMinZ)
            {
                m.Tri(sub, new Vector3(x0, yLow, z0), new Vector3(x0, yLow, z1), new Vector3(x0, yHigh, z1));
                m.Tri(sub, new Vector3(x1, yLow, z0), new Vector3(x1, yHigh, z1), new Vector3(x1, yLow, z1));
            }
            else
            {
                m.Tri(sub, new Vector3(x0, yLow, z0), new Vector3(x0, yHigh, z0), new Vector3(x0, yLow, z1));
                m.Tri(sub, new Vector3(x1, yLow, z0), new Vector3(x1, yLow, z1), new Vector3(x1, yHigh, z0));
            }
        }

        static void BuildDisc(MeshData m, int sub, float cx, float cz, float r, float y, int segments)
        {
            Vector3 c = new Vector3(cx, y, cz);
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(cx + Mathf.Cos(a0) * r, y, cz + Mathf.Sin(a0) * r);
                Vector3 p1 = new Vector3(cx + Mathf.Cos(a1) * r, y, cz + Mathf.Sin(a1) * r);
                m.Tri(sub, c, p1, p0);
            }
        }

        // Downward-facing disc (normal -Y), used for bowl undersides seen from below.
        static void BuildDiscDown(MeshData m, int sub, float cx, float cz, float r, float y, int segments)
        {
            Vector3 c = new Vector3(cx, y, cz);
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(cx + Mathf.Cos(a0) * r, y, cz + Mathf.Sin(a0) * r);
                Vector3 p1 = new Vector3(cx + Mathf.Cos(a1) * r, y, cz + Mathf.Sin(a1) * r);
                m.Tri(sub, c, p0, p1);
            }
        }

        // Sloped ramp whose rise runs along X, with triangular cheeks down to the slab.
        static void RampWedgeX(MeshData m, int sub, float x0, float x1, float z0, float z1, float yLow, float yHigh, bool lowAtMinX)
        {
            float yA = lowAtMinX ? yLow : yHigh;
            float yB = lowAtMinX ? yHigh : yLow;
            Vector3 a = new Vector3(x0, yA, z0), b = new Vector3(x0, yA, z1);
            Vector3 c = new Vector3(x1, yB, z1), d = new Vector3(x1, yB, z0);
            m.Quad(sub, a, b, c, d);
            if (lowAtMinX)
            {
                m.Tri(sub, new Vector3(x0, yLow, z0), new Vector3(x1, yHigh, z0), new Vector3(x1, yLow, z0));
                m.Tri(sub, new Vector3(x0, yLow, z1), new Vector3(x1, yLow, z1), new Vector3(x1, yHigh, z1));
            }
            else
            {
                m.Tri(sub, new Vector3(x0, yHigh, z0), new Vector3(x1, yLow, z0), new Vector3(x0, yLow, z0));
                m.Tri(sub, new Vector3(x0, yHigh, z1), new Vector3(x0, yLow, z1), new Vector3(x1, yLow, z1));
            }
        }

        static void BuildCylinder(MeshData m, int sub, float cx, float cz, float r, float y0, float y1, int segments)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 b0 = new Vector3(cx + Mathf.Cos(a0) * r, y0, cz + Mathf.Sin(a0) * r);
                Vector3 b1 = new Vector3(cx + Mathf.Cos(a1) * r, y0, cz + Mathf.Sin(a1) * r);
                Vector3 t0 = new Vector3(cx + Mathf.Cos(a0) * r, y1, cz + Mathf.Sin(a0) * r);
                Vector3 t1 = new Vector3(cx + Mathf.Cos(a1) * r, y1, cz + Mathf.Sin(a1) * r);
                m.Quad(sub, b0, t0, t1, b1);
            }
        }

        // Tapered frustum: rBottom at y0, rTop at y1. Used for fountain stems,
        // spire finials and bowl undersides so nothing reads as a plain pipe.
        static void BuildFrustum(MeshData m, int sub, float cx, float cz, float rBottom, float rTop, float y0, float y1, int segments)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 b0 = new Vector3(cx + Mathf.Cos(a0) * rBottom, y0, cz + Mathf.Sin(a0) * rBottom);
                Vector3 b1 = new Vector3(cx + Mathf.Cos(a1) * rBottom, y0, cz + Mathf.Sin(a1) * rBottom);
                Vector3 t0 = new Vector3(cx + Mathf.Cos(a0) * rTop, y1, cz + Mathf.Sin(a0) * rTop);
                Vector3 t1 = new Vector3(cx + Mathf.Cos(a1) * rTop, y1, cz + Mathf.Sin(a1) * rTop);
                m.Quad(sub, b0, t0, t1, b1);
            }
        }

        static void BuildRingWall(MeshData m, int sub, float cx, float cz, float r, float y0, float y1, int segments)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 b0 = new Vector3(cx + Mathf.Cos(a0) * r, y0, cz + Mathf.Sin(a0) * r);
                Vector3 b1 = new Vector3(cx + Mathf.Cos(a1) * r, y0, cz + Mathf.Sin(a1) * r);
                Vector3 t0 = new Vector3(cx + Mathf.Cos(a0) * r, y1, cz + Mathf.Sin(a0) * r);
                Vector3 t1 = new Vector3(cx + Mathf.Cos(a1) * r, y1, cz + Mathf.Sin(a1) * r);
                m.Quad(sub, b0, t0, t1, b1);
            }
        }

        // ---------------- POI shells into BUILDINGS ----------------

        static void BuildPoiShell(MeshData bld, float groundY, int poi)
        {
            if (poi == CassWorldLayout.PoiDiner)
            {
                // Classic roadside diner on the north side of the lot, facing the street.
                AddBuilding(bld, groundY, 22f, 54.5f, 20f, 10f, 1, 4, 1);
                // Rooftop sign frame deck.
                AxisBox(bld, BldRoof, 13.5f, 30.5f, groundY + 4.1f, groundY + 4.26f, 49.4f, 52.6f);
            }
            else if (poi == CassWorldLayout.PoiGas)
            {
                // Forecourt kiosk at the back of the lot; canopy + pumps are props.
                AddBuilding(bld, groundY, 68f, 57f, 12f, 9f, 1, 1, 1);
            }
            else if (poi == CassWorldLayout.PoiMotel)
            {
                // L-shaped two-storey motel wrapping the south and west edges.
                AddBuilding(bld, groundY, 102f, -38f, 22f, 7f, 2, 2, 0);
                AddBuilding(bld, groundY, 94.5f, -26f, 7f, 16f, 2, 3, 2);
            }
            else if (poi == CassWorldLayout.PoiWaterTower)
            {
                // Small utility shed beside the tower.
                AddBuilding(bld, groundY, -105f, -263f, 8f, 6f, 1, 1, 2);
            }
        }

        // ---------------- props for parks, skate park, forest and POIs ----------------

        static void BuildExtraProps(MeshData m, float g)
        {
            // ---- central park planting + benches ----
            System.Random rng = new System.Random(Seed + 411);
            float px0 = CassWorldLayout.ParkXMin, px1 = CassWorldLayout.ParkXMax;
            float pz0 = CassWorldLayout.ParkZMin, pz1 = CassWorldLayout.ParkZMax;
            float mx = (px0 + px1) * 0.5f, mz = (pz0 + pz1) * 0.5f;
            Vector2 pond = CassWorldLayout.ParkPondCentre;
            int placed = 0;
            for (int attempt = 0; attempt < 160 && placed < 22; attempt++)
            {
                float x = Mathf.Lerp(px0 + 2.6f, px1 - 2.6f, (float)rng.NextDouble());
                float z = Mathf.Lerp(pz0 + 2.6f, pz1 - 2.6f, (float)rng.NextDouble());
                bool onPath = (Mathf.Abs(x - mx) < 2.6f) || (Mathf.Abs(z - mz) < 2.6f);
                bool onRing = (x < px0 + 8f || x > px1 - 8f || z < pz0 + 8f || z > pz1 - 8f);
                float dFountain = Vector2.Distance(new Vector2(x, z), new Vector2(mx, mz));
                float dPond = Vector2.Distance(new Vector2(x, z), pond);
                if (onPath || onRing || dFountain < 4.3f || dPond < 7.0f) continue;
                AddTree(m, x, z, g + 0.012f, rng);
                placed++;
            }
            // Benches around the fountain and pond edge.
            AddBench(m, mx - 4.2f, mz + 1.1f, g + 0.02f);
            AddBench(m, mx + 4.2f, mz - 1.1f, g + 0.02f);
            AddBench(m, pond.x + 0.6f, pond.y + 6.6f, g + 0.02f);
            AddBench(m, pond.x - 6.9f, pond.y - 0.4f, g + 0.02f);
            AddBin(m, mx - 4.2f, mz - 0.5f, g + 0.02f);
            AddBin(m, pond.x + 0.6f, pond.y + 7.3f, g + 0.02f);
            AddStreetLight(m, px0 + 3.0f, pz0 + 3.0f, g, 1, 1);
            AddStreetLight(m, px1 - 3.0f, pz0 + 3.0f, g, -1, 1);
            AddStreetLight(m, px0 + 3.0f, pz1 - 3.0f, g, 1, -1);
            AddStreetLight(m, px1 - 3.0f, pz1 - 3.0f, g, -1, -1);

            // ---- skate park: block letter sign + park benches outside the bowls ----
            AddPylonSign(m, PrLamp, g + 0.02f, -52.0f, 21.5f, g + 6.2f, 0.24f, 6.5f, 0.05f, "SKATE", false);
            AddBench(m, -70.6f, 8.5f, g + 0.02f);
            AddBin(m, -70.6f, 7.7f, g + 0.02f);
            AddBench(m, -45.4f, -1.6f, g + 0.02f);
            AddStreetLight(m, -70.6f, 21.0f, g, 1, -1);
            AddStreetLight(m, -45.4f, 21.0f, g, -1, -1);

            // ---- forest: dense trees, clearing cabin, sign at the road mouth ----
            System.Random frng = new System.Random(CassWorldLayout.ForestSeed);
            float fx0 = CassWorldLayout.ForestXMin, fx1 = CassWorldLayout.ForestXMax;
            float fz0 = CassWorldLayout.ForestZMin, fz1 = CassWorldLayout.ForestZMax;
            Vector2 clearing = CassWorldLayout.ForestClearingCentre;
            int trees = 0;
            for (int attempt = 0; attempt < CassWorldLayout.ForestTreeCount * 2 && trees < CassWorldLayout.ForestTreeCount; attempt++)
            {
                float x = Mathf.Lerp(fx0 + 6f, fx1 - 6f, (float)frng.NextDouble());
                float z = Mathf.Lerp(fz0 + 6f, fz1 - 6f, (float)frng.NextDouble());
                if (CassWorldLayout.NearForestTrack(x, z, 6.8f)) continue;
                if (Vector2.Distance(new Vector2(x, z), clearing) < 19f) continue;
                if (x > CassWorldLayout.OffroadXMin - 4f && x < CassWorldLayout.OffroadXMax + 4f &&
                    z > CassWorldLayout.OffroadZMin - 4f && z < CassWorldLayout.OffroadZMax + 4f) continue;
                AddTree(m, x, z, g, frng);
                trees++;
            }
            // Cabin at the clearing (log walls, dark roof, porch posts).
            float cabX = clearing.x + 4.5f, cabZ = clearing.y + 1.5f;
            float cabW = 7.6f, cabD = 5.4f, cabH = 3.0f;
            PropBox(m, PrWood, cabX, cabZ, g, g + cabH, cabW, cabD);
            // Gable roof from two tilted slabs approximated by stepped boxes.
            PropBox(m, PrBlack, cabX, cabZ, g + cabH, g + cabH + 0.22f, cabW + 0.8f, cabD + 0.8f);
            PropBox(m, PrBlack, cabX, cabZ, g + cabH + 0.22f, g + cabH + 0.72f, cabW * 0.62f, cabD + 0.5f);
            PropBox(m, PrBlack, cabX, cabZ, g + cabH + 0.72f, g + cabH + 1.12f, cabW * 0.26f, cabD + 0.3f);
            // Door + two windows on the south face.
            PropBox(m, PrBlack, cabX - 0.4f, cabZ - cabD * 0.5f - 0.03f, g, g + 1.85f, 1.0f, 0.08f);
            PropBox(m, PrLamp, cabX + 2.0f, cabZ - cabD * 0.5f - 0.03f, g + 1.1f, g + 2.1f, 1.1f, 0.08f);
            PropBox(m, PrLamp, cabX - 2.8f, cabZ - cabD * 0.5f - 0.03f, g + 1.1f, g + 2.1f, 1.1f, 0.08f);
            // Chimney.
            PropBox(m, PrConc, cabX + 2.2f, cabZ + 1.2f, g + cabH, g + cabH + 2.3f, 0.7f, 0.7f);
            // Picnic table + fire ring.
            PropBox(m, PrWood, clearing.x - 3.5f, clearing.y - 2.5f, g + 0.72f, g + 0.80f, 2.0f, 0.9f);
            PropBox(m, PrWood, clearing.x - 3.5f, clearing.y - 2.5f, g, g + 0.72f, 0.18f, 0.7f);
            AddStreetLight(m, clearing.x - 8f, clearing.y + 4f, g, 1, 0);
            AddPylonSign(m, PrWood, g, 133.5f, 79.8f, g + 6.0f, 0.27f, 9.0f, 0.06f, "FOREST", false);

            // ---- diner: roof sign + parking stop posts ----
            float dinerRoof = g + 4.26f;
            PropBox(m, PrMetal, 15.5f, 50.9f, dinerRoof, dinerRoof + 2.7f, 0.14f, 0.14f);
            PropBox(m, PrMetal, 28.5f, 50.9f, dinerRoof, dinerRoof + 2.7f, 0.14f, 0.14f);
            PropBox(m, PrMetal, 22f, 50.8f, dinerRoof + 0.5f, dinerRoof + 2.7f, 15.0f, 0.20f);
            PropBox(m, PrSign, 22f, 50.68f, dinerRoof + 0.5f, dinerRoof + 0.62f, 15.1f, 0.06f);
            PropBox(m, PrSign, 22f, 50.68f, dinerRoof + 2.58f, dinerRoof + 2.70f, 15.1f, 0.06f);
            AddSignText(m, PrLamp, 22f, dinerRoof + 2.55f, 50.55f, 50.62f, "DINER", 0.28f);
            for (int k = 0; k < 5; k++)
                PropBox(m, PrConc, 13.2f + k * 4.2f, 41.6f, g, g + 0.22f, 2.2f, 0.28f);
            AddStreetLight(m, 10.5f, 38.5f, g, 1, 1);
            AddStreetLight(m, 33.5f, 38.5f, g, -1, 1);
            AddTree(m, 11.5f, 60.5f, g, rng);
            AddTree(m, 32.5f, 60.5f, g, rng);

            // ---- gas station: canopy, pumps and price pylon ----
            float gasCx = 56.5f, gasCz = 47f;
            for (int cx = -1; cx <= 1; cx += 2)
            for (int cz = -1; cz <= 1; cz += 2)
                PropBox(m, PrMetal, gasCx + cx * 3.4f, gasCz + cz * 2.6f, g, g + 5.0f, 0.34f, 0.34f);
            PropBox(m, PrWhite, gasCx, gasCz, g + 5.0f, g + 5.55f, 11.4f, 8.2f);
            PropBox(m, PrSign, gasCx, gasCz - 4.12f, g + 5.05f, g + 5.55f, 11.5f, 0.10f);
            PropBox(m, PrSign, gasCx, gasCz + 4.12f, g + 5.05f, g + 5.55f, 11.5f, 0.10f);
            for (int k = 0; k < 2; k++)
            {
                float px = gasCx - 2.2f + k * 4.4f;
                PropBox(m, PrConc, px, gasCz, g, g + 0.18f, 1.1f, 4.6f);
                for (int p = 0; p < 2; p++)
                {
                    float pz = gasCz - 1.4f + p * 2.8f;
                    PropBox(m, PrSign, px, pz, g + 0.18f, g + 1.58f, 0.72f, 0.48f);
                    PropBox(m, PrBlack, px, pz - 0.26f, g + 1.06f, g + 1.44f, 0.56f, 0.06f);
                }
            }
            AddPylonSign(m, PrLamp, g, 69.5f, 38.8f, g + 6.8f, 0.28f, 8.0f, 0.07f, "FUEL", true);

            // ---- motel: neon roadside sign + parking stops ----
            AddPylonSign(m, PrLamp, g, 109.5f, -19.2f, g + 7.4f, 0.29f, 8.5f, 0.07f, "MOTEL", true);
            for (int k = 0; k < 4; k++)
                PropBox(m, PrConc, 100.0f + k * 2.8f, -18.9f, g, g + 0.20f, 2.2f, 0.26f);

            // ---- water tower: four legs, cross braces, tank, conical roof ----
            float wx = -98f, wz = -270f;
            float legSpread = 3.3f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float lx = wx + sx * legSpread, lz = wz + sz * legSpread;
                PropBox(m, PrMetal, lx, lz, g, g + 15.0f, 0.34f, 0.34f);
            }
            for (int lvl = 0; lvl < 3; lvl++)
            {
                float y0 = g + 4.2f + lvl * 4.2f, y1 = y0 + 0.22f;
                PropBox(m, PrMetal, wx, wz - legSpread, y0, y1, legSpread * 2f, 0.16f);
                PropBox(m, PrMetal, wx, wz + legSpread, y0, y1, legSpread * 2f, 0.16f);
                PropBox(m, PrMetal, wx - legSpread, wz, y0, y1, 0.16f, legSpread * 2f);
                PropBox(m, PrMetal, wx + legSpread, wz, y0, y1, 0.16f, legSpread * 2f);
            }
            // Tank as a 12-sided drum + conical cap, drawn as faceted boxes around a centre.
            const int tankSides = 12;
            float tankR = 4.6f, tankY0 = g + 15.0f, tankY1 = g + 19.6f;
            BuildCylinder(m, PrSilver, wx, wz, tankR, tankY0, tankY1, tankSides);
            BuildDisc(m, PrMetal, wx, wz, tankR + 0.12f, tankY0, tankSides);
            BuildDisc(m, PrMetal, wx, wz, tankR + 0.12f, tankY1, tankSides);
            Vector3 apex = new Vector3(wx, g + 21.9f, wz);
            for (int i = 0; i < tankSides; i++)
            {
                float a0 = (i / (float)tankSides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)tankSides) * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(wx + Mathf.Cos(a0) * tankR, tankY1, wz + Mathf.Sin(a0) * tankR);
                Vector3 p1 = new Vector3(wx + Mathf.Cos(a1) * tankR, tankY1, wz + Mathf.Sin(a1) * tankR);
                m.Tri(PrMetal, p0, apex, p1);
            }
            // Lightning rod.
            PropBox(m, PrMetal, wx, wz, g + 21.8f, g + 24.4f, 0.12f, 0.12f);
            PropBox(m, PrSign, wx, wz, g + 17.6f, g + 18.2f, 1.0f, 1.0f);
        }

        // Freestanding pylon sign facing -Z: two posts, dark panel, lit block text.
        static void AddPylonSign(MeshData m, int textSub, float g, float x, float z, float topY, float pix,
            float panelW, float panelT, string text, bool doubleSided)
        {
            float panelH = pix * 7f + 0.5f;
            float y0 = topY - panelH;
            // Fit the block text inside the panel on both axes so long names stay on the board.
            float denom = Mathf.Max(1f, text.Length * 6.35f - 1.35f);
            float margin = Mathf.Min(0.45f, panelW * 0.14f);
            float fitPix = Mathf.Min(pix, (panelW - margin * 2f) / denom);
            fitPix = Mathf.Min(fitPix, (panelH - 0.32f) / 7f);
            float textTop = y0 + (panelH + fitPix * 7f) * 0.5f;
            PropBox(m, PrMetal, x - panelW * 0.36f, z, g, y0 + 0.2f, 0.18f, 0.18f);
            PropBox(m, PrMetal, x + panelW * 0.36f, z, g, y0 + 0.2f, 0.18f, 0.18f);
            PropBox(m, PrMetal, x, z, y0, topY, panelW, panelT);
            PropBox(m, PrSign, x, z - panelT * 0.5f - 0.02f, y0, y0 + 0.09f, panelW + 0.1f, 0.05f);
            PropBox(m, PrSign, x, z - panelT * 0.5f - 0.02f, topY - 0.09f, topY, panelW + 0.1f, 0.05f);
            AddSignText(m, textSub, x, textTop, z - panelT * 0.5f - 0.085f, z - panelT * 0.5f - 0.045f, text, fitPix);
            if (doubleSided)
            {
                AddSignText(m, textSub, x, textTop, z + panelT * 0.5f + 0.045f, z + panelT * 0.5f + 0.085f, text, fitPix);
            }
        }
    }
}
