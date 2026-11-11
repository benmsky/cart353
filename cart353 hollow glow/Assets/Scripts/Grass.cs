using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Grass growing on a sunlit floor: thousands of thin, curved blades merged into one mesh. It grows
    // thickest in the middle of the room, where the sun lands, and thins toward the walls. Blades only
    // take root on open floor: never in a pool, on a rock formation or up a wall.
    public static class Grass
    {
        private const int Levels = 3; // pairs of points up each blade, before the tip

        public static GameObject Build(Transform parent, CaveSection room, int blades, Material material,
            List<PoolLife.Surface> pools, System.Random rng)
        {
            Physics.SyncTransforms();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Collider floor = parent.GetComponent<Collider>();

            for (int i = 0; i < blades; i++)
            {
                // Two random numbers averaged lean toward the middle, so the grass thins out toward the
                // ends and the walls.
                float t = Mathf.Lerp(0.15f, 0.85f, Average(rng));
                float across = (Average(rng) * 2f - 1f) * 0.85f;
                Vector3 path = room.FloorAt(t);
                Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                Vector3 start = path + right * across * room.SizeAt(t).x + Vector3.up * 2f;

                if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 6f)) continue;
                if (hit.collider != floor || hit.normal.y < 0.75f || InPool(hit.point, pools)) continue;
                AddBlade(vertices, normals, uvs, triangles, hit.point, rng);
            }

            var mesh = new Mesh { name = "Grass", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            var grass = new GameObject("Grass");
            grass.transform.SetParent(parent, false);
            grass.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = grass.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            return grass;
        }

        // A tapering strip that curves over as it rises, closed to a point at the tip. Every point's
        // normal faces up, so a whole patch shades softly together like a lawn instead of flickering
        // blade by blade. UV v runs from root to tip, for the colour fade in the grass texture.
        private static void AddBlade(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs,
            List<int> triangles, Vector3 root, System.Random rng)
        {
            float height = Lerp(0.2f, 0.65f, rng.NextDouble());
            float width = Lerp(0.035f, 0.07f, rng.NextDouble());
            float facing = Lerp(0f, Mathf.PI * 2f, rng.NextDouble());
            var side = new Vector3(Mathf.Cos(facing), 0, Mathf.Sin(facing));
            var lean = new Vector3(-side.z, 0, side.x) * Lerp(-0.6f, 0.6f, rng.NextDouble())
                + side * Lerp(-0.15f, 0.15f, rng.NextDouble());
            root += Vector3.down * 0.04f;

            int first = vertices.Count;
            for (int level = 0; level < Levels; level++)
            {
                float s = (float)level / Levels;
                Vector3 centre = root + Vector3.up * height * s + lean * height * s * s;
                float halfWidth = width * (1f - s) * 0.5f;
                Add(vertices, normals, uvs, centre - side * halfWidth, new Vector2(0, s));
                Add(vertices, normals, uvs, centre + side * halfWidth, new Vector2(1, s));
            }
            Add(vertices, normals, uvs, root + Vector3.up * height + lean * height, new Vector2(0.5f, 1));

            for (int level = 0; level < Levels - 1; level++)
            {
                int a = first + level * 2;
                triangles.Add(a); triangles.Add(a + 2); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(a + 2); triangles.Add(a + 3);
            }
            int top = first + (Levels - 1) * 2;
            triangles.Add(top); triangles.Add(top + 2); triangles.Add(top + 1);
        }

        private static void Add(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, Vector3 point, Vector2 uv)
        {
            vertices.Add(point);
            normals.Add(Vector3.up);
            uvs.Add(uv);
        }

        private static bool InPool(Vector3 point, List<PoolLife.Surface> pools)
        {
            foreach (PoolLife.Surface pool in pools)
            {
                float dx = point.x - pool.Centre.x, dz = point.z - pool.Centre.z;
                if (dx * dx + dz * dz < pool.Radius * pool.Radius) return true;
            }
            return false;
        }

        private static float Average(System.Random rng) => (float)(rng.NextDouble() + rng.NextDouble()) * 0.5f;

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
