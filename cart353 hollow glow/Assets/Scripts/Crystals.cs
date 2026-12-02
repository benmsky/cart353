using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // crystal clusters that grow by DLA (diffusion limited aggregation) from where a ray hits rock
    // flat faces so they look cut. each cluster is its own object so it can be mined
    public static class Crystals
    {
        private const int Sides = 6;

        // rooms get bigger crystals + lights + motes, halls just a few small ones
        public static GameObject Build(Transform parent, CaveSection room, int clusters, float maxLength, float floorLevel,
            Material material, Material moteMaterial, Color colour, bool roomEffects, System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            // mound + rubble around each cluster
            var footings = new Footings(rock);
            var crystalsObject = new GameObject("Crystals");
            crystalsObject.transform.SetParent(parent, false);
            var built = new List<CrystalCluster>();

            for (int c = 0; c < clusters; c++)
            {
                // random ray from inside the room to find rock
                float t = Lerp(0.2f, 0.8f, rng.NextDouble());
                Vector3 floor = room.FloorAt(t);
                Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                float ceiling = room.CeilingAt(t, floorLevel);
                Vector3 origin = floor + Vector3.up * ceiling * Lerp(0.25f, 0.6f, rng.NextDouble())
                    + right * Lerp(-0.4f, 0.4f, rng.NextDouble()) * room.SizeAt(t).x;
                Vector3 direction = Random3(rng);
                if (!Physics.Raycast(origin, direction, out RaycastHit hit, ceiling * 2f) || hit.collider != rock) continue;

                float hero = Lerp(0.5f, 1f, rng.NextDouble()) * maxLength;
                footings.Mound(hit.point, hit.normal, hero * 0.6f + 0.25f, hero * 0.2f, rng);
                // rubble only on flat-ish ground
                if (hit.normal.y > 0.3f)
                    footings.Rubble(hit.point, hit.normal, hero * 1f + 0.3f, Mathf.Clamp(hero * 0.08f, 0.05f, 0.22f), rng.Next(5, 13), rng);

                CrystalCluster cluster = Grow(crystalsObject.transform, hit.point, hit.normal, hero, material, rng);
                cluster.Colour = colour;
                cluster.DustMaterial = moteMaterial;
                built.Add(cluster);
            }

            footings.Build(parent, "Crystal Footings");

            // lights for the biggest clusters only, lights are expensive
            // light lives on the cluster so mining it kills the light too
            built.Sort((a, b) => b.Size.CompareTo(a.Size));
            for (int i = 0; i < Mathf.Min(built.Count, roomEffects ? 18 : 4); i++)
            {
                float size = Mathf.Clamp(built[i].Size, 0.4f, 2.5f);
                built[i].Glow = GlowWorms.AddGlow(built[i].transform, "Cluster Light", built[i].Root + built[i].Normal * built[i].Size * 0.6f,
                    colour, (roomEffects ? 3.5f : 2f) * size, 2.5f + size * 2.5f);
            }

            if (roomEffects)
            {
                // violet wash light in the room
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

        // one cluster grown with DLA:
        // seed on the rock, random walkers wander around it and stick when they bump into the cluster
        // every stuck walker = a crystal growing off the one it stuck to, so it branches naturally
        private static CrystalCluster Grow(Transform parent, Vector3 root, Vector3 normal, float hero, Material material, System.Random rng)
        {
            Vector3 side = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 other = Vector3.Cross(normal, side);
            float spacing = hero * 0.22f;
            int count = rng.Next(12, 28);

            // local space, y = away from the rock
            var points = new List<Vector3> { Vector3.zero };
            var parents = new List<int> { -1 };
            float reach = 0f; // how far the cluster spreads so far

            for (int k = 1; k < count; k++)
            {
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    // spawn on a dome just outside the cluster
                    Vector3 pos = Random3(rng);
                    pos.y = Mathf.Abs(pos.y) * 0.8f + 0.2f;
                    pos = pos.normalized * (reach + spacing * 2f);
                    bool stuck = false;
                    for (int step = 0; step < 300; step++)
                    {
                        int nearest = Nearest(points, pos, out float distance);
                        if (distance < spacing)
                        {
                            // stick right next to whatever it touched
                            Vector3 away = pos - points[nearest];
                            if (away.sqrMagnitude < 1e-6f) away = Vector3.up;
                            pos = points[nearest] + away.normalized * spacing;
                            pos.y = Mathf.Max(pos.y, 0f);
                            points.Add(pos);
                            parents.Add(nearest);
                            reach = Mathf.Max(reach, pos.magnitude);
                            stuck = true;
                            break;
                        }
                        if (pos.magnitude > reach + spacing * 5f) break; // wandered off, try again
                        // big jumps when far, small steps up close. slight pull to the seed so it doesn't take forever
                        float stepLength = Mathf.Max(spacing * 0.4f, distance - spacing);
                        pos += (Random3(rng) - pos.normalized * 0.25f) * stepLength;
                        if (pos.y < spacing * 0.1f) pos.y = Mathf.Abs(pos.y) + spacing * 0.1f; // bounce off the rock
                    }
                    if (stuck) break;
                }
            }

            // how many crystals grow off each one, so the trunk ones end up biggest
            var descendants = new int[points.Count];
            for (int i = points.Count - 1; i > 0; i--) descendants[parents[i]] += descendants[i] + 1;

            Vector3 World(Vector3 local) => root + side * local.x + normal * local.y + other * local.z;

            // seed = the big one, mostly straight out
            var pieces = new List<CrystalPiece>
            {
                Piece(root - normal * 0.15f * hero, (normal + Random3(rng) * 0.2f).normalized, hero, hero * Lerp(0.12f, 0.17f, rng.NextDouble()), rng),
            };
            for (int i = 1; i < points.Count; i++)
            {
                Vector3 from = World(points[parents[i]]);
                Vector3 to = World(points[i]);
                Vector3 grow = ((to - from).normalized + normal * 0.7f).normalized;
                float share = Mathf.Sqrt((descendants[i] + 1f) / points.Count);
                float length = hero * Mathf.Lerp(0.25f, 0.8f, share) * Lerp(0.8f, 1.15f, rng.NextDouble());
                pieces.Add(Piece(from - normal * 0.12f * length, grow, length, length * Lerp(0.1f, 0.17f, rng.NextDouble()), rng));
            }
            Mesh mesh = CrystalMesh(pieces);

            var clusterObject = new GameObject("Crystal Cluster");
            clusterObject.transform.SetParent(parent, false);
            clusterObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = clusterObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            clusterObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            var cluster = clusterObject.AddComponent<CrystalCluster>();
            cluster.Root = root;
            cluster.Normal = normal;
            cluster.Size = hero;
            cluster.Pieces = pieces;
            return cluster;
        }

        // closest point in the cluster + how far
        private static int Nearest(List<Vector3> points, Vector3 pos, out float distance)
        {
            int best = 0;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                float sqr = (points[i] - pos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            distance = Mathf.Sqrt(bestSqr);
            return best;
        }

        private static CrystalPiece Piece(Vector3 root, Vector3 grow, float length, float radius, System.Random rng) => new CrystalPiece
        {
            Root = root, Grow = grow, Length = length, Radius = radius,
            Phase = (float)rng.NextDouble(), Spin = Lerp(0f, 60f, rng.NextDouble()), Shoulder = Lerp(0.65f, 0.82f, rng.NextDouble()),
        };

        // whole crystals -> one mesh
        internal static Mesh CrystalMesh(List<CrystalPiece> pieces)
        {
            var mesh = new MeshParts();
            foreach (CrystalPiece piece in pieces) AddCrystal(mesh.Vertices, mesh.Along, mesh.Phases, mesh.Triangles, piece);
            return mesh.Build("Crystal Cluster");
        }

        // what's left after mining: each crystal snapped off low with a jagged broken top
        internal static Mesh StumpMesh(List<CrystalPiece> pieces, System.Random rng)
        {
            var mesh = new MeshParts();
            foreach (CrystalPiece piece in pieces) AddStump(mesh, piece, rng);
            return mesh.Build("Crystal Stumps");
        }

        // one small loose crystal centred on its own origin, for flying shards
        internal static Mesh ShardMesh(float length, float radius, System.Random rng)
        {
            var mesh = new MeshParts();
            AddCrystal(mesh.Vertices, mesh.Along, mesh.Phases, mesh.Triangles, Piece(Vector3.down * length * 0.5f, Vector3.up, length, radius, rng));
            return mesh.Build("Crystal Shard");
        }

        private static void AddStump(MeshParts mesh, CrystalPiece piece, System.Random rng)
        {
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, piece.Grow) * Quaternion.Euler(0, piece.Spin, 0);
            float cut = piece.Length * Lerp(0.14f, 0.3f, rng.NextDouble());
            var bottom = new Vector3[Sides];
            var top = new Vector3[Sides];
            for (int s = 0; s < Sides; s++)
            {
                float angle = (float)s / Sides * Mathf.PI * 2f;
                Vector3 offset = turn * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * piece.Radius;
                bottom[s] = piece.Root + offset;
                // jagged break, every corner snapped at a different height
                top[s] = piece.Root + piece.Grow * cut * Lerp(0.65f, 1.35f, rng.NextDouble()) + offset * 0.97f;
            }
            Vector3 middle = piece.Root + piece.Grow * cut * Lerp(0.8f, 1.25f, rng.NextDouble());
            for (int s = 0; s < Sides; s++)
            {
                int n = (s + 1) % Sides;
                int first = mesh.Vertices.Count;
                Add(mesh.Vertices, mesh.Along, mesh.Phases, bottom[s], 0, piece.Phase);
                Add(mesh.Vertices, mesh.Along, mesh.Phases, bottom[n], 0, piece.Phase);
                Add(mesh.Vertices, mesh.Along, mesh.Phases, top[s], 0.3f, piece.Phase);
                Add(mesh.Vertices, mesh.Along, mesh.Phases, top[n], 0.3f, piece.Phase);
                mesh.Triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                // broken face, glows a bit brighter
                first = mesh.Vertices.Count;
                Add(mesh.Vertices, mesh.Along, mesh.Phases, top[s], 0.45f, piece.Phase);
                Add(mesh.Vertices, mesh.Along, mesh.Phases, top[n], 0.45f, piece.Phase);
                Add(mesh.Vertices, mesh.Along, mesh.Phases, middle, 0.55f, piece.Phase);
                mesh.Triangles.AddRange(new[] { first, first + 2, first + 1 });
            }
        }

        // lists for building a crystal mesh
        private class MeshParts
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> Along = new List<Vector2>();
            public readonly List<Vector2> Phases = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(Vertices);
                mesh.SetUVs(0, Along);
                mesh.SetUVs(1, Phases);
                mesh.SetTriangles(Triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // six sided crystal with a point, own verts per face so it's flat shaded
        private static void AddCrystal(List<Vector3> vertices, List<Vector2> along, List<Vector2> phases, List<int> triangles, CrystalPiece piece)
        {
            Vector3 root = piece.Root, grow = piece.Grow;
            float length = piece.Length, radius = piece.Radius, phase = piece.Phase, shoulder = piece.Shoulder;
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, grow) * Quaternion.Euler(0, piece.Spin, 0);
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
                // side
                int first = vertices.Count;
                Add(vertices, along, phases, bottom[s], 0, phase);
                Add(vertices, along, phases, bottom[n], 0, phase);
                Add(vertices, along, phases, top[s], shoulder, phase);
                Add(vertices, along, phases, top[n], shoulder, phase);
                triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                // tip facet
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

        // random direction on a sphere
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
