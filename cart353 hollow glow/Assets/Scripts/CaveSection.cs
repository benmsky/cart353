using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // How the rock is roughed up. Shared by every section so the walls match where they meet.
    [System.Serializable]
    public class RockSettings
    {
        public float NoiseScale = 0.35f;
        [Range(0, 0.6f)] public float WallRoughness = 0.38f;
        [Range(0, 0.2f)] public float FloorRoughness = 0.04f;
        // How far the floor rises and dips in mounds and hollows, in metres. The same everywhere, so floors
        // still meet seamlessly where sections join.
        public float FloorBump = 0.35f;
        // Metre-sized lumps over the walls and roof, on top of the big bulges, in metres.
        public float WallDetail = 0.18f;
        [Range(0, 0.9f)] public float FloorLevel = 0.55f;
        // Distance from the centre over which the fine bumps apply; beyond it the rock bulges broadly.
        public float BumpReach = 2.5f;
        public float RingSpacing = 0.35f;
        public int VertsPerRing = 96;
        [System.NonSerialized] public Vector3 NoiseOffset;
    }

    // One length of cave: a hall, a chamber, or the main cave. The points trace the floor,
    // and the rock is a noisy tube wrapped around them. Sections join seamlessly because each
    // starts on the same point, direction and size that the one before it ended on.
    public class CaveSection
    {
        public readonly List<Vector3> Points = new List<Vector3>();

        // Half-width and half-height of the rock at the start, the widest part, and the end.
        public Vector2 StartSize, PeakSize, EndSize;
        // Share of the length spent growing from the start size to the peak (and back down to the end).
        public float Blend = 0.3f;
        // 0 keeps the roof closed; higher cuts the opening further down the walls.
        public float SkyOpening;

        // The rock's own character, strongest through the middle and fading out at both ends so every
        // section still meets its neighbours on plain rock. Roughness multiplies the wall bumps; crevices
        // are vertical cracks this deep (metres) into the walls; alcoves are rounded pockets this deep.
        public float Roughness = 1f;
        public float CreviceDepth;
        public float AlcoveDepth;
        // Sand-and-rocks ground with moss across the floor, fading out up the walls and toward both ends.
        public bool GrassyFloor;
        // Moss on the walls. It needs light, so only sunlit rooms grow it.
        public bool MossyWalls;

        private int Segments => Points.Count - 1;

        public Vector3 EndPoint => Points[Points.Count - 1];
        public Vector3 EndDirection => (Points[Points.Count - 1] - Points[Points.Count - 2]).normalized;

        // Floor point at t (0 to 1) along the section.
        public Vector3 FloorAt(float t) => Sample(t * Segments);

        public Vector2 SizeAt(float t)
        {
            float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Blend));
            float shrink = Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - t) / Blend));
            Vector2 size = Vector2.Lerp(StartSize, PeakSize, grow);
            return Vector2.Lerp(EndSize, size, shrink);
        }

        // 0 at both ends, rising to 1 through the middle: how much of the section's own character shows.
        private float CharacterAt(float t)
        {
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Blend)) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - t) / Blend));
        }

        // Height of the rock above the floor at t, ignoring noise.
        public float CeilingAt(float t, float floorLevel) => SizeAt(t).y * (1 + floorLevel);

        // How open the roof is at t: wide open through the middle, closing before the joins.
        private float OpenAt(float t)
        {
            if (SkyOpening <= 0) return 0;
            float edge = Blend * 0.6f;
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01((Mathf.Min(t, 1 - t) - edge) / 0.15f));
        }

        public Mesh BuildMesh(RockSettings rock, ref float uvDistance)
        {
            float length = 0;
            for (int i = 1; i < Points.Count; i++) length += Vector3.Distance(Points[i - 1], Points[i]);
            int rings = Mathf.Max(2, Mathf.CeilToInt(length / rock.RingSpacing) + 1);
            int ringVerts = rock.VertsPerRing;

            var vertices = new Vector3[rings * ringVerts];
            var uvs = new Vector2[vertices.Length];
            // Red is how open the rock is: 1 on plain rock, falling toward 0 deep in a crack, a pocket
            // or a hollow. Green is how much of the floor is sand-and-rocks ground. Blue is moss on the walls.
            // The rock shader reads all three.
            var colors = new Color[vertices.Length];
            var cut = new float[vertices.Length]; // above 0 means the vertex is past the roof opening's edge

            Vector3 previousFloor = Sample(0);
            for (int r = 0; r < rings; r++)
            {
                float t = (float)r / (rings - 1);
                float u = t * Segments;
                Vector3 floor = Sample(u);
                uvDistance += Vector3.Distance(previousFloor, floor);
                previousFloor = floor;

                Vector3 tangent = Tangent(u).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
                Vector3 up = Vector3.Cross(tangent, right);
                Vector2 size = SizeAt(t);
                float openness = OpenAt(t);
                float character = CharacterAt(t);
                float roughnessScale = Mathf.Lerp(1f, Roughness, character);
                // Lift the tube so its flattened floor sits on the path, letting tall rooms grow upward.
                Vector3 centre = floor + up * rock.FloorLevel * size.y;

                for (int v = 0; v < ringVerts; v++)
                {
                    float angle = (float)v / ringVerts * Mathf.PI * 2f;
                    float sin = Mathf.Sin(angle);
                    Vector3 offset = right * Mathf.Cos(angle) * size.x + up * sin * size.y;
                    bool isFloor = sin < -rock.FloorLevel;

                    // Fine bumps stay rock-sized however big the room, or big rooms turn into ridged ribs.
                    // Past that size, the extra reach gets broad, slow bulges instead.
                    float n = Noise(centre + offset, rock) - 0.5f;
                    float broad = Noise((centre + offset) * 0.3f, rock) - 0.5f;
                    float roughness = isFloor ? rock.FloorRoughness : rock.WallRoughness * roughnessScale;
                    float reach = offset.magnitude;
                    float bump = 2f * roughness * (n * Mathf.Min(reach, rock.BumpReach) + broad * Mathf.Max(reach - rock.BumpReach, 0));
                    if (!isFloor) bump += Lumps(centre + offset, 2.2f, 41f, rock) * rock.WallDetail * roughnessScale;
                    float crack = 0, pocket = 0;
                    if (!isFloor && character > 0)
                    {
                        crack = Crevice(centre + offset, rock) * character;
                        pocket = Alcove(centre + offset, sin, rock) * character;
                        bump += crack * CreviceDepth + pocket * AlcoveDepth;
                    }
                    Vector3 point = centre + offset + offset / reach * bump;
                    float cavity = crack * Mathf.Clamp01(CreviceDepth / 0.8f) + pocket * Mathf.Clamp01(AlcoveDepth / 1.5f) * 0.45f
                        + Mathf.Max(-n, 0) * 0.5f;

                    // Everything below the floor line is pressed up onto it so the bottom is walkable, but the
                    // line itself rolls in mounds and hollows with smaller rubble-sized lumps on top.
                    float height = Vector3.Dot(point - centre, up);
                    float floorBump = (Lumps(centre + offset, 0.55f, 0f, rock) + Lumps(centre + offset, 1.7f, 17f, rock) * 0.35f) * rock.FloorBump;
                    float floorHeight = -rock.FloorLevel * size.y + floorBump;
                    if (height < floorHeight) point += up * (floorHeight - height);

                    int index = r * ringVerts + v;
                    vertices[index] = point;
                    uvs[index] = new Vector2((float)v / ringVerts * 6f, uvDistance / 4f);
                    float grass = GrassyFloor ? character * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(-rock.FloorLevel - 0.05f, -rock.FloorLevel + 0.25f, sin)) : 0f;
                    // Moss in patches, thickest where the walls meet the floor, and never right at a join.
                    float wallBase = 1f - Mathf.Clamp01(Mathf.Abs(sin + rock.FloorLevel - 0.2f) / 0.45f);
                    float patches = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.56f, 0.64f, Noise((centre + offset) * 0.6f + Vector3.one * 90f, rock)));
                    float moss = MossyWalls ? patches * (0.15f + 0.85f * wallBase) * character : 0f;
                    colors[index] = new Color(1f - Mathf.Clamp01(cavity), grass, moss, 1f);
                    // Slow noise on the cut line gives the roof opening a ragged edge.
                    cut[index] = openness > 0 ? sin + broad * 0.8f - (1f - SkyOpening * openness) : -1f;
                }
            }

            // Wound so the faces point inward, toward a player standing inside the tube.
            // Each triangle is trimmed along the roof opening's edge, so the rim follows a smooth line.
            var clipper = new RoofClipper(vertices, uvs, colors, cut);
            for (int r = 0; r < rings - 1; r++)
            {
                for (int v = 0; v < ringVerts; v++)
                {
                    int a = r * ringVerts + v;
                    int b = r * ringVerts + (v + 1) % ringVerts;
                    int c = a + ringVerts;
                    int d = b + ringVerts;
                    clipper.Add(a, c, b);
                    clipper.Add(b, c, d);
                }
            }

            var mesh = new Mesh { name = "Cave Section", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(clipper.Vertices);
            mesh.SetUVs(0, clipper.Uvs);
            mesh.SetColors(clipper.Colors);
            mesh.SetTriangles(clipper.Triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Past either end the curve continues straight, so a section's end direction is exactly
        // the direction of its last step, and the next section's first step carries it on.
        private Vector3 Point(int i)
        {
            int last = Points.Count - 1;
            if (i < 0) return 2f * Points[0] - Points[1];
            if (i > last) return 2f * Points[last] - Points[last - 1];
            return Points[i];
        }

        // Catmull-Rom curve through the points; u runs from 0 to the segment count.
        private Vector3 Sample(float u)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, Segments - 1);
            float t = u - i;
            Vector3 p0 = Point(i - 1), p1 = Point(i), p2 = Point(i + 1), p3 = Point(i + 2);
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);
        }

        private Vector3 Tangent(float u)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, Segments - 1);
            float t = u - i;
            Vector3 p0 = Point(i - 1), p1 = Point(i), p2 = Point(i + 1), p3 = Point(i + 2);
            return 0.5f * ((p2 - p0) + 2f * (2f * p0 - 5f * p1 + 4f * p2 - p3) * t
                + 3f * (3f * p1 - p0 - 3f * p2 + p3) * t * t);
        }

        // Smooth noise stretched to roughly -1 to 1 (this noise bunches up around the middle on its own),
        // at a given frequency and offset so different layers don't line up.
        private static float Lumps(Vector3 p, float frequency, float offset, RockSettings rock)
        {
            return Mathf.Clamp((Noise(p * frequency + Vector3.one * offset, rock) - 0.5f) * 5f, -1f, 1f);
        }

        // Sharp, mostly vertical cracks: noise stretched tall, folded so only a thin line along its
        // middle value is pushed back into the rock.
        private static float Crevice(Vector3 p, RockSettings rock)
        {
            // This noise bunches up around 0.5, so stretch it before folding or every wall is one big groove.
            float n = Noise(new Vector3(p.x * 1.3f, p.y * 0.25f, p.z * 1.3f), rock);
            float ridge = 1f - Mathf.Clamp01(Mathf.Abs(n - 0.5f) * 5f);
            return Mathf.Pow(ridge, 3f);
        }

        // Big rounded pockets: wherever slow noise climbs past a threshold the wall bows out, mostly
        // at standing height on the sides rather than in the roof.
        private static float Alcove(Vector3 p, float sin, RockSettings rock)
        {
            float pocket = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 0.65f, Noise(p * 0.18f + Vector3.one * 50f, rock)));
            float side = 1f - Mathf.Abs(sin);
            return pocket * side * side;
        }

        // Unity only has 2D Perlin noise, so average it across the three planes for a 3D version.
        // Sampled in world space, so two sections touching at the same spot get the same bumps.
        private static float Noise(Vector3 p, RockSettings rock)
        {
            p = p * rock.NoiseScale + rock.NoiseOffset;
            float value = 0, amplitude = 1, total = 0;
            for (int octave = 0; octave < 3; octave++)
            {
                value += amplitude * (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y, p.z) + Mathf.PerlinNoise(p.z, p.x)) / 3f;
                total += amplitude;
                amplitude *= 0.5f;
                p *= 2.1f;
            }
            return value / total;
        }
    }

    // Keeps the part of each triangle on the rock side of the roof opening's edge. Where the edge
    // crosses a triangle, a new vertex goes exactly on the crossing, shared by both triangles beside it.
    public class RoofClipper
    {
        public readonly List<Vector3> Vertices;
        public readonly List<Vector2> Uvs;
        public readonly List<Color> Colors;
        public readonly List<int> Triangles = new List<int>();
        private readonly float[] _cut;
        private readonly Dictionary<long, int> _crossings = new Dictionary<long, int>();

        public RoofClipper(Vector3[] vertices, Vector2[] uvs, Color[] colors, float[] cut)
        {
            Vertices = new List<Vector3>(vertices);
            Uvs = new List<Vector2>(uvs);
            Colors = new List<Color>(colors);
            _cut = cut;
        }

        public void Add(int a, int b, int c)
        {
            bool keepA = _cut[a] <= 0, keepB = _cut[b] <= 0, keepC = _cut[c] <= 0;
            int kept = (keepA ? 1 : 0) + (keepB ? 1 : 0) + (keepC ? 1 : 0);
            if (kept == 3) Emit(a, b, c);
            else if (kept == 1)
            {
                // Rotate so the kept corner comes first; rotating keeps the winding.
                if (keepB) (a, b, c) = (b, c, a);
                else if (keepC) (a, b, c) = (c, a, b);
                Emit(a, Crossing(a, b), Crossing(a, c));
            }
            else if (kept == 2)
            {
                // Rotate so the cut corner comes last.
                if (!keepA) (a, b, c) = (b, c, a);
                else if (!keepB) (a, b, c) = (c, a, b);
                int bc = Crossing(b, c), ca = Crossing(c, a);
                Emit(a, b, bc);
                Emit(a, bc, ca);
            }
        }

        private void Emit(int a, int b, int c)
        {
            Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
        }

        private int Crossing(int i, int j)
        {
            long key = i < j ? (long)i << 32 | (uint)j : (long)j << 32 | (uint)i;
            if (_crossings.TryGetValue(key, out int index)) return index;
            float f = _cut[i] / (_cut[i] - _cut[j]);
            index = Vertices.Count;
            Vertices.Add(Vector3.Lerp(Vertices[i], Vertices[j], f));
            Uvs.Add(Vector2.Lerp(Uvs[i], Uvs[j], f));
            Colors.Add(Color.Lerp(Colors[i], Colors[j], f));
            _crossings.Add(key, index);
            return index;
        }
    }
}
