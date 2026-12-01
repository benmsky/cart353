using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Plant life for a sunlit room: ferns bunched toward the walls, their fronds arching up and drooping
    // with ragged leaflet edges, and little patches of wildflowers through the grass. Ferns and stems share
    // the grass material (dark at the root, bright at the tip); petals take their colour from a small
    // palette texture, so every flower in the room is one mesh in one material.
    public static class Plants
    {
        private const int FrondSegments = 10;
        private const int Petals = 5;
        private const int PaletteColours = 5; // four petal colours, then the flower centre

        public static void Build(Transform parent, CaveSection room, int ferns, int flowerPatches, float floorLevel,
            Material leafMaterial, Material petalMaterial, List<PoolLife.Surface> pools, System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            var leaves = new MeshBuilder();
            var petals = new MeshBuilder();

            for (int i = 0; i < ferns; i++)
            {
                // Mostly toward the walls, where ferns would tuck themselves out of the way.
                float side = rng.NextDouble() < 0.5 ? -1 : 1;
                if (!FindGround(room, Lerp(0.2f, 0.8f, rng.NextDouble()), side * Lerp(0.45f, 0.8f, rng.NextDouble()), rock, pools, out Vector3 root))
                    continue;
                AddFern(leaves, root, Lerp(0.5f, 1.1f, rng.NextDouble()), rng);
            }

            for (int i = 0; i < flowerPatches; i++)
            {
                float t = Lerp(0.25f, 0.75f, rng.NextDouble());
                float across = Lerp(-0.6f, 0.6f, rng.NextDouble());
                int colour = rng.Next(PaletteColours - 1);
                for (int f = rng.Next(3, 8); f > 0; f--)
                {
                    float patchT = t + Lerp(-0.03f, 0.03f, rng.NextDouble());
                    float patchAcross = across + Lerp(-0.12f, 0.12f, rng.NextDouble());
                    if (FindGround(room, patchT, patchAcross, rock, pools, out Vector3 root))
                        AddFlower(leaves, petals, root, colour, rng);
                }
            }

            Spawn(parent, "Ferns", leaves.ToMesh("Ferns"), leafMaterial);
            Spawn(parent, "Wildflowers", petals.ToMesh("Wildflowers"), petalMaterial);
        }

        private static void Spawn(Transform parent, string name, Mesh mesh, Material material)
        {
            var plants = new GameObject(name);
            plants.transform.SetParent(parent, false);
            plants.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = plants.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Open floor at a spot given as how far along the room and how far across: the room's own rock,
        // fairly flat, and out of the water.
        private static bool FindGround(CaveSection room, float t, float across, Collider rock, List<PoolLife.Surface> pools, out Vector3 root)
        {
            Vector3 path = room.FloorAt(t);
            Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
            Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
            Vector3 start = path + Vector3.up * 2f + right * across * room.SizeAt(t).x;
            root = Vector3.zero;
            if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 6f) || hit.collider != rock || hit.normal.y < 0.6f) return false;
            foreach (PoolLife.Surface pool in pools)
            {
                float dx = hit.point.x - pool.Centre.x, dz = hit.point.z - pool.Centre.z;
                if (dx * dx + dz * dz < (pool.Radius + 0.3f) * (pool.Radius + 0.3f)) return false;
            }
            root = hit.point + Vector3.down * 0.03f;
            return true;
        }

        // A ring of fronds that rise steeply from the root and arch over, each a strip that swells and
        // tapers with every other segment pinched in, so the edges read as leaflets.
        private static void AddFern(MeshBuilder leaves, Vector3 root, float size, System.Random rng)
        {
            int fronds = rng.Next(6, 11);
            for (int f = 0; f < fronds; f++)
            {
                float yaw = (f + Lerp(-0.3f, 0.3f, rng.NextDouble())) / fronds * Mathf.PI * 2f;
                var outward = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float length = size * Lerp(0.75f, 1.1f, rng.NextDouble());
                float rise = Lerp(0.9f, 1.4f, rng.NextDouble());
                float droop = Lerp(0.7f, 1.1f, rng.NextDouble());
                float width = length * Lerp(0.12f, 0.17f, rng.NextDouble());

                int first = leaves.Count;
                for (int s = 0; s <= FrondSegments; s++)
                {
                    float t = (float)s / FrondSegments;
                    Vector3 centre = root + outward * length * t * 0.8f + Vector3.up * length * (rise * t - droop * t * t);
                    float half = width * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.7f)) * (s % 2 == 0 ? 1f : 0.55f) * 0.5f;
                    leaves.Add(centre - side * half, new Vector2(0, t));
                    leaves.Add(centre + side * half, new Vector2(1, t));
                }
                for (int s = 0; s < FrondSegments; s++)
                {
                    int a = first + s * 2;
                    leaves.Triangle(a, a + 2, a + 1);
                    leaves.Triangle(a + 1, a + 2, a + 3);
                }
            }
        }

        // A thin stem leaning a little, topped with a ring of petals tipped slightly up around a small centre.
        private static void AddFlower(MeshBuilder leaves, MeshBuilder petals, Vector3 root, int colour, System.Random rng)
        {
            float height = Lerp(0.2f, 0.5f, rng.NextDouble());
            Vector3 lean = new Vector3(Lerp(-1f, 1f, rng.NextDouble()), 0, Lerp(-1f, 1f, rng.NextDouble())) * 0.06f;
            Vector3 head = root + Vector3.up * height + lean;
            Vector3 side = Vector3.Cross(Vector3.up, (head - root).normalized).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;

            int stem = leaves.Count;
            leaves.Add(root - side * 0.006f, new Vector2(0, 0.1f));
            leaves.Add(root + side * 0.006f, new Vector2(1, 0.1f));
            leaves.Add(head - side * 0.004f, new Vector2(0, 0.6f));
            leaves.Add(head + side * 0.004f, new Vector2(1, 0.6f));
            leaves.Triangle(stem, stem + 2, stem + 1);
            leaves.Triangle(stem + 1, stem + 2, stem + 3);

            float petal = Lerp(0.035f, 0.07f, rng.NextDouble());
            float spin = Lerp(0f, Mathf.PI * 2f, rng.NextDouble());
            var petalUV = new Vector2((colour + 0.5f) / PaletteColours, 0.5f);
            var centreUV = new Vector2((PaletteColours - 0.5f) / PaletteColours, 0.5f);
            for (int p = 0; p < Petals; p++)
            {
                float angle = spin + (float)p / Petals * Mathf.PI * 2f;
                var outward = new Vector3(Mathf.Cos(angle), 0.35f, Mathf.Sin(angle)).normalized;
                Vector3 across = Vector3.Cross(Vector3.up, outward).normalized * petal * 0.45f;
                int first = petals.Count;
                petals.Add(head, petalUV);
                petals.Add(head + outward * petal * 0.6f - across, petalUV);
                petals.Add(head + outward * petal, petalUV);
                petals.Add(head + outward * petal * 0.6f + across, petalUV);
                petals.Triangle(first, first + 1, first + 2);
                petals.Triangle(first, first + 2, first + 3);
            }
            // The centre: a little raised point in the middle of the petals.
            int middle = petals.Count;
            petals.Add(head + Vector3.up * petal * 0.25f, centreUV);
            for (int p = 0; p < Petals; p++)
            {
                float angle = spin + (float)p / Petals * Mathf.PI * 2f;
                petals.Add(head + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * petal * 0.25f, centreUV);
            }
            for (int p = 0; p < Petals; p++)
                petals.Triangle(middle, middle + 1 + (p + 1) % Petals, middle + 1 + p);
        }

        // Points, UVs and triangles for one merged mesh. Every point faces up, so a patch shades softly
        // together; the materials draw both sides, so winding doesn't matter.
        private class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            public int Count => _vertices.Count;

            public void Add(Vector3 point, Vector2 uv)
            {
                _vertices.Add(point);
                _uvs.Add(uv);
            }

            public void Triangle(int a, int b, int c)
            {
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }

            public Mesh ToMesh(string name)
            {
                var normals = new List<Vector3>(_vertices.Count);
                for (int i = 0; i < _vertices.Count; i++) normals.Add(Vector3.up);
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
