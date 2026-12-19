using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CassPrototype.EditorTools
{
    // CASS'S PROTOTYPE map dressing, baked under the existing "Map" empty:
    //   ROADS             asphalt grid mesh + MeshCollider (scooter ground raycast lands on it)
    //   ROAD_MARKINGS     centre dashes + zebra crossings, render only
    //   SIDEWALKS         kerbed pavement ring around every block + MeshCollider
    //   HOUSES            gabled houses on the suburban blocks + outer strips, merged MeshCollider
    //   BUILDINGS         flat-roofed city blocks + merged MeshCollider
    //   HIGHWAY           curved highway ribbon (ramps + elevated deck over the river) + MeshCollider
    //   HIGHWAY_MARKINGS  highway centre dashes + edge lines, render only
    //   BRIDGE            cable-stayed bridge over the river: slab, parapets, piers, towers, cables + MeshCollider
    //   RIVER             flat water plane between the piers, render only
    // Dimensions come from CassWorldLayout so the minimap and the cops share one layout.
    // Deterministic: fixed seed, same town every run. Rebuild via CassPrototype > Rebuild Map Environment.
    public static partial class CassEnvironmentBuilder
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string MeshFolder = "Assets/Meshes/Cass/Map";
        const string MatFolder = "Assets/Materials/Cass/Map";
        const int Seed = 20261217;

        // Road grid, world metres (spawn bus stop at 2.07, -3.13 sits on the x=2 street).
        static readonly float[] RoadX = CassWorldLayout.RoadX;
        static readonly float[] RoadZ = CassWorldLayout.RoadZ;
        const float RoadHalf = CassWorldLayout.RoadHalf;
        const float RoadLift = CassWorldLayout.RoadLift;
        const float MarkLift = CassWorldLayout.MarkLift;
        const float SidewalkW = CassWorldLayout.SidewalkW;
        const float SidewalkH = CassWorldLayout.SidewalkH;
        const float Yard = CassWorldLayout.Yard;
        const float DashLen = 2.2f;
        const float DashGap = 3.0f;
        const float DashW = 0.16f;
        const float IntersectionClear = 6.9f;
        const float CrossDepth = 1.8f;
        const float CrossGap = 0.10f;

        // Submesh layout
        const int WallSubCount = 5;                 // brick, concrete, sand, sage, slate
        const int BldRoof = 5, BldWindow = 6, BldDoor = 7, BldSubs = 8;
        const int HseRoofDark = 5, HseRoofTile = 6, HseWindow = 7, HseDoor = 8, HseSubs = 9;
        const int HwyConcrete = 1;                  // highway submesh 0 = asphalt, 1 = embankment concrete
        const int BrConc = 0, BrSteel = 1;          // bridge submesh 0 = concrete, 1 = steel

        static int houseCount, buildingCount;

        static readonly string[] WallMatNames =
        {
            "ENV_WALL_BRICK", "ENV_WALL_CONCRETE", "ENV_WALL_SAND", "ENV_WALL_SAGE", "ENV_WALL_SLATE"
        };
        static readonly Color[] WallColours =
        {
            new Color(0.56f, 0.27f, 0.21f), new Color(0.58f, 0.60f, 0.63f), new Color(0.78f, 0.70f, 0.55f),
            new Color(0.44f, 0.55f, 0.48f), new Color(0.30f, 0.35f, 0.45f)
        };

        [MenuItem("CassPrototype/Rebuild Map Environment")]
        public static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new Exception("SampleScene not found: " + ScenePath);

            GameObject map = FindRoot(scene, "Map");
            if (map == null) throw new Exception("Map root object missing from SampleScene.");
            Transform mapT = map.transform;
            // Baked vertices are world-minus-Map.position, so Map rotation/scale must stay identity.
            if (Quaternion.Angle(mapT.rotation, Quaternion.identity) > 0.01f || Vector3.Distance(mapT.lossyScale, Vector3.one) > 0.001f)
                throw new Exception("Map must have identity rotation and unit scale for baked meshes.");

            // Wipe previously generated children before deleting their mesh assets.
            string[] names =
            {
                "ROADS", "ROAD_MARKINGS", "SIDEWALKS", "HOUSES", "BUILDINGS",
                "HIGHWAY", "HIGHWAY_MARKINGS", "BRIDGE", "RIVER", "OFFROAD", "PROPS",
                "PARKS", "SKATE"
            };
            foreach (string n in names)
            {
                Transform old = mapT.Find(n);
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            Transform cube = mapT.Find("Cube");
            if (cube == null) throw new Exception("Map/Cube ground missing.");

            // Grow the ground slab to the layout's ground extents; its top is the ground plane.
            float groundW = CassWorldLayout.GroundXMax - CassWorldLayout.GroundXMin;
            float groundD = CassWorldLayout.GroundZMax - CassWorldLayout.GroundZMin;
            float cubeY = cube.localScale.y;
            cube.localPosition = new Vector3(
                (CassWorldLayout.GroundXMin + CassWorldLayout.GroundXMax) * 0.5f - mapT.position.x,
                cube.localPosition.y,
                (CassWorldLayout.GroundZMin + CassWorldLayout.GroundZMax) * 0.5f - mapT.position.z);
            cube.localScale = new Vector3(groundW, cubeY, groundD);
            float groundY = mapT.position.y + cube.localPosition.y + cubeY * 0.5f;
            Bounds gb = new Bounds(
                new Vector3((CassWorldLayout.GroundXMin + CassWorldLayout.GroundXMax) * 0.5f, groundY - cubeY * 0.5f,
                    (CassWorldLayout.GroundZMin + CassWorldLayout.GroundZMax) * 0.5f),
                new Vector3(groundW, cubeY, groundD));
            Physics.SyncTransforms();

            EnsureFolder("Assets/Meshes");
            EnsureFolder("Assets/Meshes/Cass");
            EnsureFolder(MeshFolder);
            EnsureFolder("Assets/Materials/Cass");
            EnsureFolder(MatFolder);

            houseCount = 0; buildingCount = 0;
            Vector3 origin = mapT.position;

            MeshData roads = new MeshData(1, origin);
            MeshData marks = new MeshData(1, origin);
            MeshData sidewalks = new MeshData(1, origin);
            MeshData houses = new MeshData(HseSubs, origin);
            MeshData buildings = new MeshData(BldSubs, origin);
            MeshData highway = new MeshData(2, origin);
            MeshData hwyMarks = new MeshData(1, origin);
            MeshData bridge = new MeshData(2, origin);
            MeshData river = new MeshData(1, origin);
            MeshData parks = new MeshData(ParkSubCount, origin);
            MeshData skate = new MeshData(SkateSubCount, origin);

            BuildRoads(roads, groundY);
            BuildExtraRoads(roads, marks, groundY);
            BuildMarkings(marks, groundY);
            BuildBlocksSidewalks(sidewalks, groundY);
            BuildBlocksAndBuildings(buildings, houses, groundY, gb);
            BuildOuterRows(houses, groundY, rng: new System.Random(Seed + 17), gb);
            BuildHighway(highway, hwyMarks, bridge, groundY);
            BuildRiver(river, groundY);
            Mesh offroadMesh = BuildOffroadMesh(groundY, origin);
            BuildParkMesh(parks, groundY);
            BuildSkateMesh(skate, groundY);

            // Street furniture + planting: the layer that turns empty roads and
            // pavements into a town you can recognise from the saddle.
            MeshData props = new MeshData(PropSubCount, origin);
            BuildProps(props, groundY);

            // ---- materials ----
            Material matAsphalt = MakeMat("ENV_ASPHALT", new Color(0.115f, 0.12f, 0.135f), 0.22f, false, Color.black);
            Material matMarking = MakeMat("ENV_MARKING", new Color(0.86f, 0.84f, 0.72f), 0.15f, false, Color.black);
            Material matSidewalk = MakeMat("ENV_SIDEWALK", new Color(0.55f, 0.55f, 0.52f), 0.12f, false, Color.black);
            Material[] walls = new Material[WallSubCount];
            for (int i = 0; i < WallSubCount; i++) walls[i] = MakeMat(WallMatNames[i], WallColours[i], 0.15f, false, Color.black);
            Material matRoof = MakeMat("ENV_ROOF", new Color(0.16f, 0.17f, 0.19f), 0.20f, false, Color.black);
            Material matRoofTile = MakeMat("ENV_ROOF_TILE", new Color(0.52f, 0.23f, 0.16f), 0.20f, false, Color.black);
            Material matWindow = MakeMat("ENV_WINDOW", new Color(0.05f, 0.08f, 0.13f), 0.88f, true, new Color(1.0f, 0.78f, 0.45f) * 0.55f);
            Material matDoor = MakeMat("ENV_DOOR", new Color(0.22f, 0.14f, 0.09f), 0.30f, false, Color.black);
            Material matHwyConcrete = MakeMat("ENV_HIGHWAY_CONCRETE", new Color(0.40f, 0.41f, 0.43f), 0.14f, false, Color.black);
            Material matBridgeConcrete = MakeMat("ENV_BRIDGE_CONCRETE", new Color(0.62f, 0.62f, 0.60f), 0.14f, false, Color.black);
            Material matBridgeSteel = MakeMat("ENV_BRIDGE_STEEL", new Color(0.74f, 0.30f, 0.14f), 0.45f, false, Color.black);
            Material matWater = MakeMat("ENV_WATER", new Color(0.05f, 0.22f, 0.36f), 0.88f, false, Color.black);
            Material matOffroad = MakeMat("ENV_OFFROAD", new Color(0.30f, 0.27f, 0.15f), 0.09f, false, Color.black);

            // Street-furniture materials. Names carry ENV_PROP_ so a user re-tuned one
            // in the inspector is never overwritten by MakeMat (it returns existing).
            Material matPropMetal = MakeMat("ENV_PROP_METAL", new Color(0.15f, 0.16f, 0.18f), 0.44f, false, Color.black);
            Material matPropLamp = MakeMat("ENV_PROP_LAMP", new Color(1f, 0.86f, 0.55f), 0.60f, true, new Color(1f, 0.80f, 0.45f) * 1.35f);
            Material matPropConcrete = MakeMat("ENV_PROP_CONCRETE", new Color(0.50f, 0.50f, 0.48f), 0.12f, false, Color.black);
            Material matPropWood = MakeMat("ENV_PROP_WOOD", new Color(0.40f, 0.27f, 0.16f), 0.20f, false, Color.black);
            Material matPropLeaf = MakeMat("ENV_PROP_LEAF", new Color(0.15f, 0.33f, 0.13f), 0.10f, false, Color.black);
            Material matPropSign = MakeMat("ENV_PROP_SIGN", new Color(0.80f, 0.20f, 0.14f), 0.34f, false, Color.black);
            Material matPropCar = MakeMat("ENV_PROP_CAR", new Color(0.60f, 0.64f, 0.68f), 0.62f, false, Color.black);
            Material matPropGlass = MakeMat("ENV_PROP_GLASS", new Color(0.06f, 0.09f, 0.12f), 0.90f, false, Color.black);
            Material matPropCar2 = MakeMat("ENV_PROP_CAR_RED", new Color(0.46f, 0.12f, 0.11f), 0.60f, false, Color.black);
            Material matPropTyre = MakeMat("ENV_PROP_TYRE", new Color(0.035f, 0.036f, 0.04f), 0.12f, false, Color.black);
            Material matPropChrome = MakeMat("ENV_PROP_CHROME", new Color(0.72f, 0.74f, 0.78f), 0.86f, false, Color.black);
            Material matPropWhite = MakeMat("ENV_PROP_CAR_WHITE", new Color(0.82f, 0.83f, 0.80f), 0.62f, false, Color.black);
            Material matPropBlack = MakeMat("ENV_PROP_CAR_BLACK", new Color(0.06f, 0.065f, 0.075f), 0.66f, false, Color.black);
            Material matPropSilver = MakeMat("ENV_PROP_CAR_SILVER", new Color(0.55f, 0.58f, 0.62f), 0.70f, false, Color.black);
            Material matPropBlue = MakeMat("ENV_PROP_CAR_BLUE", new Color(0.10f, 0.22f, 0.44f), 0.62f, false, Color.black);
            Material matPropGreen = MakeMat("ENV_PROP_CAR_GREEN", new Color(0.12f, 0.30f, 0.20f), 0.60f, false, Color.black);
            Material matPropYellow = MakeMat("ENV_PROP_CAR_YELLOW", new Color(0.80f, 0.62f, 0.10f), 0.62f, false, Color.black);
            Material matPropOrange2 = MakeMat("ENV_PROP_CAR_ORANGE", new Color(0.72f, 0.30f, 0.07f), 0.62f, false, Color.black);
            Material matGrass = MakeMat("ENV_GRASS", new Color(0.21f, 0.36f, 0.18f), 0.08f, false, Color.black);
            Material matPath = MakeMat("ENV_PATH", new Color(0.62f, 0.55f, 0.42f), 0.10f, false, Color.black);
            Material matSkateConcrete = MakeMat("ENV_SKATE_CONCRETE", new Color(0.60f, 0.58f, 0.53f), 0.30f, false, Color.black);

            Material[] roadMats = { matAsphalt };
            Material[] markMats = { matMarking };
            Material[] sideMats = { matSidewalk };
            Material[] bldMats = new Material[BldSubs];
            for (int i = 0; i < WallSubCount; i++) bldMats[i] = walls[i];
            bldMats[BldRoof] = matRoof; bldMats[BldWindow] = matWindow; bldMats[BldDoor] = matDoor;
            Material[] hseMats = new Material[HseSubs];
            for (int i = 0; i < WallSubCount; i++) hseMats[i] = walls[i];
            hseMats[HseRoofDark] = matRoof; hseMats[HseRoofTile] = matRoofTile; hseMats[HseWindow] = matWindow; hseMats[HseDoor] = matDoor;
            Material[] hwyMats = { matAsphalt, matHwyConcrete };
            Material[] hwyMarkMats = { matMarking };
            Material[] bridgeMats = { matBridgeConcrete, matBridgeSteel };
            Material[] riverMats = { matWater };
            Material[] offroadMats = { matOffroad };
            Material[] propMats =
            {
                matPropMetal, matPropLamp, matPropConcrete, matPropWood, matPropLeaf,
                matPropSign, matPropCar, matPropGlass, matPropCar2,
                matPropTyre, matPropChrome, matPropWhite, matPropBlack, matPropSilver,
                matPropBlue, matPropGreen, matPropYellow, matPropOrange2
            };

            // ---- bake meshes + scene objects ----
            Mesh roadsMesh = SaveMesh(MeshFolder + "/ROADS.asset", roads.ToMesh("ROADS"));
            Mesh marksMesh = SaveMesh(MeshFolder + "/ROAD_MARKINGS.asset", marks.ToMesh("ROAD_MARKINGS"));
            Mesh sideMesh = SaveMesh(MeshFolder + "/SIDEWALKS.asset", sidewalks.ToMesh("SIDEWALKS"));
            Mesh houseMesh = SaveMesh(MeshFolder + "/HOUSES.asset", houses.ToMesh("HOUSES"));
            Mesh bldMesh = SaveMesh(MeshFolder + "/BUILDINGS.asset", buildings.ToMesh("BUILDINGS"));
            Mesh hwyMesh = SaveMesh(MeshFolder + "/HIGHWAY.asset", highway.ToMesh("HIGHWAY"));
            Mesh hwyMarkMesh = SaveMesh(MeshFolder + "/HIGHWAY_MARKINGS.asset", hwyMarks.ToMesh("HIGHWAY_MARKINGS"));
            Mesh bridgeMesh = SaveMesh(MeshFolder + "/BRIDGE.asset", bridge.ToMesh("BRIDGE"));
            Mesh riverMesh = SaveMesh(MeshFolder + "/RIVER.asset", river.ToMesh("RIVER"));
            offroadMesh = SaveMesh(MeshFolder + "/OFFROAD.asset", offroadMesh);
            Mesh propsMesh = SaveMesh(MeshFolder + "/PROPS.asset", props.ToMesh("PROPS"));
            Mesh parksMesh = SaveMesh(MeshFolder + "/PARKS.asset", parks.ToMesh("PARKS"));
            Mesh skateMesh = SaveMesh(MeshFolder + "/SKATE.asset", skate.ToMesh("SKATE"));

            Material[] parkMats = { matGrass, matPath, matWater, matPropConcrete };
            Material[] skateMats = { matSkateConcrete, matPropMetal, matPropWood };

            MakeMeshObject(mapT, "ROADS", roadsMesh, roadMats, true);
            MakeMeshObject(mapT, "ROAD_MARKINGS", marksMesh, markMats, false);
            MakeMeshObject(mapT, "SIDEWALKS", sideMesh, sideMats, true);
            MakeMeshObject(mapT, "HOUSES", houseMesh, hseMats, true);
            MakeMeshObject(mapT, "BUILDINGS", bldMesh, bldMats, true);
            MakeMeshObject(mapT, "HIGHWAY", hwyMesh, hwyMats, true);
            MakeMeshObject(mapT, "HIGHWAY_MARKINGS", hwyMarkMesh, hwyMarkMats, false);
            MakeMeshObject(mapT, "BRIDGE", bridgeMesh, bridgeMats, true);
            MakeMeshObject(mapT, "RIVER", riverMesh, riverMats, false);
            MakeMeshObject(mapT, "OFFROAD", offroadMesh, offroadMats, true);
            MakeMeshObject(mapT, "PROPS", propsMesh, propMats, true);
            MakeMeshObject(mapT, "PARKS", parksMesh, parkMats, true);
            MakeMeshObject(mapT, "SKATE", skateMesh, skateMats, true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[CASS] ENVIRONMENT VALIDATION houses=" + houseCount + " buildings=" + buildingCount +
                      " groundY=" + groundY.ToString("0.0000") +
                      " ground=" + groundW.ToString("0") + "x" + groundD.ToString("0") +
                      " roads(v=" + roads.VertexCount + ",t=" + roads.TriangleCount + ")" +
                      " marks(v=" + marks.VertexCount + ",t=" + marks.TriangleCount + ")" +
                      " sidewalks(v=" + sidewalks.VertexCount + ",t=" + sidewalks.TriangleCount + ")" +
                      " housesMesh(v=" + houses.VertexCount + ",t=" + houses.TriangleCount + ")" +
                      " buildingsMesh(v=" + buildings.VertexCount + ",t=" + buildings.TriangleCount + ")" +
                      " highway(v=" + highway.VertexCount + ",t=" + highway.TriangleCount + ")" +
                      " hwyMarks(v=" + hwyMarks.VertexCount + ",t=" + hwyMarks.TriangleCount + ")" +
                      " bridge(v=" + bridge.VertexCount + ",t=" + bridge.TriangleCount + ")" +
                      " river(v=" + river.VertexCount + ",t=" + river.TriangleCount + ")" +
                      " offroad(v=" + offroadMesh.vertexCount + ",t=" + offroadMesh.triangles.Length / 3 + ")" +
                      " roadBounds=" + roadsMesh.bounds.size.ToString("0") + " houseBounds=" + houseMesh.bounds.size.ToString("0") +
                      " bldBounds=" + bldMesh.bounds.size.ToString("0") + " hwyBounds=" + hwyMesh.bounds.size.ToString("0") +
                      " bridgeBounds=" + bridgeMesh.bounds.size.ToString("0") +
                      " props(v=" + propsMesh.vertexCount + ",t=" + propsMesh.triangles.Length / 3 + ")" +
                      " propsBounds=" + propsMesh.bounds.size.ToString("0") +
                      " parks(v=" + parks.VertexCount + ",t=" + parks.TriangleCount + ")" +
                      " skate(v=" + skate.VertexCount + ",t=" + skate.TriangleCount + ")" +
                      " parksBounds=" + parksMesh.bounds.size.ToString("0") + " skateBounds=" + skateMesh.bounds.size.ToString("0") +
                      " roadsX=" + RoadX.Length + " roadsZ=" + RoadZ.Length);
        }

        // Rebuilds only the BUILDINGS mesh. Used after the spawn house claims its
        // block: the merged towers for that block have to come out of the baked mesh,
        // and re-running Build() would rewrite every other map mesh for no reason.
        public static void RebuildBuildings()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new Exception("SampleScene not found: " + ScenePath);

            GameObject map = FindRoot(scene, "Map");
            if (map == null) throw new Exception("Map root object missing from SampleScene.");
            Transform mapT = map.transform;
            Transform cube = mapT.Find("Cube");
            if (cube == null) throw new Exception("Map/Cube ground missing.");

            float groundW = CassWorldLayout.GroundXMax - CassWorldLayout.GroundXMin;
            float groundD = CassWorldLayout.GroundZMax - CassWorldLayout.GroundZMin;
            float cubeY = cube.localScale.y;
            float groundY = mapT.position.y + cube.localPosition.y + cubeY * 0.5f;
            Bounds gb = new Bounds(
                new Vector3((CassWorldLayout.GroundXMin + CassWorldLayout.GroundXMax) * 0.5f, groundY - cubeY * 0.5f,
                    (CassWorldLayout.GroundZMin + CassWorldLayout.GroundZMax) * 0.5f),
                new Vector3(groundW, cubeY, groundD));
            Physics.SyncTransforms();

            houseCount = 0; buildingCount = 0;
            MeshData buildings = new MeshData(BldSubs, mapT.position);
            MeshData housesScratch = new MeshData(HseSubs, mapT.position);
            BuildBlocksAndBuildings(buildings, housesScratch, groundY, gb);

            Material[] walls = new Material[WallSubCount];
            for (int i = 0; i < WallSubCount; i++) walls[i] = MakeMat(WallMatNames[i], WallColours[i], 0.15f, false, Color.black);
            Material[] bldMats = new Material[BldSubs];
            for (int i = 0; i < WallSubCount; i++) bldMats[i] = walls[i];
            bldMats[BldRoof] = MakeMat("ENV_ROOF", new Color(0.16f, 0.17f, 0.19f), 0.20f, false, Color.black);
            bldMats[BldWindow] = MakeMat("ENV_WINDOW", new Color(0.05f, 0.08f, 0.13f), 0.88f, true, new Color(1.0f, 0.78f, 0.45f) * 0.55f);
            bldMats[BldDoor] = MakeMat("ENV_DOOR", new Color(0.22f, 0.14f, 0.09f), 0.30f, false, Color.black);

            Mesh bldMesh = SaveMesh(MeshFolder + "/BUILDINGS.asset", buildings.ToMesh("BUILDINGS"));

            Transform old = mapT.Find("BUILDINGS");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            MakeMeshObject(mapT, "BUILDINGS", bldMesh, bldMats, true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[CASS] BUILDINGS REBUILT buildings=" + buildingCount +
                      " mesh(v=" + bldMesh.vertexCount + ",t=" + bldMesh.triangles.Length / 3 + ")");
        }

        // ---------------- roads + markings ----------------

        static void BuildRoads(MeshData m, float groundY)
        {
            float xMin = RoadX[0] - RoadHalf, xMax = RoadX[RoadX.Length - 1] + RoadHalf;
            float zMin = RoadZ[0] - RoadHalf, zMax = RoadZ[RoadZ.Length - 1] + RoadHalf;
            float y = groundY + RoadLift;

            // Horizontal strips own the intersections; vertical strips fill between them (no coplanar overlap).
            for (int j = 0; j < RoadZ.Length; j++)
                QuadTop(m, 0, xMin, xMax, RoadZ[j] - RoadHalf, RoadZ[j] + RoadHalf, y);

            for (int i = 0; i < RoadX.Length; i++)
            {
                float xc = RoadX[i];
                for (int k = 0; k <= RoadZ.Length; k++)
                {
                    float lo = k == 0 ? zMin : RoadZ[k - 1] + RoadHalf;
                    float hi = k == RoadZ.Length ? zMax : RoadZ[k] - RoadHalf;
                    if (hi - lo > 0.01f) QuadTop(m, 0, xc - RoadHalf, xc + RoadHalf, lo, hi, y);
                }
            }

            // Curved parkway ribbon, baked into the same ROADS collider. Sits a
            // hair above the grid asphalt so the shared junction quads never z-fight.
            List<CassWorldLayout.HighwayPoint> park = CassWorldLayout.SampleParkway();
            float py = y + 0.0004f;
            float phw = CassWorldLayout.ParkwayHalfWidth;
            for (int i = 0; i < park.Count - 1; i++)
            {
                CassWorldLayout.HighwayPoint a = park[i], b = park[i + 1];
                m.Quad(0,
                    V(a.Pos + a.Right * phw, py), V(a.Pos - a.Right * phw, py),
                    V(b.Pos - b.Right * phw, py), V(b.Pos + b.Right * phw, py));
            }
        }

        static void BuildMarkings(MeshData m, float groundY)
        {
            float xMin = RoadX[0] - RoadHalf, xMax = RoadX[RoadX.Length - 1] + RoadHalf;
            float zMin = RoadZ[0] - RoadHalf, zMax = RoadZ[RoadZ.Length - 1] + RoadHalf;
            float y = groundY + MarkLift;

            // Centre dashes along X roads
            for (int j = 0; j < RoadZ.Length; j++)
            {
                float zc = RoadZ[j];
                for (float x = xMin + 0.8f; x + DashLen <= xMax - 0.4f; x += DashLen + DashGap)
                {
                    if (NearAny(x + DashLen * 0.5f, RoadX, IntersectionClear)) continue;
                    QuadTop(m, 0, x, x + DashLen, zc - DashW * 0.5f, zc + DashW * 0.5f, y);
                }
            }
            // Centre dashes along Z roads
            for (int i = 0; i < RoadX.Length; i++)
            {
                float xc = RoadX[i];
                for (float z = zMin + 0.8f; z + DashLen <= zMax - 0.4f; z += DashLen + DashGap)
                {
                    if (NearAny(z + DashLen * 0.5f, RoadZ, IntersectionClear)) continue;
                    QuadTop(m, 0, xc - DashW * 0.5f, xc + DashW * 0.5f, z, z + DashLen, y);
                }
            }
            // Zebra crossings on every leg of every junction that stays inside the road extents
            for (int i = 0; i < RoadX.Length; i++)
            for (int j = 0; j < RoadZ.Length; j++)
            {
                float xc = RoadX[i], zc = RoadZ[j];
                // north + south legs (crossing the Z-running road)
                float nz0 = zc + RoadHalf + CrossGap, nz1 = nz0 + CrossDepth;
                if (nz1 <= zMax + 0.01f) ZebraAcrossZ(m, xc, nz0, nz1, y);
                float sz1 = zc - RoadHalf - CrossGap, sz0 = sz1 - CrossDepth;
                if (sz0 >= zMin - 0.01f) ZebraAcrossZ(m, xc, sz0, sz1, y);
                // east + west legs (crossing the X-running road)
                float ex0 = xc + RoadHalf + CrossGap, ex1 = ex0 + CrossDepth;
                if (ex1 <= xMax + 0.01f) ZebraAcrossX(m, zc, ex0, ex1, y);
                float wx1 = xc - RoadHalf - CrossGap, wx0 = wx1 - CrossDepth;
                if (wx0 >= xMin - 0.01f) ZebraAcrossX(m, zc, wx0, wx1, y);
            }

            // Curved parkway centre dashes (same dash cadence as the grid).
            List<CassWorldLayout.HighwayPoint> park = CassWorldLayout.SampleParkway();
            float pTotal = park.Count > 0 ? park[park.Count - 1].S : 0f;
            for (float s = 12f; s + DashLen <= pTotal - 12f; s += DashLen + DashGap)
            {
                CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateHighway(park, s);
                CassWorldLayout.HighwayPoint b = CassWorldLayout.EvaluateHighway(park, s + DashLen);
                Vector3 aL = new Vector3(a.Pos.x - a.Right.x * DashW * 0.5f, y + 0.0004f, a.Pos.y - a.Right.y * DashW * 0.5f);
                Vector3 aR = new Vector3(a.Pos.x + a.Right.x * DashW * 0.5f, y + 0.0004f, a.Pos.y + a.Right.y * DashW * 0.5f);
                Vector3 bR = new Vector3(b.Pos.x + b.Right.x * DashW * 0.5f, y + 0.0004f, b.Pos.y + b.Right.y * DashW * 0.5f);
                Vector3 bL = new Vector3(b.Pos.x - b.Right.x * DashW * 0.5f, y + 0.0004f, b.Pos.y - b.Right.y * DashW * 0.5f);
                m.Quad(0, aR, aL, bL, bR);
            }
        }

        static bool NearAny(float v, float[] centres, float clear)
        {
            for (int i = 0; i < centres.Length; i++)
                if (Mathf.Abs(v - centres[i]) < clear) return true;
            return false;
        }

        static void ZebraAcrossZ(MeshData m, float xc, float z0, float z1, float y)
        {
            const int n = 10;
            float usable = RoadHalf * 2f - 0.6f;
            float pitch = usable / n;
            float barW = pitch * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float cx = xc - usable * 0.5f + pitch * (i + 0.5f);
                QuadTop(m, 0, cx - barW * 0.5f, cx + barW * 0.5f, z0, z1, y);
            }
        }

        static void ZebraAcrossX(MeshData m, float zc, float x0, float x1, float y)
        {
            const int n = 10;
            float usable = RoadHalf * 2f - 0.6f;
            float pitch = usable / n;
            float barW = pitch * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float cz = zc - usable * 0.5f + pitch * (i + 0.5f);
                QuadTop(m, 0, x0, x1, cz - barW * 0.5f, cz + barW * 0.5f, y);
            }
        }

        // ---------------- highway + bridge + river ----------------

        static Vector3 V(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        static void RibbonLine(MeshData m, int sub, CassWorldLayout.HighwayPoint a, CassWorldLayout.HighwayPoint b,
            float latA, float latB, float halfW, float yBase)
        {
            Vector3 R0 = V(a.Pos + a.Right * (latA + halfW), yBase + a.Height);
            Vector3 L0 = V(a.Pos + a.Right * (latA - halfW), yBase + a.Height);
            Vector3 R1 = V(b.Pos + b.Right * (latB + halfW), yBase + b.Height);
            Vector3 L1 = V(b.Pos + b.Right * (latB - halfW), yBase + b.Height);
            m.Quad(sub, R0, L0, L1, R1);
        }

        static void BuildHighway(MeshData hwy, MeshData marks, MeshData bridge, float groundY)
        {
            List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleHighway();
            int n = pts.Count;
            float total = pts[n - 1].S;
            float baseY = groundY + RoadLift;
            float markY = groundY + MarkLift;
            float hwFull = CassWorldLayout.HighwayHalfWidth;

            // ---- asphalt ribbon + embankment skirts outside the bridge span ----
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i];
                CassWorldLayout.HighwayPoint p1 = pts[i + 1];
                float hw0 = CassWorldLayout.HighwayHalfWidthAt(p0.S, total);
                float hw1 = CassWorldLayout.HighwayHalfWidthAt(p1.S, total);
                Vector3 R0 = V(p0.Pos + p0.Right * hw0, baseY + p0.Height);
                Vector3 L0 = V(p0.Pos - p0.Right * hw0, baseY + p0.Height);
                Vector3 R1 = V(p1.Pos + p1.Right * hw1, baseY + p1.Height);
                Vector3 L1 = V(p1.Pos - p1.Right * hw1, baseY + p1.Height);
                hwy.Quad(0, R0, L0, L1, R1);

                float midS = (p0.S + p1.S) * 0.5f;
                bool bridgeSpan = midS >= CassWorldLayout.BridgeStartS && midS <= CassWorldLayout.BridgeEndS;
                if (!bridgeSpan && (p0.Height > 0.02f || p1.Height > 0.02f))
                {
                    Vector3 R0b = V(p0.Pos + p0.Right * hw0, groundY);
                    Vector3 R1b = V(p1.Pos + p1.Right * hw1, groundY);
                    Vector3 L0b = V(p0.Pos - p0.Right * hw0, groundY);
                    Vector3 L1b = V(p1.Pos - p1.Right * hw1, groundY);
                    hwy.Quad(HwyConcrete, R0, R1, R1b, R0b);
                    hwy.Quad(HwyConcrete, L1, L0, L0b, L1b);
                }
            }

            // ---- bridge span: slab, parapets, abutments ----
            float bHalf = CassWorldLayout.BridgeHalfWidth;
            float slabDepth = CassWorldLayout.BridgeSlabDepth;
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i];
                CassWorldLayout.HighwayPoint p1 = pts[i + 1];
                float midS = (p0.S + p1.S) * 0.5f;
                if (midS < CassWorldLayout.BridgeStartS || midS > CassWorldLayout.BridgeEndS) continue;

                Vector3 tan3 = new Vector3(p0.Tangent.x + p1.Tangent.x, 0f, p0.Tangent.y + p1.Tangent.y).normalized;
                Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                Vector3 mid = new Vector3((p0.Pos.x + p1.Pos.x) * 0.5f, 0f, (p0.Pos.y + p1.Pos.y) * 0.5f);
                float segLen = Vector2.Distance(p0.Pos, p1.Pos);
                float deckY = baseY + (p0.Height + p1.Height) * 0.5f;

                Vector3 slabC = new Vector3(mid.x, deckY - 0.02f - slabDepth * 0.5f, mid.z);
                Box(bridge, BrConc, slabC, right3, tan3, bHalf, segLen * 0.5f + 0.02f, slabDepth * 0.5f, true);

                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    float lat = sgn * (hwFull + 0.225f);
                    Vector3 pc = mid + right3 * lat + Vector3.up * (deckY + CassWorldLayout.BridgeParapetH * 0.5f);
                    Box(bridge, BrConc, pc, right3, tan3, 0.225f, segLen * 0.5f + 0.02f, CassWorldLayout.BridgeParapetH * 0.5f, false);
                }
            }

            for (int e = 0; e < 2; e++)
            {
                float sA = e == 0 ? CassWorldLayout.BridgeStartS : CassWorldLayout.BridgeEndS;
                CassWorldLayout.HighwayPoint p = CassWorldLayout.EvaluateHighway(pts, sA);
                Vector3 tan3 = new Vector3(p.Tangent.x, 0f, p.Tangent.y).normalized;
                Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                float top = baseY + p.Height - 0.02f;
                float hUp = Mathf.Max(0.2f, (top - groundY) * 0.5f);
                Box(bridge, BrConc, V(p.Pos, groundY + hUp), right3, tan3, bHalf, 0.7f, hUp, false);
            }

            // ---- piers under the deck ----
            float[] pierS = { 82f, 90f, 98f, 106f, 114f };
            for (int k = 0; k < pierS.Length; k++)
            {
                CassWorldLayout.HighwayPoint p = CassWorldLayout.EvaluateHighway(pts, pierS[k]);
                Vector3 tan3 = new Vector3(p.Tangent.x, 0f, p.Tangent.y).normalized;
                Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                float top = baseY + p.Height - 0.02f - slabDepth;
                float hUp = Mathf.Max(0.2f, (top - groundY) * 0.5f);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 c = V(p.Pos + p.Right * (sgn * 4.1f), groundY + hUp);
                    Box(bridge, BrConc, c, right3, tan3, 0.65f, 0.8f, hUp, false);
                }
            }

            // ---- cable-stayed pylons + stay cables ----
            float[] towerS = { 88f, 108f };
            float[] cableOffsets = { -9f, -5.5f, 5.5f, 9f };
            for (int k = 0; k < towerS.Length; k++)
            {
                CassWorldLayout.HighwayPoint tp = CassWorldLayout.EvaluateHighway(pts, towerS[k]);
                Vector3 tan3 = new Vector3(tp.Tangent.x, 0f, tp.Tangent.y).normalized;
                Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                float deckY = baseY + tp.Height;
                float towerTop = deckY + 14f;
                float hUp = (towerTop - groundY) * 0.5f;
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 c = V(tp.Pos + tp.Right * (sgn * 6.7f), groundY + hUp);
                    Box(bridge, BrSteel, c, right3, tan3, 0.5f, 0.5f, hUp, false);
                }
                Box(bridge, BrSteel, V(tp.Pos, deckY + 8.6f), right3, tan3, 6.9f, 0.42f, 0.42f, true);
                Box(bridge, BrSteel, V(tp.Pos, towerTop - 0.35f), right3, tan3, 7.1f, 0.55f, 0.45f, true);

                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 topPt = V(tp.Pos + tp.Right * (sgn * 6.7f), towerTop - 0.7f);
                    for (int c = 0; c < cableOffsets.Length; c++)
                    {
                        CassWorldLayout.HighwayPoint ap = CassWorldLayout.EvaluateHighway(pts, towerS[k] + cableOffsets[c]);
                        Vector3 anchor = V(ap.Pos + ap.Right * (sgn * 5.72f), baseY + ap.Height + CassWorldLayout.BridgeParapetH + 0.05f);
                        SegmentBox(bridge, BrSteel, topPt, anchor, 0.06f);
                    }
                }
            }

            // ---- highway markings: centre dashes + edge lines ----
            for (float s = 1.2f; s + 2.2f <= total - 1.2f; s += 5.2f)
            {
                CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateHighway(pts, s);
                CassWorldLayout.HighwayPoint b = CassWorldLayout.EvaluateHighway(pts, s + 2.2f);
                RibbonLine(marks, 0, a, b, 0f, 0f, 0.08f, markY);
            }
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i];
                CassWorldLayout.HighwayPoint p1 = pts[i + 1];
                if (p0.S < CassWorldLayout.HighwayMergeLength + 1f || p1.S > total - CassWorldLayout.HighwayMergeLength - 1f) continue;
                float hw0 = CassWorldLayout.HighwayHalfWidthAt(p0.S, total) - 0.38f;
                float hw1 = CassWorldLayout.HighwayHalfWidthAt(p1.S, total) - 0.38f;
                RibbonLine(marks, 0, p0, p1, hw0, hw1, 0.07f, markY);
                RibbonLine(marks, 0, p0, p1, -hw0, -hw1, 0.07f, markY);
            }

            BuildLongHighway(hwy, marks, groundY);
        }

        // Long straight highway east + hairpin + return leg, sharing the HIGHWAY
        // mesh/submeshes with the curved loop. The river crossing is a concrete
        // viaduct with slab sides, parapets and piers baked into submesh 1.
        static void BuildLongHighway(MeshData hwy, MeshData marks, float groundY)
        {
            List<CassWorldLayout.HighwayPoint> pts = CassWorldLayout.SampleLongHighway();
            int n = pts.Count;
            float total = pts[n - 1].S;
            float baseY = groundY + RoadLift;
            float markY = groundY + MarkLift;
            float brMinX = CassWorldLayout.LongHighwayBridgeXMin;
            float brMaxX = CassWorldLayout.LongHighwayBridgeXMax;
            float slabDepth = CassWorldLayout.LongHighwayBridgeSlabDepth;
            float parapetH = CassWorldLayout.LongHighwayBridgeParapetH;

            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i];
                CassWorldLayout.HighwayPoint p1 = pts[i + 1];
                float hw0 = CassWorldLayout.LongHighwayHalfWidthAt(p0.S, total);
                float hw1 = CassWorldLayout.LongHighwayHalfWidthAt(p1.S, total);
                Vector3 R0 = V(p0.Pos + p0.Right * hw0, baseY + p0.Height);
                Vector3 L0 = V(p0.Pos - p0.Right * hw0, baseY + p0.Height);
                Vector3 R1 = V(p1.Pos + p1.Right * hw1, baseY + p1.Height);
                Vector3 L1 = V(p1.Pos - p1.Right * hw1, baseY + p1.Height);
                hwy.Quad(0, R0, L0, L1, R1);

                float midX = (p0.Pos.x + p1.Pos.x) * 0.5f;
                bool bridgeSpan = midX >= brMinX && midX <= brMaxX;
                float deckY0 = baseY + p0.Height;
                float deckY1 = baseY + p1.Height;
                float skirt0 = bridgeSpan ? deckY0 - slabDepth : groundY;
                float skirt1 = bridgeSpan ? deckY1 - slabDepth : groundY;

                if (bridgeSpan || p0.Height > 0.02f || p1.Height > 0.02f)
                {
                    Vector3 R0b = V(p0.Pos + p0.Right * hw0, skirt0);
                    Vector3 R1b = V(p1.Pos + p1.Right * hw1, skirt1);
                    Vector3 L0b = V(p0.Pos - p0.Right * hw0, skirt0);
                    Vector3 L1b = V(p1.Pos - p1.Right * hw1, skirt1);
                    hwy.Quad(HwyConcrete, R0, R1, R1b, R0b);
                    hwy.Quad(HwyConcrete, L1, L0, L0b, L1b);
                    if (bridgeSpan) hwy.Quad(HwyConcrete, R1b, L1b, L0b, R0b);
                }

                if (bridgeSpan)
                {
                    Vector3 tan3 = new Vector3(p0.Tangent.x + p1.Tangent.x, 0f, p0.Tangent.y + p1.Tangent.y).normalized;
                    Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                    Vector3 mid = new Vector3((p0.Pos.x + p1.Pos.x) * 0.5f, 0f, (p0.Pos.y + p1.Pos.y) * 0.5f);
                    float segLen = Vector2.Distance(p0.Pos, p1.Pos);
                    float deckMidY = (deckY0 + deckY1) * 0.5f;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        float lat = sgn * ((hw0 + hw1) * 0.5f + 0.225f);
                        Vector3 pc = mid + right3 * lat + Vector3.up * (deckMidY + parapetH * 0.5f);
                        Box(hwy, HwyConcrete, pc, right3, tan3, 0.225f, segLen * 0.5f + 0.02f, parapetH * 0.5f, false);
                    }
                }
            }

            // Viaduct piers under both river crossings.
            for (float s = 6f; s < total; s += 18f)
            {
                CassWorldLayout.HighwayPoint p = CassWorldLayout.EvaluateLongHighway(pts, s);
                if (p.Pos.x < brMinX + 2f || p.Pos.x > brMaxX - 2f) continue;
                Vector3 tan3 = new Vector3(p.Tangent.x, 0f, p.Tangent.y).normalized;
                Vector3 right3 = new Vector3(tan3.z, 0f, -tan3.x);
                float top = baseY + p.Height - slabDepth;
                float hUp = Mathf.Max(0.2f, (top - groundY) * 0.5f);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector3 c = V(p.Pos + p.Right * (sgn * 4.1f), groundY + hUp);
                    Box(hwy, HwyConcrete, c, right3, tan3, 0.65f, 0.8f, hUp, false);
                }
            }

            // Markings: centre dashes + edge lines away from the merge ends.
            for (float s = 1.2f; s + 2.2f <= total - 1.2f; s += 5.2f)
            {
                CassWorldLayout.HighwayPoint a = CassWorldLayout.EvaluateLongHighway(pts, s);
                CassWorldLayout.HighwayPoint b = CassWorldLayout.EvaluateLongHighway(pts, s + 2.2f);
                RibbonLine(marks, 0, a, b, 0f, 0f, 0.08f, markY);
            }
            for (int i = 0; i < n - 1; i++)
            {
                CassWorldLayout.HighwayPoint p0 = pts[i];
                CassWorldLayout.HighwayPoint p1 = pts[i + 1];
                if (p0.S < CassWorldLayout.LongHighwayMergeLength + 1f || p1.S > total - CassWorldLayout.LongHighwayMergeLength - 1f) continue;
                float hw0 = CassWorldLayout.LongHighwayHalfWidthAt(p0.S, total) - 0.38f;
                float hw1 = CassWorldLayout.LongHighwayHalfWidthAt(p1.S, total) - 0.38f;
                RibbonLine(marks, 0, p0, p1, hw0, hw1, 0.07f, markY);
                RibbonLine(marks, 0, p0, p1, -hw0, -hw1, 0.07f, markY);
            }
        }

        static Mesh BuildOffroadMesh(float groundY, Vector3 origin)
        {
            const float step = 1.5f;
            float x0 = CassWorldLayout.OffroadXMin, x1 = CassWorldLayout.OffroadXMax;
            float z0 = CassWorldLayout.OffroadZMin, z1 = CassWorldLayout.OffroadZMax;
            int nx = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / step));
            int nz = Mathf.Max(2, Mathf.RoundToInt((z1 - z0) / step));

            List<Vector3> verts = new List<Vector3>((nx + 1) * (nz + 1));
            for (int iz = 0; iz <= nz; iz++)
            {
                float z = z0 + (z1 - z0) * iz / nz;
                for (int ix = 0; ix <= nx; ix++)
                {
                    float x = x0 + (x1 - x0) * ix / nx;
                    float y = groundY + CassWorldLayout.OffroadHeightAt(x, z) + 0.015f;
                    verts.Add(new Vector3(x, y, z) - origin);
                }
            }

            List<int> tris = new List<int>(nx * nz * 6);
            for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                int a = iz * (nx + 1) + ix;
                int b = (iz + 1) * (nx + 1) + ix;
                int c = (iz + 1) * (nx + 1) + ix + 1;
                int d = iz * (nx + 1) + ix + 1;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }

            Mesh mesh = new Mesh();
            mesh.name = "OFFROAD";
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildRiver(MeshData m, float groundY)
        {
            QuadTop(m, 0, CassWorldLayout.RiverXMin, CassWorldLayout.RiverXMax,
                CassWorldLayout.RiverZMin, CassWorldLayout.RiverZMax, groundY + 0.016f);
        }

        // Thin square-section tube between two world points (bridge stay cables).
        static void SegmentBox(MeshData m, int sub, Vector3 a, Vector3 b, float halfW)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            Vector3 refUp = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            Vector3 side = Vector3.Cross(axis, refUp).normalized;
            Vector3 perp = Vector3.Cross(axis, side).normalized;
            float h = halfW;
            Vector3 a1 = a + side * h + perp * h;
            Vector3 a2 = a - side * h + perp * h;
            Vector3 a3 = a - side * h - perp * h;
            Vector3 a4 = a + side * h - perp * h;
            Vector3 b1 = b + side * h + perp * h;
            Vector3 b2 = b - side * h + perp * h;
            Vector3 b3 = b - side * h - perp * h;
            Vector3 b4 = b + side * h - perp * h;
            m.Quad(sub, a2, b2, b1, a1);
            m.Quad(sub, a4, b4, b3, a3);
            m.Quad(sub, a1, b1, b4, a4);
            m.Quad(sub, a3, b3, b2, a2);
            m.Quad(sub, a1, a4, a3, a2);
            m.Quad(sub, b1, b2, b3, b4);
        }

        // ---------------- blocks ----------------

        static void BuildBlocksSidewalks(MeshData m, float groundY)
        {
            float y0 = groundY, y1 = groundY + SidewalkH;
            for (int i = 0; i < RoadX.Length - 1; i++)
            for (int j = 0; j < RoadZ.Length - 1; j++)
            {
                float bx0 = RoadX[i] + RoadHalf, bx1 = RoadX[i + 1] - RoadHalf;
                float bz0 = RoadZ[j] + RoadHalf, bz1 = RoadZ[j + 1] - RoadHalf;
                AxisBox(m, 0, bx0, bx1, y0, y1, bz0, bz0 + SidewalkW);
                AxisBox(m, 0, bx0, bx1, y0, y1, bz1 - SidewalkW, bz1);
                AxisBox(m, 0, bx0, bx0 + SidewalkW, y0, y1, bz0 + SidewalkW, bz1 - SidewalkW);
                AxisBox(m, 0, bx1 - SidewalkW, bx1, y0, y1, bz0 + SidewalkW, bz1 - SidewalkW);
            }
        }

        static void BuildBlocksAndBuildings(MeshData bld, MeshData hse, float groundY, Bounds gb)
        {
            System.Random rng = new System.Random(Seed);
            for (int i = 0; i < RoadX.Length - 1; i++)
            for (int j = 0; j < RoadZ.Length - 1; j++)
            {
                float bx0 = RoadX[i] + RoadHalf, bx1 = RoadX[i + 1] - RoadHalf;
                float bz0 = RoadZ[j] + RoadHalf, bz1 = RoadZ[j + 1] - RoadHalf;
                float ix0 = bx0 + SidewalkW, ix1 = bx1 - SidewalkW;
                float iz0 = bz0 + SidewalkW, iz1 = bz1 - SidewalkW;
                // The spawn house owns its block; generated towers would sit inside it.
                if (CassSpawnLayout.IsSpawnBlock(bx0, bx1, bz0, bz1)) continue;
                // Parks, skate park, curved avenue, POIs and the boarded-up dealership own their blocks.
                if (CassWorldLayout.IsParkBlock(bx0, bx1, bz0, bz1) ||
                    CassWorldLayout.IsSkateBlock(bx0, bx1, bz0, bz1) ||
                    CassWorldLayout.IsAvenueBlock(bx0, bx1, bz0, bz1)) continue;
                int poi = CassWorldLayout.PoiKindForBlock(bx0, bx1, bz0, bz1);
                if (poi != CassWorldLayout.PoiNone)
                {
                    BuildPoiShell(bld, groundY, poi);
                    continue;
                }
                if (CassWorldLayout.IsDealershipBlock(bx0, bx1, bz0, bz1))
                {
                    AddDealership(bld, groundY);
                    continue;
                }
                // Keep buildings off the curved parkway ribbon.
                if (CassWorldLayout.ParkwayNearRect(bx0, bx1, bz0, bz1, CassWorldLayout.ParkwayClearance)) continue;
                bool city = CassWorldLayout.IsCityBlock(bx0, bx1, bz0, bz1);
                bool alley = CassWorldLayout.HasAlley(bx0, bx1, bz0, bz1);

                if (CassWorldLayout.IsOldTownBlock(bx0, bx1, bz0, bz1))
                {
                    BuildOldTownBlock(bld, groundY, rng, ix0, ix1, iz0, iz1);
                }
                else if (CassWorldLayout.IsIndustrialBlock(bx0, bx1, bz0, bz1))
                {
                    BuildIndustrialBlock(bld, groundY, rng, ix0, ix1, iz0, iz1);
                }
                else if (city)
                {
                    float cellW = (ix1 - ix0) * 0.5f, cellD = (iz1 - iz0) * 0.5f;
                    for (int col = 0; col < 2; col++)
                    for (int row = 0; row < 2; row++)
                    {
                        float cx0 = ix0 + col * cellW, cx1 = cx0 + cellW;
                        float cz0 = iz0 + row * cellD, cz1 = cz0 + cellD;
                        // Leave the mid-block alley lanes clear when this block has alleys.
                        float wMax = alley ? cellW - 3.6f : cellW - 1.2f;
                        float dMax = alley ? cellD - 3.6f : cellD - 1.2f;
                        float w = Mathf.Min(Rand(rng, 9.6f, 11.6f), wMax);
                        float d = Mathf.Min(Rand(rng, 9.6f, 11.6f), dMax);
                        float jx = alley ? 0f : Mathf.Max(0f, (cellW - w) * 0.5f - 0.5f);
                        float jz = alley ? 0f : Mathf.Max(0f, (cellD - d) * 0.5f - 0.5f);
                        float cx = (cx0 + cx1) * 0.5f + Rand(rng, -jx, jx);
                        float cz = (cz0 + cz1) * 0.5f + Rand(rng, -jz, jz);
                        int floors = 3 + rng.Next(6);
                        int wall = PickWall(rng);
                        int doorSide = col == 0 ? 3 : 2;
                        AddBuilding(bld, groundY, cx, cz, w, d, floors, wall, doorSide);
                    }
                }
                else
                {
                    float rowX0 = ix0 + 0.6f, rowX1 = ix1 - 0.6f;
                    float blockDepth = bz1 - bz0;
                    HouseRowAlongX(hse, groundY, rng, rowX0, rowX1, bz1 - SidewalkW - Yard, +1);
                    if (blockDepth >= 27f)
                    {
                        HouseRowAlongX(hse, groundY, rng, rowX0, rowX1, bz0 + SidewalkW + Yard, -1);
                        float zLo = iz0 + Yard + 7.8f + 1.0f;
                        float zHi = iz1 - Yard - 7.8f - 1.0f;
                        // Side rows are dropped when a rear alley cuts through the middle of the block.
                        if (!alley && zHi - zLo > 5.4f)
                        {
                            HouseRowAlongZ(hse, groundY, rng, zLo, zHi, bx1 - SidewalkW - Yard, +1);
                            HouseRowAlongZ(hse, groundY, rng, zLo, zHi, bx0 + SidewalkW + Yard, -1);
                        }
                    }
                }
            }
        }

        // ---------------- districts (old town, industrial park, dealership) ----------------

        static void BuildOldTownBlock(MeshData bld, float groundY, System.Random rng, float ix0, float ix1, float iz0, float iz1)
        {
            float wSpan = ix1 - ix0;
            const float gap = 0.9f;
            float w = (wSpan - gap * 2f) / 3f;
            // Shopfront rows on the south (+1, faces -Z) and north (faces +Z) edges.
            for (int side = 0; side < 2; side++)
            {
                float depth = Rand(rng, 7.4f, 8.4f);
                float cz = side == 0 ? iz0 + depth * 0.5f : iz1 - depth * 0.5f;
                for (int k = 0; k < 3; k++)
                {
                    float cx = ix0 + w * (k + 0.5f) + gap * k;
                    AddBuilding(bld, groundY, cx, cz, w - 0.25f, depth, rng.Next(2, 4), PickWall(rng), side == 0 ? 1 : 0);
                }
            }
            // East + west rows fill the middle of the block.
            float innerZ0 = iz0 + 9.4f, innerZ1 = iz1 - 9.4f;
            if (innerZ1 - innerZ0 > 9f)
            {
                float depth = Rand(rng, 7.2f, 8.2f);
                float len = innerZ1 - innerZ0;
                float wZ = (len - 0.8f) * 0.5f;
                for (int k = 0; k < 2; k++)
                {
                    float cz = innerZ0 + wZ * (k + 0.5f) + 0.8f * k;
                    AddBuilding(bld, groundY, ix0 + depth * 0.5f, cz, depth, wZ - 0.25f, rng.Next(2, 4), PickWall(rng), 3);
                    AddBuilding(bld, groundY, ix1 - depth * 0.5f, cz, depth, wZ - 0.25f, rng.Next(2, 4), PickWall(rng), 2);
                }
            }
        }

        static void BuildIndustrialBlock(MeshData bld, float groundY, System.Random rng, float ix0, float ix1, float iz0, float iz1)
        {
            float w = Mathf.Min(26f, (ix1 - ix0) * 0.72f);
            float d = Mathf.Min(20f, (iz1 - iz0) * 0.72f);
            float cx = (ix0 + ix1) * 0.5f - 2.5f + Rand(rng, -1.5f, 1.5f);
            float cz = (iz0 + iz1) * 0.5f + Rand(rng, -1.5f, 1.5f);
            AddBuilding(bld, groundY, cx, cz, w, d, rng.Next(1, 3), PickWall(rng), 2);

            // Low annex in the remaining east strip of the block.
            float ax0 = cx + w * 0.5f + 0.9f;
            float ax1 = ix1 - 0.4f;
            if (ax1 - ax0 > 5f)
            {
                float aw = ax1 - ax0;
                AddBuilding(bld, groundY, (ax0 + ax1) * 0.5f, cz + Rand(rng, -2.5f, 2.5f),
                    aw, Mathf.Min(11f, d * 0.7f), 1, 1, 3);
            }
        }

        // Boarded-up showroom on the block east of the spawn house.
        // Shell + concrete lot pad go into BUILDINGS; boards, roof sign and
        // "COMING SOON" letters are baked into PROPS by BuildDealershipProps.
        static void AddDealership(MeshData m, float groundY)
        {
            buildingCount++;
            const float cx = 66f, cz = 15f, w = 16f, d = 14f, h = 6.4f;
            float hw = w * 0.5f, hd = d * 0.5f;
            Vector3 c = new Vector3(cx, groundY, cz);
            Vector3 up = Vector3.up;

            // Concrete lot pad across the whole block interior.
            AxisBox(m, 1, CassWorldLayout.DealershipXMin + 2f, CassWorldLayout.DealershipXMax - 2f,
                groundY, groundY + 0.035f, CassWorldLayout.DealershipZMin + 2f, CassWorldLayout.DealershipZMax - 2f);

            // Shell walls.
            Plane(m, 1, c + Vector3.forward * hd + up * (h * 0.5f), Vector3.right, up, hw, h * 0.5f);
            Plane(m, 1, c + Vector3.back * hd + up * (h * 0.5f), Vector3.left, up, hw, h * 0.5f);
            Plane(m, 1, c + Vector3.right * hw + up * (h * 0.5f), Vector3.back, up, hd, h * 0.5f);
            Plane(m, 1, c + Vector3.left * hw + up * (h * 0.5f), Vector3.forward, up, hd, h * 0.5f);
            float roofY = groundY + h;
            QuadTop(m, BldRoof, cx - hw, cx + hw, cz - hd, cz + hd, roofY);

            float pt = 0.36f, ph = 0.55f;
            AxisBox(m, BldRoof, cx - hw, cx + hw, roofY, roofY + ph, cz + hd - pt, cz + hd);
            AxisBox(m, BldRoof, cx - hw, cx + hw, roofY, roofY + ph, cz - hd, cz - hd + pt);
            AxisBox(m, BldRoof, cx - hw, cx - hw + pt, roofY, roofY + ph, cz - hd + pt, cz + hd - pt);
            AxisBox(m, BldRoof, cx + hw - pt, cx + hw, roofY, roofY + ph, cz - hd + pt, cz + hd - pt);

            // Full-width showroom glazing + twin glass doors on the front (-Z).
            Plane(m, BldWindow, c + Vector3.back * (hd + 0.03f) + up * 2.75f, Vector3.left, up, hw - 0.7f, 2.35f);
            Plane(m, BldWindow, c + Vector3.back * (hd + 0.05f) + up * 1.25f + Vector3.left * 2.2f, Vector3.left, up, 0.9f, 1.2f);
            Plane(m, BldWindow, c + Vector3.back * (hd + 0.05f) + up * 1.25f + Vector3.right * 2.2f, Vector3.left, up, 0.9f, 1.2f);
            // Rear service door.
            Plane(m, BldDoor, c + Vector3.forward * (hd + 0.03f) + up * 1.2f, Vector3.right, up, 0.8f, 1.2f);
        }

        static void BuildOuterRows(MeshData hse, float groundY, System.Random rng, Bounds gb)
        {
            // West strip beside the first x road, houses facing +X.
            float westFront = (RoadX[0] - RoadHalf) - SidewalkW - Yard;
            for (float z = RoadZ[0] - 36f; ; )
            {
                float w = Rand(rng, 6.8f, 7.4f);
                if (z + w > RoadZ[RoadZ.Length - 1] + 12f) break;
                float d = Rand(rng, 7.0f, 7.6f);
                // The scenic parkway bows outside the west edge; drop the strip
                // houses whose lot would sit in its shoulder or lane.
                float hseX0 = westFront - d, hseZ0 = z, hseZ1 = z + w;
                bool onParkway = CassWorldLayout.NearExtraCurve(CassWorldLayout.CurveParkway,
                    hseX0, westFront, hseZ0, hseZ1, CassWorldLayout.ParkwayHalfWidth + 3.2f);
                if (!onParkway && westFront - d >= gb.min.x + 0.8f)
                {
                    AddHouse(hse, groundY, Vector3.back, Vector3.right, westFront - d * 0.5f, z + w * 0.5f, w, d,
                        Rand(rng, 2.8f, 3.4f), Rand(rng, 1.15f, 1.75f), PickWall(rng), PickRoof(rng), rng);
                }
                z += w + 1.8f;
            }

            // South strip below the first z road, houses facing +Z; leaves the river channel clear.
            float southFront = (RoadZ[0] - RoadHalf) - SidewalkW - Yard;
            float riverPad = 4f;
            float southMaxX = Mathf.Min(gb.max.x - 4f, CassWorldLayout.OuterRowXMax);
            for (float x = RoadX[0] - 36f; ; )
            {
                float w = Rand(rng, 6.8f, 7.4f);
                if (x + w > southMaxX) break;
                float d = Rand(rng, 7.0f, 7.6f);
                float cx = x + w * 0.5f;
                bool inRiver = cx + w * 0.5f > CassWorldLayout.RiverXMin - riverPad &&
                               cx - w * 0.5f < CassWorldLayout.RiverXMax + riverPad;
                if (!inRiver && southFront - d >= gb.min.z + 0.8f)
                {
                    AddHouse(hse, groundY, Vector3.right, Vector3.forward, cx, southFront - d * 0.5f, w, d,
                        Rand(rng, 2.8f, 3.4f), Rand(rng, 1.15f, 1.75f), PickWall(rng), PickRoof(rng), rng);
                }
                x += w + 1.8f;
            }
        }

        static void HouseRowAlongX(MeshData m, float groundY, System.Random rng, float xStart, float xEnd, float frontZ, int dirZ)
        {
            const int count = 3;
            float[] widths = new float[count];
            float[] gaps = new float[count - 1];
            float wSum = 0f, gapSum = 0f;
            for (int i = 0; i < count; i++) { widths[i] = Rand(rng, 6.8f, 7.5f); wSum += widths[i]; }
            for (int i = 0; i < gaps.Length; i++) { gaps[i] = Rand(rng, 1.1f, 1.6f); gapSum += gaps[i]; }

            float rowLen = xEnd - xStart;
            float total = wSum + gapSum;
            if (total > rowLen)
            {
                float f = Mathf.Max(0.5f, (rowLen - gapSum) / wSum);
                wSum = 0f;
                for (int i = 0; i < count; i++) { widths[i] *= f; wSum += widths[i]; }
                total = wSum + gapSum;
            }

            Vector3 normal = dirZ > 0 ? Vector3.forward : Vector3.back;
            Vector3 right = dirZ > 0 ? Vector3.right : Vector3.left;
            float cursor = xStart + (rowLen - total) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float w = widths[i];
                float cx = cursor + w * 0.5f;
                cursor += w + (i < gaps.Length ? gaps[i] : 0f);
                float d = Rand(rng, 7.0f, 7.8f);
                float cz = frontZ - dirZ * (d * 0.5f);
                AddHouse(m, groundY, right, normal, cx, cz, w, d, Rand(rng, 2.8f, 3.4f), Rand(rng, 1.15f, 1.75f),
                    PickWall(rng), PickRoof(rng), rng);
            }
        }

        static void HouseRowAlongZ(MeshData m, float groundY, System.Random rng, float zStart, float zEnd, float frontX, int dirX)
        {
            float rowLen = zEnd - zStart;
            float w = Mathf.Min(7.0f, rowLen);
            if (w < 5.4f) return;
            float cz = (zStart + zEnd) * 0.5f;
            float d = Rand(rng, 7.0f, 7.6f);
            float cx = frontX - dirX * (d * 0.5f);
            Vector3 normal = dirX > 0 ? Vector3.right : Vector3.left;
            Vector3 right = dirX > 0 ? Vector3.back : Vector3.forward;
            AddHouse(m, groundY, right, normal, cx, cz, w, d, Rand(rng, 2.8f, 3.4f), Rand(rng, 1.15f, 1.75f),
                PickWall(rng), PickRoof(rng), rng);
        }

        static int PickWall(System.Random rng) { return rng.Next(WallSubCount); }
        static int PickRoof(System.Random rng) { return rng.NextDouble() < 0.62 ? HseRoofTile : HseRoofDark; }
        static float Rand(System.Random rng, float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        // ---------------- house ----------------

        static void AddHouse(MeshData m, float groundY, Vector3 right, Vector3 normal, float cx, float cz,
            float w, float d, float h, float roofH, int wallSub, int roofSub, System.Random rng)
        {
            houseCount++;
            Vector3 c = new Vector3(cx, groundY, cz);
            float hw = w * 0.5f, hd = d * 0.5f;
            Vector3 up = Vector3.up;

            Vector3 P(float r, float n, float u) { return c + right * r + normal * n + up * u; }

            // Walls (no bottom face: sits on the ground plane).
            m.Quad(wallSub, P(-hw, hd, 0f), P(hw, hd, 0f), P(hw, hd, h), P(-hw, hd, h));
            m.Quad(wallSub, P(hw, -hd, 0f), P(-hw, -hd, 0f), P(-hw, -hd, h), P(hw, -hd, h));
            m.Quad(wallSub, P(hw, hd, 0f), P(hw, -hd, 0f), P(hw, -hd, h), P(hw, hd, h));
            m.Quad(wallSub, P(-hw, -hd, 0f), P(-hw, hd, 0f), P(-hw, hd, h), P(-hw, -hd, h));

            // Gable end triangles.
            m.Tri(wallSub, P(hw, hd, h), P(hw, -hd, h), P(hw, 0f, h + roofH));
            m.Tri(wallSub, P(-hw, -hd, h), P(-hw, hd, h), P(-hw, 0f, h + roofH));

            // Pitched roof: ridge runs along the facade width.
            float R = hw + 0.28f, D = hd + 0.28f, ridge = h + roofH;
            m.Quad(roofSub, P(-R, D, h), P(R, D, h), P(R, 0f, ridge), P(-R, 0f, ridge));
            m.Quad(roofSub, P(R, -D, h), P(-R, -D, h), P(-R, 0f, ridge), P(R, 0f, ridge));
            m.Quad(roofSub, P(-R, D, h - 0.12f), P(R, D, h - 0.12f), P(R, D, h), P(-R, D, h));
            m.Quad(roofSub, P(R, -D, h - 0.12f), P(-R, -D, h - 0.12f), P(-R, -D, h), P(R, -D, h));

            // Chimney on most houses.
            if (rng.NextDouble() < 0.72)
            {
                float top = h + roofH + 0.42f, bottom = h + 0.06f;
                Vector3 cc = P(w * 0.24f, d * 0.12f, (top + bottom) * 0.5f);
                Box(m, 0, cc, right, normal, 0.31f, 0.31f, (top - bottom) * 0.5f, false);
            }

            // Front: two windows + door. Back: two windows. Sides: one window each.
            Plane(m, HseWindow, P(-w * 0.29f, hd + 0.02f, 1.55f), right, up, 0.55f, 0.6f);
            Plane(m, HseWindow, P(w * 0.29f, hd + 0.02f, 1.55f), right, up, 0.55f, 0.6f);
            Plane(m, HseDoor, P(0f, hd + 0.03f, 1.03f), right, up, 0.48f, 1.03f);
            Plane(m, HseWindow, P(-w * 0.24f, -(hd + 0.02f), 1.55f), -right, up, 0.55f, 0.6f);
            Plane(m, HseWindow, P(w * 0.24f, -(hd + 0.02f), 1.55f), -right, up, 0.55f, 0.6f);
            Plane(m, HseWindow, P(hw + 0.02f, 0f, 1.55f), -normal, up, 0.5f, 0.6f);
            Plane(m, HseWindow, P(-(hw + 0.02f), 0f, 1.55f), normal, up, 0.5f, 0.6f);
        }

        // ---------------- city building ----------------

        static void AddBuilding(MeshData m, float groundY, float cx, float cz, float w, float d, int floors, int wallSub, int doorSide)
        {
            buildingCount++;
            Vector3 c = new Vector3(cx, groundY, cz);
            const float floorH = 3.1f, groundFloorH = 3.4f, parapetBase = 0.7f;
            float bodyH = groundFloorH + (floors - 1) * floorH + parapetBase;
            float hw = w * 0.5f, hd = d * 0.5f;
            Vector3 up = Vector3.up;

            Plane(m, wallSub, c + Vector3.forward * hd + up * (bodyH * 0.5f), Vector3.right, up, hw, bodyH * 0.5f);
            Plane(m, wallSub, c + Vector3.back * hd + up * (bodyH * 0.5f), Vector3.left, up, hw, bodyH * 0.5f);
            Plane(m, wallSub, c + Vector3.right * hw + up * (bodyH * 0.5f), Vector3.back, up, hd, bodyH * 0.5f);
            Plane(m, wallSub, c + Vector3.left * hw + up * (bodyH * 0.5f), Vector3.forward, up, hd, bodyH * 0.5f);

            float roofY = groundY + bodyH;
            QuadTop(m, BldRoof, cx - hw, cx + hw, cz - hd, cz + hd, roofY);

            // Parapet ring + rooftop plant box.
            float pt = 0.36f, ph = 0.55f;
            AxisBox(m, BldRoof, cx - hw, cx + hw, roofY, roofY + ph, cz + hd - pt, cz + hd);
            AxisBox(m, BldRoof, cx - hw, cx + hw, roofY, roofY + ph, cz - hd, cz - hd + pt);
            AxisBox(m, BldRoof, cx - hw, cx - hw + pt, roofY, roofY + ph, cz - hd + pt, cz + hd - pt);
            AxisBox(m, BldRoof, cx + hw - pt, cx + hw, roofY, roofY + ph, cz - hd + pt, cz + hd - pt);
            AxisBox(m, wallSub, cx + w * 0.02f, cx + w * 0.34f, roofY, roofY + 1.5f, cz - d * 0.28f, cz - d * 0.04f);

            // Facade sides: 0:+Z 1:-Z 2:+X 3:-X
            Vector3[] nrm = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            Vector3[] rgt = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward };
            float[] planeOff = { hd, hd, hw, hw };
            float[] facadeLen = { w, w, d, d };

            for (int s = 0; s < 4; s++)
            {
                float L = facadeLen[s];
                int cols = Mathf.Max(2, Mathf.FloorToInt((L - 1.4f) / 2.5f));
                float usable = L - 2.2f;
                float pitch = usable / cols;
                float winW = Mathf.Min(1.5f, pitch * 0.62f);
                const float winH = 1.65f;
                for (int f = 0; f < floors; f++)
                {
                    float baseY = f == 0 ? 0f : groundFloorH + (f - 1) * floorH;
                    float winY = baseY + (f == 0 ? 1.75f : 1.60f);
                    for (int k = 0; k < cols; k++)
                    {
                        float along = -usable * 0.5f + pitch * (k + 0.5f);
                        if (s == doorSide && f == 0 && Mathf.Abs(along) < 1.5f) continue;
                        Vector3 centre = c + nrm[s] * (planeOff[s] + 0.02f) + rgt[s] * along + up * winY;
                        Plane(m, BldWindow, centre, rgt[s], up, winW * 0.5f, winH * 0.5f);
                    }
                }
            }

            Vector3 door = c + nrm[doorSide] * (planeOff[doorSide] + 0.03f) + up * 1.18f;
            Plane(m, BldDoor, door, rgt[doorSide], up, 0.76f, 1.18f);
        }

        // ---------------- mesh primitives ----------------

        static void QuadTop(MeshData m, int sub, float x0, float x1, float z0, float z1, float y)
        {
            m.Quad(sub, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0));
        }

        // Flat quad; t1 x t2 must equal the outward normal.
        static void Plane(MeshData m, int sub, Vector3 centre, Vector3 t1, Vector3 t2, float h1, float h2)
        {
            Vector3 a = centre - t1 * h1 - t2 * h2;
            Vector3 b = centre + t1 * h1 - t2 * h2;
            Vector3 c = centre + t1 * h1 + t2 * h2;
            Vector3 d = centre - t1 * h1 + t2 * h2;
            m.Quad(sub, a, b, c, d);
        }

        // Box in the frame (right, normal, up); winding derived from cross(t1, t2) = outward.
        static void Box(MeshData m, int sub, Vector3 centre, Vector3 right, Vector3 normal, float hRight, float hNormal, float hUp, bool bottom)
        {
            Vector3 up = Vector3.up;
            Face(m, sub, centre, up, hUp, normal, hNormal, right, hRight);
            if (bottom) Face(m, sub, centre, -up, hUp, right, hRight, normal, hNormal);
            Face(m, sub, centre, normal, hNormal, right, hRight, up, hUp);
            Face(m, sub, centre, -normal, hNormal, -right, hRight, up, hUp);
            Face(m, sub, centre, right, hRight, -normal, hNormal, up, hUp);
            Face(m, sub, centre, -right, hRight, normal, hNormal, up, hUp);
        }

        static void Face(MeshData m, int sub, Vector3 centre, Vector3 o, float ho, Vector3 t1, float h1, Vector3 t2, float h2)
        {
            Vector3 fc = centre + o * ho;
            m.Quad(sub,
                fc - t1 * h1 - t2 * h2,
                fc + t1 * h1 - t2 * h2,
                fc + t1 * h1 + t2 * h2,
                fc - t1 * h1 + t2 * h2);
        }

        static void AxisBox(MeshData m, int sub, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            Box(m, sub, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f),
                Vector3.right, Vector3.forward, (x1 - x0) * 0.5f, (z1 - z0) * 0.5f, (y1 - y0) * 0.5f, false);
        }

        // ---------------- asset + scene helpers ----------------

        sealed class MeshData
        {
            readonly Vector3 origin;
            readonly List<Vector3>[] verts;
            readonly List<int>[] tris;

            public MeshData(int submeshes, Vector3 worldOrigin)
            {
                origin = worldOrigin;
                verts = new List<Vector3>[submeshes];
                tris = new List<int>[submeshes];
                for (int i = 0; i < submeshes; i++) { verts[i] = new List<Vector3>(); tris[i] = new List<int>(); }
            }

            public int VertexCount { get { int n = 0; for (int i = 0; i < verts.Length; i++) n += verts[i].Count; return n; } }
            public int TriangleCount { get { int n = 0; for (int i = 0; i < tris.Length; i++) n += tris[i].Count / 3; return n; } }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
            {
                List<Vector3> v = verts[sub];
                List<int> t = tris[sub];
                int i0 = v.Count;
                v.Add(a - origin); v.Add(b - origin); v.Add(c - origin);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Tri(sub, a, b, c);
                Tri(sub, a, c, d);
            }

            public Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh();
                mesh.name = name;
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                List<Vector3> all = new List<Vector3>();
                List<int>[] final = new List<int>[verts.Length];
                for (int s = 0; s < verts.Length; s++)
                {
                    int baseIndex = all.Count;
                    all.AddRange(verts[s]);
                    List<int> list = new List<int>(tris[s].Count);
                    for (int i = 0; i < tris[s].Count; i++) list.Add(tris[s][i] + baseIndex);
                    final[s] = list;
                }
                mesh.SetVertices(all);
                mesh.subMeshCount = verts.Length;
                for (int s = 0; s < verts.Length; s++) mesh.SetTriangles(final[s], s);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static Material MakeMat(string name, Color baseCol, float smoothness, bool emissive, Color emission)
        {
            string path = MatFolder + "/" + name + ".mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Existing material assets are authored content: a rebuild must never
            // overwrite a tuned colour or smoothness the user set in the inspector.
            if (mat != null) return mat;

            mat = new Material(sh);
            mat.name = name;
            AssetDatabase.CreateAsset(mat, path);

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            mat.color = baseCol;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Mesh SaveMesh(string path, Mesh mesh)
        {
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        static GameObject MakeMeshObject(Transform parent, string name, Mesh mesh, Material[] mats, bool collider)
        {
            GameObject go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            if (collider)
            {
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = false;
            }
            return go;
        }

        static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
