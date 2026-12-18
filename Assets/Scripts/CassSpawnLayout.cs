using UnityEngine;

namespace CassPrototype
{
    // Shared geometry for the spawn house, its garage and the per-player garage
    // slots. The editor builder bakes the building from these numbers and the
    // runtime scooter spawner reads the same slots, so the scene and the network
    // can never disagree about where a player's G4 lives.
    //
    // The lot sits on the city block bounded by RoadX[4] = 2, RoadX[5] = 42,
    // RoadZ[4] = -10 and RoadZ[5] = 30 - the block the original spawn junction
    // looks at. CassEnvironmentBuilder skips its generated towers so the house
    // owns the whole 28 x 28 m block interior.
    public static class CassSpawnLayout
    {
        // Block bounds = road edge to road edge (the sidewalk ring lives inside).
        public const float BlockMinX = 8f;
        public const float BlockMaxX = 36f;
        public const float BlockMinZ = -4f;
        public const float BlockMaxZ = 24f;

        // ---- garage: attached to the house's west wall, roller door facing the street ----
        public const float GarageMinX = 10.2f;
        public const float GarageMaxX = 20.2f;
        public const float GarageMinZ = 1.5f;
        public const float GarageMaxZ = 17.5f;
        public const float GarageWallH = 4.0f;
        public const float GarageDoorXMin = 11.2f;
        public const float GarageDoorXMax = 19.2f;
        public const float GarageDoorH = 3.4f;

        // ---- house body: gable roof, ridge running east-west ----
        public const float HouseMinX = 20.2f;
        public const float HouseMaxX = 33.8f;
        public const float HouseMinZ = 1.5f;
        public const float HouseMaxZ = 20.0f;
        public const float HouseWallH = 4.4f;
        public const float HouseRidgeH = 6.2f;
        public const float WallThick = 0.2f;
        public const float FrontDoorXMin = 24.8f;
        public const float FrontDoorXMax = 28.0f;
        public const float FrontDoorH = 3.2f;
        public const float PartitionZ = 12.5f;

        public const int GarageSlotCount = 8;

        // Top of the baked ground slab (Map/Cube). CassEnvironmentBuilder computes the
        // same value from the scene, so the house floor, the bays and the rider spawn
        // all sit on the surface the scooter probe raycasts onto.
        public const float GroundY = 0.0307085f;

        // Two rows of four, noses at the door so every rider can ride straight out.
        public const float GarageSlotX0 = 11.6f;
        public const float GarageSlotDx = 2.2f;
        public const float GarageSlotZ0 = 6.5f;
        public const float GarageSlotDz = 5.5f;
        public const float GarageSlotYaw = 180f;

        // Riders spawn in a line just inside the front door, facing the room.
        public const float PlayerSpawnX0 = 21.0f;
        public const float PlayerSpawnDx = 1.45f;
        public const float PlayerSpawnZ = 3.8f;
        public const float PlayerSpawnY = GroundY + 0.08f;
        public const float PlayerSpawnYaw = 0f;

        public static bool IsSpawnBlock(float x0, float x1, float z0, float z1)
        {
            return Mathf.Abs(x0 - BlockMinX) < 0.5f && Mathf.Abs(x1 - BlockMaxX) < 0.5f &&
                   Mathf.Abs(z0 - BlockMinZ) < 0.5f && Mathf.Abs(z1 - BlockMaxZ) < 0.5f;
        }

        public static int ClampSlot(int index)
        {
            if (index < 0) return 0;
            if (index >= GarageSlotCount) return GarageSlotCount - 1;
            return index;
        }

        // Ground point (top of the slab) of a garage bay.
        public static Vector3 GarageSlotGround(int index)
        {
            int i = ClampSlot(index);
            int col = i % 4;
            int row = i / 4;
            return new Vector3(GarageSlotX0 + col * GarageSlotDx, GroundY, GarageSlotZ0 + row * GarageSlotDz);
        }

        public static Vector3 PlayerSpawnFor(int slot)
        {
            int i = ClampSlot(slot);
            return new Vector3(PlayerSpawnX0 + i * PlayerSpawnDx, PlayerSpawnY, PlayerSpawnZ);
        }

        // Photon assigns actor numbers on the server; deriving the bay from it keeps
        // the allocation authoritative and collision free for a full 8 player room.
        public static int SlotForActor(int actorNumber)
        {
            if (actorNumber <= 0) return 0;
            return (actorNumber - 1) % GarageSlotCount;
        }
    }
}
