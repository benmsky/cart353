using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // min/max of each formation per room
    [System.Serializable]
    public class FormationSettings
    {
        public Vector2Int Columns = new Vector2Int(2, 6);
        public Vector2Int Stalagmites = new Vector2Int(3, 10);
        public Vector2Int Stalactites = new Vector2Int(3, 10);
        public Vector2Int Boulders = new Vector2Int(1, 6);
        public Vector2Int WallSlabs = new Vector2Int(4, 10);
        public Vector2Int Pools = new Vector2Int(0, 3);
    }

    // rock pack model + its material
    [System.Serializable]
    public class RockPiece
    {
        public Mesh Mesh;
        public Material Material;
    }

    // rock pack sorted by use
    [System.Serializable]
    public class RockKit
    {
        public RockPiece[] Boulders = new RockPiece[0];
        public RockPiece[] Spikes = new RockPiece[0];   // pivot at the base
        public RockPiece[] Columns = new RockPiece[0];  // stretched floor to ceiling
        public RockPiece[] Hanging = new RockPiece[0];  // pivot at the top
        public RockPiece[] WallSlabs = new RockPiece[0]; // pressed into the walls
    }

    // rock pack stuff: columns, stalagmites, stalactites, boulders, wall slabs
    // random spin + size, all with colliders
    public static class RockFormations
    {
        public static GameObject Build(Transform parent, CaveSection room, FormationSettings settings, RockKit kit,
            float floorLevel, List<PoolLife.Surface> pools, System.Random rng, Vector3? keepClear = null)
        {
            Physics.SyncTransforms();
            var formations = new GameObject("Rock Formations");
            formations.transform.SetParent(parent, false);
            // only the room's rock counts, not other pieces
            Collider rock = parent.GetComponent<Collider>();
            // mounds + rubble around the bases
            var footings = new Footings(rock);

            for (int i = Roll(settings.WallSlabs, rng); i > 0; i--)
                AddWallSlab(formations.transform, room, rock, kit.WallSlabs, rng, keepClear);

            for (int i = Roll(settings.Columns, rng); i > 0; i--)
            {
                if (!FindSpot(room, floorLevel, rng, keepClear, out Vector3 floor, out Vector3 ceiling, out bool hasCeiling, rock)
                    || !hasCeiling || InPool(floor, pools, 1.5f)) continue;
                RockPiece piece = Pick(kit.Columns, rng);
                if (piece == null) break;
                float girth = Lerp(0.8f, 1.6f, rng.NextDouble());
                float stretch = (ceiling.y - floor.y + 1f) / piece.Mesh.bounds.size.y;
                Place(formations.transform, piece, Seat(piece, floor, rock, girth, stretch, 0.08f), Spin(rng),
                    new Vector3(girth, stretch, girth));
                float girthRadius = Footprint(piece, girth);
                Grow(footings, floor, Vector3.up, girthRadius, rng);
                footings.Mound(ceiling, Vector3.down, girthRadius * 1.4f + 0.3f, girthRadius * 0.4f, rng);
            }

            for (int i = Roll(settings.Stalagmites, rng); i > 0; i--)
            {
                if (!FindSpot(room, floorLevel, rng, keepClear, out Vector3 floor, out Vector3 ceiling, out bool hasCeiling, rock)
                    || InPool(floor, pools, 1f)) continue;
                RockPiece piece = Pick(kit.Spikes, rng);
                if (piece == null) break;
                // no roof under open sky so any height
                float roomHeight = hasCeiling ? ceiling.y - floor.y : 10f;
                float size = Lerp(0.5f, 1.3f, rng.NextDouble()) * Mathf.Min(1f, roomHeight * 0.55f / piece.Mesh.bounds.size.y);
                Place(formations.transform, piece, Seat(piece, floor, rock, size, size, 0.08f), Spin(rng), Vector3.one * size);
                Grow(footings, floor, Vector3.up, Footprint(piece, size), rng);
            }

            // no stalactites under the sky hole, they'd float
            for (int i = room.SkyOpening > 0 ? 0 : Roll(settings.Stalactites, rng); i > 0; i--)
            {
                if (!FindSpot(room, floorLevel, rng, keepClear, out Vector3 floor, out Vector3 ceiling, out bool hasCeiling, rock)
                    || !hasCeiling) continue;
                RockPiece piece = Pick(kit.Hanging, rng);
                if (piece == null) break;
                float size = Lerp(0.45f, 1f, rng.NextDouble()) * Mathf.Min(1f, (ceiling.y - floor.y) * 0.35f / piece.Mesh.bounds.size.y);
                // push the top into the roof so slopes don't leave a gap
                Place(formations.transform, piece, ceiling + Vector3.up * (0.5f - piece.Mesh.bounds.max.y * size), Spin(rng),
                    Vector3.one * size);
                float hangRadius = Footprint(piece, size);
                footings.Mound(ceiling, Vector3.down, hangRadius * 1.5f + 0.25f, hangRadius * 0.45f, rng);
            }

            for (int i = Roll(settings.Boulders, rng); i > 0; i--)
            {
                if (!FindSpot(room, floorLevel, rng, keepClear, out Vector3 floor, out _, out _, rock)) continue;
                RockPiece piece = Pick(kit.Boulders, rng);
                if (piece == null) break;
                float size = Lerp(0.35f, 0.9f, rng.NextDouble());
                float footprint = Mathf.Max(piece.Mesh.bounds.extents.x, piece.Mesh.bounds.extents.z) * size;
                if (InPool(floor, pools, footprint + 0.5f)) continue;
                if (keepClear.HasValue && Vector3.Distance(floor, keepClear.Value) < footprint + 4f) continue;
                // sunk a bit like it settled
                Place(formations.transform, piece, Seat(piece, floor, rock, size, size, 0.2f), Spin(rng), Vector3.one * size);
                // boulders just get a small mound + a few chips
                footings.Mound(floor, Vector3.up, footprint * 1.3f + 0.2f, footprint * 0.25f, rng);
                footings.Rubble(floor, Vector3.up, footprint * 1.4f + 0.3f, Mathf.Clamp(footprint * 0.18f, 0.06f, 0.25f), rng.Next(1, 4), rng);
            }
            footings.Build(parent, "Rock Footings");
            return formations;
        }

        // piece radius at its scale
        private static float Footprint(RockPiece piece, float scaleXZ) =>
            Mathf.Max(piece.Mesh.bounds.extents.x, piece.Mesh.bounds.extents.z) * scaleXZ;

        // mound + rubble around a column/stalagmite
        private static void Grow(Footings footings, Vector3 foot, Vector3 up, float radius, System.Random rng)
        {
            footings.Mound(foot, up, radius * 1.6f + 0.3f, radius * 0.5f, rng);
            footings.Rubble(foot, up, radius * 1.8f + 0.4f, Mathf.Clamp(radius * 0.25f, 0.08f, 0.35f), rng.Next(3, 8), rng);
        }

        // where the pivot goes so the bottom sits on the floor (works off bounds, pivots vary)
        // sits on the lowest ground under it so no edge hangs over a dip
        private static Vector3 Seat(RockPiece piece, Vector3 floor, Collider rock, float scaleXZ, float scaleY, float sink)
        {
            Bounds bounds = piece.Mesh.bounds;
            float footprint = Mathf.Max(bounds.extents.x, bounds.extents.z) * scaleXZ * 0.8f;
            floor.y = LowestFloor(floor, footprint, rock, floor.y);
            return floor + Vector3.up * (-bounds.min.y * scaleY - bounds.size.y * sink * scaleY);
        }

        // lowest floor in a ring around a spot
        private static float LowestFloor(Vector3 centre, float radius, Collider rock, float fallback)
        {
            float lowest = fallback;
            for (int p = 0; p < 6; p++)
            {
                float angle = p / 6f * Mathf.PI * 2f;
                Vector3 probe = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius + Vector3.up * 1.5f;
                if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 4f) && hit.collider == rock)
                    lowest = Mathf.Min(lowest, hit.point.y);
            }
            return lowest;
        }

        private static bool InPool(Vector3 point, List<PoolLife.Surface> pools, float margin)
        {
            if (pools == null) return false;
            foreach (PoolLife.Surface pool in pools)
            {
                float dx = point.x - pool.Centre.x, dz = point.z - pool.Centre.z;
                float reach = pool.Radius + margin;
                if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        // wall slab: cast sideways to the wall, face it, lean with it, push it in
        private static void AddWallSlab(Transform parent, CaveSection room, Collider rock, RockPiece[] slabs,
            System.Random rng, Vector3? keepClear)
        {
            RockPiece piece = Pick(slabs, rng);
            if (piece == null) return;
            float t = Lerp(0.22f, 0.78f, rng.NextDouble());
            Vector3 path = room.FloorAt(t);
            Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
            Vector3 outward = Vector3.Cross(Vector3.up, ahead).normalized * (rng.NextDouble() < 0.5 ? -1 : 1);
            Vector3 origin = path + Vector3.up * 1.2f;
            if (!Physics.Raycast(origin, outward, out RaycastHit wall, room.SizeAt(t).x * 2.5f) || wall.collider != rock) return;
            if (keepClear.HasValue && Vector3.Distance(wall.point, keepClear.Value) < 6f) return;

            // keep it fairly upright
            Vector3 face = wall.normal;
            face.y = Mathf.Clamp(face.y, -0.35f, 0.35f);
            face.Normalize();
            Vector3 lean = Vector3.ProjectOnPlane(Vector3.up, face).normalized;
            Quaternion facing = Quaternion.LookRotation(face, lean)
                * Quaternion.Euler(0, rng.NextDouble() < 0.5 ? 0 : 180, Lerp(-5f, 5f, rng.NextDouble()));

            float size = Lerp(0.25f, 0.5f, rng.NextDouble());
            float depth = piece.Mesh.bounds.extents.z * size;
            Vector3 position = wall.point - face * depth * Lerp(0.6f, 1f, rng.NextDouble());
            // down to the lowest floor along the slab
            float slabWidth = piece.Mesh.bounds.extents.x * size;
            Vector3 along = Vector3.Cross(Vector3.up, face).normalized;
            float floorY = float.MaxValue;
            for (int p = -2; p <= 2; p++)
            {
                Vector3 probe = wall.point + face * 0.8f + along * slabWidth * p * 0.5f + Vector3.up;
                if (Physics.Raycast(probe, Vector3.down, out RaycastHit floor, 6f) && floor.collider == rock)
                    floorY = Mathf.Min(floorY, floor.point.y);
            }
            position.y = (floorY < float.MaxValue ? floorY : path.y) - piece.Mesh.bounds.size.y * size * 0.1f;
            Place(parent, piece, position, facing, Vector3.one * size);
        }

        private static void Place(Transform parent, RockPiece piece, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var rock = new GameObject(piece.Mesh.name);
            rock.transform.SetParent(parent, false);
            rock.transform.SetPositionAndRotation(position, rotation);
            rock.transform.localScale = scale;
            rock.AddComponent<MeshFilter>().sharedMesh = piece.Mesh;
            var meshRenderer = rock.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = piece.Material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            rock.AddComponent<MeshCollider>().sharedMesh = piece.Mesh;
        }

        // random floor spot away from walls + the roof above it
        public static bool FindSpot(CaveSection room, float floorLevel, System.Random rng, Vector3? keepClear,
            out Vector3 floor, out Vector3 ceiling, out bool hasCeiling, Collider rock = null)
        {
            floor = ceiling = Vector3.zero;
            hasCeiling = false;
            float t = Lerp(0.2f, 0.8f, rng.NextDouble());
            Vector3 path = room.FloorAt(t);
            Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
            Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
            Vector3 start = path + Vector3.up * 1.5f + right * Lerp(-0.75f, 0.75f, rng.NextDouble()) * room.SizeAt(t).x;
            if (keepClear.HasValue && Vector3.Distance(start, keepClear.Value) < 4f) return false;

            float reach = room.CeilingAt(t, floorLevel) * 2f;
            if (!Physics.Raycast(start, Vector3.down, out RaycastHit down, reach)) return false;
            if (rock != null && (down.collider != rock || down.normal.y < 0.7f)) return false;
            floor = down.point;
            hasCeiling = Physics.Raycast(start, Vector3.up, out RaycastHit up, reach) && (rock == null || up.collider == rock);
            ceiling = hasCeiling ? up.point : floor;
            return true;
        }

        public static int Roll(Vector2Int range, System.Random rng) => rng.Next(range.x, range.y + 1);

        private static RockPiece Pick(RockPiece[] pieces, System.Random rng)
        {
            if (pieces == null || pieces.Length == 0) return null;
            RockPiece piece = pieces[rng.Next(pieces.Length)];
            return piece != null && piece.Mesh != null ? piece : null;
        }

        private static Quaternion Spin(System.Random rng) => Quaternion.Euler(0, Lerp(0f, 360f, rng.NextDouble()), 0);

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
