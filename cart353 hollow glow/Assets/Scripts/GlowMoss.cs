using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // moss patch on the floor of a glow worm cave, full of tiny glowing worms
    // each worm is its own little agent: hears noise -> goes dark -> tells its neighbours -> relights later
    public class GlowMoss : MonoBehaviour
    {
        private const int Rings = 12;
        private const int Segments = 40;
        private const int Beads = 3;
        private const float NeighbourReach = 0.45f;

        private class Worm
        {
            public Vector3 Position;
            public float Glow = 1f;
            public float StartleAt = float.MaxValue; // when a neighbour's warning reaches it
            public float Strength;                   // how strong that warning is
            public float DarkUntil;
            public int FirstVertex;
            public readonly List<int> Neighbours = new List<int>();
        }

        private readonly List<Worm> _worms = new List<Worm>();
        private Mesh _mesh;
        private Vector2[] _glowUVs;
        private float[] _beadGlow;
        private Light _light;
        private float _lightIntensity;
        private Transform _player;
        private Vector3 _lastPlayer;
        private float _lastFallSpeed;

        public static GlowMoss Build(Transform parent, CaveSection room, List<PoolLife.Surface> pools, Material wormMaterial,
            Color glowColour, System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            if (rock == null) return null;

            // somewhere in the middle of the room, on open floor, not in a pool
            Vector3 centre = Vector3.zero;
            bool found = false;
            for (int tries = 0; tries < 20 && !found; tries++)
            {
                float t = Mathf.Lerp(0.3f, 0.7f, (float)rng.NextDouble());
                Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                Vector3 start = room.FloorAt(t) + Vector3.up * 2f + right * Mathf.Lerp(-0.35f, 0.35f, (float)rng.NextDouble()) * room.SizeAt(t).x;
                if (!rock.Raycast(new Ray(start, Vector3.down), out RaycastHit hit, 6f) || hit.normal.y < 0.7f) continue;
                if (NearPool(hit.point, pools, 1.5f)) continue;
                centre = hit.point;
                found = true;
            }
            if (!found) return null;

            var moss = new GameObject("Glow Moss").AddComponent<GlowMoss>();
            moss.transform.SetParent(parent, false);
            moss.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            float radius = Mathf.Lerp(2.6f, 3.6f, (float)rng.NextDouble());
            moss.BuildPatch(parent, rock, centre, radius, pools, rng);
            moss.BuildWorms(rock, centre, radius, pools, wormMaterial, rng);

            // one soft light so the patch actually lights the floor, dims with the worms
            moss._light = GlowWorms.AddGlow(moss.transform, "Moss Glow", centre + Vector3.up * 0.6f, glowColour, 2.2f, radius + 2f);
            moss._lightIntensity = moss._light.intensity;
            return moss;
        }

        // the moss itself: flat-ish mesh draped on the floor, rock material with the moss channel on
        // edge fades out and dips under the floor so there's no seam
        private void BuildPatch(Transform parent, Collider rock, Vector3 centre, float radius, List<PoolLife.Surface> pools, System.Random rng)
        {
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            var floorColour = new Footings(rock); // just for reading the floor's vertex colours
            float seed = (float)rng.NextDouble() * 100f;
            float wobble2 = (float)rng.NextDouble() * 6.3f, wobble3 = (float)rng.NextDouble() * 6.3f;

            for (int ring = 0; ring <= Rings; ring++)
            {
                float r = (float)ring / Rings;
                int count = ring == 0 ? 1 : Segments;
                for (int s = 0; s < count; s++)
                {
                    float angle = (float)s / Segments * Mathf.PI * 2f;
                    // wobbly outline so it's not a circle
                    float reach = 1f + 0.22f * Mathf.Sin(angle * 2f + wobble2) + 0.12f * Mathf.Sin(angle * 3f + wobble3);
                    Vector3 spot = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius * r * reach;
                    Vector3 point = spot;
                    float open = 1f;
                    Color colour = new Color(1f, 0f, 0f, 1f);
                    if (rock.Raycast(new Ray(spot + Vector3.up * 2f, Vector3.down), out RaycastHit hit, 5f))
                    {
                        point = hit.point;
                        open = hit.normal.y;
                        colour = floorColour.ColourAt(hit);
                    }
                    // ragged edge: noise eats into the outer part
                    float edge = Mathf.PerlinNoise(point.x * 1.3f + seed, point.z * 1.3f + seed);
                    float thick = Mathf.Clamp01((1f - r) * 3.2f - edge * 0.9f + 0.25f);
                    if (NearPool(point, pools, 0.2f)) thick = 0f;
                    thick *= Mathf.SmoothStep(0.45f, 0.8f, open); // no moss up walls
                    float lumps = Mathf.PerlinNoise(point.x * 4f + seed, point.z * 4f - seed);
                    vertices.Add(point + Vector3.up * (thick * (0.02f + 0.03f * lumps) - 0.03f * (1f - thick)));
                    // floor colour at the edge, moss in the middle
                    colour.g *= 1f - thick;
                    colour.b = Mathf.Max(colour.b, thick);
                    colours.Add(colour);
                }
            }

            for (int s = 0; s < Segments; s++)
            {
                int n = (s + 1) % Segments;
                AddTriangle(vertices, triangles, 0, 1 + s, 1 + n);
                for (int ring = 1; ring < Rings; ring++)
                {
                    int inner = 1 + (ring - 1) * Segments, outer = inner + Segments;
                    AddTriangle(vertices, triangles, inner + s, outer + s, outer + n);
                    AddTriangle(vertices, triangles, inner + s, outer + n, inner + n);
                }
            }

            var mesh = new Mesh { name = "Moss Patch", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var patch = new GameObject("Moss Patch");
            patch.transform.SetParent(transform, false);
            patch.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = patch.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = parent.GetComponent<MeshRenderer>()?.sharedMaterial;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // worms scattered over the thick part of the moss, each a little 3 bead body
        private void BuildWorms(Collider rock, Vector3 centre, float radius, List<PoolLife.Surface> pools, Material material, System.Random rng)
        {
            var vertices = new List<Vector3>();
            var phases = new List<Vector2>();
            var triangles = new List<int>();
            var beadGlow = new List<float>();
            int wanted = Mathf.RoundToInt(radius * radius * 26f);

            for (int i = 0; i < wanted * 3 && _worms.Count < wanted; i++)
            {
                // denser toward the middle
                float r = Mathf.Pow((float)rng.NextDouble(), 0.75f) * radius * 0.85f;
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                Vector3 spot = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * r;
                if (!rock.Raycast(new Ray(spot + Vector3.up * 2f, Vector3.down), out RaycastHit hit, 5f) || hit.normal.y < 0.7f) continue;
                if (NearPool(hit.point, pools, 0.3f)) continue;

                var worm = new Worm { Position = hit.point + Vector3.up * 0.04f, FirstVertex = vertices.Count };
                float phase = (float)rng.NextDouble();
                float heading = (float)rng.NextDouble() * Mathf.PI * 2f;
                float curl = Mathf.Lerp(-0.8f, 0.8f, (float)rng.NextDouble());
                Vector3 bead = worm.Position;
                for (int b = 0; b < Beads; b++)
                {
                    // head is the brightest, tail fades
                    float size = b == 0 ? 0.016f : 0.013f - b * 0.002f;
                    AddBead(vertices, phases, triangles, beadGlow, bead, size, phase, b == 0 ? 1f : 0.55f - b * 0.12f);
                    heading += curl;
                    bead += new Vector3(Mathf.Cos(heading), 0, Mathf.Sin(heading)) * 0.022f;
                }
                _worms.Add(worm);
            }

            // who's close enough to pass the warning to
            for (int a = 0; a < _worms.Count; a++)
            for (int b = a + 1; b < _worms.Count; b++)
            {
                if ((_worms[a].Position - _worms[b].Position).sqrMagnitude > NeighbourReach * NeighbourReach) continue;
                _worms[a].Neighbours.Add(b);
                _worms[b].Neighbours.Add(a);
            }

            _beadGlow = beadGlow.ToArray();
            _glowUVs = new Vector2[vertices.Count];
            for (int v = 0; v < _glowUVs.Length; v++) _glowUVs[v] = new Vector2(_beadGlow[v], 0);
            _mesh = new Mesh { name = "Moss Worms", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.SetVertices(vertices);
            _mesh.SetUVs(0, _glowUVs);
            _mesh.SetUVs(1, phases);
            _mesh.SetTriangles(triangles, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            var worms = new GameObject("Moss Worms");
            worms.transform.SetParent(transform, false);
            worms.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = worms.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void OnEnable() => Noise.Made += Heard;
        private void OnDisable() => Noise.Made -= Heard;

        // something loud somewhere (pickaxe hits), same reaction as hearing the player
        private void Heard(Vector3 position, float loudness)
        {
            float hearing = loudness * 8f;
            float now = Time.time;
            for (int i = 0; i < _worms.Count; i++)
            {
                Worm worm = _worms[i];
                float distance = Vector3.Distance(worm.Position, position);
                if (distance >= hearing) continue;
                float strength = loudness * (1f - distance / hearing * 0.5f);
                if (now < worm.DarkUntil) worm.DarkUntil = Mathf.Max(worm.DarkUntil, now + DarkTime(strength, i));
                else Startle(i, strength, now);
            }
        }

        private void Start()
        {
            var player = FindAnyObjectByType<PlayerController>();
            if (player == null) return;
            _player = player.transform;
            _lastPlayer = _player.position;
        }

        private void Update()
        {
            if (_mesh == null || _player == null || Time.deltaTime <= 0) return;
            float now = Time.time;

            // how loud the player is: standing = silent, walking = a bit, sprinting = loud, landing a jump = loud
            Vector3 moved = (_player.position - _lastPlayer) / Time.deltaTime;
            _lastPlayer = _player.position;
            float fall = -moved.y;
            float speed = new Vector2(moved.x, moved.z).magnitude;
            float loudness = Mathf.Pow(Mathf.InverseLerp(0.5f, 6f, speed), 1.5f);
            if (_lastFallSpeed > 3f && fall < 1f) loudness = 1f; // just landed
            _lastFallSpeed = fall;
            float hearing = loudness * 6.5f;

            float total = 0;
            for (int i = 0; i < _worms.Count; i++)
            {
                Worm worm = _worms[i];
                bool dark = now < worm.DarkUntil;

                // hears the player directly
                if (hearing > 0)
                {
                    float distance = Vector3.Distance(worm.Position, _player.position);
                    if (distance < hearing)
                    {
                        float strength = loudness * (1f - distance / hearing * 0.5f);
                        if (dark) worm.DarkUntil = Mathf.Max(worm.DarkUntil, now + DarkTime(strength, i)); // keeps them down while it's loud
                        else Startle(i, strength, now);
                        dark = true;
                    }
                }

                // a neighbour's warning arrived
                if (!dark && now >= worm.StartleAt)
                {
                    Startle(i, worm.Strength, now);
                    dark = true;
                }

                // fade fast to dark, come back slow
                float target = dark ? 0.04f : 1f;
                float rate = dark ? 9f : 0.7f;
                worm.Glow = Mathf.MoveTowards(worm.Glow, target, rate * Time.deltaTime);
                total += worm.Glow;
                for (int v = 0; v < Beads * BeadVertices; v++)
                {
                    int index = worm.FirstVertex + v;
                    _glowUVs[index].x = _beadGlow[index] * worm.Glow;
                }
            }
            _mesh.SetUVs(0, _glowUVs);
            if (_light != null && _worms.Count > 0) _light.intensity = _lightIntensity * (0.1f + 0.9f * total / _worms.Count);
        }

        // goes dark, then passes a weaker warning to its neighbours a moment later
        private void Startle(int index, float strength, float now)
        {
            Worm worm = _worms[index];
            worm.DarkUntil = now + DarkTime(strength, index);
            worm.StartleAt = float.MaxValue;
            float passed = strength - 0.11f;
            if (passed < 0.12f) return; // too weak to spread any further
            foreach (int n in worm.Neighbours)
            {
                Worm neighbour = _worms[n];
                if (now < neighbour.DarkUntil) continue;
                float arrives = now + 0.09f + 0.08f * Hash(index * 31 + n);
                if (arrives < neighbour.StartleAt || passed > neighbour.Strength)
                {
                    neighbour.StartleAt = Mathf.Min(neighbour.StartleAt, arrives);
                    neighbour.Strength = Mathf.Max(neighbour.Strength, passed);
                }
            }
        }

        // stronger scare = longer dark, plus a random bit so they relight one by one
        private static float DarkTime(float strength, int index) => 1.2f + 2.5f * strength + 1.8f * Hash(index * 17 + 3);

        // cheap stable random 0-1 per number
        private static float Hash(int n)
        {
            n = (n << 13) ^ n;
            return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f;
        }

        private static bool NearPool(Vector3 point, List<PoolLife.Surface> pools, float margin)
        {
            if (pools == null) return false;
            foreach (PoolLife.Surface pool in pools)
            {
                float dx = point.x - pool.Centre.x, dz = point.z - pool.Centre.z;
                if (dx * dx + dz * dz < (pool.Radius + margin) * (pool.Radius + margin)) return true;
            }
            return false;
        }

        // round bead: small squashed ball (pole, 3 rings of 8, pole), faces wound outward
        internal const int BeadVertices = 26;

        internal static void AddBead(List<Vector3> vertices, List<Vector2> phases, List<int> triangles, List<float> glow,
            Vector3 centre, float size, float phase, float brightness)
        {
            const int rings = 3, segments = 8;
            int first = vertices.Count;
            var squash = new Vector3(1f, 0.7f, 1f);
            void Point(Vector3 p)
            {
                vertices.Add(centre + Vector3.Scale(p, squash) * size);
                phases.Add(new Vector2(phase, 0)); // y = 0 so the worm shader doesn't sway them
                glow.Add(brightness);
            }
            Point(Vector3.up);
            for (int r = 1; r <= rings; r++)
            {
                float down = Mathf.PI * r / (rings + 1);
                for (int s = 0; s < segments; s++)
                {
                    float around = s * Mathf.PI * 2f / segments;
                    Point(new Vector3(Mathf.Sin(down) * Mathf.Cos(around), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Sin(around)));
                }
            }
            Point(Vector3.down);
            int bottom = first + 1 + rings * segments;

            void Face(int a, int b, int c)
            {
                // flip if it'd face inward
                Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Vector3.Dot(normal, (vertices[a] + vertices[b] + vertices[c]) / 3f - centre) < 0) (b, c) = (c, b);
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }
            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                Face(first, first + 1 + s, first + 1 + n);
                for (int r = 0; r < rings - 1; r++)
                {
                    int a = first + 1 + r * segments;
                    int b = a + segments;
                    Face(a + s, b + s, b + n);
                    Face(a + s, b + n, a + n);
                }
                int last = first + 1 + (rings - 1) * segments;
                Face(last + s, bottom, last + n);
            }
        }

        // triangle facing up
        private static void AddTriangle(List<Vector3> vertices, List<int> triangles, int a, int b, int c)
        {
            if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y < 0) (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }
}
