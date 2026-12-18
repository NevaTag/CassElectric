using System;
using System.Collections.Generic;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    // Street dressing baked into the PROPS child of Map. Everything here is
    // deterministic (fixed seed) and placed against CassWorldLayout so a road move
    // carries its lamps, trees, benches and parked cars with it.
    //
    // Submesh order matches propMats in CassEnvironmentBuilder.Build().
    public static partial class CassEnvironmentBuilder
    {
        const int PropSubCount = 9;
        const int PrMetal = 0, PrLamp = 1, PrConc = 2, PrWood = 3, PrLeaf = 4,
                  PrSign = 5, PrCar = 6, PrGlass = 7, PrCar2 = 8;

        // Keep props out of the spawn lot so the garage exit and front door stay clear.
        static bool InSpawnLot(float x, float z, float pad)
        {
            return x > CassSpawnLayout.BlockMinX - pad && x < CassSpawnLayout.BlockMaxX + pad &&
                   z > CassSpawnLayout.BlockMinZ - pad && z < CassSpawnLayout.BlockMaxZ + pad;
        }

        static bool NearRoadX(float x, float clear)
        {
            for (int i = 0; i < RoadX.Length; i++)
                if (Mathf.Abs(x - RoadX[i]) < clear) return true;
            return false;
        }

        static bool NearRoadZ(float z, float clear)
        {
            for (int j = 0; j < RoadZ.Length; j++)
                if (Mathf.Abs(z - RoadZ[j]) < clear) return true;
            return false;
        }

        static bool InCityCore(float x, float z)
        {
            return x > -40f && x < 44f && z > -52f && z < 32f;
        }

        // Oriented box: local +X runs along `right`, local +Z along `fwd`.
        static void YBox(MeshData m, int sub, Vector3 origin, Vector3 right, Vector3 fwd,
            float lx, float lz, float y0, float y1, float sx, float sz, bool bottom = false)
        {
            Vector3 c = origin + right * lx + fwd * lz;
            c.y = (y0 + y1) * 0.5f;
            Box(m, sub, c, right, fwd, sx * 0.5f, sz * 0.5f, (y1 - y0) * 0.5f, bottom);
        }

        static void YawAxes(float yawDeg, out Vector3 right, out Vector3 fwd)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            float s = Mathf.Sin(rad), c = Mathf.Cos(rad);
            right = new Vector3(c, 0f, -s);
            fwd = new Vector3(s, 0f, c);
        }

        static void PropBox(MeshData m, int sub, float cx, float cz, float y0, float y1, float sx, float sz)
        {
            Box(m, sub, new Vector3(cx, (y0 + y1) * 0.5f, cz), Vector3.right, Vector3.forward,
                sx * 0.5f, sz * 0.5f, (y1 - y0) * 0.5f, false);
        }

        // ---------------- street light ----------------
        // pole at (x, z); `towardX` / `towardZ` is the unit direction the arm
        // reaches over the road (exactly one is non-zero).
        static void AddStreetLight(MeshData m, float x, float z, float g, int towardX, int towardZ)
        {
            if (InSpawnLot(x, z, 0.9f)) return;
            PropBox(m, PrConc, x, z, g, g + 0.34f, 0.36f, 0.36f);
            PropBox(m, PrMetal, x, z, g + 0.30f, g + 5.86f, 0.15f, 0.15f);

            float tipX = towardX * 1.22f, tipZ = towardZ * 1.22f;
            float armLen = 1.26f;
            float armX = towardX != 0 ? x + tipX * 0.5f : x;
            float armZ = towardZ != 0 ? z + tipZ * 0.5f : z;
            PropBox(m, PrMetal, armX, armZ, g + 5.70f, g + 5.80f,
                towardX != 0 ? armLen : 0.11f, towardZ != 0 ? armLen : 0.11f);

            float hx = x + tipX, hz = z + tipZ;
            PropBox(m, PrLamp, hx, hz, g + 5.54f, g + 5.68f,
                towardX != 0 ? 0.62f : 0.28f, towardZ != 0 ? 0.62f : 0.28f);
        }

        // ---------------- tree ----------------
        static void AddTree(MeshData m, float x, float z, float g, System.Random rng)
        {
            if (InSpawnLot(x, z, 1.6f)) return;
            float h = Rand(rng, 3.6f, 4.9f);
            PropBox(m, PrWood, x, z, g, g + h * 0.62f, 0.17f, 0.17f);
            float crown = Rand(rng, 1.7f, 2.35f);
            float y0 = g + h * 0.46f;
            Box(m, PrLeaf, new Vector3(x, y0 + h * 0.36f, z), Vector3.right, Vector3.forward,
                crown * 0.5f, crown * 0.5f, h * 0.38f, true);
            Box(m, PrLeaf, new Vector3(x, y0 + h * 0.72f, z), Vector3.right, Vector3.forward,
                crown * 0.34f, crown * 0.34f, h * 0.24f, true);
        }

        // ---------------- bench + bin ----------------
        static void AddBench(MeshData m, float x, float z, float g)
        {
            if (InSpawnLot(x, z, 1.2f)) return;
            const float len = 1.45f, dep = 0.48f;
            // Seat slats.
            PropBox(m, PrWood, x, z, g + 0.40f, g + 0.46f, dep, len);
            // Backrest on the block side (+X).
            PropBox(m, PrWood, x + 0.26f, z, g + 0.58f, g + 0.86f, 0.07f, len);
            // Legs.
            PropBox(m, PrMetal, x, z - len * 0.40f, g, g + 0.40f, dep * 0.8f, 0.08f);
            PropBox(m, PrMetal, x, z + len * 0.40f, g, g + 0.40f, dep * 0.8f, 0.08f);
        }

        static void AddBin(MeshData m, float x, float z, float g)
        {
            if (InSpawnLot(x, z, 1.2f)) return;
            PropBox(m, PrMetal, x, z, g, g + 0.78f, 0.42f, 0.42f);
            PropBox(m, PrMetal, x, z, g + 0.78f, g + 0.84f, 0.48f, 0.48f);
            PropBox(m, PrConc, x, z, g, g + 0.06f, 0.50f, 0.50f);
        }

        // ---------------- fire hydrant ----------------
        static void AddHydrant(MeshData m, float x, float z, float g)
        {
            if (InSpawnLot(x, z, 1.2f)) return;
            PropBox(m, PrSign, x, z, g, g + 0.62f, 0.20f, 0.20f);
            PropBox(m, PrSign, x, z, g + 0.62f, g + 0.76f, 0.26f, 0.26f);
            PropBox(m, PrMetal, x, z, g + 0.56f, g + 0.66f, 0.42f, 0.16f);
        }

        // ---------------- traffic light ----------------
        static void AddTrafficLight(MeshData m, float x, float z, float g, int faceX, int faceZ)
        {
            if (InSpawnLot(x, z, 1.4f)) return;
            PropBox(m, PrConc, x, z, g, g + 0.30f, 0.34f, 0.34f);
            PropBox(m, PrMetal, x, z, g + 0.28f, g + 4.36f, 0.15f, 0.15f);

            float hx = x + faceX * 0.04f, hz = z + faceZ * 0.04f;
            PropBox(m, PrMetal, hx, hz, g + 4.32f, g + 5.44f, 0.34f, 0.34f);
            float lx = hx + faceX * 0.19f, lz = hz + faceZ * 0.19f;
            float w = 0.21f;
            PropBox(m, PrSign, lx, lz, g + 5.14f, g + 5.34f, faceX != 0 ? 0.04f : w, faceZ != 0 ? 0.04f : w);
            PropBox(m, PrLamp, lx, lz, g + 4.84f, g + 5.04f, faceX != 0 ? 0.04f : w, faceZ != 0 ? 0.04f : w);
            PropBox(m, PrMetal, lx, lz, g + 4.54f, g + 4.74f, faceX != 0 ? 0.04f : w, faceZ != 0 ? 0.04f : w);
        }

        // ---------------- parked car ----------------
        static void AddCar(MeshData m, float cx, float cz, float yaw, float g, int bodySub)
        {
            Vector3 right, fwd;
            YawAxes(yaw, out right, out fwd);
            Vector3 o = new Vector3(cx, 0f, cz);

            // Body + sill.
            YBox(m, bodySub, o, right, fwd, 0f, 0f, g + 0.30f, g + 1.00f, 1.84f, 4.28f);
            // Glass cabin with a painted roof cap.
            YBox(m, PrGlass, o, right, fwd, 0f, -0.16f, g + 1.00f, g + 1.56f, 1.66f, 2.42f);
            YBox(m, bodySub, o, right, fwd, 0f, -0.16f, g + 1.56f, g + 1.64f, 1.56f, 2.14f);
            // Wheels.
            float wx = 0.92f, wz = 1.34f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                YBox(m, PrMetal, o, right, fwd, sx * wx * 0.86f, sz * wz, g, g + 0.62f, 0.24f, 0.62f, true);
            // Headlights on the nose (-Z local), tail lights on the back (+Z local).
            YBox(m, PrLamp, o, right, fwd, -0.62f, -2.15f, g + 0.68f, g + 0.84f, 0.34f, 0.06f);
            YBox(m, PrLamp, o, right, fwd, 0.62f, -2.15f, g + 0.68f, g + 0.84f, 0.34f, 0.06f);
            YBox(m, PrSign, o, right, fwd, -0.62f, 2.15f, g + 0.68f, g + 0.84f, 0.34f, 0.06f);
            YBox(m, PrSign, o, right, fwd, 0.62f, 2.15f, g + 0.68f, g + 0.84f, 0.34f, 0.06f);
        }

        // ---------------- build ----------------
        static void BuildProps(MeshData m, float groundY)
        {
            System.Random rng = new System.Random(Seed + 91);
            float g = groundY;

            float xLo = RoadX[0], xHi = RoadX[RoadX.Length - 1];
            float zLo = RoadZ[0], zHi = RoadZ[RoadZ.Length - 1];

            // ---- street lights: both kerbs of every road, staggered ----
            const float lampStep = 36f;
            for (int i = 0; i < RoadX.Length; i++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = RoadX[i] + side * (RoadHalf + 1.05f);
                    // Arm reaches back over the asphalt.
                    int towardX = -side;
                    float zStart = zLo + 16f + (side > 0 ? lampStep * 0.5f : 0f);
                    for (float z = zStart; z <= zHi - 12f; z += lampStep)
                    {
                        if (NearRoadZ(z, 10.5f)) continue;
                        AddStreetLight(m, x, z, g, towardX, 0);
                    }
                }
            }
            for (int j = 0; j < RoadZ.Length; j++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = RoadZ[j] + side * (RoadHalf + 1.05f);
                    int towardZ = -side;
                    float xStart = xLo + 16f + (side > 0 ? lampStep * 0.5f : 0f);
                    for (float x = xStart; x <= xHi - 12f; x += lampStep)
                    {
                        if (NearRoadX(x, 10.5f)) continue;
                        AddStreetLight(m, x, z, g, 0, towardZ);
                    }
                }
            }

            // ---- street trees in the yard strip, skipping the city core ----
            const float treeStep = 27f;
            for (int i = 0; i < RoadX.Length; i++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = RoadX[i] + side * (RoadHalf + SidewalkW + 0.78f);
                    float zStart = zLo + 22f + (side > 0 ? treeStep * 0.5f : 0f);
                    for (float z = zStart; z <= zHi - 14f; z += treeStep)
                    {
                        if (NearRoadZ(z, 12f)) continue;
                        if (InCityCore(x, z)) continue;
                        AddTree(m, x, z, g, rng);
                    }
                }
            }
            for (int j = 0; j < RoadZ.Length; j++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = RoadZ[j] + side * (RoadHalf + SidewalkW + 0.78f);
                    float xStart = xLo + 22f + (side > 0 ? treeStep * 0.5f : 0f);
                    for (float x = xStart; x <= xHi - 14f; x += treeStep)
                    {
                        if (NearRoadX(x, 12f)) continue;
                        if (InCityCore(x, z)) continue;
                        AddTree(m, x, z, g, rng);
                    }
                }
            }

            // ---- benches, bins and hydrants on the pavement ring ----
            for (int i = 0; i < RoadX.Length; i++)
            {
                for (int j = 0; j < RoadZ.Length; j++)
                {
                    // Corner square of the block south-east of intersection (i, j).
                    float cx = RoadX[i] + RoadHalf + 1.05f;
                    float cz = RoadZ[j] + RoadHalf + 1.05f;
                    AddBench(m, cx, cz + 0.35f, g);
                    AddBin(m, cx, cz - 0.62f, g);
                }
            }

            const float hydrantStep = 58f;
            for (int i = 0; i < RoadX.Length; i++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = RoadX[i] + side * (RoadHalf + 0.55f);
                    float zStart = zLo + 24f + (side > 0 ? hydrantStep * 0.5f : 0f);
                    for (float z = zStart; z <= zHi - 14f; z += hydrantStep)
                    {
                        if (NearRoadZ(z, 11f)) continue;
                        AddHydrant(m, x, z, g);
                    }
                }
            }

            // ---- traffic lights on the four city intersections ----
            for (int i = 0; i < RoadX.Length; i++)
            {
                float xr = RoadX[i];
                if (xr < -38.1f || xr > 42.1f) continue;
                for (int j = 0; j < RoadZ.Length; j++)
                {
                    float zr = RoadZ[j];
                    if (zr < -50.1f || zr > 30.1f) continue;
                    AddTrafficLight(m, xr + RoadHalf + 1.15f, zr - RoadHalf - 1.15f, g, 0, 0);
                    AddTrafficLight(m, xr - RoadHalf - 1.15f, zr + RoadHalf + 1.15f, g, 0, 0);
                }
            }

            // ---- parked cars on block shoulders ----
            for (int i = 0; i < RoadX.Length - 1; i++)
            for (int j = 0; j < RoadZ.Length - 1; j++)
            {
                float bx0 = RoadX[i] + RoadHalf, bx1 = RoadX[i + 1] - RoadHalf;
                float bz0 = RoadZ[j] + RoadHalf, bz1 = RoadZ[j + 1] - RoadHalf;
                bool city = CassWorldLayout.IsCityBlock(bx0, bx1, bz0, bz1);
                float chance = city ? 0.78f : 0.15f;

                // West shoulder (road RoadX[i]) and east shoulder (road RoadX[i+1]).
                for (int e = 0; e < 4; e++)
                {
                    if (rng.NextDouble() > chance) continue;
                    int body = rng.NextDouble() < 0.35 ? PrCar2 : PrCar;

                    if (e == 0) // west shoulder, parallel to a N-S road
                    {
                        float x = RoadX[i] + RoadHalf - 1.32f;
                        float z = Rand(rng, bz0 + 3.4f, bz1 - 3.4f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 0f, g, body);
                    }
                    else if (e == 1) // east shoulder
                    {
                        float x = RoadX[i + 1] - RoadHalf + 1.32f;
                        float z = Rand(rng, bz0 + 3.4f, bz1 - 3.4f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 0f, g, body);
                    }
                    else if (e == 2) // south shoulder, parallel to an E-W road
                    {
                        float z = RoadZ[j] + RoadHalf - 1.32f;
                        float x = Rand(rng, bx0 + 3.6f, bx1 - 3.6f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 90f, g, body);
                    }
                    else // north shoulder
                    {
                        float z = RoadZ[j + 1] - RoadHalf + 1.32f;
                        float x = Rand(rng, bx0 + 3.6f, bx1 - 3.6f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 90f, g, body);
                    }
                }
            }
        }
    }
}
