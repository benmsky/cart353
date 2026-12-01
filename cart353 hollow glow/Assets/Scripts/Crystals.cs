using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Clusters of glowing crystals growing out of a room's rock. Each cluster starts where a ray from the
    // middle of the room meets the floor, a wall or the roof, and fans a handful of six-sided crystals out
    // from that spot along the surface's facing: one or two big ones and smaller ones around them. Every
    // face is cut flat, so they catch light like gems. They're merged into one solid mesh.
    public static class Crystals
    {
        private const int Sides = 6;

        // Full rooms get bigger crystals, violet light and drifting motes; halls get a few small clusters.
        public static GameObject Build(Transform parent, CaveSection room, int clusters, float maxLength, float floorLevel,
            Material material, Material moteMaterial, Color colour, bool roomEffects, System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            // A mound of rock around the foot of each cluster, and broken stone where it pushed its way out.
            var footings = new Footings(rock);
            var vertices = new List<Vector3>();
            var along = new List<Vector2>();
            var phases = new List<Vector2>();
            var triangles = new List<int>();
            // Where each cluster's glow sits and how big its biggest crystal is, for lighting the rock around it.
            var glows = new List<(Vector3 position, float size)>();

            for (int c = 0; c < clusters; c++)
            {
                // A ray from somewhere inside the room, in a random direction, to find rock to grow from.
                float t = Lerp(0.2f, 0.8f, rng.NextDouble());
                Vector3 floor = room.FloorAt(t);
                Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                float ceiling = room.CeilingAt(t, floorLevel);
                Vector3 origin = floor + Vector3.up * ceiling * Lerp(0.25f, 0.6f, rng.NextDouble())
                    + right * Lerp(-0.4f, 0.4f, rng.NextDouble()) * room.SizeAt(t).x;
                Vector3 direction = Random3(rng);
                if (!Physics.Raycast(origin, direction, out RaycastHit hit, ceiling * 2f) || hit.collider != rock) continue;

                int crystals = rng.Next(3, 10);
                float hero = Lerp(0.5f, 1f, rng.NextDouble()) * maxLength;
                glows.Add((hit.point + hit.normal * hero * 0.6f, hero));
                footings.Mound(hit.point, hit.normal, hero * 0.5f + 0.25f, hero * 0.2f, rng);
                // Stones only stay put on ground that's fairly level.
                if (hit.normal.y > 0.3f)
                    footings.Rubble(hit.point, hit.normal, hero * 0.9f + 0.3f, Mathf.Clamp(hero * 0.08f, 0.05f, 0.22f), rng.Next(5, 13), rng);
                for (int i = 0; i < crystals; i++)
                {
                    // The first is the biggest; the rest are smaller and lean further out.
                    float size = i == 0 ? hero : hero * Lerp(0.2f, 0.7f, rng.NextDouble());
                    float spread = i == 0 ? 0.25f : 0.75f;
                    Vector3 grow = (hit.normal + Random3(rng) * spread).normalized;
                    Vector3 root = hit.point + (Random3(rng) * 0.25f * hero) - hit.normal * 0.15f * size;
                    AddCrystal(vertices, along, phases, triangles, root, grow, size, size * Lerp(0.1f, 0.17f, rng.NextDouble()),
                        (float)rng.NextDouble(), rng);
                }
            }

            footings.Build(parent, "Crystal Footings");

            var mesh = new Mesh { name = "Crystals", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, along);
            mesh.SetUVs(1, phases);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var crystalsObject = new GameObject("Crystals");
            crystalsObject.transform.SetParent(parent, false);
            crystalsObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = crystalsObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            if (vertices.Count > 0) crystalsObject.AddComponent<MeshCollider>().sharedMesh = mesh;

            // The biggest clusters light the rock around them, brighter and further the bigger they are.
            // Kept to the largest few, since every light has a cost.
            glows.Sort((a, b) => b.size.CompareTo(a.size));
            for (int i = 0; i < Mathf.Min(glows.Count, roomEffects ? 18 : 4); i++)
            {
                float size = Mathf.Clamp(glows[i].size, 0.4f, 2.5f);
                GlowWorms.AddGlow(crystalsObject.transform, "Cluster Light", glows[i].position, colour,
                    (roomEffects ? 3.5f : 2f) * size, 2.5f + size * 2.5f);
            }

            if (roomEffects)
            {
                // A soft violet wash on the rock, kept inside the room like the glow-worm lights.
                for (int i = 0; i < 3; i++)
                {
                    float t = 0.3f + i * 0.2f;
                    float ceiling = room.CeilingAt(t, floorLevel);
                    var light = new GameObject("Crystal Light").AddComponent<Light>();
                    light.transform.SetParent(crystalsObject.transform, false);
                    light.transform.position = room.FloorAt(t) + Vector3.up * ceiling * 0.4f;
                    light.type = LightType.Point;
                    light.color = Color.Lerp(Color.white, colour, 0.6f);
                    light.intensity = 4f;
                    light.range = Mathf.Max(room.SizeAt(t).x, ceiling * 0.5f) * 1.1f;
                    light.shadows = LightShadows.None;
                }
                if (moteMaterial != null) GlowWorms.AddMotes(crystalsObject.transform, room, floorLevel, moteMaterial, colour);
            }
            return crystalsObject;
        }

        // A six-sided prism with a pointed tip. Every face gets its own corners so it shades flat, like a cut gem.
        private static void AddCrystal(List<Vector3> vertices, List<Vector2> along, List<Vector2> phases, List<int> triangles,
            Vector3 root, Vector3 grow, float length, float radius, float phase, System.Random rng)
        {
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, grow) * Quaternion.Euler(0, Lerp(0f, 60f, rng.NextDouble()), 0);
            float shoulder = Lerp(0.65f, 0.82f, rng.NextDouble());
            Vector3 tip = root + grow * length;
            var bottom = new Vector3[Sides];
            var top = new Vector3[Sides];
            for (int s = 0; s < Sides; s++)
            {
                float angle = (float)s / Sides * Mathf.PI * 2f;
                Vector3 offset = turn * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                bottom[s] = root + offset;
                top[s] = root + grow * length * shoulder + offset * 0.92f;
            }

            for (int s = 0; s < Sides; s++)
            {
                int n = (s + 1) % Sides;
                // Side face.
                int first = vertices.Count;
                Add(vertices, along, phases, bottom[s], 0, phase);
                Add(vertices, along, phases, bottom[n], 0, phase);
                Add(vertices, along, phases, top[s], shoulder, phase);
                Add(vertices, along, phases, top[n], shoulder, phase);
                triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                // Facet leading up to the tip.
                first = vertices.Count;
                Add(vertices, along, phases, top[s], shoulder, phase);
                Add(vertices, along, phases, top[n], shoulder, phase);
                Add(vertices, along, phases, tip, 1, phase);
                triangles.AddRange(new[] { first, first + 2, first + 1 });
            }
        }

        private static void Add(List<Vector3> vertices, List<Vector2> along, List<Vector2> phases, Vector3 point, float howFar, float phase)
        {
            vertices.Add(point);
            along.Add(new Vector2(howFar, 0));
            phases.Add(new Vector2(phase, 0));
        }

        // A random direction, evenly spread over a sphere.
        private static Vector3 Random3(System.Random rng)
        {
            float z = Lerp(-1f, 1f, rng.NextDouble());
            float angle = Lerp(0f, Mathf.PI * 2f, rng.NextDouble());
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(Mathf.Cos(angle) * r, z, Mathf.Sin(angle) * r);
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
