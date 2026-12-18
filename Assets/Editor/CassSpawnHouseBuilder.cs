using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CassPrototype.EditorTools
{
    // Bakes the spawn house on the block east of the original spawn junction.
    //
    //   SPAWN_HOUSE (child of Map, offset so every child uses world coordinates)
    //     SHELL      floor, walls with door/window openings, gable roof, gable ends
    //     GARAGE     attached west bay: roller door opening, flat roof, 8 bays
    //     EXTERIOR   driveway, front path, porch, window trim, hedges
    //     INTERIOR   bed, TV, sofa, coffee table, dining table, kitchen, wardrobe
    //     LIGHTS     warm point lights so the interior reads at night
    //
    // The player and the G4 are moved into bay 0 and the front door respectively, and
    // a CassScooterSpawner root is wired so every lobby member gets their own bay.
    // Idempotent: the old SPAWN_HOUSE is destroyed and rebuilt every run.
    public static class CassSpawnHouseBuilder
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string RootName = "SPAWN_HOUSE";
        const string SpawnerRootName = "SCOOTER_SPAWNER";
        const string MatFolder = "Assets/Materials/Cass/Map";

        static Transform root;
        static float gy;

        static Material matWall, matTrim, matFloor, matRoof, matGlass, matDoor;
        static Material matFabric, matBed, matSide, matAsphalt, matHedge, matMetal;

        public static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new System.Exception("SampleScene not found: " + ScenePath);

            GameObject mapGo = FindRoot(scene, "Map");
            if (mapGo == null) throw new System.Exception("Map root missing from SampleScene.");
            gy = GroundHeight(mapGo.transform);

            Transform old = mapGo.transform.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject rootGo = new GameObject(RootName);
            rootGo.transform.SetParent(mapGo.transform, false);
            // Map sits at (-1.29, 0, -2.77); cancel it so children are authored in world space.
            rootGo.transform.localPosition = -mapGo.transform.position;
            rootGo.transform.localRotation = Quaternion.identity;
            rootGo.transform.localScale = Vector3.one;
            root = rootGo.transform;

            LoadMaterials();
            BuildShell();
            BuildGarage();
            BuildExterior();
            BuildInterior();
            BuildLights();
            WireSpawner(scene);
            PlaceSceneSpawns();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            int renderers = rootGo.GetComponentsInChildren<Renderer>(true).Length;
            int colliders = rootGo.GetComponentsInChildren<Collider>(true).Length;
            Debug.Log("[CASS] SPAWN HOUSE built groundY=" + gy.ToString("0.0000") +
                      " renderers=" + renderers + " colliders=" + colliders +
                      " bays=" + CassSpawnLayout.GarageSlotCount +
                      " playerSpawn=" + CassSpawnLayout.PlayerSpawnFor(0).ToString("0.00") +
                      " scooterBay0=" + CassSpawnLayout.GarageSlotGround(0).ToString("0.00"));
        }

        static float GroundHeight(Transform mapT)
        {
            Transform cube = mapT.Find("Cube");
            if (cube == null) return CassSpawnLayout.GroundY;
            return mapT.position.y + cube.localPosition.y + cube.localScale.y * 0.5f;
        }

        // ---------------- materials ----------------

        static void LoadMaterials()
        {
            matWall = MakeMat("ENV_WALL_SAND", new Color(0.74f, 0.68f, 0.57f), 0.12f, false);
            matTrim = MakeMat("ENV_HOUSE_TRIM", new Color(0.89f, 0.87f, 0.81f), 0.22f, false);
            matFloor = MakeMat("ENV_HOUSE_FLOOR", new Color(0.36f, 0.24f, 0.15f), 0.24f, false);
            matRoof = MakeMat("ENV_ROOF_TILE", new Color(0.52f, 0.23f, 0.16f), 0.20f, false);
            matGlass = MakeMat("ENV_WINDOW", new Color(0.05f, 0.08f, 0.13f), 0.88f, true);
            matDoor = MakeMat("ENV_DOOR", new Color(0.22f, 0.14f, 0.09f), 0.30f, false);
            matFabric = MakeMat("ENV_FABRIC_SOFA", new Color(0.20f, 0.32f, 0.36f), 0.18f, false);
            matBed = MakeMat("ENV_FABRIC_BED", new Color(0.87f, 0.83f, 0.75f), 0.18f, false);
            matSide = MakeMat("ENV_SIDEWALK", new Color(0.55f, 0.55f, 0.52f), 0.12f, false);
            matAsphalt = MakeMat("ENV_ASPHALT", new Color(0.115f, 0.12f, 0.135f), 0.22f, false);
            matHedge = MakeMat("ENV_WALL_SAGE", new Color(0.44f, 0.52f, 0.42f), 0.12f, false);
            matMetal = MakeMat("ENV_HOUSE_METAL", new Color(0.32f, 0.34f, 0.36f), 0.55f, false);
        }

        static Material MakeMat(string name, Color colour, float smoothness, bool emissive)
        {
            string path = MatFolder + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material mat = new Material(sh);
            mat.name = name;
            AssetDatabase.CreateAsset(mat, path);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", colour);
            mat.color = colour;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(1f, 0.78f, 0.45f) * 0.55f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------- shell ----------------

        static void BuildShell()
        {
            float x0 = CassSpawnLayout.HouseMinX, x1 = CassSpawnLayout.HouseMaxX;
            float z0 = CassSpawnLayout.HouseMinZ, z1 = CassSpawnLayout.HouseMaxZ;
            float top = gy + CassSpawnLayout.HouseWallH;

            // Floor slab sits just proud of the ground so the scooter probe never
            // straddles the seam at the front door.
            Box("SHELL_FLOOR", new Vector3((x0 + x1) * 0.5f, gy + 0.015f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, 0.03f, z1 - z0), matFloor);

            // Ceiling closes the interior so the roof interior is never visible.
            Box("SHELL_CEILING", new Vector3((x0 + x1) * 0.5f, top + 0.05f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, 0.10f, z1 - z0), matTrim);

            // South wall: front door + two front windows.
            WallRun("SHELL_WALL_S", true, x0, x1, z0, gy, top, matWall,
                Opening(20.6f, 22.2f, gy + 1.20f, gy + 2.40f),
                Opening(23.0f, 24.4f, gy, gy + 2.20f),
                Opening(26.6f, 28.2f, gy + 1.20f, gy + 2.40f));

            // North wall: bedroom window.
            WallRun("SHELL_WALL_N", true, x0, x1, z1, gy, top, matWall,
                Opening(22.2f, 24.6f, gy + 1.20f, gy + 2.40f));

            // East wall: living room window.
            WallRun("SHELL_WALL_E", false, z0, z1, x1, gy, top, matWall,
                Opening(5.0f, 6.6f, gy + 1.20f, gy + 2.40f));

            // West wall is shared with the garage; solid.
            WallRun("SHELL_WALL_W", false, z0, z1, x0, gy, top, matWall);

            // Bedroom partition with a doorway.
            WallRun("SHELL_PARTITION", true, x0, x1, CassSpawnLayout.PartitionZ, gy, top, matWall,
                Opening(26.8f, 28.4f, gy, gy + 2.10f));

            // Window glass + trim.
            WindowX("SHELL_WIN_S1", 20.6f, 22.2f, z0, gy + 1.20f, gy + 2.40f, -1f);
            WindowX("SHELL_WIN_S2", 26.6f, 28.2f, z0, gy + 1.20f, gy + 2.40f, -1f);
            WindowX("SHELL_WIN_N1", 22.2f, 24.6f, z1, gy + 1.20f, gy + 2.40f, +1f);
            WindowZ("SHELL_WIN_E1", 5.0f, 6.6f, x1, gy + 1.20f, gy + 2.40f, +1f);

            // Front door frame + a door swung open into the room.
            Box("SHELL_DOOR_FRAME_L", new Vector3(22.93f, gy + 1.10f, z0), new Vector3(0.14f, 2.24f, 0.30f), matTrim);
            Box("SHELL_DOOR_FRAME_R", new Vector3(24.47f, gy + 1.10f, z0), new Vector3(0.14f, 2.24f, 0.30f), matTrim);
            Box("SHELL_DOOR_FRAME_T", new Vector3(23.7f, gy + 2.26f, z0), new Vector3(1.68f, 0.14f, 0.30f), matTrim);
            // Hinged on the west jamb and parked flat along the door jamb, so the leaf
            // clears both the spawn line and the living-room sofa.
            Box("SHELL_DOOR_PANEL", new Vector3(23.06f, gy + 1.08f, z0 + 0.78f),
                new Vector3(1.36f, 2.12f, 0.07f), matDoor, true, 0f, 90f);

            // Gable roof: ridge east-west at the house centre.
            float ridgeZ = (z0 + z1) * 0.5f;
            float eaveY = top;
            float ridgeY = gy + CassSpawnLayout.HouseRidgeH;
            float halfDepth = (z1 - z0) * 0.5f + 0.4f;
            float rise = ridgeY - eaveY;
            float slopeLen = Mathf.Sqrt(halfDepth * halfDepth + rise * rise);
            float angle = Mathf.Atan2(rise, halfDepth) * Mathf.Rad2Deg;
            float roofX0 = x0 - 0.4f, roofX1 = x1 + 0.4f;

            Box("ROOF_S", new Vector3((roofX0 + roofX1) * 0.5f, eaveY + rise * 0.5f, ridgeZ - halfDepth * 0.5f),
                new Vector3(roofX1 - roofX0, 0.16f, slopeLen), matRoof, true, -angle, 0f);
            Box("ROOF_N", new Vector3((roofX0 + roofX1) * 0.5f, eaveY + rise * 0.5f, ridgeZ + halfDepth * 0.5f),
                new Vector3(roofX1 - roofX0, 0.16f, slopeLen), matRoof, true, angle, 0f);
            Box("ROOF_RIDGE", new Vector3((roofX0 + roofX1) * 0.5f, ridgeY - 0.02f, ridgeZ),
                new Vector3(roofX1 - roofX0, 0.20f, 0.46f), matRoof, true);

            GableEnd("ROOF_GABLE_W", x0, x0 + CassSpawnLayout.WallThick, z0, z1, eaveY, ridgeY);
            GableEnd("ROOF_GABLE_E", x1 - CassSpawnLayout.WallThick, x1, z0, z1, eaveY, ridgeY);
        }

        // ---------------- garage ----------------

        static void BuildGarage()
        {
            float x0 = CassSpawnLayout.GarageMinX, x1 = CassSpawnLayout.GarageMaxX;
            float z0 = CassSpawnLayout.GarageMinZ, z1 = CassSpawnLayout.GarageMaxZ;
            float top = gy + CassSpawnLayout.GarageWallH;

            Box("GARAGE_FLOOR", new Vector3((x0 + x1) * 0.5f, gy + 0.01f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, 0.02f, z1 - z0), matSide);

            // South wall with the roller door opening.
            WallRun("GARAGE_WALL_S", true, x0, x1, z0, gy, top, matWall,
                Opening(CassSpawnLayout.GarageDoorXMin, CassSpawnLayout.GarageDoorXMax, gy, gy + CassSpawnLayout.GarageDoorH));

            WallRun("GARAGE_WALL_N", true, x0, x1, z1, gy, top, matWall);
            WallRun("GARAGE_WALL_W", false, z0, z1, x0, gy, top, matWall);
            // No east wall: the house's west wall is the shared wall.

            Box("GARAGE_ROOF", new Vector3((x0 + x1) * 0.5f, top + 0.07f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, 0.14f, z1 - z0), matRoof);
            Box("GARAGE_PARAPET_S", new Vector3((x0 + x1) * 0.5f, top + 0.22f, z0 + 0.10f),
                new Vector3(x1 - x0, 0.30f, 0.20f), matRoof);
            Box("GARAGE_PARAPET_N", new Vector3((x0 + x1) * 0.5f, top + 0.22f, z1 - 0.10f),
                new Vector3(x1 - x0, 0.30f, 0.20f), matRoof);
            Box("GARAGE_PARAPET_W", new Vector3(x0 + 0.10f, top + 0.22f, (z0 + z1) * 0.5f),
                new Vector3(0.20f, 0.30f, z1 - z0), matRoof);

            // Roller door, rolled up above the opening.
            Box("GARAGE_DOOR_ROLL", new Vector3((CassSpawnLayout.GarageDoorXMin + CassSpawnLayout.GarageDoorXMax) * 0.5f,
                    gy + CassSpawnLayout.GarageDoorH + 0.16f, z0),
                new Vector3(CassSpawnLayout.GarageDoorXMax - CassSpawnLayout.GarageDoorXMin, 0.30f, 0.24f), matMetal, false);
            Box("GARAGE_DOOR_TRACK_L", new Vector3(CassSpawnLayout.GarageDoorXMin + 0.04f, gy + CassSpawnLayout.GarageDoorH + 0.15f, z0),
                new Vector3(0.10f, 0.44f, 0.30f), matMetal, false);
            Box("GARAGE_DOOR_TRACK_R", new Vector3(CassSpawnLayout.GarageDoorXMax - 0.04f, gy + CassSpawnLayout.GarageDoorH + 0.15f, z0),
                new Vector3(0.10f, 0.44f, 0.30f), matMetal, false);

            // Bay markings so each player can see their own slot.
            for (int i = 0; i < CassSpawnLayout.GarageSlotCount; i++)
            {
                Vector3 bay = CassSpawnLayout.GarageSlotGround(i);
                Box("GARAGE_BAY_" + i, new Vector3(bay.x, gy + 0.025f, bay.z),
                    new Vector3(1.10f, 0.01f, 2.00f), matTrim, false);
            }

            // Workbench along the north wall, clear of the back row of bays.
            Box("GARAGE_BENCH", new Vector3(12.4f, gy + 0.88f, 12.6f), new Vector3(3.6f, 0.10f, 0.66f), matDoor);
            Box("GARAGE_BENCH_LEG_A", new Vector3(10.8f, gy + 0.44f, 12.6f), new Vector3(0.10f, 0.88f, 0.60f), matDoor);
            Box("GARAGE_BENCH_LEG_B", new Vector3(14.0f, gy + 0.44f, 12.6f), new Vector3(0.10f, 0.88f, 0.60f), matDoor);
        }

        // ---------------- exterior ----------------

        static void BuildExterior()
        {
            float x0 = CassSpawnLayout.GarageMinX, x1 = CassSpawnLayout.GarageMaxX;

            Box("EXT_DRIVEWAY", new Vector3((x0 + x1) * 0.5f, gy + 0.01f, 1.0f), new Vector3(x1 - x0, 0.02f, 6.0f), matAsphalt);
            Box("EXT_PATH", new Vector3(24.2f, gy + 0.01f, 0.45f), new Vector3(2.6f, 0.02f, 4.9f), matSide);
            Box("EXT_PORCH", new Vector3(24.2f, gy + 0.07f, 2.6f), new Vector3(3.6f, 0.14f, 0.8f), matSide);
            Box("EXT_PORCH_ROOF", new Vector3(24.2f, gy + 2.56f, 2.4f), new Vector3(4.0f, 0.12f, 1.3f), matRoof);
            Box("EXT_PORCH_POST_L", new Vector3(22.4f, gy + 1.28f, 1.95f), new Vector3(0.14f, 2.56f, 0.14f), matTrim);
            Box("EXT_PORCH_POST_R", new Vector3(26.0f, gy + 1.28f, 1.95f), new Vector3(0.14f, 2.56f, 0.14f), matTrim);

            // Hedges framing the path, and a low garden wall along the garage drive.
            Box("EXT_HEDGE_A", new Vector3(20.6f, gy + 0.30f, 2.4f), new Vector3(1.4f, 0.60f, 0.7f), matHedge);
            Box("EXT_HEDGE_B", new Vector3(27.9f, gy + 0.30f, 2.4f), new Vector3(1.4f, 0.60f, 0.7f), matHedge);
            Box("EXT_HEDGE_C", new Vector3(19.7f, gy + 0.30f, 0.6f), new Vector3(0.7f, 0.60f, 1.6f), matHedge);
            Box("EXT_HEDGE_D", new Vector3(31.0f, gy + 0.30f, 1.4f), new Vector3(0.7f, 0.60f, 1.6f), matHedge);
            Box("EXT_GARDEN_WALL", new Vector3(9.6f, gy + 0.22f, 1.0f), new Vector3(0.24f, 0.44f, 6.0f), matSide);

            // Porch light fixtures (the lights themselves live in BuildLights).
            Box("EXT_LAMP_A", new Vector3(22.7f, gy + 2.20f, 2.95f), new Vector3(0.16f, 0.24f, 0.16f), matMetal, false);
            Box("EXT_LAMP_B", new Vector3(25.7f, gy + 2.20f, 2.95f), new Vector3(0.16f, 0.24f, 0.16f), matMetal, false);
        }

        // ---------------- interior ----------------

        static void BuildInterior()
        {
            // Living room: sofa faces the TV wall.
            Box("INT_SOFA_BASE", new Vector3(24.0f, gy + 0.30f, 7.15f), new Vector3(3.2f, 0.30f, 1.10f), matFabric);
            Box("INT_SOFA_BACK", new Vector3(24.0f, gy + 0.66f, 7.60f), new Vector3(3.2f, 0.78f, 0.22f), matFabric);
            Box("INT_SOFA_ARM_L", new Vector3(22.50f, gy + 0.55f, 7.15f), new Vector3(0.22f, 0.50f, 1.10f), matFabric);
            Box("INT_SOFA_ARM_R", new Vector3(25.50f, gy + 0.55f, 7.15f), new Vector3(0.22f, 0.50f, 1.10f), matFabric);
            Box("INT_SOFA_CUSHION_A", new Vector3(23.35f, gy + 0.50f, 7.05f), new Vector3(1.30f, 0.14f, 0.90f), matFabric);
            Box("INT_SOFA_CUSHION_B", new Vector3(24.65f, gy + 0.50f, 7.05f), new Vector3(1.30f, 0.14f, 0.90f), matFabric);

            Box("INT_RUG", new Vector3(24.0f, gy + 0.04f, 8.55f), new Vector3(3.6f, 0.02f, 1.50f), matBed, false);

            Box("INT_COFFEE_TOP", new Vector3(24.0f, gy + 0.41f, 8.45f), new Vector3(2.0f, 0.06f, 0.80f), matDoor);
            Box("INT_COFFEE_LEG_A", new Vector3(23.15f, gy + 0.20f, 8.10f), new Vector3(0.08f, 0.40f, 0.08f), matDoor, false);
            Box("INT_COFFEE_LEG_B", new Vector3(24.85f, gy + 0.20f, 8.10f), new Vector3(0.08f, 0.40f, 0.08f), matDoor, false);
            Box("INT_COFFEE_LEG_C", new Vector3(23.15f, gy + 0.20f, 8.80f), new Vector3(0.08f, 0.40f, 0.08f), matDoor, false);
            Box("INT_COFFEE_LEG_D", new Vector3(24.85f, gy + 0.20f, 8.80f), new Vector3(0.08f, 0.40f, 0.08f), matDoor, false);

            // TV wall: stand, panel, emissive screen.
            Box("INT_TV_STAND", new Vector3(25.6f, gy + 0.25f, 9.34f), new Vector3(3.2f, 0.50f, 0.44f), matDoor);
            Box("INT_TV_PANEL", new Vector3(25.6f, gy + 1.02f, 9.46f), new Vector3(2.5f, 1.42f, 0.08f), matMetal);
            Box("INT_TV_SCREEN", new Vector3(25.6f, gy + 1.02f, 9.41f), new Vector3(2.32f, 1.24f, 0.03f), matGlass, false);
            Box("INT_TV_SOUNDBAR", new Vector3(25.6f, gy + 0.56f, 9.38f), new Vector3(1.6f, 0.12f, 0.16f), matMetal, false);

            // Dining table + two chairs.
            Box("INT_TABLE_TOP", new Vector3(29.1f, gy + 0.75f, 6.10f), new Vector3(2.6f, 0.08f, 1.80f), matDoor);
            Box("INT_TABLE_LEG_A", new Vector3(28.0f, gy + 0.37f, 5.35f), new Vector3(0.10f, 0.74f, 0.10f), matDoor, false);
            Box("INT_TABLE_LEG_B", new Vector3(30.2f, gy + 0.37f, 5.35f), new Vector3(0.10f, 0.74f, 0.10f), matDoor, false);
            Box("INT_TABLE_LEG_C", new Vector3(28.0f, gy + 0.37f, 6.85f), new Vector3(0.10f, 0.74f, 0.10f), matDoor, false);
            Box("INT_TABLE_LEG_D", new Vector3(30.2f, gy + 0.37f, 6.85f), new Vector3(0.10f, 0.74f, 0.10f), matDoor, false);

            Chair("INT_CHAIR_A", 27.35f, 5.60f, 0f);
            Chair("INT_CHAIR_B", 27.35f, 6.60f, 0f);

            // Kitchen run along the east wall.
            Box("INT_KITCHEN_BASE", new Vector3(31.10f, gy + 0.44f, 4.80f), new Vector3(0.92f, 0.88f, 3.20f), matTrim);
            Box("INT_KITCHEN_TOP", new Vector3(31.10f, gy + 0.91f, 4.80f), new Vector3(1.00f, 0.06f, 3.26f), matMetal, false);
            Box("INT_KITCHEN_UPPER", new Vector3(31.30f, gy + 1.90f, 4.80f), new Vector3(0.54f, 0.80f, 3.20f), matTrim);
            Box("INT_FRIDGE", new Vector3(31.00f, gy + 0.92f, 8.90f), new Vector3(1.20f, 1.84f, 0.86f), matMetal);

            // Bedroom.
            Box("INT_BED_FRAME", new Vector3(29.2f, gy + 0.22f, 11.80f), new Vector3(3.2f, 0.44f, 2.80f), matDoor);
            Box("INT_BED_MATTRESS", new Vector3(29.2f, gy + 0.55f, 11.80f), new Vector3(3.06f, 0.22f, 2.68f), matBed);
            Box("INT_BED_PILLOW", new Vector3(28.7f, gy + 0.70f, 12.75f), new Vector3(1.30f, 0.16f, 0.60f), matTrim);
            Box("INT_BED_HEADBOARD", new Vector3(29.2f, gy + 0.60f, 13.28f), new Vector3(3.2f, 1.20f, 0.16f), matDoor);
            Box("INT_NIGHTSTAND", new Vector3(27.05f, gy + 0.27f, 12.90f), new Vector3(0.80f, 0.54f, 0.70f), matDoor);
            Box("INT_WARDROBE", new Vector3(19.95f, gy + 1.10f, 11.40f), new Vector3(1.10f, 2.20f, 3.00f), matDoor);
            Box("INT_WARDROBE_DOOR", new Vector3(20.52f, gy + 1.10f, 11.40f), new Vector3(0.05f, 2.04f, 2.80f), matTrim, false);
        }

        static void Chair(string name, float x, float z, float yaw)
        {
            Box(name + "_SEAT", new Vector3(x, gy + 0.45f, z), new Vector3(0.48f, 0.08f, 0.48f), matDoor, true, 0f, yaw);
            Box(name + "_BACK", new Vector3(x - 0.21f, gy + 0.72f, z), new Vector3(0.07f, 0.50f, 0.46f), matDoor, true, 0f, yaw);
            Box(name + "_LEG_A", new Vector3(x - 0.18f, gy + 0.21f, z - 0.18f), new Vector3(0.06f, 0.42f, 0.06f), matDoor, false);
            Box(name + "_LEG_B", new Vector3(x + 0.18f, gy + 0.21f, z - 0.18f), new Vector3(0.06f, 0.42f, 0.06f), matDoor, false);
            Box(name + "_LEG_C", new Vector3(x - 0.18f, gy + 0.21f, z + 0.18f), new Vector3(0.06f, 0.42f, 0.06f), matDoor, false);
            Box(name + "_LEG_D", new Vector3(x + 0.18f, gy + 0.21f, z + 0.18f), new Vector3(0.06f, 0.42f, 0.06f), matDoor, false);
        }

        // ---------------- lights ----------------

        static void BuildLights()
        {
            PointLight("LIGHT_LIVING", new Vector3(25.4f, gy + 2.90f, 6.20f), 9.0f, 1.7f);
            PointLight("LIGHT_BEDROOM", new Vector3(25.2f, gy + 2.90f, 11.60f), 8.0f, 1.3f);
            PointLight("LIGHT_GARAGE", new Vector3(14.7f, gy + 2.72f, 8.50f), 12.0f, 1.5f);
            PointLight("LIGHT_PORCH", new Vector3(24.2f, gy + 2.30f, 2.30f), 7.0f, 1.2f);

            // Fixture shells so the lights read as lamps, not floating glow.
            Box("LIGHT_LIVING_FIXTURE", new Vector3(25.4f, gy + 3.02f, 6.20f), new Vector3(0.46f, 0.08f, 0.46f), matTrim, false);
            Box("LIGHT_BEDROOM_FIXTURE", new Vector3(25.2f, gy + 3.02f, 11.60f), new Vector3(0.40f, 0.08f, 0.40f), matTrim, false);
            Box("LIGHT_GARAGE_FIXTURE", new Vector3(14.7f, gy + 2.86f, 8.50f), new Vector3(1.20f, 0.06f, 0.20f), matTrim, false);
        }

        static void PointLight(string name, Vector3 position, float range, float intensity)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = position;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.86f, 0.68f);
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;
        }

        // ---------------- primitives ----------------

        struct Hole
        {
            public float A0, A1, Y0, Y1;
        }

        static Hole Opening(float a0, float a1, float y0, float y1)
        {
            Hole h;
            h.A0 = a0; h.A1 = a1; h.Y0 = y0; h.Y1 = y1;
            return h;
        }

        static GameObject Box(string name, Vector3 centre, Vector3 size, Material mat, bool collider = true, float pitch = 0f, float yaw = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localPosition = centre;
            go.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            go.transform.localScale = size;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            if (!collider)
            {
                Collider c = go.GetComponent<Collider>();
                if (c != null) Object.DestroyImmediate(c);
            }
            return go;
        }

        // Splits a wall run into solid panels around rectangular openings.
        static void WallRun(string name, bool alongX, float a0, float a1, float b, float y0, float y1, Material mat, params Hole[] holes)
        {
            float thick = CassSpawnLayout.WallThick;
            Hole[] sorted = (Hole[])holes.Clone();
            for (int i = 1; i < sorted.Length; i++)
            {
                Hole key = sorted[i];
                int j = i - 1;
                while (j >= 0 && sorted[j].A0 > key.A0) { sorted[j + 1] = sorted[j]; j--; }
                sorted[j + 1] = key;
            }

            float cursor = a0;
            int index = 0;
            for (int i = 0; i < sorted.Length; i++)
            {
                Hole h = sorted[i];
                if (h.A0 > cursor + 0.001f) Panel(name + "_" + index++, alongX, cursor, h.A0, b, y0, y1, thick, mat);
                if (h.Y0 > y0 + 0.001f) Panel(name + "_" + index++, alongX, h.A0, h.A1, b, y0, h.Y0, thick, mat);
                if (h.Y1 < y1 - 0.001f) Panel(name + "_" + index++, alongX, h.A0, h.A1, b, h.Y1, y1, thick, mat);
                if (h.A1 > cursor) cursor = h.A1;
            }
            if (cursor < a1 - 0.001f) Panel(name + "_" + index++, alongX, cursor, a1, b, y0, y1, thick, mat);
        }

        static void Panel(string name, bool alongX, float aLo, float aHi, float b, float yLo, float yHi, float thick, Material mat)
        {
            Vector3 size = alongX
                ? new Vector3(aHi - aLo, yHi - yLo, thick)
                : new Vector3(thick, yHi - yLo, aHi - aLo);
            Vector3 centre = alongX
                ? new Vector3((aLo + aHi) * 0.5f, (yLo + yHi) * 0.5f, b)
                : new Vector3(b, (yLo + yHi) * 0.5f, (aLo + aHi) * 0.5f);
            Box(name, centre, size, mat);
        }

        static void WindowX(string name, float x0, float x1, float z, float y0, float y1, float outward)
        {
            Box(name + "_GLASS", new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, z),
                new Vector3(x1 - x0, y1 - y0, 0.05f), matGlass, false);
            float zs = z + outward * 0.12f;
            float w = (x1 - x0) + 0.20f;
            float h = (y1 - y0) + 0.20f;
            Box(name + "_SILL", new Vector3((x0 + x1) * 0.5f, y0 - 0.05f, zs), new Vector3(w, 0.10f, 0.26f), matTrim, false);
            Box(name + "_HEAD", new Vector3((x0 + x1) * 0.5f, y1 + 0.05f, zs), new Vector3(w, 0.10f, 0.26f), matTrim, false);
            Box(name + "_JAMB_L", new Vector3(x0 - 0.05f, (y0 + y1) * 0.5f, zs), new Vector3(0.10f, h, 0.26f), matTrim, false);
            Box(name + "_JAMB_R", new Vector3(x1 + 0.05f, (y0 + y1) * 0.5f, zs), new Vector3(0.10f, h, 0.26f), matTrim, false);
        }

        static void WindowZ(string name, float z0, float z1, float x, float y0, float y1, float outward)
        {
            Box(name + "_GLASS", new Vector3(x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f),
                new Vector3(0.05f, y1 - y0, z1 - z0), matGlass, false);
            float xs = x + outward * 0.12f;
            float w = (z1 - z0) + 0.20f;
            float h = (y1 - y0) + 0.20f;
            Box(name + "_SILL", new Vector3(xs, y0 - 0.05f, (z0 + z1) * 0.5f), new Vector3(0.26f, 0.10f, w), matTrim, false);
            Box(name + "_HEAD", new Vector3(xs, y1 + 0.05f, (z0 + z1) * 0.5f), new Vector3(0.26f, 0.10f, w), matTrim, false);
            Box(name + "_JAMB_L", new Vector3(xs, (y0 + y1) * 0.5f, z0 - 0.05f), new Vector3(0.26f, h, 0.10f), matTrim, false);
            Box(name + "_JAMB_R", new Vector3(xs, (y0 + y1) * 0.5f, z1 + 0.05f), new Vector3(0.26f, h, 0.10f), matTrim, false);
        }

        // Triangular gable end: two faces plus the underside. Winding matches Unity's
        // clockwise front face, so the normals point out of the volume.
        static void GableEnd(string name, float x0, float x1, float z0, float z1, float eaveY, float ridgeY)
        {
            float zm = (z0 + z1) * 0.5f;
            Vector3 a = new Vector3(x0, eaveY, z0);
            Vector3 b = new Vector3(x0, eaveY, z1);
            Vector3 c = new Vector3(x0, ridgeY, zm);
            Vector3 a2 = new Vector3(x1, eaveY, z0);
            Vector3 b2 = new Vector3(x1, eaveY, z1);
            Vector3 c2 = new Vector3(x1, ridgeY, zm);

            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.vertices = new[] { a, b, c, a2, b2, c2 };
            mesh.triangles = new[]
            {
                0, 1, 2,        // west face, normal -X
                3, 5, 4,        // east face, normal +X
                0, 3, 4,        // underside
                0, 4, 1
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matRoof;
        }

        // ---------------- spawns ----------------

        static void WireSpawner(Scene scene)
        {
            GameObject go = null;
            foreach (GameObject candidate in scene.GetRootGameObjects())
                if (candidate.name == SpawnerRootName) { go = candidate; break; }

            if (go == null)
            {
                go = new GameObject(SpawnerRootName);
                SceneManager.MoveGameObjectToScene(go, scene);
            }

            CassScooterSpawner spawner = go.GetComponent<CassScooterSpawner>();
            if (spawner == null) spawner = go.AddComponent<CassScooterSpawner>();
            spawner.player = Object.FindFirstObjectByType<PlayerController>();
            spawner.scooter = Object.FindFirstObjectByType<ScooterController>();
            spawner.network = Object.FindFirstObjectByType<CassNetwork>();

            Transform existing = go.transform.Find("REMOTE_RIDERS");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            GameObject remote = new GameObject("REMOTE_RIDERS");
            remote.transform.SetParent(go.transform, false);
            spawner.remoteRoot = remote.transform;

            EditorUtility.SetDirty(spawner);
        }

        static void PlaceSceneSpawns()
        {
            ScooterController sc = Object.FindFirstObjectByType<ScooterController>();
            if (sc != null)
            {
                Vector3 bay = CassSpawnLayout.GarageSlotGround(0);
                sc.transform.position = bay + Vector3.up * sc.rideHeight;
                sc.transform.rotation = Quaternion.Euler(0f, CassSpawnLayout.GarageSlotYaw, 0f);
            }

            PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
            if (pc != null)
            {
                pc.transform.position = CassSpawnLayout.PlayerSpawnFor(0);
                pc.transform.rotation = Quaternion.Euler(0f, CassSpawnLayout.PlayerSpawnYaw, 0f);
            }

            Physics.SyncTransforms();
        }

        static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }
    }
}
