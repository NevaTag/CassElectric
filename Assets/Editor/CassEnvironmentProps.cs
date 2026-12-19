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
        const int PropSubCount = 18;
        const int PrMetal = 0, PrLamp = 1, PrConc = 2, PrWood = 3, PrLeaf = 4,
                  PrSign = 5, PrCar = 6, PrGlass = 7, PrCar2 = 8,
                  PrTyre = 9, PrChrome = 10, PrWhite = 11, PrBlack = 12, PrSilver = 13,
                  PrBlue = 14, PrGreen = 15, PrYellow = 16, PrOrange = 17;

        // Paint submeshes for parked / traffic cars (all ENV_PROP_CAR* / ENV_PROP_*).
        static readonly int[] CarPaintSubs =
        {
            PrCar, PrCar2, PrWhite, PrBlack, PrSilver, PrBlue, PrGreen, PrYellow, PrOrange
        };

        enum CarModel { Sedan, Hatch, Pickup, Van, Sports, Classic }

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

        static bool InDealershipLot(float x, float z, float pad)
        {
            return x > CassWorldLayout.DealershipXMin - pad && x < CassWorldLayout.DealershipXMax + pad &&
                   z > CassWorldLayout.DealershipZMin - pad && z < CassWorldLayout.DealershipZMax + pad;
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

        // ---------------- car (6 body styles, painted body, chrome/tyre trim) ----------------
        static void AddWheel(MeshData m, Vector3 o, Vector3 right, Vector3 fwd, float lx, float lz,
            float g, float dia, float width, int hubSub)
        {
            YBox(m, PrTyre, o, right, fwd, lx, lz, g, g + dia, width, dia, true);
            YBox(m, hubSub, o, right, fwd, lx, lz, g + dia * 0.26f, g + dia * 0.74f, width + 0.03f, dia * 0.44f);
        }

        static void AddBumper(MeshData m, int sub, Vector3 o, Vector3 right, Vector3 fwd,
            float lz, float g, float y, float w, float h)
        {
            YBox(m, sub, o, right, fwd, 0f, lz, g + y - h * 0.5f, g + y + h * 0.5f, w, 0.15f);
        }

        static void AddLamps(MeshData m, Vector3 o, Vector3 right, Vector3 fwd, float g,
            float lzFront, float lzRear, float lx, float yFront0, float yFront1,
            float yRear0, float yRear1, float w)
        {
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                YBox(m, PrLamp, o, right, fwd, sgn * lx, lzFront, g + yFront0, g + yFront1, w, 0.06f);
                YBox(m, PrSign, o, right, fwd, sgn * lx, lzRear, g + yRear0, g + yRear1, w, 0.06f);
            }
        }

        static void AddCar(MeshData m, float cx, float cz, float yaw, float g, CarModel model, int paintSub)
        {
            Vector3 right, fwd;
            YawAxes(yaw, out right, out fwd);
            Vector3 o = new Vector3(cx, 0f, cz);

            switch (model)
            {
                case CarModel.Hatch:
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.30f, g + 0.96f, 1.76f, 3.90f);
                    YBox(m, PrGlass, o, right, fwd, 0f, 0.22f, g + 0.96f, g + 1.50f, 1.58f, 2.35f);
                    YBox(m, paintSub, o, right, fwd, 0f, 0.22f, g + 1.50f, g + 1.58f, 1.48f, 2.15f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddWheel(m, o, right, fwd, sx * 0.83f, sz * 1.24f, g, 0.62f, 0.22f, PrChrome);
                    AddBumper(m, PrChrome, o, right, fwd, -1.98f, g, 0.50f, 1.80f, 0.15f);
                    AddBumper(m, PrChrome, o, right, fwd, 1.98f, g, 0.50f, 1.80f, 0.15f);
                    AddLamps(m, o, right, fwd, g, -1.975f, 1.975f, 0.58f, 0.72f, 0.86f, 0.76f, 0.92f, 0.36f);
                    YBox(m, PrBlack, o, right, fwd, 0f, -1.975f, g + 0.60f, g + 0.74f, 0.62f, 0.05f);
                    YBox(m, PrWhite, o, right, fwd, 0f, -2.06f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrWhite, o, right, fwd, 0f, 2.06f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrBlack, o, right, fwd, -0.93f, -0.80f, g + 1.02f, g + 1.14f, 0.16f, 0.10f);
                    YBox(m, PrBlack, o, right, fwd, 0.93f, -0.80f, g + 1.02f, g + 1.14f, 0.16f, 0.10f);
                    break;

                case CarModel.Pickup:
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.40f, g + 1.02f, 1.94f, 5.35f);
                    YBox(m, PrBlack, o, right, fwd, 0f, 1.55f, g + 1.02f, g + 1.05f, 1.62f, 2.00f);
                    YBox(m, paintSub, o, right, fwd, -0.86f, 1.55f, g + 1.02f, g + 1.18f, 0.12f, 2.20f);
                    YBox(m, paintSub, o, right, fwd, 0.86f, 1.55f, g + 1.02f, g + 1.18f, 0.12f, 2.20f);
                    YBox(m, paintSub, o, right, fwd, 0f, 2.55f, g + 1.02f, g + 1.18f, 1.84f, 0.12f);
                    YBox(m, PrGlass, o, right, fwd, 0f, -0.55f, g + 1.02f, g + 1.62f, 1.78f, 1.75f);
                    YBox(m, paintSub, o, right, fwd, 0f, -0.55f, g + 1.62f, g + 1.70f, 1.66f, 1.60f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddWheel(m, o, right, fwd, sx * 0.90f, sz * 1.68f, g, 0.72f, 0.28f, PrChrome);
                    AddBumper(m, PrChrome, o, right, fwd, -2.62f, g, 0.62f, 1.98f, 0.20f);
                    AddBumper(m, PrChrome, o, right, fwd, 2.62f, g, 0.62f, 1.98f, 0.20f);
                    AddLamps(m, o, right, fwd, g, -2.665f, 2.665f, 0.66f, 0.80f, 0.96f, 0.80f, 0.98f, 0.38f);
                    YBox(m, PrBlack, o, right, fwd, 0f, -2.665f, g + 0.72f, g + 0.94f, 0.80f, 0.06f);
                    YBox(m, PrWhite, o, right, fwd, 0f, 2.72f, g + 0.54f, g + 0.66f, 0.42f, 0.03f);
                    YBox(m, PrBlack, o, right, fwd, -1.04f, -1.45f, g + 1.10f, g + 1.24f, 0.18f, 0.10f);
                    YBox(m, PrBlack, o, right, fwd, 1.04f, -1.45f, g + 1.10f, g + 1.24f, 0.18f, 0.10f);
                    break;

                case CarModel.Van:
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.36f, g + 1.22f, 1.98f, 5.00f);
                    YBox(m, PrGlass, o, right, fwd, 0f, 0.15f, g + 1.22f, g + 1.74f, 1.88f, 4.50f);
                    YBox(m, paintSub, o, right, fwd, 0f, 0.15f, g + 1.74f, g + 2.06f, 1.82f, 4.56f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddWheel(m, o, right, fwd, sx * 0.90f, sz * 1.62f, g, 0.70f, 0.26f, PrChrome);
                    AddBumper(m, PrMetal, o, right, fwd, -2.48f, g, 0.54f, 2.00f, 0.18f);
                    AddBumper(m, PrMetal, o, right, fwd, 2.48f, g, 0.54f, 2.00f, 0.18f);
                    AddLamps(m, o, right, fwd, g, -2.485f, 2.485f, 0.68f, 0.78f, 0.94f, 0.86f, 1.10f, 0.38f);
                    YBox(m, PrBlack, o, right, fwd, 0f, -2.485f, g + 0.62f, g + 0.76f, 0.78f, 0.06f);
                    YBox(m, PrWhite, o, right, fwd, 0f, -2.58f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrWhite, o, right, fwd, 0f, 2.58f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrBlack, o, right, fwd, -1.06f, -1.72f, g + 1.24f, g + 1.42f, 0.18f, 0.10f);
                    YBox(m, PrBlack, o, right, fwd, 1.06f, -1.72f, g + 1.24f, g + 1.42f, 0.18f, 0.10f);
                    break;

                case CarModel.Sports:
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.26f, g + 0.80f, 1.90f, 4.35f);
                    YBox(m, PrGlass, o, right, fwd, 0f, 0.12f, g + 0.80f, g + 1.16f, 1.62f, 1.80f);
                    YBox(m, paintSub, o, right, fwd, 0f, 0.12f, g + 1.16f, g + 1.22f, 1.46f, 1.42f);
                    YBox(m, PrBlack, o, right, fwd, -0.62f, 2.00f, g + 1.00f, g + 1.16f, 0.10f, 0.12f);
                    YBox(m, PrBlack, o, right, fwd, 0.62f, 2.00f, g + 1.00f, g + 1.16f, 0.10f, 0.12f);
                    YBox(m, paintSub, o, right, fwd, 0f, 2.02f, g + 1.16f, g + 1.22f, 1.72f, 0.30f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddWheel(m, o, right, fwd, sx * 0.88f, sz * 1.36f, g, 0.66f, 0.26f, PrChrome);
                    YBox(m, PrBlack, o, right, fwd, 0f, -2.16f, g + 0.26f, g + 0.36f, 1.84f, 0.14f);
                    AddLamps(m, o, right, fwd, g, -2.18f, 2.18f, 0.64f, 0.56f, 0.68f, 0.62f, 0.76f, 0.40f);
                    YBox(m, PrBlack, o, right, fwd, 0f, -2.16f, g + 0.46f, g + 0.56f, 1.50f, 0.06f);
                    YBox(m, PrBlack, o, right, fwd, -1.00f, -0.62f, g + 0.88f, g + 0.98f, 0.16f, 0.10f);
                    YBox(m, PrBlack, o, right, fwd, 1.00f, -0.62f, g + 0.88f, g + 0.98f, 0.16f, 0.10f);
                    break;

                case CarModel.Classic:
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.40f, g + 1.00f, 1.86f, 4.72f);
                    YBox(m, PrGlass, o, right, fwd, 0f, 0.10f, g + 1.00f, g + 1.52f, 1.62f, 2.25f);
                    YBox(m, paintSub, o, right, fwd, 0f, 0.10f, g + 1.52f, g + 1.60f, 1.54f, 2.05f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        AddWheel(m, o, right, fwd, sx * 0.88f, sz * 1.48f, g, 0.68f, 0.26f, PrWhite);
                        YBox(m, PrChrome, o, right, fwd, sx * 0.90f, sz * 1.48f, g + 0.30f, g + 0.40f, 0.30f, 0.16f);
                    }
                    AddBumper(m, PrChrome, o, right, fwd, -2.40f, g, 0.50f, 1.94f, 0.20f);
                    AddBumper(m, PrChrome, o, right, fwd, 2.40f, g, 0.50f, 1.94f, 0.20f);
                    AddLamps(m, o, right, fwd, g, -2.365f, 2.365f, 0.62f, 0.72f, 0.90f, 0.66f, 0.82f, 0.32f);
                    YBox(m, PrChrome, o, right, fwd, 0f, -2.365f, g + 0.62f, g + 0.86f, 0.70f, 0.06f);
                    YBox(m, PrChrome, o, right, fwd, 0f, -2.20f, g + 0.98f, g + 1.06f, 1.60f, 0.08f);
                    YBox(m, PrChrome, o, right, fwd, -0.97f, -0.85f, g + 1.02f, g + 1.12f, 0.14f, 0.10f);
                    YBox(m, PrChrome, o, right, fwd, 0.97f, -0.85f, g + 1.02f, g + 1.12f, 0.14f, 0.10f);
                    break;

                default: // Sedan
                    YBox(m, paintSub, o, right, fwd, 0f, 0f, g + 0.30f, g + 0.94f, 1.82f, 4.55f);
                    YBox(m, PrGlass, o, right, fwd, 0f, -0.10f, g + 0.94f, g + 1.46f, 1.60f, 2.30f);
                    YBox(m, paintSub, o, right, fwd, 0f, -0.10f, g + 1.46f, g + 1.54f, 1.50f, 2.10f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddWheel(m, o, right, fwd, sx * 0.86f, sz * 1.42f, g, 0.64f, 0.24f, PrChrome);
                    AddBumper(m, PrChrome, o, right, fwd, -2.30f, g, 0.52f, 1.88f, 0.16f);
                    AddBumper(m, PrChrome, o, right, fwd, 2.30f, g, 0.52f, 1.88f, 0.16f);
                    AddLamps(m, o, right, fwd, g, -2.285f, 2.285f, 0.62f, 0.72f, 0.86f, 0.72f, 0.86f, 0.36f);
                    YBox(m, PrBlack, o, right, fwd, 0f, -2.285f, g + 0.64f, g + 0.82f, 0.66f, 0.05f);
                    YBox(m, PrWhite, o, right, fwd, 0f, -2.36f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrWhite, o, right, fwd, 0f, 2.36f, g + 0.44f, g + 0.56f, 0.42f, 0.03f);
                    YBox(m, PrBlack, o, right, fwd, -0.96f, -1.05f, g + 1.00f, g + 1.12f, 0.16f, 0.10f);
                    YBox(m, PrBlack, o, right, fwd, 0.96f, -1.05f, g + 1.00f, g + 1.12f, 0.16f, 0.10f);
                    break;
            }
        }

        // ---------------- dealership dressing: boards + roof sign ----------------

        static string[] Glyph(char c)
        {
            switch (c)
            {
                case 'C': return new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" };
                case 'O': return new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" };
                case 'M': return new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" };
                case 'I': return new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" };
                case 'N': return new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" };
                case 'G': return new[] { "01110", "10001", "10000", "10111", "10001", "10001", "01110" };
                case 'S': return new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" };
                case 'A': return new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" };
                case 'B': return new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" };
                case 'D': return new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" };
                case 'E': return new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" };
                case 'F': return new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" };
                case 'H': return new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" };
                case 'J': return new[] { "00111", "00010", "00010", "00010", "00010", "10010", "01100" };
                case 'K': return new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" };
                case 'L': return new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" };
                case 'P': return new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" };
                case 'Q': return new[] { "01110", "10001", "10001", "10001", "10101", "10010", "01101" };
                case 'R': return new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" };
                case 'T': return new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" };
                case 'U': return new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" };
                case 'V': return new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" };
                case 'W': return new[] { "10001", "10001", "10001", "10101", "10101", "10101", "01010" };
                case 'X': return new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" };
                case 'Y': return new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" };
                case 'Z': return new[] { "11111", "00001", "00010", "00100", "01000", "10000", "11111" };
                default: return new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" };
            }
        }

        // Block-pixel lettering on the vertical plane z=z0..z1 facing -Z.
        static void AddSignText(MeshData m, int sub, float centreX, float topY, float z0, float z1,
            string text, float pix)
        {
            float advance = pix * 6.35f;
            float total = text.Length * advance - pix * 1.35f;
            float x = centreX - total * 0.5f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c != ' ')
                {
                    string[] rows = Glyph(c);
                    for (int r = 0; r < 7; r++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (rows[r][col] != '1') continue;
                        float px0 = x + col * pix;
                        float py0 = topY - (r + 1) * pix;
                        AxisBox(m, sub, px0, px0 + pix * 0.94f, py0, py0 + pix * 0.94f, z0, z1);
                    }
                }
                x += advance;
            }
        }

        static void BuildDealershipProps(MeshData m, float g)
        {
            // Boarded showroom glazing, front face at z = 8.
            const float frontZ = 7.88f;
            float[] rows = { 0.95f, 2.15f, 3.35f, 4.50f };
            for (int r = 0; r < rows.Length; r++)
            {
                float y = g + rows[r];
                PropBox(m, PrWood, 61.1f, frontZ, y, y + 0.26f, 6.7f, 0.09f);
                PropBox(m, PrWood, 66.0f, frontZ - 0.006f, y + 0.04f, y + 0.30f, 3.3f, 0.09f);
                PropBox(m, PrWood, 70.9f, frontZ, y, y + 0.26f, 6.7f, 0.09f);
            }
            // Vertical boards nailed across the twin doors.
            PropBox(m, PrWood, 63.8f, frontZ - 0.11f, g + 0.35f, g + 4.86f, 0.26f, 0.10f);
            PropBox(m, PrWood, 68.2f, frontZ - 0.11f, g + 0.35f, g + 4.86f, 0.26f, 0.10f);
            PropBox(m, PrWood, 66.0f, frontZ - 0.13f, g + 0.85f, g + 4.25f, 0.24f, 0.10f);

            // Roof sign: posts, dark panel, orange frame, lit block letters.
            float roofTop = g + 6.4f;
            PropBox(m, PrMetal, 60.5f, 8.05f, roofTop, roofTop + 3.15f, 0.16f, 0.16f);
            PropBox(m, PrMetal, 71.5f, 8.05f, roofTop, roofTop + 3.15f, 0.16f, 0.16f);
            PropBox(m, PrMetal, 66f, 7.95f, roofTop + 0.75f, roofTop + 3.15f, 13.2f, 0.22f);
            PropBox(m, PrSign, 66f, 7.83f, roofTop + 0.75f, roofTop + 0.87f, 13.3f, 0.06f);
            PropBox(m, PrSign, 66f, 7.83f, roofTop + 3.03f, roofTop + 3.15f, 13.3f, 0.06f);
            PropBox(m, PrSign, 59.35f, 7.83f, roofTop + 0.75f, roofTop + 3.15f, 0.10f, 0.06f);
            PropBox(m, PrSign, 72.65f, 7.83f, roofTop + 0.75f, roofTop + 3.15f, 0.10f, 0.06f);
            AddSignText(m, PrLamp, 66f, roofTop + 2.51f, 7.72f, 7.79f, "COMING SOON", 0.16f);

            // Traffic cones on the lot apron.
            for (int c = 0; c < 4; c++)
            {
                float x = 61.2f + c * 1.55f;
                float z = 4.4f + (c & 1) * 0.55f;
                PropBox(m, PrOrange, x, z, g, g + 0.05f, 0.36f, 0.36f);
                PropBox(m, PrOrange, x, z, g + 0.05f, g + 0.42f, 0.20f, 0.20f);
                PropBox(m, PrWhite, x, z, g + 0.20f, g + 0.28f, 0.24f, 0.24f);
            }

            // Two unsold cars waiting on the pad.
            AddCar(m, 54.8f, 12.5f, 90f, g + 0.035f, CarModel.Classic, PrSilver);
            AddCar(m, 70.2f, 6.2f, 0f, g + 0.035f, CarModel.Van, PrWhite);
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
                        if (InDealershipLot(x, z, 1.5f)) continue;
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
                        if (InDealershipLot(x, z, 1.5f)) continue;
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

            // ---- traffic lights on the city-core intersections ----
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
                    CarModel model = (CarModel)rng.Next(6);
                    int paint = CarPaintSubs[rng.Next(CarPaintSubs.Length)];

                    if (e == 0) // west shoulder, parallel to a N-S road
                    {
                        float x = RoadX[i] + RoadHalf - 1.32f;
                        float z = Rand(rng, bz0 + 3.4f, bz1 - 3.4f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 0f, g, model, paint);
                    }
                    else if (e == 1) // east shoulder
                    {
                        float x = RoadX[i + 1] - RoadHalf + 1.32f;
                        float z = Rand(rng, bz0 + 3.4f, bz1 - 3.4f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 0f, g, model, paint);
                    }
                    else if (e == 2) // south shoulder, parallel to an E-W road
                    {
                        float z = RoadZ[j] + RoadHalf - 1.32f;
                        float x = Rand(rng, bx0 + 3.6f, bx1 - 3.6f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 90f, g, model, paint);
                    }
                    else // north shoulder
                    {
                        float z = RoadZ[j + 1] - RoadHalf + 1.32f;
                        float x = Rand(rng, bx0 + 3.6f, bx1 - 3.6f);
                        if (InSpawnLot(x, z, 5.5f)) continue;
                        AddCar(m, x, z, 90f, g, model, paint);
                    }
                }
            }

            // ---- dealership boards + roof sign ----
            BuildDealershipProps(m, g);

            // ---- parks, skate park, forest, POI props ----
            BuildExtraProps(m, g);
        }
    }
}
