using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // How many of each formation a room can get. Each room rolls a random count between min and max.
    [System.Serializable]
    public class FormationSettings
    {
        public Vector2Int Columns = new Vector2Int(0, 4);
        public Vector2Int Stalagmites = new Vector2Int(2, 14);
        public Vector2Int Stalactites = new Vector2Int(4, 24);
        public Vector2Int Pools = new Vector2Int(0, 3);
    }

    // Rock that grows inside a room: columns joining floor and ceiling, stalagmites rising from the
    // floor, stalactites hanging from the roof. Each is a lumpy spindle around a vertical line, and a
    // room's formations are merged into one solid mesh.
    public static class RockFormations
    {
        private const int Rings = 10;
        private const int Sides = 10;

        public static GameObject Build(Transform parent, CaveSection room, FormationSettings settings,
            float floorLevel, Material material, System.Random rng, Vector3? keepClear = null)
        {
            Physics.SyncTransforms();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 noiseOffset = new Vector3((float)rng.NextDouble(), 0, (float)rng.NextDouble()) * 1000f;

            int columns = Roll(settings.Columns, rng);
            int stalagmites = Roll(settings.Stalagmites, rng);
            int stalactites = Roll(settings.Stalactites, rng);
            int total = columns + stalagmites + stalactites;

            for (int i = 0; i < total; i++)
            {
                if (!FindSpot(room, floorLevel, rng, keepClear, out Vector3 floor, out Vector3 ceiling, out bool hasCeiling))
                    continue;
                // Under open sky there's no roof to stop a stalagmite, so any height goes.
                float height = hasCeiling ? ceiling.y - floor.y : 10f;

                if (i < columns)
                {
                    // Thick where it meets the rock, pinched in the middle like two formations that grew together.
                    if (!hasCeiling) continue;
                    float radius = Lerp(0.5f, 1.3f, rng.NextDouble());
                    float waist = Lerp(0.35f, 0.7f, rng.NextDouble());
                    AddSpindle(vertices, triangles, floor + Vector3.down * 0.5f, ceiling + Vector3.up * 0.5f,
                        s => radius * (1f - waist * Mathf.Sin(s * Mathf.PI)), noiseOffset, rng);
                }
                else if (i < columns + stalagmites)
                {
                    float rise = Mathf.Min(Lerp(0.4f, 3f, rng.NextDouble()), height * 0.6f);
                    float radius = Lerp(0.2f, 0.4f, rng.NextDouble()) * rise;
                    AddSpindle(vertices, triangles, floor + Vector3.down * 0.3f, floor + Vector3.up * rise,
                        s => radius * Mathf.Pow(1f - s, 1.3f), noiseOffset, rng);
                }
                else
                {
                    if (!hasCeiling) continue;
                    float drop = Mathf.Min(Lerp(0.4f, 2.5f, rng.NextDouble()), height * 0.4f);
                    float radius = Lerp(0.15f, 0.3f, rng.NextDouble()) * drop;
                    AddSpindle(vertices, triangles, ceiling + Vector3.up * 0.3f, ceiling + Vector3.down * drop,
                        s => radius * Mathf.Pow(1f - s, 1.5f), noiseOffset, rng);
                }
            }

            var mesh = new Mesh { name = "Rock Formations", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var formations = new GameObject("Rock Formations");
            formations.transform.SetParent(parent, false);
            formations.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = formations.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            // Physics refuses to build a collider from an empty mesh.
            if (vertices.Count > 0) formations.AddComponent<MeshCollider>().sharedMesh = mesh;
            return formations;
        }

        // A random point on the room's floor, away from the walls, and the roof straight above it if there is one.
        public static bool FindSpot(CaveSection room, float floorLevel, System.Random rng, Vector3? keepClear,
            out Vector3 floor, out Vector3 ceiling, out bool hasCeiling)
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
            floor = down.point;
            hasCeiling = Physics.Raycast(start, Vector3.up, out RaycastHit up, reach);
            ceiling = hasCeiling ? up.point : floor;
            return true;
        }

        // A lumpy tube around the line from start to end, closed to a point wherever the radius reaches zero.
        // Faces point outward, the opposite of the cave walls. The ends sink into the rock, so they stay open.
        private static void AddSpindle(List<Vector3> vertices, List<int> triangles, Vector3 start, Vector3 end,
            System.Func<float, float> radiusAt, Vector3 noiseOffset, System.Random rng)
        {
            int first = vertices.Count;
            float twist = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int r = 0; r < Rings; r++)
            {
                float s = (float)r / (Rings - 1);
                Vector3 centre = Vector3.Lerp(start, end, s);
                float radius = radiusAt(s);
                for (int v = 0; v < Sides; v++)
                {
                    float angle = twist + (float)v / Sides * Mathf.PI * 2f;
                    var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    Vector3 p = (centre + direction * radius) * 0.8f + noiseOffset;
                    float lump = 0.75f + 0.5f * Mathf.PerlinNoise(p.x + p.y, p.z - p.y);
                    vertices.Add(centre + direction * radius * lump);
                }
            }

            // A spindle built top-down (a stalactite) runs its rings the other way, so its winding flips too.
            bool downward = end.y < start.y;
            for (int r = 0; r < Rings - 1; r++)
            {
                for (int v = 0; v < Sides; v++)
                {
                    int a = first + r * Sides + v;
                    int b = first + r * Sides + (v + 1) % Sides;
                    int c = a + Sides;
                    int d = b + Sides;
                    if (downward)
                    {
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                    else
                    {
                        triangles.Add(a); triangles.Add(c); triangles.Add(b);
                        triangles.Add(b); triangles.Add(c); triangles.Add(d);
                    }
                }
            }
        }

        public static int Roll(Vector2Int range, System.Random rng) => rng.Next(range.x, range.y + 1);

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
